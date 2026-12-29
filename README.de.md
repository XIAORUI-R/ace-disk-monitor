[简体中文](README.md) | [繁體中文](README.zh-TW.md) | [English](README.en.md) | [日本語](README.ja.md) | [한국어](README.ko.md) | [Deutsch](README.de.md) | [Français](README.fr.md) | [Español](README.es.md) | [Português](README.pt.md) | [Русский](README.ru.md)

# ACE Disk Monitor

Ein kleines Windows-Tool: Zeigt die Datenträger-I/O von **ACE-bezogenen Prozessen (AntiCheatExpert)** in Echtzeit an und warnt dich bei **ungewöhnlichen Schreibvorgängen**.

Es nutzt nur die I/O-Zähler der Systemprozesse zur Anzeige – keine Injektion, kein Hooking, kein Lesen/Schreiben des Speichers anderer Prozesse, kein Laden/Ändern von Treibern und keine Administratorrechte erforderlich.

> ⚠️ **Haftungsausschluss**
> Dieses Projekt liest über System-APIs nur die I/O-Zähler lokaler Prozesse und **interagiert nicht mit Spielen, Anti-Cheat-Komponenten oder irgendeiner Sicherheitssoftware**. Es steht in keinerlei Verbindung zu Tencent / ACE.
> Nach den Nutzungsbedingungen mancher Spiele kann die Verwendung von Tools von Drittanbietern umstritten sein. Bitte beurteile dies selbst und trage das Verwendungsrisiko.
> Dieses Projekt wird unter der MIT-Lizenz „wie besehen (AS IS)“ bereitgestellt, ohne ausdrückliche oder stillschweigende Garantie jeglicher Art.

---

## Funktionen

- **Automatische Erkennung von ACE-Prozessen**: Der Prozessname entspricht `^(SGuard|ACE-|AntiCheatExpert)` oder der Pfad der ausführbaren Datei enthält `\AntiCheatExpert\`.
- **Abtastung einmal pro Sekunde**, die Oberfläche zeigt 4 Kennzahlen in Echtzeit:
  - Lesegeschwindigkeit (MB/s)
  - Schreibgeschwindigkeit (MB/s)
  - Lese-IOPS (Vorgänge/Sekunde)
  - Metadatenoperationen (Vorgänge/Sekunde, angenähert durch `OtherOperationCount`)
- **Warnung nur bei Schreibvorgängen** (drei Arten, rotes Banner + Warnton + Protokoll):
  - **Dauerhaftes Schreiben**: Alle ACE-Prozesse zusammen schreiben ≥ 10 MB/s und dies kontinuierlich ≥ 3 Sekunden
  - **Schreibspitze**: Ein einzelner ACE-Prozess schreibt ≥ 60 MB/s
  - **Kumulatives Schreiben**: In einer einzelnen Sitzung kumuliert ≥ 50 GB geschrieben (wird pro Sitzung nur einmal gemeldet)
  - Lesegeschwindigkeit, Lese-IOPS und Metadatenoperationen werden **nur angezeigt, ohne Warnung**: Die Lebensdauer einer SSD wird hauptsächlich durch Schreibvorgänge bestimmt, Lesen verursacht fast keinen Verschleiß, und umfangreiches Lesen ist meist Spiel-Ladevorgang oder Dateiverifizierung.
- **Adaptive Basislinie**: In den ersten 60 Sekunden jeder Sitzung werden ruhige Proben gesammelt (Lesen und Schreiben jeweils < 3 MB/s); bei ≥ 20 Proben wird der wirksame Schwellenwert auf `max(Standard-Schwellenwert, Mittelwert + 2,5×Standardabweichung)` angehoben, um Fehlalarme durch das eigene I/O-Rauschen des Rechners zu vermeiden; bei zu wenigen Proben oder einer Standardabweichung von 0 wird auf den Standard-Schwellenwert zurückgefallen.
- **Abtastung mit geringem Overhead**: Bevorzugt wird `NtQuerySystemInformation(SystemProcessInformation)` verwendet, um mit einer einzigen Kernel-Abfrage (ca. 3 ms) die I/O-Zähler aller Systemprozesse zu erhalten; beim Start wird mit `GetProcessIoCounters` des eigenen Prozesses ein Selbsttest des Struktur-Layouts durchgeführt, bei Fehlschlag erfolgt ein automatischer Rückfall auf WMI `Win32_Process` (ca. 50 ms). Die Zeile „Datenquelle“ in der Oberfläche zeigt den aktuell tatsächlich verwendeten Pfad an.
- **Oberfläche**: Obere Statusleiste (Statuspunkt / Statustext / Datenquelle / Kontrollkästchen für Autostart / Uhrzeit), 4 Kennzahlenkarten, Lese-/Schreib-Trenddiagramm der letzten 180 Sekunden, Sitzungsinformationen (Prozessanzahl, Sitzungsdauer, kumulatives Lesen, kumulatives Schreiben, Spitzen-Lesen, Spitzen-Schreiben, Anzahl der Warnungen), Beschreibung der aktuellen Schwellenwerte, Details der ACE-Prozesse.
- **Dauerhaft im Infobereich**: Ein Klick auf die Schließen-Schaltfläche des Fensters versteckt es nur im Infobereich; Doppelklick auf das Symbol im Infobereich stellt es wieder her; Kontextmenü im Infobereich: „Hauptfenster anzeigen / Überwachung beenden“.
- **Einzelinstanz**: Erneutes Starten aktiviert das vorhandene Fenster und öffnet kein zweites.
- **Autostart**: Das Anhaken schreibt in `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (Wertname `ACE硬盘监控`, Wert ist der vollständige exe-Pfad in Anführungszeichen), ohne Administratorrechte.
- **Protokoll**: `%LOCALAPPDATA%\AceDiskMonitor\log\yyyy-MM-dd.log` (täglich angehängt, 30 Tage aufbewahrt; Warnungen, Sitzungsbeginn/-ende, Aktualisierungen der adaptiven Schwellenwerte und Ausnahmen werden alle protokolliert).
- **Globale Ausnahmebehandlung**: Unbehandelte Ausnahmen sowohl des UI-Threads als auch anderer Threads werden ins Protokoll geschrieben, ohne Absturz-Dialog.
- **Fenster-Skalierung**: Positionen der Steuerelemente und Schriftgrößen skalieren proportional (mindestens 720×520).
- **Null Abhängigkeiten**: Hängt nur vom in Windows enthaltenen .NET Framework 4.x ab, Kompilierung als einzelne Datei, keine Installation von .NET SDK / Visual Studio / PowerShell erforderlich.

## Oberfläche

<!-- Screenshot nach dem Ausführen als docs/screenshot.png speichern und die nächste Zeile auskommentieren -->
<!-- ![screenshot](docs/screenshot.png) -->

| Bereich | Inhalt |
|---|---|
| Obere Statusleiste | Statusleuchte, Statustext (Warten auf ACE-Prozesse … / Überwachung läuft · Anzahl der ACE-Prozesse n / ⚠ Ungewöhnliche Datenträgeraktivität erkannt), Datenquelle, Kontrollkästchen für Autostart, aktuelle Uhrzeit |
| Kennzahlenkarten | Lesegeschwindigkeit, Schreibgeschwindigkeit, Lese-IOPS, Metadatenoperationen |
| Trenddiagramm | Letzte 180 Abtastpunkte (ca. 180 Sekunden), Türkis = Lesen, Gelb = Schreiben |
| Sitzungsinformationen | Prozessanzahl, Sitzungsdauer, kumulatives Lesen, kumulatives Schreiben, Spitzen-Lesen, Spitzen-Schreiben, Anzahl der Warnungen |
| Aktuelle Schwellenwerte | Zeigt in Echtzeit die aktuell wirksamen Schreib-Warnschwellenwerte an (werden nach der Anpassung aktualisiert) |
| ACE-Prozessdetails | PID, Lese-/Schreib-MB/s und Metadatenoperationen/Sekunde jedes ACE-Prozesses |
| Warnbanner | Erscheint bei Auslösung der Bedingung oben im Fenster mit weißer Schrift auf rotem Grund, begleitet vom System-Warnton (während des Andauerns alle 12 Sekunden erneut gemeldet) |

## Laufzeitumgebung

- Windows 10 / 11 x64 (verwendet das im System enthaltene .NET Framework 4.x)
- Keine Administratorrechte erforderlich
- Der 32-Bit-Zweig behält nur die Struktur-Offsets bei und ist **nicht verifiziert**; es wird empfohlen, nur x64 zu verwenden

## Schnellstart

### Methode A: Kompiliertes Programm direkt ausführen

1. Doppelklicke auf `build-exe.cmd`, um `ACE-Disk-Monitor.exe` zu erzeugen (oder lade die exe aus dem Release herunter);
2. Doppelklicke auf `ACE-Disk-Monitor.exe`;
3. Starte das Spiel oder warte, bis ACE-Prozesse erscheinen; die Oberfläche wechselt automatisch zu „Überwachung läuft · Anzahl der ACE-Prozesse n“;
4. Fenster schließen = in den Infobereich minimieren; zum vollständigen Beenden Rechtsklick auf das Symbol im Infobereich → „Überwachung beenden“.

### Methode B: Manuell über die Befehlszeile kompilieren

```bat
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ ^
  /win32icon:ace-monitor.ico /out:ACE-Disk-Monitor.exe ^
  /reference:System.Management.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll ^
  ace-monitor.cs
```

(`csc.exe` ist der C#-Compiler des in Windows enthaltenen .NET Framework 4.x und befindet sich unter `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\`.)

### Symbol neu erzeugen (optional)

```bat
python make-icon.py
```

Reine Implementierung mit der Python-Standardbibliothek, Ausgabe ist ein `ace-monitor.ico` in mehreren Größen (16/32/48/64/128/256), kein PIL erforderlich.

## Warnregeln und Schwellenwerte

Die Standard-Schwellenwerte stehen in den Feldern von `MainForm` in `ace-monitor.cs`; drei davon lassen sich in der Registrierung unter `HKCU\Software\AceDiskMonitor` überschreiben (Zeichenfolge oder Zahl, Neustart zum Übernehmen): `WriteSustainMBps` (dauerhaftes Schreiben, MB/s), `WriteSpikeMBps` (Schreibspitze, MB/s), `CumulativeGB` (kumulatives Schreiben, GB). Das Tray-Kontextmenü bietet „1 Stunde stumm / Ton an“; der Stumm-Status wird ebenfalls in der Registrierung gespeichert.

| Feld | Standardwert | Beschreibung |
|---|---:|---|
| `Interval` | 1.0 | Abtastintervall (Sekunden) |
| `WriteMBps` | 10.0 | Schwellenwert für dauerhaftes Schreiben (MB/s, alle ACE-Prozesse zusammen) |
| `WriteSustain` | 3 | Sekunden, die dauerhaftes Schreiben kontinuierlich erreichen muss |
| `SpikeMBps` | 60.0 | Schwellenwert für Schreibspitzen (einzelner Prozess, MB/s) |
| `TotalGB` | 50.0 | Warnschwellenwert für kumulatives Schreiben in einer einzelnen Sitzung (GB) |
| `Adaptive` | true | Ob die adaptive Basislinie aktiviert ist |
| `BaselineSec` | 60 | Sekunden nach Sitzungsbeginn zum Sammeln ruhiger Proben |
| Koeffizient in `UpdateAdaptive` | 2.5σ | Wirksamer Schwellenwert = `max(Standard-Schwellenwert, Mittelwert + 2,5×Standardabweichung)`, mindestens 20 Proben |

> Hinweis: Nach der Anpassung beträgt der Schwellenwert für Schreibspitzen `max(Standardwert für Spitzen, 6 × wirksamer Schwellenwert für dauerhaftes Schreiben)` (Standard 10 MB/s → 60 MB/s); nur „dauerhaftes Schreiben / Schreibspitze / kumulatives Schreiben“ lösen tatsächlich eine Warnung aus, Lesen/Scans/Metadaten werden nur angezeigt.

## Verzeichnisstruktur

```
ace-monitor.cs        Quellcode des Hauptprogramms (C# WinForms, einzelne Datei, v2: Warnung nur bei Schreibvorgängen)
build-exe.cmd         Ein-Klick-Kompilierungsskript (ruft csc.exe des im System enthaltenen .NET Framework 4.x auf, Ausgabe ACE-Disk-Monitor.exe)
ace-monitor.ico       Programmsymbol
make-icon.py          Erzeugt das Symbol nur mit der Standardbibliothek (Python 3)
legacy/               Frühe PowerShell-Version (v1, mit Lese-/Scan-Warnungen, als Referenz beibehalten)
  ace-monitor-ui.ps1      PowerShell + WinForms GUI-Version
  ace-monitor-ui.cmd      Startet die GUI-Version (mit Konsolenfenster)
  ace-disk-monitor.ps1    PowerShell-Konsolenversion (umfangreichste Parameter: Selbsttest / Zeitsteuerung / Protokoll / System-Überwachung)
  ace-disk-monitor.cmd    Startskript (ruft tatsächlich ace-monitor-ui.ps1 auf)
```

## Legacy-PowerShell-Version (legacy/)

v1 ist eine reine PowerShell-5.1-Implementierung, erfordert keine Kompilierung und kann geöffnet und direkt geändert werden:

- Die Abtastung verwendet WMI `Win32_Process` (ca. 50 ms pro Runde), ohne schnellen Kernel-Abfragepfad.
- **Warnungen umfassen Lesevorgänge**: dauerhaftes Lesen (≥15 MB/s × 3), Lesespitze (einzelner Prozess ≥60 MB/s), Lese-IOPS (≥1000 × 3), Scan (dauerhaftes Lesen + Metadaten ≥2000 Vorgänge/Sekunde × 3, `-ScanMode`), kumulatives **Lesen** (`-TotalGB`, Standard 4 GB) usw.

### GUI-Version

Doppelklicke auf `legacy\ace-monitor-ui.cmd` (oder `legacy\ace-disk-monitor.cmd`); die Oberfläche ähnelt v2, aber die Schwellenwert-Texte umfassen den kompletten Satz aus Lesen/Schreiben/Scan.

### Konsolenversion

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1 -Quiet -WriteMBps 5 -TotalGB 20
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1 -SelfTest
```

Häufig verwendete Parameter (vollständige Beschreibung siehe `.PARAMETER`-Kommentare am Anfang des Skripts):

| Parameter | Standard | Beschreibung |
|---|---|---|
| `-Interval` | 1.0 | Abtastintervall (Sekunden) |
| `-ReadMBps` / `-ReadSustain` | 15 / 3 | Schwellenwert für dauerhaftes Lesen (MB/s) und Anzahl aufeinanderfolgender Proben |
| `-SpikeMBps` | 60 | Schwellenwert für Lesespitzen eines einzelnen Prozesses (MB/s) |
| `-WriteMBps` / `-WriteSustain` | 10 / 3 | Schwellenwert für dauerhaftes Schreiben (MB/s) und Anzahl aufeinanderfolgender Proben |
| `-ReadIOPS` / `-IopsSustain` | 1000 / 3 | Lese-IOPS-Schwellenwert |
| `-TotalGB` | 4 | Warnschwellenwert für kumulatives **Lesen** in einer einzelnen Sitzung (GB) |
| `-MetaIOPS` / `-MetaSustain` | 2000 / 3 | Schwellenwert für Metadatenoperationen (für die Scan-Erkennung) |
| `-ScanMode` | true | Die Scan-Erkennung erfordert, dass dauerhaftes Lesen und der Metadaten-Schwellenwert gleichzeitig erfüllt sind |
| `-Adaptive` / `-BaselineSec` / `-AdaptiveFactor` | true / 15 / 3.0 | Adaptive Basislinie: Ruhige Proben (Lesen/Schreiben < 3 MB/s) in den ersten N Sekunden der Sitzung berechnen `Mittelwert + Koeffizient×Standardabweichung` |
| `-CooldownSec` | 12 | Wiederholungsintervall von Warnbanner und Warnton (Sekunden) |
| `-DurationSec` | 0 | Nach N Sekunden Laufzeit automatisch beenden (0 = dauerhaft laufen) |
| `-SystemMBps` / `-SystemSustain` | 0 / 5 | Optional: I/O von `System` (PID 4) ebenfalls überwachen (aktiviert bei >0) |
| `-LogDir` | `.\ace-monitor-logs` | Protokollverzeichnis (`ace-monitor-events.log`, `ace-monitor-samples.csv`) |
| `-NamePattern` / `-PathPattern` | Siehe Skript | Regex zur Erkennung von ACE-Prozessen |
| `-NoBeep` / `-NoColor` / `-Quiet` | — | Stumm / ohne Farbe / nur Ereignisse und Warnungen ausgeben |
| `-SelfTest` / `-SelfTestScan` | — | Selbsttest-Modus: Betrachtet nur das Skript selbst und erzeugt Lese-/Schreib-/Aufzählungslast zur Überprüfung der Warnkette, nicht für die tägliche Überwachung |

> Hinweis: In den legacy-Skripten zählt die „kumulative Warnung“ das **kumulative Lesen**, anders als das „kumulative Schreiben“ in v2.

## Hinweise / Bekannte Einschränkungen

1. **Es wird nur die User-Mode-I/O von ACE-Prozessen gezählt**: Prozesse, deren Name/Pfad nicht übereinstimmt, werden nicht einbezogen (falls ACE umbenannt wird, werden sie übersehen); Datenträger-I/O, die von Kernel-Treibern oder `System` (PID 4) stellvertretend ausgeführt wird, ist in der C#-Version **nicht sichtbar** (die legacy-Konsolenversion kann mit `-SystemMBps` System nebenbei beobachten, aber nur grobkörnig).
2. **`OtherOperationCount` ist nur eine Annäherung an „Metadatenoperationen“**: Er umfasst FSCTL, Gerätesteuerung, Pipes und alle anderen Nicht-Lese-/Schreiboperationen und kann nur als relative Referenz dienen; in v2 ist er nicht mehr an Warnungen beteiligt.
3. **Die schnelle Kernel-Abfrage hängt von x64-Struktur-Offsets ab** (`SYSTEM_PROCESS_INFORMATION`: 0x38 / 0x50 / 0xD0 usw.). Das Programm führt beim Start einen Selbsttest durch; falls eine künftige Windows-Version das Layout ändert, fällt es automatisch auf WMI zurück (in der Oberfläche unter „Datenquelle“ angezeigt) und stürzt nicht ab, aber die Abtastkosten sind dann höher.
4. **Bei einem ungewöhnlichen Abtastintervall** (> 3×Interval, z. B. System-Ruhezustand/Hänger) wird diese Probe verworfen und die Basislinie neu aufgebaut, um zu vermeiden, dass die Byte-Differenz eines langen Intervalls als momentan hohe Geschwindigkeit berechnet wird.
5. **Schließen ≠ Beenden**: Ein Klick auf das × des Fensters versteckt es nur im Infobereich; zum Beenden das Kontextmenü im Infobereich verwenden; das Programm ist eine Einzelinstanz.
6. **Hinweis zur unsignierten exe**: Beim ersten Ausführen kann SmartScreen oder ein Fehlalarm der Antivirensoftware ausgelöst werden (das Programm liest Prozess-I/O-Zähler und schreibt in den Run-Schlüssel von HKCU). Es wird empfohlen, zuerst den Quellcode anzusehen und dann selbst mit `build-exe.cmd` zu kompilieren; die standardmäßige `.gitignore` des Repositorys ignoriert die kompilierte exe.
7. **Keine Einstellungsoberfläche für Schwellenwerte**: Die drei Schreib-Schwellenwerte lassen sich über die Registrierung überschreiben (siehe „Warnregeln und Schwellenwerte“); andere Parameter erfordern eine Änderung des Quellcodes und Neukompilieren.
8. **Automatische Protokollbereinigung**: unter `%LOCALAPPDATA%\AceDiskMonitor\log\`, eine Datei pro Tag; beim Start werden Protokolle gelöscht, die älter als 30 Tage sind, und dieselbe Ausnahme wird höchstens einmal pro Minute protokolliert.
9. **Nur Windows**: macOS / Linux werden nicht unterstützt.
10. **`build-exe.cmd` ist ein reines ASCII-Skript** (um Zeichensalat von cmd unter verschiedenen Codepages zu vermeiden), der Ausgabedateiname ist `ACE-Disk-Monitor.exe` und kann bei Bedarf umbenannt werden; das legacy `ace-monitor-ui.ps1` ist UTF-8 with BOM (damit PowerShell 5.1 Chinesisch erkennt).
11. **Compliance-Hinweis**: Achte bei der öffentlichen Bereitstellung auf GitHub darauf, das Projekt als Werkzeug zur „Beobachtung der Datenträger-I/O / Diagnose der SSD-Schreib-Lebensdauer“ zu positionieren und Beschreibungen wie „Umgehung, Cracken, Verstecken, Anti-Cheat bekämpfen“ zu vermeiden; reiche keine Spieldateien, Treiber oder Reverse-Engineering-Materialien ein.

## Tipps zur Weiterentwicklung

- Andere Programme überwachen: Ändere die Regex `NameRe` / `PathRe` in `AceProcessSampler` oder füge Schlüsselwörter zum String-Array `ExtraKeywords` hinzu (derzeit nicht in der Oberfläche verfügbar).
- Warnlogik/Schwellenwerte/UI ändern: Siehe den Feldbereich von `MainForm` (Schwellenwerte), `BuildUI()` (Oberfläche) und `ProcessSample()` (Beurteilung und Aktualisierung).
- Symbol wechseln: Ändere `make-icon.py`, führe dann `python make-icon.py` aus und kompiliere neu.

## Lizenz

[MIT](LICENSE) © 2026 Lingxiaorui
