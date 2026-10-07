# Lumintra.Hardware

Bibliotheque `net10.0-windows`, avec `System.Management` 10.0.0.
Point d'entree public : `Lumintra.Hardware.HardwareServer.Run(): void`.
Le programme worker doit appeler cette methode dans son propre processus.
La bibliotheque n'est pas un executable. La solution et le parent ne sont pas modifies.

## Protocole

Une requete JSON par ligne sur stdin, une `HardwareResponse` serialisee avec
`System.Text.Json` par ligne sur stdout. stdout est reserve au protocole.
Les noms de proprietes entrants sont insensibles a la casse; les commandes sont
exactement `detect` et `set`. Les reponses utilisent les noms des contrats Core.

```json
{"Command":"detect"}
{"Command":"set","MonitorId":"DISPLAY\\ABC123\\4&123&0&UID456","Percent":50}
```

Remplacer l'identifiant d'exemple par l'`Id` complet retourne par `detect` dans
ce worker. `Percent` doit etre un entier entre 0 et 100. Les requetes mal formees
produisent une reponse `Error`, sans interrompre les requetes suivantes.

`detect` ne fait aucune ecriture. Il libere les handles precedents, reconstitue
la liste et conserve les nouveaux handles physiques dans des `SafeHandle`.
Les ecrans non controlables restent presents avec `UnavailableReason` et des
pistes de depannage DDC/CI. Une indisponibilite WMI est rapportee dans `Warning`
sans supprimer les controles DDC fonctionnels.

Lors de l'acquisition seulement, un handle retourne `0` ou `-1`, ou une
`Win32Exception` de code `ERROR_INVALID_HANDLE` (`6`), permet au plus trois
essais complets (recomptage et nouveaux handles), avec pauses de 500 puis
1500 ms dans le worker. Les pauses sont injectables pour les tests. Chaque
echec libere tous ses handles partiels avant la pause; le dernier diagnostic
est conserve si les essais echouent. `PhysicalMonitorSet.Acquire` seul garde
son comportement d'echec immediat, sans reprise.

Les clones, les identites absentes ou dupliquees, un ensemble physique vide,
les ensembles valides a plusieurs handles, les erreurs de lecture, les plages
invalides et les autres erreurs natives ne declenchent pas ces reprises.
L'identite, le HMONITOR et l'unicite de la cible sont reverifies avant chaque
reacquisition et avant toute lecture DDC ou WMI qui suit les essais. Si cette
verification echoue, la detection est annulee et ses handles sont liberes.
Cette verification n'est pas atomique avec les appels du pilote. Elle ne
constitue pas une preuve que le firmware d'un moniteur donne est compatible.

`set` ne touche que l'identifiant demande. Il verifie la topologie, relit la
plage native, normalise avec `BrightnessRange`, ecrit puis relit le resultat.
La reponse contient la luminosite normalisee effectivement relue, pas une
valeur optimiste. Une difference donne `Warning`; une lecture de retour en
echec donne `Error` et aucune luminosite supposee. Un echec invalide ce controle
jusqu'au prochain `detect`. Aucune nouvelle tentative d'ecriture automatique.

La lecture de confirmation DDC attend 100 ms apres une ecriture reussie.
Un retour d'echec de `TryRead` autorise deux reprises apres 150 puis 300 ms,
sur le meme handle et avec la meme methode high-level ou VCP 0x10. Les valeurs
invalides et exceptions ne sont pas retentees. Seule une lecture valide donne
une luminosite de retour; aucune consigne n'est rejouee. Ces attentes ont lieu
dans le worker et restent soumises au delai global de 4 s impose par le client.
La lecture prealable a l'ecriture et le comportement WMI ne changent pas.
Pour DDC, la lecture prealable est aussi retentee apres 100, 250 puis 500 ms si
`TryRead` echoue; aucune ecriture n'est envoyee tant qu'elle n'a pas reussi.

## Selection Et Limites

- DDC utilise `EnumDisplayMonitors`, `GetPhysicalMonitorsFromHMONITOR`,
  `GetMonitorBrightness` et `SetMonitorBrightness`. VCP **0x10 seulement** est
  essaye si la lecture high-level echoue pendant la detection, jamais apres
  une plage high-level invalide ou un echec de reglage. Son type doit etre
  `MC_SET_PARAMETER`. Aucun contraste, HDR, gamma ou parametre de couleur.
- VCP fournit la valeur courante et le maximum, **pas le minimum** : ce backend
  utilise zero comme minimum pour 0x10. Les plages incoherentes sont refusees.
- Les noms et identites proviennent des cibles actives de `QueryDisplayConfig`,
  avec repli `EnumDisplayDevices` et noms `WmiMonitorID` si disponibles.
  L'identite conserve le chemin PnP complet, pas seulement le modele EDID.
  Elle peut changer avec le port, le dock ou une reinstallation du pilote.
- Une association DDC exige une cible Windows identifiable et un seul handle
  physique pour son HMONITOR. Les clones ou associations multiples ambigues
  restent non controlables par DDC; essayer le mode Etendre. Les descriptions
  et l'ordre des handles ne servent jamais a deviner leur association.
  Une cible active sans HMONITOR est conservee, mais ne peut pas utiliser DDC.
- WMI utilise les instances actives de `WmiMonitorBrightness` et
  `WmiMonitorBrightnessMethods`, jointes par leur `InstanceName` complet.
  L'association Windows compare l'instance PnP complete, avec ou sans suffixe
  WMI terminal `_<chiffres>`, et exige l'unicite dans les deux sens. Aucun
  panneau integre n'est choisi par position ou nom de modele. Une instance WMI
  exacte peut fonctionner dans un groupe clone meme si DDC est bloque.
- Seuls les panneaux exposes par le fournisseur WMI compatible fonctionnent.
  Les bornes WMI viennent de `Level`; le niveau supporte le plus proche est
  choisi, avec preference au plus bas en cas d'egalite. Une plage sans variation
  est refusee. La lecture de retour est immediate : certains pilotes peuvent
  rapporter temporairement l'ancienne valeur ou appliquer une limite.
- La liste concerne les cibles actives exposees par Windows, pas tous les ecrans
  branches mais desactives. Une session distante, un pilote, un KVM ou un
  repartiteur qui masque ses cibles peut empecher une identification exacte.
  Une lecture reussie ne garantit pas que le firmware acceptera l'ecriture.
- La verification de topologie et l'ecriture ne sont pas atomiques. Une
  deconnexion entre les deux peut encore provoquer une erreur materielle.
  Relancer `detect` apres un changement de branchement ou de mode d'affichage.
- Tous les appels sont synchrones et reserves au worker. Le parent doit imposer
  son timeout et tuer le worker bloque; aucune tache ou boucle d'attente annexe
  n'est creee. EOF, erreurs de pipe et exceptions gerees liberent les handles.
  Une terminaison forcee du processus ne peut pas executer `Dispose`/`finally`;
  la reclamation des ressources depend alors de Windows et du pilote.

## Verification

Depuis la racine du workspace, dans PowerShell :

```powershell
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" build src/Lumintra.Hardware/Lumintra.Hardware.csproj --nologo
& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" test tests/Lumintra.Hardware.Tests/Lumintra.Hardware.Tests.csproj --nologo
```

Les tests Windows utilisent des doubles pour les moniteurs, la topologie et
WMI. Ils couvrent le protocole, les normalisations, le repli, les ambiguites,
les erreurs, la lecture de retour et la liberation des handles. Les tailles
des structures et l'existence des exports DLL sont aussi verifiees, sans appel
aux fonctions de moniteur. Ils n'ecrivent jamais sur du materiel reel et ne
constituent pas une certification de compatibilite avec un ecran ou un pilote.

## References Windows

- [ERROR_INVALID_HANDLE (6)](https://learn.microsoft.com/en-us/windows/win32/debug/system-error-codes--0-499-)
- [Chemin et nom de cible](https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ns-wingdi-displayconfig_target_device_name)
- [Lecture VCP et avertissement de compatibilite MCCS](https://learn.microsoft.com/en-us/windows/win32/api/lowlevelmonitorconfigurationapi/nf-lowlevelmonitorconfigurationapi-getvcpfeatureandvcpfeaturereply)
- [Types VCP](https://learn.microsoft.com/en-us/windows/win32/api/lowlevelmonitorconfigurationapi/ne-lowlevelmonitorconfigurationapi-mc_vcp_code_type)
- [WmiSetBrightness et statut de retour](https://learn.microsoft.com/en-us/windows/win32/wmicoreprov/wmisetbrightness-method-in-class-wmimonitorbrightnessmethods)