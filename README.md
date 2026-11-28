# Lumintra

## Français

Lumintra règle la **luminosité matérielle** de chacun de vos écrans depuis la zone de
notification de Windows 11 : écrans externes par DDC/CI et écran intégré d'un portable
par WMI. Aucun filtre n'est appliqué à l'image, aucun compte, aucune télémétrie et aucun
accès réseau.

### Télécharger

1. Téléchargez **`Lumintra.exe`** depuis la page *Releases* du dépôt GitHub (un seul
   fichier, rien d'autre à installer : le runtime .NET est inclus).
2. Placez-le dans un dossier permanent, par exemple `%LOCALAPPDATA%\Programs\Lumintra`.
   Si vous activez le démarrage avec Windows puis déplacez l'EXE, Lumintra met à jour
   son entrée de démarrage au lancement suivant.

### Avertissement SmartScreen

L'exécutable n'est pas signé. Au premier lancement, Windows peut afficher « Windows a
protégé votre ordinateur ». Cliquez sur **Informations complémentaires**, puis sur
**Exécuter quand même**.

### Utiliser

- **Clic gauche** sur l'icône : panneau avec un curseur par écran. Avec au moins deux
  écrans réglables, un curseur **Tous les écrans** en haut du panneau affiche la moyenne
  et règle tous les écrans à la même valeur.
- **Molette** sur l'icône : ±5 % sur tous les écrans réglables (palier suivant pour un écran
  intégré qui n'accepte que certains niveaux). L'info-bulle de l'icône indique la nouvelle luminosité.
- **Clic droit** : détection des écrans, **Préréglages** (Jour 100 %, Soir 60 %,
  Nuit 25 %), démarrage avec Windows, thème sombre ou clair, langue, redémarrage et
  fermeture. Un préréglage s'applique à tous les écrans réglables. **Préréglages >
  Enregistrer les valeurs actuelles comme…** remplace Jour, Soir ou Nuit par la
  luminosité moyenne actuelle.
- Escape, un clic ailleurs ou la fermeture du panneau le masquent; seule l'action
  **Quitter** arrête Lumintra.
- Au premier lancement, la langue suit celle de Windows (français si Windows est en
  français, sinon anglais) et le démarrage avec Windows est activé pour votre compte.
  Les deux choix se modifient au clic droit et sont mémorisés.
- Après une mise en veille, un réveil de l'écran ou un branchement, Lumintra détecte
  de nouveau les écrans automatiquement.

Si un écran reste « Indisponible », activez DDC/CI dans le menu de l'écran et essayez
un câble HDMI ou DisplayPort direct, sans dock, adaptateur ni KVM.

### Données

| Élément | Emplacement |
|---|---|
| Préférences (thème, langue, préréglages) | `%LOCALAPPDATA%\Lumintra\settings.json` |
| Journal des erreurs | `%LOCALAPPDATA%\Lumintra\lumintra.log` (et `lumintra.old.log`) |
| Démarrage avec Windows | Registre `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, valeur `Lumintra` |
| Fichiers du runtime extraits au premier lancement | `%TEMP%\.net\Lumintra` |

Aucune valeur de luminosité n'est réappliquée au démarrage. Les licences tierces et une
copie de ce guide sont intégrées à l'EXE :

```powershell
.\Lumintra.exe --export-licenses .\Lumintra-licences
```

L'export refuse d'écraser des fichiers existants.

### Désinstaller

1. Clic droit sur l'icône : décochez **Démarrer avec Windows**, puis choisissez **Quitter**.
2. Supprimez `Lumintra.exe`.
3. Facultatif : supprimez les dossiers `%LOCALAPPDATA%\Lumintra` et `%TEMP%\.net\Lumintra`.

### Pour les développeurs

Prérequis : Windows 11 et SDK .NET 10 (`global.json`). Depuis la racine du dépôt :

```powershell
.\build.ps1 -Task Build          # compilation Release
.\build.ps1 -Task Test           # tests xUnit + vérification visuelle WPF
.\build.ps1 -Task Publish        # artifacts\portable\win-x64\Lumintra.exe (fichier unique)
.\build.ps1 -Task TestPortable   # essai de l'EXE seul dans un dossier isolé
```

`Publish` échoue si le dossier de sortie contient autre chose que `Lumintra.exe`.
L'architecture, les protocoles, les validations et les limites connues sont décrits
dans [docs/TECHNICAL.md](docs/TECHNICAL.md).

## English

Lumintra adjusts the **hardware brightness** of each of your displays from the Windows 11
notification area: external monitors through DDC/CI and a laptop's built-in panel through
WMI. No image filter, no account, no telemetry and no network access.

### Download

1. Download **`Lumintra.exe`** from the *Releases* page of the GitHub repository (a single
   file, nothing else to install: the .NET runtime is included).
2. Put it in a permanent folder, for example `%LOCALAPPDATA%\Programs\Lumintra`. If you
   enable Start with Windows and later move the EXE, Lumintra updates its startup entry
   the next time it runs.

### SmartScreen warning

The executable is not signed. On first launch, Windows may show "Windows protected your
PC". Click **More info**, then **Run anyway**.

### Use

- **Left-click** the icon: panel with one slider per display. With two or more adjustable
  displays, an **All displays** slider at the top shows the average and sets every display
  to the same value.
- **Mouse wheel** over the icon: ±5 % on every adjustable display (next supported level for a
  built-in panel that only accepts certain levels). The icon tooltip shows the new brightness.
- **Right-click**: detect displays, **Presets** (Day 100 %, Evening 60 %, Night 25 %),
  Start with Windows, dark or light theme, language, restart and quit. A preset applies to
  every adjustable display. **Presets > Save current values as…** replaces Day, Evening or
  Night with the current average brightness.
- Escape, clicking elsewhere or closing the panel hides it; only **Quit** stops Lumintra.
- On first launch, the language follows Windows (French when Windows is in French,
  otherwise English) and Start with Windows is enabled for your account. Both are changed
  from the right-click menu and remembered.
- After sleep, a display waking up or a display being plugged in, Lumintra detects the
  displays again automatically.

If a display stays "Unavailable", enable DDC/CI in the monitor's menu and try a direct
HDMI or DisplayPort cable, without a dock, adapter or KVM.

### Data

| Item | Location |
|---|---|
| Preferences (theme, language, presets) | `%LOCALAPPDATA%\Lumintra\settings.json` |
| Error log | `%LOCALAPPDATA%\Lumintra\lumintra.log` (and `lumintra.old.log`) |
| Start with Windows | Registry `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, value `Lumintra` |
| Runtime files extracted on first launch | `%TEMP%\.net\Lumintra` |

No brightness value is reapplied at startup. Third-party licenses and a copy of this guide
are embedded in the EXE:

```powershell
.\Lumintra.exe --export-licenses .\Lumintra-licenses
```

The export refuses to overwrite existing files.

### Uninstall

1. Right-click the icon: uncheck **Start with Windows**, then choose **Quit**.
2. Delete `Lumintra.exe`.
3. Optional: delete the `%LOCALAPPDATA%\Lumintra` and `%TEMP%\.net\Lumintra` folders.

### For developers

Requirements: Windows 11 and the .NET 10 SDK (`global.json`). From the repository root:

```powershell
.\build.ps1 -Task Build          # Release build
.\build.ps1 -Task Test           # xUnit tests + WPF visual check
.\build.ps1 -Task Publish        # artifacts\portable\win-x64\Lumintra.exe (single file)
.\build.ps1 -Task TestPortable   # runs the lone EXE in an isolated folder
```

`Publish` fails if the output folder contains anything other than `Lumintra.exe`.
Architecture, protocols, validation and known limitations are described (in French) in
[docs/TECHNICAL.md](docs/TECHNICAL.md).

## Licence / License

Code sous licence MIT — voir [LICENSE](LICENSE). Les composants tiers gardent leur propre licence (voir les avis intégrés à l'EXE).

MIT-licensed — see [LICENSE](LICENSE). Third-party components keep their own licenses (see the notices embedded in the EXE).
