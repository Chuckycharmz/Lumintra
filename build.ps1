param(
    [ValidateSet('Build', 'Test', 'Publish', 'TestPortable')]
    [string]$Task = 'Build',
    [ValidateSet('win-x64', 'win-arm64')]
    [string]$Runtime = 'win-x64',
    [string]$PortableDirectory = ''
)

$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$localSdk = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
$dotnet = if (Test-Path $localSdk) { $localSdk } else { 'dotnet' }
$staging = $null
$portableRoot = if ($PortableDirectory) { $PortableDirectory } else { "artifacts/portable/$Runtime" }
Push-Location $PSScriptRoot
try {
    switch ($Task) {
        'Build' {
            & $dotnet build Lumintra.slnx -c Release --nologo
            if ($LASTEXITCODE -ne 0) { throw 'Compilation echouee.' }
        }
        'Test' {
            & $dotnet test Lumintra.slnx -c Release --nologo
            if ($LASTEXITCODE -ne 0) { throw 'Tests echoues.' }
            & $dotnet run --project src/Lumintra/Lumintra.csproj -c Release -- --visual-check artifacts/visual-check
            if ($LASTEXITCODE -ne 0) { throw 'Verification WPF echouee.' }
            Get-Content artifacts/visual-check/result.txt
        }
        'TestPortable' {
            $executable = Join-Path $PSScriptRoot "$portableRoot/Lumintra.exe"
            if (-not (Test-Path $executable)) { throw 'Publier avec -Task Publish avant le test portable.' }
            if (@(Get-Process Lumintra -ErrorAction SilentlyContinue).Count -gt 0) {
                throw 'Quitter Lumintra avant le test portable; aucune instance utilisateur ne sera arretee automatiquement.'
            }
            $sandbox = Join-Path $env:TEMP ('Lumintra portable validation ' + [Guid]::NewGuid().ToString('N'))
            $appDirectory = Join-Path $sandbox 'Application alone'
            New-Item $appDirectory -ItemType Directory -Force | Out-Null
            Copy-Item $executable $appDirectory
            $isolatedApp = Join-Path $appDirectory 'Lumintra.exe'
            $results = Join-Path $PSScriptRoot ('artifacts/portable-checks/' + [Guid]::NewGuid().ToString('N'))
            New-Item $results -ItemType Directory -Force | Out-Null
            $environmentBackup = @{}
            foreach ($name in @('DOTNET_ROOT', 'DOTNET_ROOT_X64', 'DOTNET_ROOT_ARM64', 'DOTNET_MULTILEVEL_LOOKUP', 'DOTNET_BUNDLE_EXTRACT_BASE_DIR')) {
                $environmentBackup[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
            }
            try {
                $env:DOTNET_ROOT = Join-Path $sandbox 'No installed runtime'
                $env:DOTNET_ROOT_X64 = $env:DOTNET_ROOT
                $env:DOTNET_ROOT_ARM64 = $env:DOTNET_ROOT
                $env:DOTNET_MULTILEVEL_LOOKUP = '0'
                $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = Join-Path $sandbox 'Extracted runtime'
                foreach ($mode in @('export-licenses', 'visual-check', 'smoke-test', 'restart-check')) {
                    $destination = Join-Path $results $mode
                    $process = Start-Process $isolatedApp -ArgumentList "--$mode", ('"' + $destination + '"') -PassThru -Wait
                    if ($process.ExitCode -ne 0) { throw "Echec portable $mode : $($process.ExitCode). Rapports : $results" }
                    if ($mode -eq 'visual-check') {
                        $report = Join-Path $destination 'result.txt'
                        if (-not (Test-Path $report)) { throw "Rapport visuel absent : $destination" }
                        Get-Content $report
                    }
                    if ($mode -in @('smoke-test', 'restart-check')) {
                        $report = Join-Path $destination 'smoke-result.txt'
                        if (-not (Test-Path $report)) { throw "Rapport de session absent : $destination" }
                        Get-Content $report
                    }
                }
                $diagnostics = Join-Path $results 'startup-diagnostics.txt'
                $process = Start-Process $isolatedApp -ArgumentList '--startup-diagnostics', ('"' + $diagnostics + '"') -PassThru -Wait
                if ($process.ExitCode -ne 0 -or (Get-Content $diagnostics -Raw).Trim() -ne 'portable=true') {
                    throw "L'EXE portable ne porte pas le marqueur LumintraPortable : $diagnostics"
                }
                $notices = Join-Path $results 'export-licenses'
                $sourceHash = (Get-FileHash assets/lucide/LICENSE -Algorithm SHA256).Hash
                if ((Get-FileHash (Join-Path $notices 'Lucide-LICENSE.txt') -Algorithm SHA256).Hash -ne $sourceHash) {
                    throw 'La licence Lucide embarquee ne correspond pas a la source.'
                }
                if (@(Get-ChildItem $notices -Filter 'microsoft.netcore.app.runtime.*-LICENSE*').Count -eq 0 -or
                    @(Get-ChildItem $notices -Filter 'microsoft.windowsdesktop.app.runtime.*-LICENSE*').Count -eq 0) {
                    throw 'Licences des runtimes embarques absentes.'
                }
                foreach ($runtimeFile in @('System.Private.CoreLib.dll', 'PresentationFramework.dll')) {
                    if (@(Get-ChildItem $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR -Recurse -Force -Filter $runtimeFile).Count -eq 0) {
                        throw "Bibliotheque autonome extraite introuvable : $runtimeFile"
                    }
                }
                $runtimeConfigFile = Get-ChildItem $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR -Recurse -Force -Filter 'Lumintra.runtimeconfig.json' | Select-Object -First 1
                if (-not $runtimeConfigFile) { throw 'Configuration autonome introuvable.' }
                $runtimeConfig = Get-Content $runtimeConfigFile.FullName -Raw | ConvertFrom-Json
                if (-not $runtimeConfig.runtimeOptions.includedFrameworks -or $runtimeConfig.runtimeOptions.frameworks) {
                    throw 'La configuration du portable depend de frameworks externes.'
                }
                if (@(Get-ChildItem $appDirectory -Recurse -File).Count -ne 1) {
                    throw 'Des fichiers supplementaires ont ete crees a cote de l executable.'
                }
                if (@(Get-Process Lumintra -ErrorAction SilentlyContinue).Count -gt 0) { throw 'Un processus Lumintra subsiste apres le test.' }
                Write-Output "PASS: portable autonome, licences embarquees, extraction isolee, redemarrage et aucun fichier voisin. Rapports : $results"
            }
            finally {
                foreach ($name in $environmentBackup.Keys) { [Environment]::SetEnvironmentVariable($name, $environmentBackup[$name], 'Process') }
                Remove-Item $sandbox -Recurse -Force
            }
        }
        'Publish' {
            $staging = Join-Path 'artifacts/package-staging' ([Guid]::NewGuid().ToString('N'))
            $output = $staging
            & $dotnet publish src/Lumintra/Lumintra.csproj -c Release -r $Runtime --self-contained true -p:PublishSingleFile=false -o $output --nologo
            if ($LASTEXITCODE -ne 0) { throw 'Publication echouee.' }
            $assets = Get-Content src/Lumintra/obj/project.assets.json -Raw | ConvertFrom-Json
            $licenseDirectory = Join-Path $output 'licenses'
            foreach ($package in $assets.libraries.PSObject.Properties) {
                if ($package.Value.type -ne 'package') { continue }
                foreach ($folder in $assets.packageFolders.PSObject.Properties.Name) {
                    $packagePath = Join-Path $folder $package.Value.path
                    if (-not (Test-Path $packagePath)) { continue }
                    $prefix = $package.Name.Replace('/', '-')
                    Get-ChildItem $packagePath -File | Where-Object { $_.Name -match 'LICENSE|NOTICE' } | ForEach-Object {
                        Copy-Item $_.FullName (Join-Path $licenseDirectory "$prefix-$($_.Name)") -Force
                    }
                    break
                }
            }
            $runtimeConfig = Get-Content "$output/Lumintra.runtimeconfig.json" -Raw | ConvertFrom-Json
            foreach ($framework in $runtimeConfig.runtimeOptions.includedFrameworks) {
                $packageName = "$($framework.name.ToLowerInvariant()).runtime.$Runtime"
                $foundLicense = $false
                foreach ($folder in $assets.packageFolders.PSObject.Properties.Name) {
                    $packagePath = Join-Path $folder "$packageName/$($framework.version)"
                    if (-not (Test-Path $packagePath)) { continue }
                    $notices = @(Get-ChildItem $packagePath -File | Where-Object { $_.Name -match 'LICENSE|NOTICE' })
                    foreach ($notice in $notices) {
                        Copy-Item $notice.FullName (Join-Path $licenseDirectory "$packageName-$($framework.version)-$($notice.Name)") -Force
                    }
                    $foundLicense = $notices.Count -gt 0
                    break
                }
                if (-not $foundLicense) { throw "Licence runtime absente : $packageName" }
            }
            Copy-Item README.md, THIRD-PARTY-NOTICES.md -Destination $output -Force
            $notices = Join-Path (Resolve-Path $staging) 'notices.zip'
            Compress-Archive -Path "$licenseDirectory/*", "$output/README.md", "$output/THIRD-PARTY-NOTICES.md" -DestinationPath $notices
            $portable = $portableRoot
            & $dotnet publish src/Lumintra/Lumintra.csproj -c Release -r $Runtime -p:PublishProfile=Portable -p:DebugType=None -p:DebugSymbols=false "-p:PortableNoticesArchive=$notices" -o $portable --nologo
            if ($LASTEXITCODE -ne 0) { throw 'Publication portable echouee.' }
            $files = @(Get-ChildItem $portable -Recurse -File)
            if ($files.Count -ne 1 -or $files[0].Name -ne 'Lumintra.exe') { throw 'La publication portable doit contenir uniquement Lumintra.exe.' }
            $version = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version
            $archive = "artifacts/Lumintra-$version-$Runtime.zip"
            Compress-Archive -Path "$portable/Lumintra.exe" -DestinationPath $archive -Force
            Get-Item "$portable/Lumintra.exe" | Select-Object FullName, Length
            Get-FileHash "$portable/Lumintra.exe", $archive -Algorithm SHA256 | Format-List
        }
    }
}
finally {
    if ($staging -and (Test-Path $staging)) { Remove-Item $staging -Recurse -Force }
    Pop-Location
}