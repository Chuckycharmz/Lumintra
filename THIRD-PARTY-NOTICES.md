# Third-party components

## Lucide

Nine original Lucide SVG icons are embedded in the application. The brand PNG
images are user-provided and are separate from Lucide. Lucide source revision:
`66d8f9fc394b8530377e5f6112f0b8908ba01280`.

The full ISC and inherited Feather MIT license is preserved in
`assets/lucide/LICENSE` in source and `Lucide-LICENSE.txt` inside the portable
executable's embedded notices archive. Immutable source URLs are in
`assets/lucide/README.md` and the embedded `Lucide-SOURCES.md` respectively.
Export the embedded archive with `Lumintra.exe --export-licenses <new-directory>`.

## Microsoft .NET and System.Management

The self-contained Windows distribution includes the .NET runtime, Windows
Desktop runtime and System.Management (10.0.0) with its dependencies.
These components are distributed under the MIT license and their upstream
third-party notices. The exact restored package license and notice files are
collected by build.ps1, prefixed by package name and version, and embedded in
the portable executable. No external license file is required for distribution;
the full texts can be exported with the command above.

Sources and license texts:

- https://github.com/dotnet/runtime/blob/main/LICENSE.TXT
- https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT
- https://github.com/dotnet/wpf/blob/main/LICENSE.TXT
- https://github.com/dotnet/wpf/blob/main/THIRD-PARTY-NOTICES.TXT
- https://github.com/dotnet/winforms/blob/main/LICENSE.TXT

## Test-only packages

xUnit.net, xunit.runner.visualstudio and Microsoft.NET.Test.Sdk are used only
for development tests; they are not dependencies of the published application.
Package versions are recorded in the test project files.