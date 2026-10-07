# Lumintra

Utilitaire Windows 11 natif, C# / WPF / .NET 10, pour regler independamment la
luminosite materielle des ecrans depuis la zone de notification. Aucun compte,
service cloud, filtre visuel, telemetrie ou acces reseau dans l'application.

## Lancer la version portable

1. Copier **uniquement** `artifacts/portable/win-x64/Lumintra.exe` dans un dossier
   utilisateur permanent, par exemple `%LOCALAPPDATA%\Programs\Lumintra`.
   Ce fichier suffit pour partager l'application. Le ZIP facultatif
   `artifacts/Lumintra-0.1.0-win-x64.zip` contient lui aussi uniquement cet EXE.
2. Double-cliquer sur `Lumintra.exe`. Aucun installateur, fichier DLL voisin,
   acces Internet ou runtime .NET a installer : tout est inclus dans l'executable.
3. Au premier lancement normal, le panneau s'ouvre et le demarrage avec Windows
   est active pour le compte courant, sans droits administrateur.

L'executable autonome fait environ 78 Mo. Au premier lancement, les fichiers
embarques sont extraits automatiquement dans le cache temporaire .NET de
l'utilisateur (habituellement `%TEMP%\.net\Lumintra`). L'extraction utilise plus
d'espace disque que l'EXE compresse et peut ralentir ce premier lancement.
Les fichiers extraits ne sont pas a partager ni a placer avec l'EXE.
Les preferences restent dans `%LOCALAPPDATA%\Lumintra`, comme avant.

Pour mettre a jour, choisir **Quit**, puis remplacer seulement `Lumintra.exe`.
Pour passer de l'ancienne version multifichier au portable, quitter l'ancienne
version et lancer le nouvel EXE. Apres avoir choisi son emplacement definitif,
reactiver **Start with Windows** si necessaire pour enregistrer son nouveau chemin.
Les anciens fichiers de publication sous `artifacts/publish` ne sont plus a partager.

Les licences sont **embarquees** dans l'EXE, avec une copie de ce guide. Pour les
consulter, cette commande les exporte dans un dossier nouveau, sans demarrer
l'application et sans modifier les preferences :

```powershell
.\Lumintra.exe --export-licenses .\Lumintra-licenses
```

L'export refuse d'ecraser les fichiers deja presents. Ce dossier n'est pas
necessaire au fonctionnement du portable.

Le clic gauche ouvre uniquement les noms des ecrans, les pourcentages et les
curseurs. Les sous-titres techniques et les confirmations de reglage sont caches;
les erreurs utiles restent visibles pour les ecrans indisponibles.
Le clic droit ouvre exclusivement les actions et les preferences : detection,
demarrage Windows, theme sombre/clair, langue, redemarrage et fermeture.
La detection manuelle donne son resultat par notification; le dernier resultat
reste accessible dans l'infobulle de la commande de detection.

Lumintra redetecte les ecrans au reveil de l'affichage signale par Windows,
au deverrouillage de la session, apres une reprise de veille du PC et lors
d'un changement de configuration d'affichage. Les evenements sont regroupes
pendant 900 ms pour laisser le branchement se stabiliser.

Apres une detection incomplete ou une erreur de reglage, trois reprises rapides
sont possibles apres des attentes de 2, 5 puis 15 secondes. Si aucun ecran n'est
detecte, si la detection echoue ou si un ecran reste indisponible, une verification
en lecture seule continue toutes les 30 secondes entre les detections. Elle
s'arrete des que tous les ecrans detectes sont reglables. Cela couvre les ecrans
encore en cours de reveil et les rallumages sans nouvel evenement Windows lorsque
Lumintra les sait indisponibles. Les essais automatiques ne produisent pas de
notifications repetitives. Un ecran durablement incompatible maintient cette
verification; son erreur reste visible. Windows ne signale pas necessairement
le bouton physique de chaque ecran : un rallumage silencieux d'un ecran encore
considere comme disponible ne peut pas etre garanti par cette surveillance.
La valeur affichee provient de la nouvelle lecture : la consigne echouee n'est
jamais renvoyee automatiquement. Si le probleme persiste, le diagnostic reste
visible et **Detect displays** reste accessible. Cette reprise ne corrige pas
un pilote, un cable ou un ecran qui refuse durablement les commandes DDC/CI.

Pour limiter les erreurs de confirmation DDC/CI, le worker attend 100 ms apres
une ecriture reussie avant de relire la luminosite. Si l'API refuse cette lecture,
il la retente apres 150 puis 300 ms, sans repeter l'ecriture ni changer de methode
DDC/VCP. Une valeur incoherente reste une erreur, et les echecs persistants
declenchent la redetection ci-dessus. Ce delai laisse un temps de traitement a
l'ecran, mais son efficacite depend du moniteur et du pilote. WMI reste inchange.
La lecture faite avant chaque reglage DDC est retentee de la meme facon
(100, 250 puis 500 ms); aucune ecriture n'est envoyee sans lecture valide.

L'application est **en anglais par defaut**, independamment de la langue Windows.
Choisir **Francais** (affiche avec cedille) ou **English** dans le menu du clic
droit pour changer immediatement la langue et memoriser le choix. Les anciens
parametres sans langue utilisent l'anglais sans perdre les autres preferences.
Les messages Windows/pilote externes peuvent conserver la langue du systeme.

Fermer le
panneau, Escape, Alt+F4 ou cliquer ailleurs le masque. Seule l'action **Quitter**
arrete l'application. **Redemarrer** nettoie le worker et la notification, puis
relance un seul parent. Un second lancement normal quitte immediatement.

Le binaire est **non signe**. Windows peut afficher un avertissement SmartScreen.
Il n'y a ni installateur ni mise a jour automatique. Pour desinstaller, desactiver
**Demarrer avec Windows**, quitter, puis supprimer le dossier. Les preferences
peuvent aussi etre supprimees sous `%LOCALAPPDATA%\Lumintra`.

## Compiler et tester

Prerequis : Windows 11 et SDK **.NET 10**. `global.json` accepte les SDK stables
10.0 compatibles. SDK utilise pour cette livraison : 10.0.401, runtime 10.0.12.
Les restaurations initiales de paquets necessitent Internet; l'application non.

Depuis la racine dans Windows PowerShell 5.1 :

```powershell
.\build.ps1 -Task Build
.\build.ps1 -Task Test
.\src\Lumintra\bin\Release\net10.0-windows\Lumintra.exe
.\build.ps1 -Task Publish -Runtime win-x64
.\build.ps1 -Task TestPortable -Runtime win-x64
```

Le script utilise le SDK present dans `%LOCALAPPDATA%\Microsoft\dotnet` s'il
existe, sinon `dotnet` du PATH. Si les scripts sont bloques par une politique
Windows, utiliser les commandes equivalentes ci-dessous, sans changer cette
politique. Adapter `$dotnet` a `dotnet` si le SDK est installe normalement.

Si VS Code signale un SDK systeme incomplet alors que le script compile, il
utilise une autre installation. Fermer toutes les fenetres VS Code, puis le
relancer depuis PowerShell avec le SDK utilisateur en tete du PATH :

```powershell
$env:DOTNET_ROOT = "$env:LOCALAPPDATA\Microsoft\dotnet"
$env:PATH = "$env:DOTNET_ROOT;$env:PATH"
code .
```

```powershell
$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
& $dotnet build Lumintra.slnx -c Release
& $dotnet test Lumintra.slnx -c Release
& $dotnet run --project src/Lumintra/Lumintra.csproj -- --visual-check artifacts/visual-check
& $dotnet publish src/Lumintra/Lumintra.csproj -c Release -r win-x64 -p:PublishProfile=Portable -p:DebugType=None -p:DebugSymbols=false -o artifacts/portable-local/win-x64
```

La commande `dotnet publish` ci-dessus est un essai local du format monofichier.
Pour une **distribution**, utiliser `build.ps1 -Task Publish` : il prepare les
licences des versions exactes du runtime et des dependances, les embarque avec
le guide, verifie qu'un seul EXE est produit, puis cree le ZIP facultatif.
Le profil `Properties/PublishProfiles/Portable.pubxml` active le runtime autonome,
la compression et l'extraction du contenu. Le trimming est volontairement
desactive pour conserver la compatibilite WPF/WMI.

`-Task TestPortable` copie uniquement l'EXE dans un dossier temporaire avec espaces,
rend les chemins DOTNET_ROOT installes inaccessibles pour les processus de test,
verifie les frameworks embarques et leurs fichiers extraits, exporte les licences,
puis teste l'interface, la detection en lecture seule, les langues et le redemarrage.
Il confirme qu'aucun fichier annexe n'est apparu a cote de l'EXE et qu'aucun processus
ne reste ouvert. Quitter toute instance normale de Lumintra avant ce test.

`--visual-check <dossier>` genere des captures de **donnees de test** dans les
deux langues et les deux themes a 100/150/200 %, capture aussi le menu, verifie
l'absence d'actions et de sous-titres techniques dans le panneau et teste le regroupement des commandes de curseur,
la derniere consigne, la lecture de retour, les erreurs et le retrait d'un ecran.
Il simule aussi la recuperation apres erreur ou exception, sans rejeu de consigne,
et verifie qu'un ecran retire ne declenche pas de recuperation tardive.
Il ne change aucune preference ni luminosite et n'active pas l'autostart.

```powershell
& $dotnet run --project src/Lumintra/Lumintra.csproj -- --smoke-test artifacts/smoke
```

Ce second test ouvre temporairement une vraie notification et un panneau, fait
une detection **en lecture seule**, verifie le masquage et le refus d'une seconde
instance, puis quitte. Il actionne aussi les choix EN/FR du vrai menu et controle
leur persistance dans un dossier de parametres temporaire sous le dossier de test.
Fermer une instance normale avant ce test. Aucun autostart ni preference utilisateur
n'est modifie. Les rapports locaux sont dans le dossier choisi.

`win-arm64` peut etre publie avec le script, mais n'a pas ete compile ou teste
dans cette livraison. La version livree et verifiee est x64.

## Architecture

- `src/Lumintra` : hote WPF, panneau, notification, themes, placement multi-DPI,
  coordination hotplug et cycle de vie.
- `src/Lumintra.Core` : contrats JSON et conversion des plages natives en %.
- `src/Lumintra.Hardware` : interop Win32, identites de cibles Windows, handles
  physiques, DDC/CI et fournisseur WMI des panneaux integres.
- `src/Lumintra.Services` : worker isole, preferences atomiques, autostart HKCU,
  mutex par utilisateur et session.
- `tests` : suites de tests avec faux materiel, faux registre et workers de test.
- `assets/lucide` : neuf SVG officiels uniquement, licence et revision source.

Le worker est le meme executable lance avec `--hardware-worker`, sans fenetre.
Il recoit uniquement des lignes JSON par ses flux rediriges, jamais par reseau.
Un seul worker est conserve; tous les appels sont serialises. Le parent ne
bloque pas le thread WPF pendant les appels materiels.

Les notifications `GUID_SESSION_DISPLAY_STATUS`, les changements d'affichage,
les deverrouillages et les reprises de veille sont regroupes pendant 900 ms.
Une detection en cours ne peut en empiler qu'une autre. Chaque curseur regroupe ses valeurs pendant
140 ms et n'a qu'une commande en vol; le resultat est relu sur le materiel.
La reprise apres erreur utilise le meme client serialise et respecte ses limites
de duree et d'arret du worker. La verification periodique de 30 secondes est
active uniquement tant qu'une detection reste incomplete. Les notifications
sont desinscrites et les attentes annulees a la fermeture de l'application.
Le smoke test simule les messages d'extinction/rallumage et le deverrouillage,
verifie leur regroupement et le demarrage/arret du temporisateur d'indisponibilite.

Les appels sont limites a 20 s pour une detection et 4 s pour un reglage, plus
le nettoyage borne du worker. La fermeture du client est plafonnee a 6 s. Un
arret de worker non confirme bloque son remplacement et donne un diagnostic.

Si le pilote renvoie un handle physique invalide pendant la detection, l'acquisition
est retentee apres 500 puis 1500 ms, trois essais maximum. Les handles partiels sont
liberes et l'identite Windows est reverifiee entre les essais. Une cible ambigue,
une lecture non prise en charge ou une plage invalide ne declenche pas cette reprise.
Aucune commande de luminosite n'est rejouee. Si le pilote reste indisponible,
le diagnostic final est conserve et la detection manuelle reste accessible.

## Personnalisation et donnees

Le nom visible est centralise dans `AppIdentity`, dans `src/Lumintra.Services/SettingsStore.cs`.
Garder `StableId` stable pour conserver preferences, autostart et mutex lors
d'un changement de marque. L'executable et son nom d'assembly se configurent
dans `src/Lumintra/Lumintra.csproj`; les ressources pack WPF utilisent cet
assembly. La propriete Product commune est dans `Directory.Build.props`.

Les themes neutres sont centralises dans `Presentation/Theme.cs` : graphite,
gris et blanc, sans accent cyan ou ambre. Le panneau et le menu utilisent un flou
natif Windows avec un voile translucide controle par l'application et des poignees
blanches. Le fond derriere ces deux surfaces reste visible, dans les deux themes.
Les pinceaux sont lies a une palette observable pour que les menus reutilises ne
conservent pas les couleurs du theme precedent.
Le flou utilise `SetWindowCompositionAttribute` (AccentPolicy), une API Windows
non documentee, sur Windows 11 22H2 ou plus recent. Elle n'offre pas de garantie
de compatibilite future; un refus ou une API absente conserve le repli opaque.
Un fond opaque prend le relais si les effets de transparence Windows sont desactives,
si l'API est indisponible ou si le contraste eleve est active. Dans ce dernier cas,
les couleurs systeme sont utilisees. Windows peut aussi rendre son materiau opaque
selon la session ou ses regles d'economie d'energie. Aucun filtre n'est applique aux ecrans.
Les captures `desktop-dark.png` et `desktop-light.png` de `--visual-check` incluent
le compositeur Windows; les captures WPF aux trois DPI verifient le repli opaque.
Les captures `glass-panel-*` et `glass-menu-*` utilisent deux fonds contrastes :
la difference mesuree des pixels doit confirmer la translucence reelle. Un simple
code de succes de l'API ne suffit pas. Le meme menu est teste en sombre/clair/sombre.
Les logos fournis `assets/lumintra.png` et `assets/lumintra_systray.png` sont
utilises comme ressources de marque et pour la notification. Le panneau compact
n'affiche pas d'en-tete ni de logo. L'ICO multi-resolution derive de
l'image de notification via `TrayIconFactory`; les PNG sources restent intacts.
Pour regenerer l'ICO apres changement de logo, lancer `--visual-check`, copier
son `Lumintra.ico` dans `assets/Lumintra.ico`, puis recompiler et publier.

`%LOCALAPPDATA%\Lumintra\settings.json` stocke seulement le theme, la langue (`en`/`fr`) et le fait que
l'initialisation du demarrage a eu lieu. Aucune consigne de luminosite n'est
persistee ou reappliquee au lancement. L'etat du demarrage est lu dans Windows,
et non devine a partir des preferences. Un veto du Gestionnaire des taches est
respecte : reactiver dans Parametres Windows > Applications > Demarrage.
Ne pas deplacer l'executable apres activation sans desactiver/reactiver l'option.

## Validation physique sur ton PC

1. Ouvrir Lumintra, comparer les noms et valeurs avec les menus des ecrans.
   Sur chaque ecran, passer par exemple de 60 a 45 %, puis restaurer la valeur.
   Verifier que **seul cet ecran** change et que la luminosite de son menu suit.
2. Deplacer rapidement chaque curseur, relacher, verifier la valeur finale.
   Avec un portable compatible, tester aussi le panneau integre et ses touches
   de luminosite; utiliser Detecter les ecrans pour relire une modification externe.
3. Debrancher/rebrancher un ecran, sortir de veille, puis utiliser la detection
   du menu du clic droit. Les ecrans retires disparaissent; les erreurs expliquent
   l'indisponibilite. Desactiver DDC/CI dans l'OSD pour verifier l'etat non reglable.
4. Ouvrir le panneau sur les barres des taches de plusieurs ecrans a DPI differents,
   tester les noms longs, le defilement, Tab, fleches, Escape et les deux themes.
   Verifier que le clic gauche n'affiche aucune action. Choisir Francais puis
   English au clic droit, et verifier la langue apres un redemarrage de l'application.
5. Tester Redemarrer : preferences conservees, une seule notification et un seul
   parent (un worker supplementaire est normal). Tester Quitter : aucun processus
   Lumintra restant. Lancer deux fois pour verifier l'instance unique.
6. Activer/desactiver le demarrage, comparer avec les parametres Windows, puis
   fermer/rouvrir une session pour verifier l'ouverture sans panneau au demarrage.

## Limites connues et verification effectuee

Compilation Release et publication autonome x64 monofichier, 215 tests automatises reussis;
chargement WPF, SVG, interactions simulees et captures DPI verifies. Essai reel
en lecture seule : **2 ecrans detectes comme reglables**, ouverture/masquage,
notification, instance unique et arret sans processus residuel verifies.
Le vrai redemarrage du parent vers une nouvelle instance a aussi ete verifie,
sans modifier l'autostart ni les preferences.
Le portable seul a passe les essais dans un dossier isole avec espaces : runtime
embarque, ressources WPF, export des licences, langues, detection en lecture seule,
instance unique et redemarrage. Aucun fichier voisin ni processus residuel.

Les themes verre clair/sombre du panneau et du menu ont ete captures sur le bureau
Windows; la translucence et le repli opaque ont ete verifies. Les reprises d'acquisition incluent des tests de
recuperation, d'echec persistant, de nettoyage et de changement de topologie.

Non verifies physiquement : recuperation de l'AW2725DF au demarrage a froid,
ecritures DDC/CI/WMI, reconnexion et veille reelles,
session de demarrage Windows, placement sur plusieurs DPI physiques et acceptance
des commandes par chaque firmware. Une lecture reussie ne garantit pas l'ecriture.

- Seuls les ecrans actifs exposes par Windows sont listes. Docks, KVM, adaptateurs,
  pilotes, HDR ou modes d'image peuvent bloquer DDC/CI. L'application ne modifie
  ni HDR, ni contraste, ni gamma, ni profils de couleur. Aucun filtre de repli.
- DDC high-level fournit minimum/maximum/courant. Le repli VCP **0x10** ne fournit
  pas de minimum; zero est utilise selon cette convention VCP. WMI choisit le
  niveau supporte le plus proche. Certains firmwares limitent ou retardent le resultat.
- Une association ambigue en mode Dupliquer est refusee plutot que devinee;
  essayer Etendre. Les identifiants de ports peuvent changer apres un dock/pilote.
- Pendant une modification de topologie, les commandes non envoyees sont annulees
  pour eviter un reglage sur une cible obsolete. Refaire le dernier reglage apres
  la detection. Aucune ecriture au resultat inconnu n'est rejouee automatiquement.
- Un fournisseur WMI totalement bloque peut faire echouer la detection globale;
  l'interface reste reactive et le worker est arrete. Relancer la detection apres
  remise en etat du pilote. La limite WMI d'enumeration ne borne pas tous les appels COM.
- Les handles sont liberes normalement via SafeHandle. Apres terminaison forcee,
  leur recuperation depend de Windows et du pilote. Un pilote noyau bloque peut
  imposer un redemarrage Windows, meme si le parent termine son attente.

## Sources techniques

- https://learn.microsoft.com/en-us/windows/win32/api/highlevelmonitorconfigurationapi/nf-highlevelmonitorconfigurationapi-getmonitorbrightness
- https://learn.microsoft.com/en-us/windows/win32/wmicoreprov/wmimonitorbrightness
- https://learn.microsoft.com/en-us/windows/win32/wmicoreprov/wmisetbrightness-method-in-class-wmimonitorbrightnessmethods
- https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-install-script
- https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/ne-dwmapi-dwm_systembackdrop_type

Les details du protocole et des garanties sont aussi documentes dans les README
des bibliotheques Hardware et Services. Aucun commit ni push Git effectue.