# Lumintra.Services

Bibliotheque `net10.0-windows`, espace de noms `Lumintra.Services`. Seule dependance
de projet : `Lumintra.Core`. Aucun acces reseau, aucune elevation et aucun restart.
La solution et les props communes ne sont pas modifies.

## API publique

- `AppIdentity.DisplayName` et `AppIdentity.StableId` : constantes `Lumintra`.
- `AppSettings` : record avec `Theme = "Dark"`, `Language` (langue de Windows : `fr` ou `en`),
  `StartupInitialized = false` et `Presets` (`BrightnessPresets` : Jour 100, Soir 60, Nuit 25).
- `SettingsStore(string? directory = null)` : `Load()`, `Save(AppSettings)` et
  `string? Warning { get; private set; }`.
- `StartupService(bool isPortable = false)` : `StartupState Read()`, `void SetEnabled(bool enabled)` et
  `bool UpdatePathIfMoved()` (réécrit l'entrée `Run` existante si l'EXE a été déplacé, seulement quand
  `isPortable` est vrai, c'est-à-dire pour l'EXE portable publié).
- `AppLog.Write(string context, Exception exception)` : journal local
  `%LOCALAPPDATA%\Lumintra\lumintra.log`.
- `StartupState(bool Enabled, string? Warning)` : record.
- `SingleInstance()` : `bool TryAcquire()` et `IDisposable`.
- `HardwareClient(string? executablePath = null)` : `DetectAsync(CancellationToken)`
  et `SetAsync(string id, int percent, CancellationToken)`, retournant
  `Task<HardwareResponse>`, avec jetons optionnels, et `IAsyncDisposable`.

Aucun ecart de signature par rapport a la demande. Les points d'injection de test
sont internes; ils ne font pas partie de l'API publique.

## Integration

L'application parente doit aiguiller `--hardware-worker` vers son worker **avant**
de prendre le mutex ou de creer l'interface. Elle gere elle-meme `--startup`, la
premiere initialisation du demarrage et tout restart. Garder un `HardwareClient`
pour la duree de vie du parent. Aucun processus n'est lance dans son constructeur.

Appeler `TryAcquire()` et `Dispose()` du `SingleInstance` sur le meme thread UI.
Le mutex utilise `Local\Lumintra.<SID>` (session courante en repli). L'acquisition
est immediate; une deuxieme instance peut quitter si elle recoit `false`.
Ne pas changer de thread apres un `await` avant de liberer le mutex.

Les parametres sont ecrits sous `%LOCALAPPDATA%\Lumintra\settings.json`, ou dans
le dossier fourni au constructeur. Le temporaire est synchronise sur disque puis remplace
le fichier cible par renommage dans le meme dossier. Seuls les trois parametres
sont serialises. Un fichier absent donne les valeurs par defaut sans avertissement.
Un fichier corrompu ou illisible donne les valeurs par defaut avec `Warning`; son
contenu original reste intact jusqu'a une sauvegarde explicite. `Save` propage les
erreurs d'ecriture et remet `Warning` a null seulement apres une sauvegarde reussie.

Le demarrage ecrit uniquement la valeur `Lumintra` de HKCU Run avec la commande
`"<Environment.ProcessPath>" --startup`. L'hote `dotnet.exe` est refuse. Les valeurs
`StartupApproved\Run` et `Run32` sont seulement lues : aucune API d'ecriture de ces
octets n'est exposee, meme dans la facade interne. Un etat Disabled dans l'une des
deux bloque l'activation; un format inconnu est aussi traite prudemment. `Read`
renvoie `Enabled = false` et un avertissement actionnable. `SetEnabled(true)` leve
`InvalidOperationException` dans ces cas; afficher le message invitant a ouvrir
manuellement Parametres Windows > Applications > Demarrage. Les erreurs d'acces
en ecriture sont propagees. Desactiver retire seulement la valeur Run.

Le worker reutilise le meme apphost avec `--hardware-worker`, sans shell ni fenetre,
avec stdin/stdout/stderr rediriges en UTF-8. Le protocole est une ligne JSON par
requete/reponse; stderr est draine sans accumulation. Une detection reussie est
requise avant tout reglage, y compris apres la perte d'un worker. Les requetes sont
serialisees; les delais de 20 s (detect) et 4 s (set) commencent apres l'attente du
semaphore. Un timeout tue uniquement le worker possede et son arbre, attend sa fin
et renvoie `HardwareResponse.Error`. Seule une nouvelle detection peut le recreer.
Aucun reglage n'est rejoue automatiquement.

Une annulation en attente ne touche pas au worker. Une annulation en cours le tue
et propage `OperationCanceledException`. Les arguments invalides de `SetAsync`
levent une exception d'argument. `DisposeAsync` interrompt les appels en cours,
ferme stdin d'un worker au repos, attend 1,5 s, puis tue et attend au besoin.
Les appels suivants levent `ObjectDisposedException`; un appel deja en attente
peut etre annule pendant la fermeture. Les fermetures repetees sont idempotentes.

## Verification

Les tests emploient des dossiers temporaires, un faux registre et l'apphost du
projet de tests comme worker simule. Aucun materiel ni autostart reel n'est touche.
Les delais internes sont raccourcis dans ces tests; les valeurs de
production sont verifiees separement.

```powershell
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" build .\src\Lumintra.Services\Lumintra.Services.csproj
& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" test .\tests\Lumintra.Services.Tests\Lumintra.Services.Tests.csproj
```