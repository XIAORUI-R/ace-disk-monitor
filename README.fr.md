[简体中文](README.md) | [繁體中文](README.zh-TW.md) | [English](README.en.md) | [日本語](README.ja.md) | [한국어](README.ko.md) | [Deutsch](README.de.md) | [Français](README.fr.md) | [Español](README.es.md) | [Português](README.pt.md) | [Русский](README.ru.md)

# ACE Disk Monitor

Un petit outil Windows : affiche en temps réel les E/S disque des **processus liés à ACE (AntiCheatExpert)** et vous alerte en cas d'**écriture anormale**.

Il n'utilise que les compteurs d'E/S des processus du système pour l'affichage : pas d'injection, pas de hook, pas de lecture/écriture de la mémoire d'autres processus, pas de chargement/modification de pilotes, et aucun droit d'administrateur requis.

> ⚠️ **Avertissement**
> Ce projet ne lit, via les API du système, que les compteurs d'E/S des processus locaux, et **n'interagit ni avec les jeux, ni avec les composants anti-triche, ni avec aucun logiciel de sécurité**. Il n'a aucun lien avec Tencent / ACE officiel.
> Selon les conditions d'utilisation de certains jeux, l'usage de tout outil tiers peut être sujet à controverse ; veuillez l'évaluer vous-même et assumer les risques liés à son utilisation.
> Ce projet est fourni sous licence MIT « en l'état (AS IS) », sans aucune garantie expresse ou implicite.

---

## Fonctionnalités

- **Détection automatique des processus ACE** : le nom du processus correspond à `^(SGuard|ACE-|AntiCheatExpert)`, ou le chemin de l'exécutable contient `\AntiCheatExpert\`.
- **Échantillonnage une fois par seconde**, l'interface affiche 4 indicateurs en temps réel :
  - Vitesse de lecture (Mo/s)
  - Vitesse d'écriture (Mo/s)
  - IOPS de lecture (opérations/seconde)
  - Opérations de métadonnées (opérations/seconde, approximées par `OtherOperationCount`)
- **Alerte uniquement pour les écritures** (trois types, bannière rouge + signal sonore + journal) :
  - **Écriture soutenue** : écriture totale de tous les processus ACE ≥ 10 Mo/s pendant ≥ 3 secondes consécutives
  - **Pic d'écriture** : écriture d'un seul processus ACE ≥ 60 Mo/s
  - **Écriture cumulée** : écriture cumulée sur une seule session ≥ 50 Go (signalée une seule fois par session)
  - La vitesse de lecture, les IOPS de lecture et les opérations de métadonnées sont **uniquement affichées, sans alerte** : la durée de vie d'un SSD dépend principalement des écritures, les lectures ne provoquent presque aucune usure, et les lectures massives correspondent le plus souvent au chargement du jeu ou à la vérification de fichiers.
- **Ligne de base adaptative** : pendant les 60 premières secondes de chaque session, collecte d'échantillons calmes (lecture et écriture toutes deux < 3 Mo/s) ; si le nombre d'échantillons est ≥ 20, le seuil effectif est relevé à `max(seuil par défaut, moyenne + 2,5×écart type)` afin d'éviter les fausses alertes dues au bruit d'E/S propre à la machine ; si les échantillons sont insuffisants ou si l'écart type est de 0, retour au seuil par défaut.
- **Échantillonnage à faible coût** : utilise en priorité `NtQuerySystemInformation(SystemProcessInformation)` pour obtenir, en une seule requête noyau (environ 3 ms), les compteurs d'E/S de tous les processus du système ; au démarrage, auto-vérification de la disposition des structures par comparaison avec `GetProcessIoCounters` de son propre processus, et en cas d'échec, bascule automatique vers WMI `Win32_Process` (environ 50 ms). La ligne « Source des données » de l'interface indique le chemin réellement utilisé.
- **Interface** : barre d'état supérieure (point d'état / texte d'état / source des données / case de démarrage automatique / heure), 4 cartes d'indicateurs, graphique de tendance lecture/écriture des 180 dernières secondes, informations de session (nombre de processus, durée de session, lecture cumulée, écriture cumulée, pic de lecture, pic d'écriture, nombre d'alertes), description des seuils actuels, détails des processus ACE.
- **Résident dans la zone de notification** : cliquer sur le bouton de fermeture de la fenêtre ne fait que la masquer dans la zone de notification ; double-cliquer sur l'icône de la zone de notification la restaure ; menu contextuel de l'icône : « Afficher la fenêtre principale / Quitter la surveillance ».
- **Instance unique** : un nouveau lancement active la fenêtre existante au lieu d'en ouvrir une deuxième.
- **Démarrage automatique** : cocher la case écrit dans `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (nom de valeur `ACE硬盘监控`, valeur = chemin complet de l'exe entre guillemets), sans droits d'administrateur.
- **Journal** : `%LOCALAPPDATA%\AceDiskMonitor\log\yyyy-MM-dd.log` (ajout par jour, conservé 30 jours ; alertes, début/fin de session, mises à jour du seuil adaptatif et exceptions sont tous enregistrés).
- **Gestion globale des exceptions** : les exceptions non gérées des threads UI et non-UI sont toutes écrites dans le journal, sans boîte de dialogue de plantage.
- **Redimensionnement de la fenêtre** : la position des contrôles et la taille de police s'adaptent proportionnellement (minimum 720×520).
- **Zéro dépendance** : dépend uniquement du .NET Framework 4.x fourni avec Windows, compilation en un seul fichier, aucune installation de .NET SDK / Visual Studio / PowerShell requise.

## Interface

<!-- Après exécution, enregistrer la capture d'écran sous docs/screenshot.png et décommenter la ligne suivante -->
<!-- ![screenshot](docs/screenshot.png) -->

| Zone | Contenu |
|---|---|
| Barre d'état supérieure | Voyant d'état, texte d'état (En attente des processus ACE… / Surveillance en cours · Nombre de processus ACE n / ⚠ Activité disque anormale détectée), source des données, case de démarrage automatique, heure actuelle |
| Cartes d'indicateurs | Vitesse de lecture, vitesse d'écriture, IOPS de lecture, opérations de métadonnées |
| Graphique de tendance | 180 derniers points d'échantillonnage (environ 180 secondes), cyan = lecture, jaune = écriture |
| Informations de session | Nombre de processus, durée de session, lecture cumulée, écriture cumulée, pic de lecture, pic d'écriture, nombre d'alertes |
| Seuils actuels | Affiche en temps réel les seuils d'alerte d'écriture actuellement en vigueur (mis à jour après adaptation) |
| Détails des processus ACE | PID, Mo/s en lecture/écriture et opérations de métadonnées/seconde de chaque processus ACE |
| Bannière d'alerte | Lorsque la condition est déclenchée, apparaît en haut de la fenêtre en texte blanc sur fond rouge, accompagnée du signal sonore du système (répétée toutes les 12 secondes tant qu'elle persiste) |

## Environnement d'exécution

- Windows 10 / 11 x64 (utilise le .NET Framework 4.x fourni avec le système)
- Aucun droit d'administrateur requis
- La branche 32 bits ne conserve que les décalages de structures et n'a **pas été vérifiée** ; il est recommandé d'utiliser uniquement la version x64

## Démarrage rapide

### Méthode A : exécuter directement le programme compilé

1. Double-cliquez sur `build-exe.cmd` pour générer `ACE-Disk-Monitor.exe` (ou téléchargez l'exe depuis les Releases) ;
2. Double-cliquez sur `ACE-Disk-Monitor.exe` ;
3. Lancez le jeu ou attendez l'apparition des processus ACE, l'interface passera automatiquement à « Surveillance en cours · Nombre de processus ACE n » ;
4. Fermer la fenêtre = réduire dans la zone de notification ; pour quitter complètement, clic droit sur l'icône de la zone de notification → « Quitter la surveillance ».

### Méthode B : compilation manuelle en ligne de commande

```bat
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ ^
  /win32icon:ace-monitor.ico /out:ACE-Disk-Monitor.exe ^
  /reference:System.Management.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll ^
  ace-monitor.cs
```

(`csc.exe` est le compilateur C# du .NET Framework 4.x fourni avec Windows, situé dans `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\`.)

### Régénérer l'icône (facultatif)

```bat
python make-icon.py
```

Implémentation en bibliothèque standard Python pure, produit un `ace-monitor.ico` multi-tailles (16/32/48/64/128/256), sans PIL.

## Règles d'alerte et seuils

Les seuils par défaut sont écrits dans les champs de `MainForm` dans `ace-monitor.cs` ; trois d'entre eux peuvent être remplacés dans le Registre sous `HKCU\Software\AceDiskMonitor` (chaîne ou nombre, redémarrage pour appliquer) : `WriteSustainMBps` (écriture soutenue, Mo/s), `WriteSpikeMBps` (pic d'écriture, Mo/s), `CumulativeGB` (écriture cumulée, Go). Le menu contextuel de la zone de notification propose « Silence 1 heure / Réactiver le son » ; l'état du silence est aussi stocké dans le Registre.

| Champ | Valeur par défaut | Description |
|---|---:|---|
| `Interval` | 1.0 | Intervalle d'échantillonnage (secondes) |
| `WriteMBps` | 10.0 | Seuil d'écriture soutenue (Mo/s, total de tous les processus ACE) |
| `WriteSustain` | 3 | Nombre de secondes consécutives pendant lesquelles l'écriture soutenue doit être atteinte |
| `SpikeMBps` | 60.0 | Seuil de pic d'écriture (processus unique, Mo/s) |
| `TotalGB` | 50.0 | Seuil d'alerte d'écriture cumulée sur une seule session (Go) |
| `Adaptive` | true | Activer ou non la ligne de base adaptative |
| `BaselineSec` | 60 | Secondes après le début de la session pour collecter les échantillons calmes |
| Coefficient dans `UpdateAdaptive` | 2.5σ | Seuil effectif = `max(seuil par défaut, moyenne + 2,5×écart type)`, au moins 20 échantillons |

> Remarque : après adaptation, le seuil de pic d'écriture vaut `max(valeur par défaut du pic, 6 × seuil effectif d'écriture soutenue)` (par défaut 10 Mo/s → 60 Mo/s) ; seules « écriture soutenue / pic d'écriture / écriture cumulée » déclenchent réellement une alerte, la lecture/le scan/les métadonnées sont en affichage seul.

## Structure des répertoires

```
ace-monitor.cs        Code source du programme principal (C# WinForms, fichier unique, v2 : alerte uniquement pour les écritures)
build-exe.cmd         Script de compilation en un clic (appelle csc.exe du .NET Framework 4.x fourni avec le système, produit ACE-Disk-Monitor.exe)
ace-monitor.ico       Icône du programme
make-icon.py          Génération de l'icône en bibliothèque standard pure (Python 3)
legacy/               Ancienne version PowerShell (v1, avec alertes de lecture/scan, conservée à titre de référence)
  ace-monitor-ui.ps1      Version interface graphique PowerShell + WinForms
  ace-monitor-ui.cmd      Lance la version GUI (avec fenêtre de console)
  ace-disk-monitor.ps1    Version console PowerShell (paramètres les plus complets : auto-test / minuteur / journal / surveillance de System)
  ace-disk-monitor.cmd    Script de lancement (appelle en réalité ace-monitor-ui.ps1)
```

## Version PowerShell legacy (legacy/)

La v1 est une implémentation pure PowerShell 5.1, sans compilation, modifiable dès l'ouverture :

- L'échantillonnage utilise WMI `Win32_Process` (environ 50 ms par tour), sans chemin de requête noyau rapide.
- **Les alertes incluent les lectures** : lecture soutenue (≥15 Mo/s × 3), pic de lecture (processus unique ≥60 Mo/s), IOPS de lecture (≥1000 × 3), scan (lecture soutenue + métadonnées ≥2000 opérations/seconde × 3, `-ScanMode`), **lecture** cumulée (`-TotalGB`, 4 Go par défaut), etc.

### Version interface graphique

Double-cliquez sur `legacy\ace-monitor-ui.cmd` (ou `legacy\ace-disk-monitor.cmd`) ; l'interface ressemble à la v2, mais les libellés de seuils couvrent l'ensemble lecture/écriture/scan.

### Version console

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1 -Quiet -WriteMBps 5 -TotalGB 20
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1 -SelfTest
```

Paramètres courants (description complète dans les commentaires `.PARAMETER` en tête du script) :

| Paramètre | Défaut | Description |
|---|---|---|
| `-Interval` | 1.0 | Intervalle d'échantillonnage (secondes) |
| `-ReadMBps` / `-ReadSustain` | 15 / 3 | Seuil de lecture soutenue (Mo/s) et nombre d'échantillons consécutifs |
| `-SpikeMBps` | 60 | Seuil de pic de lecture d'un processus unique (Mo/s) |
| `-WriteMBps` / `-WriteSustain` | 10 / 3 | Seuil d'écriture soutenue (Mo/s) et nombre d'échantillons consécutifs |
| `-ReadIOPS` / `-IopsSustain` | 1000 / 3 | Seuil d'IOPS de lecture |
| `-TotalGB` | 4 | Seuil d'alerte de **lecture** cumulée sur une seule session (Go) |
| `-MetaIOPS` / `-MetaSustain` | 2000 / 3 | Seuil d'opérations de métadonnées (pour la détection de scan) |
| `-ScanMode` | true | La détection de scan exige que la lecture soutenue et le seuil de métadonnées soient satisfaits simultanément |
| `-Adaptive` / `-BaselineSec` / `-AdaptiveFactor` | true / 15 / 3.0 | Ligne de base adaptative : les échantillons calmes (lecture/écriture < 3 Mo/s) des N premières secondes de la session calculent `moyenne + coefficient×écart type` |
| `-CooldownSec` | 12 | Intervalle de répétition de la bannière d'alerte et du signal sonore (secondes) |
| `-DurationSec` | 0 | Quitter automatiquement après N secondes d'exécution (0 = fonctionner indéfiniment) |
| `-SystemMBps` / `-SystemSustain` | 0 / 5 | Facultatif : surveiller aussi les E/S de `System` (PID 4) (activé si >0) |
| `-LogDir` | `.\ace-monitor-logs` | Répertoire des journaux (`ace-monitor-events.log`, `ace-monitor-samples.csv`) |
| `-NamePattern` / `-PathPattern` | Voir le script | Expressions régulières d'identification des processus ACE |
| `-NoBeep` / `-NoColor` / `-Quiet` | — | Silencieux / sans couleur / n'afficher que les événements et les alertes |
| `-SelfTest` / `-SelfTestScan` | — | Mode auto-test : ne surveille que le script lui-même et génère une charge de lecture/écriture/énumération pour vérifier la chaîne d'alerte, pas destiné à la surveillance quotidienne |

> Attention : dans les scripts legacy, l'« alerte cumulée » comptabilise la **lecture cumulée**, contrairement à l'« écriture cumulée » de la v2.

## Remarques / Limitations connues

1. **Seules les E/S en mode utilisateur des processus ACE sont comptabilisées** : les processus dont le nom/chemin ne correspond pas ne sont pas inclus (si ACE change de nom, ils seront manqués) ; les E/S disque effectuées par un pilote noyau ou par `System` (PID 4) sont **invisibles** dans la version C# (la version console legacy peut observer System au passage avec `-SystemMBps`, mais de façon grossière).
2. **`OtherOperationCount` n'est qu'une approximation des « opérations de métadonnées »** : il inclut FSCTL, le contrôle de périphériques, les tubes et toutes les autres opérations ni lecture ni écriture, et ne peut servir que de référence relative ; en v2, il ne participe plus aux alertes.
3. **La requête noyau rapide dépend des décalages de structures x64** (`SYSTEM_PROCESS_INFORMATION` : 0x38 / 0x50 / 0xD0, etc.). Le programme s'auto-vérifie au démarrage ; si une future version de Windows modifie la disposition, il basculera automatiquement vers WMI (affiché dans « Source des données » de l'interface) sans planter, mais le coût d'échantillonnage sera alors plus élevé.
4. **En cas d'intervalle d'échantillonnage anormal** (> 3×Interval, par exemple veille/blocage du système), cet échantillon est écarté et la ligne de base est reconstruite, afin d'éviter de calculer la différence d'octets d'un long intervalle comme une vitesse instantanée élevée.
5. **Fermer ≠ quitter** : cliquer sur le × de la fenêtre ne fait que la masquer dans la zone de notification ; pour quitter, utilisez le menu contextuel de l'icône ; le programme est à instance unique.
6. **Avertissement pour exe non signé** : le premier lancement peut déclencher SmartScreen ou un faux positif de l'antivirus (le programme lit les compteurs d'E/S des processus et écrit dans la clé Run de HKCU). Il est recommandé de d'abord consulter le code source, puis de compiler vous-même avec `build-exe.cmd` ; le `.gitignore` par défaut du dépôt ignore l'exe compilé.
7. **Pas d'interface de réglages pour les seuils** : les trois seuils d'écriture peuvent être remplacés via le Registre (voir « Règles d'alerte et seuils ») ; les autres paramètres exigent de modifier le code source et de recompiler.
8. **Nettoyage automatique du journal** : situé dans `%LOCALAPPDATA%\AceDiskMonitor\log\`, un fichier par jour ; au démarrage, les journaux de plus de 30 jours sont supprimés, et une même exception n'est journalisée qu'une fois par minute au maximum.
9. **Windows uniquement** : macOS / Linux ne sont pas pris en charge.
10. **`build-exe.cmd` est un script purement ASCII** (pour éviter les caractères illisibles de cmd selon les pages de codes), le fichier de sortie s'appelle `ACE-Disk-Monitor.exe` et peut être renommé au besoin ; le `ace-monitor-ui.ps1` legacy est en UTF-8 with BOM (nécessaire pour que PowerShell 5.1 reconnaisse le chinois).
11. **Rappel de conformité** : lors d'une publication sur GitHub, veillez à positionner le projet comme un outil d'« observation des E/S disque / diagnostic de la durée de vie en écriture des SSD », en évitant les descriptions du type « contourner, cracker, masquer, contrer l'anti-triche » ; ne soumettez aucun fichier de jeu, pilote ou matériel de rétro-ingénierie.

## Conseils pour le développement ultérieur

- Surveiller un autre programme : modifiez les expressions régulières `NameRe` / `PathRe` dans `AceProcessSampler`, ou ajoutez des mots-clés au tableau de chaînes `ExtraKeywords` (actuellement non exposé dans l'interface).
- Modifier la logique d'alerte/les seuils/l'UI : voir la zone des champs de `MainForm` (seuils), `BuildUI()` (interface) et `ProcessSample()` (décision et rafraîchissement).
- Changer d'icône : modifiez `make-icon.py`, exécutez `python make-icon.py`, puis recompilez.

## Licence

[MIT](LICENSE) © 2026 Lingxiaorui
