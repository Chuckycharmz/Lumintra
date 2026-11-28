# Lumintra — documentation technique

Utilitaire Windows 11 natif (C# / WPF / .NET 10) qui règle indépendamment la luminosité
matérielle des écrans depuis la zone de notification. Ce document regroupe les détails
techniques retirés du README; le guide utilisateur reste dans [README.md](../README.md).

## Architecture

- `src/Lumintra` : hôte WPF, panneau, notification, molette sur l'icône (`TrayWheel`),
  préréglages, thèmes, placement multi-DPI, coordination hotplug et cycle de vie.
- `src/Lumintra.Core` : contrats JSON, conversion des plages natives en %, pas de molette
  (`BrightnessRange.Step`) et dictionnaires FR/EN de l'interface (`LocalizedText`).
- `src/Lumintra.Hardware` : interop Win32, identités de cibles Windows, handles
  physiques, DDC/CI et fournisseur WMI des panneaux intégrés.
- `src/Lumintra.Services` : worker isolé, préférences atomiques, autostart HKCU,
  mutex par utilisateur et session, journal local (`AppLog`).
- `tests` : suites xUnit avec faux matériel, faux registre et workers de test;
  `Lumintra.App.Tests` couvre les modèles de présentation WPF.
- `assets/lucide` : neuf SVG officiels uniquement, licence et révision source.

Le worker est le même exécutable lancé avec `--hardware-worker`, sans fenêtre.
Il reçoit uniquement des lignes JSON par ses flux redirigés, jamais par le réseau.
Un seul worker est conservé; tous les appels sont sérialisés. Le parent ne
bloque pas le thread WPF pendant les appels matériels.

Les détails du protocole et des garanties sont aussi documentés dans les README des
bibliothèques `src/Lumintra.Hardware` et `src/Lumintra.Services`.

## Langue et textes

Tous les textes de l'interface sont dans deux dictionnaires (`LocalizedText.English` et
`LocalizedText.French`) qui doivent avoir exactement les mêmes clés; le test
`DictionariesHaveSameKeys` échoue sinon. Les messages techniques du worker et des
services utilisent des paires anglais/français (`LocalizedText.Choose`).

Sans langue mémorisée (premier lancement ou réglages d'une version antérieure), la
langue suit Windows : `fr` si `CultureInfo.CurrentUICulture` est en français, sinon `en`.
Les autres préférences d'un ancien fichier sont conservées. Les messages Windows ou
pilote externes peuvent garder la langue du système.

Les exceptions inattendues ne sont pas affichées telles quelles : l'interface montre un
message localisé et le détail complet est ajouté à `%LOCALAPPDATA%\Lumintra\lumintra.log`
(rotation vers `lumintra.old.log` au-delà de 512 Ko). Les modes `--visual-check`,
`--smoke-test` et `--restart-check` écrivent leur journal dans le dossier de test.

## Molette sur l'icône de notification

Les icônes `Shell_NotifyIcon` ne reçoivent jamais `WM_MOUSEWHEEL`. Quand l'icône signale
un déplacement de la souris, `TrayWheel` lit son rectangle avec `Shell_NotifyIconGetRect`
et installe un hook `WH_MOUSE_LL` **seulement pendant que le curseur reste dans ce
rectangle**. Un minuteur de 100 ms retire le hook dès que le curseur en sort. Le rappel
du hook ne fait que lire le delta, le transmettre au thread WPF par `BeginInvoke` et
consommer la molette au-dessus de l'icône; tous les autres événements sont transmis.

Les deltas sont cumulés pendant 150 ms, puis `BrightnessRange.Step` applique 5 % par cran
(120), bornés entre 0 et 100, à chaque écran réglable à partir de sa propre valeur.
Les panneaux WMI à paliers (par exemple tous les 10 ou 25 %) exposent leurs niveaux dans
`MonitorSnapshot.Levels`; la molette passe alors au palier suivant dans son sens, sinon
une demande de 25 % depuis 20 % serait ramenée à 20 % par l'arrondi au niveau le plus proche.
Un delta partiel de pavé tactile compte pour un cran par fenêtre de 150 ms. L'info-bulle
affiche la moyenne obtenue, puis revient à « Lumintra » quand le curseur quitte l'icône.
L'identifiant de l'icône WinForms (`_window`, `_id`) est lu par réflexion; si une future
version de WinForms le change, la molette est désactivée, l'erreur est journalisée et le
test `TrayIconIdentityIsReadable` échoue.

## Curseur « Tous les écrans » et préréglages

`PanelViewModel.ShowAll` est vrai à partir de deux écrans réglables.
`PanelViewModel.AllBrightness` vaut la moyenne arrondie des écrans réglables; l'écrire
règle chacun d'eux, avec le même regroupement de commandes que les curseurs individuels.

Les préréglages sont stockés dans `settings.json` (`Presets` : `Day` 100, `Evening` 60,
`Night` 25 par défaut, bornés entre 0 et 100). Un fichier sans `Presets` ou avec des
valeurs partielles se charge avec les valeurs par défaut manquantes. « Enregistrer les
valeurs actuelles comme… » enregistre la moyenne des écrans réglables.

## Détection, reprise et délais

Lumintra redétecte les écrans au réveil de l'affichage signalé par Windows
(`GUID_SESSION_DISPLAY_STATUS`), au déverrouillage de la session, après une reprise de
veille et lors d'un changement de configuration d'affichage. Ces événements sont regroupés
pendant 900 ms; une détection en cours ne peut en empiler qu'une autre.

Après une détection incomplète ou une erreur de réglage, trois reprises rapides ont lieu
après 2, 5 puis 15 secondes. Tant qu'un écran reste indisponible, une vérification en
lecture seule continue toutes les 30 secondes et s'arrête dès que tous les écrans détectés
sont réglables. Windows ne signale pas nécessairement le bouton physique de chaque écran :
un rallumage silencieux d'un écran considéré comme disponible n'est pas garanti. La
consigne échouée n'est jamais renvoyée automatiquement; la valeur affichée provient de la
nouvelle lecture.

Chaque curseur regroupe ses valeurs pendant 140 ms et n'a qu'une commande en vol; le
résultat est relu sur le matériel. Après une écriture DDC/CI réussie, le worker attend
100 ms avant de relire la luminosité, puis retente la lecture après 150 et 300 ms sans
répéter l'écriture. La lecture faite avant chaque réglage DDC est retentée de la même
façon (100, 250 puis 500 ms); aucune écriture n'est envoyée sans lecture valide.

Les appels sont limités à 20 s pour une détection et 4 s pour un réglage, plus le
nettoyage borné du worker. La fermeture du client est plafonnée à 6 s. Un arrêt de worker
non confirmé bloque son remplacement et donne un diagnostic.

Si le pilote renvoie un handle physique invalide pendant la détection, l'acquisition est
retentée après 500 puis 1500 ms (trois essais au maximum). Les handles partiels sont
libérés et l'identité Windows est revérifiée entre les essais.

## Démarrage avec Windows et données

`%LOCALAPPDATA%\Lumintra\settings.json` stocke le thème, la langue (`en`/`fr`), les
préréglages et le fait que l'initialisation du démarrage a eu lieu. Aucune consigne de
luminosité n'est persistée ni réappliquée au lancement. L'écriture est atomique (fichier
temporaire puis remplacement).

L'état du démarrage est lu dans `HKCU\...\Run` et `StartupApproved`, et non deviné à partir
des préférences. Un veto du Gestionnaire des tâches est respecté : réactiver dans
Paramètres Windows > Applications > Démarrage. Si l'entrée `Run` existe mais pointe vers
un autre chemin (EXE déplacé), l'EXE portable publié la réécrit au lancement suivant, sauf
si Windows a désactivé le démarrage. L'EXE portable est reconnu par la métadonnée
d'assembly `LumintraPortable=true`, ajoutée uniquement par le profil
`Properties/PublishProfiles/Portable.pubxml` (`Assembly.Location` ne convient pas : avec
`IncludeAllContentForSelfExtract`, les assemblys sont chargés depuis le dossier
d'extraction). Une sortie `dotnet build` (`bin\Debug`, `bin\Release`) ne modifie jamais
l'entrée et affiche seulement l'avertissement « ne correspond pas ». Le commutateur caché
`Lumintra.exe --startup-diagnostics <fichier>` écrit `portable=true|false`;
`-Task TestPortable` vérifie qu'il vaut `true` pour l'EXE publié.

## Personnalisation

Le nom visible est centralisé dans `AppIdentity` (`src/Lumintra.Services/SettingsStore.cs`).
Garder `StableId` stable pour conserver préférences, autostart et mutex. La version et la
propriété `Product` sont dans `Directory.Build.props`.

Les thèmes neutres sont dans `Presentation/Theme.cs`. Le panneau et le menu utilisent un
flou natif (`SetWindowCompositionAttribute` / AccentPolicy, API non documentée, Windows 11
22H2 ou plus récent) avec un voile translucide. Un fond opaque prend le relais si la
transparence Windows est désactivée, si l'API est indisponible ou en contraste élevé.
L'ICO multirésolution dérive de `assets/lumintra_systray.png` via `TrayIconFactory`; pour
la régénérer, lancer `--visual-check`, copier son `Lumintra.ico` dans `assets/`, puis
recompiler.

## Compiler, tester et publier

Prérequis : Windows 11 et SDK .NET 10 (`global.json` accepte les SDK 10.0 compatibles).
Les restaurations de paquets nécessitent Internet; l'application non.

```powershell
.\build.ps1 -Task Build
.\build.ps1 -Task Test
.\build.ps1 -Task Publish -Runtime win-x64
.\build.ps1 -Task TestPortable -Runtime win-x64
```

Le script utilise le SDK de `%LOCALAPPDATA%\Microsoft\dotnet` s'il existe, sinon `dotnet`
du PATH. Commandes équivalentes si les scripts sont bloqués :

```powershell
$dotnet = "dotnet"
& $dotnet build Lumintra.slnx -c Release
& $dotnet test Lumintra.slnx -c Release
& $dotnet run --project src/Lumintra/Lumintra.csproj -c Release -- --visual-check artifacts/visual-check
```

`-Task Publish` prépare les licences des versions exactes du runtime et des dépendances,
les embarque avec le README (`--export-licenses`), publie `win-x64` autonome en fichier
unique compressé sans `.pdb` (profil `Properties/PublishProfiles/Portable.pubxml`, sans
trimming pour WPF/WMI), **échoue si le dossier contient autre chose que `Lumintra.exe`**,
puis crée le ZIP facultatif `artifacts/Lumintra-<version>-win-x64.zip`. Le paramètre
facultatif `-PortableDirectory <dossier relatif>` publie ailleurs que
`artifacts/portable/win-x64`, par exemple quand une instance lancée depuis ce dossier
verrouille l'EXE; `-Task TestPortable` accepte le même paramètre.

`-Task TestPortable` copie uniquement l'EXE dans un dossier temporaire avec espaces, rend
les runtimes installés inaccessibles, vérifie les frameworks embarqués, exporte les
licences, puis lance `--visual-check`, `--smoke-test` et `--restart-check`. Il confirme
qu'aucun fichier n'apparaît à côté de l'EXE et qu'aucun processus ne reste ouvert.
Quitter toute instance normale de Lumintra avant ce test.

`--visual-check <dossier>` génère des captures de **données de test** dans les deux
langues et les deux thèmes à 96/144/192 DPI (panneau, menu et sous-menu des préréglages),
vérifie le curseur « Tous les écrans », le regroupement des commandes, la relecture, les
erreurs, la reprise sans rejeu et le retrait d'un écran, sans appel matériel ni
modification des préférences.

`--smoke-test <dossier>` ouvre temporairement une vraie notification et le panneau, fait
une détection **en lecture seule**, vérifie le masquage, l'instance unique et les choix
de langue et de thème dans un dossier de paramètres temporaire, puis quitte.

`win-arm64` peut être publié avec le script, mais n'a pas été testé.

## Validation physique

1. Comparer noms et valeurs avec les menus des écrans; régler chaque écran (par exemple
   de 60 à 45 %) et vérifier que **seul cet écran** change.
2. Déplacer rapidement chaque curseur et le curseur « Tous les écrans », relâcher,
   vérifier la valeur finale de chaque écran.
3. Molette sur l'icône (visible et dans la zone de débordement) : ±5 % par cran sur tous
   les écrans, info-bulle mise à jour; la molette ailleurs reste normale.
4. Préréglages Jour/Soir/Nuit, puis « Enregistrer les valeurs actuelles comme… » et
   vérification après redémarrage de Lumintra.
5. Débrancher/rebrancher un écran, sortir de veille, utiliser la détection du clic droit.
   Désactiver DDC/CI dans l'OSD pour vérifier l'état non réglable.
6. Ouvrir le panneau sur des écrans à DPI différents; tester Tab, flèches, Escape, les
   deux thèmes et les deux langues.
7. Activer le démarrage avec Windows, déplacer l'EXE, le relancer, puis vérifier dans
   Paramètres Windows > Applications > Démarrage et après une nouvelle session.

## Limites connues

- Seuls les écrans actifs exposés par Windows sont listés. Docks, KVM, adaptateurs,
  pilotes, HDR ou modes d'image peuvent bloquer DDC/CI. L'application ne modifie ni HDR,
  ni contraste, ni gamma, ni profils de couleur.
- DDC high-level fournit minimum/maximum/courant. Le repli VCP **0x10** ne fournit pas de
  minimum; zéro est utilisé selon la convention VCP. WMI choisit le niveau pris en charge
  le plus proche. Certains firmwares limitent ou retardent le résultat.
- Une association ambiguë en mode Dupliquer est refusée plutôt que devinée; essayer
  Étendre. Les identifiants de ports peuvent changer après un dock ou un pilote.
- Pendant une modification de topologie, les commandes non envoyées sont annulées.
  Aucune écriture au résultat inconnu n'est rejouée automatiquement.
- Un fournisseur WMI totalement bloqué peut faire échouer la détection globale;
  l'interface reste réactive et le worker est arrêté.
- Les handles sont libérés via SafeHandle. Après une terminaison forcée, leur récupération
  dépend de Windows et du pilote.
- Le hook de molette dépend d'un champ privé de `System.Windows.Forms.NotifyIcon`
  (voir plus haut). Si un rappel de hook dépasse le délai de Windows, le système peut
  retirer le hook; il est réinstallé au survol suivant.

## Sources techniques

- https://learn.microsoft.com/en-us/windows/win32/api/highlevelmonitorconfigurationapi/nf-highlevelmonitorconfigurationapi-getmonitorbrightness
- https://learn.microsoft.com/en-us/windows/win32/wmicoreprov/wmimonitorbrightness
- https://learn.microsoft.com/en-us/windows/win32/wmicoreprov/wmisetbrightness-method-in-class-wmimonitorbrightnessmethods
- https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shell_notifyicongetrect
- https://learn.microsoft.com/en-us/windows/win32/winmsg/lowlevelmouseproc
- https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/ne-dwmapi-dwm_systembackdrop_type
