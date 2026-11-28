# Micro Doom Launcher 667

Kompakter Doom-Launcher für Windows auf Basis von WPF und .NET 10. Die x64-Ausgabe ist eine einzelne EXE und verwendet die installierte .NET 10 Desktop Runtime.

Die Oberfläche startet auf Englisch. Unter **Settings → Language** kannst du direkt zu Deutsch, Französisch, Spanisch oder Italienisch wechseln. Die Auswahl wird gespeichert.

Unter **Settings → Theme** wechselst du direkt zwischen sechs an Doom Launcher 667 angelehnten Paletten und den Retro-Themes **Windows 3.11**, **MS-DOS 6.22** und **Masters of Doom**. Standard ist **Dark**. Die Auswahl wird in der portablen `settings.json` gespeichert. Eine zuvor gespeicherte Auswahl von Micro Doom 667 wechselt auf Dark. Eine gespeicherte Windows-95-Auswahl wechselt auf Windows 3.11. [Paletten von Doom Launcher 667](https://github.com/Realm667/DoomLauncher667/tree/main/DoomLauncher.WinUI/Assets/Themes)

Die modernen Themes verwenden wie Doom Launcher 667 Segoe UI Variable Text für Oberfläche und Schaltflächen sowie Titillium Web Semibold für Überschriften. Titillium Web wird unter der SIL Open Font License 1.1 mitgeliefert. [Schriftlizenz](Assets/Fonts/TitilliumWeb-OFL.txt)

MS-DOS 6.22 und Masters of Doom verwenden **PxPlus IBM VGA 9x16** von VileR aus dem Ultimate Oldschool PC Font Pack v2.2. Die Schrift wird unverändert mitgeliefert. Pro Monitor verwendet der Launcher die größte ganzzahlige Vergrößerung des 16-Pixel-Rasters, die in die eingestellte Skalierung passt. [Schriftquelle](https://int10h.org/oldschool-pc-fonts/) · [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/)

[Startansicht](docs/screenshots/launch.png) · [Bibliothek](docs/screenshots/library.png) · [Windows-Download](https://github.com/Realm667/MicroDoomLauncher667/releases/latest)

## Spiel starten

1. In **Bibliothek** die ausführbare Datei des Source Ports hinzufügen, etwa GZDoom oder UZDoom. Dort lassen sich auch IWADs hinzufügen sowie vorhandene Ordner nach Ports und IWADs durchsuchen.
2. Unter **Start** den Port und das Basisspiel auswählen. **Standard des Source Ports** lässt die IWAD-Auswahl beim Port.
3. Mods, Patches, Konfigurationen oder Ordner hinzufügen oder ins Fenster ziehen. Die Pfeile ändern die Ladereihenfolge. Das Häkchen steuert, welche Einträge geladen werden.
4. Optional Map, Schwierigkeit, Startparameter oder eine Mehrspielersitzung festlegen. **Startbefehl** zeigt die Argumente und das Arbeitsverzeichnis. **F5** startet das Spiel.

Die Map-Liste liest WAD- und UDMF-Maps sowie die `maps/`-Einträge in ZIP-basierten Archiven und Mod-Ordnern. Eine Map kann auch direkt eingegeben werden. Ressourcen in 7z-basierten Archiven werden zum Laden an den Port übergeben. Die verfügbaren Mehrspieleroptionen richten sich nach dem gewählten Port.

Die IWAD-Ordnersuche schlägt eigenständige Basisspiele anhand der Spielmerkmale von UZDoom 5.0.3 vor. Bei eigenen IWAD-Paketen prüft sie die `IWADINFO`-Definition auf ein erforderliches Basisspiel.

Bibliothek und Spielauswahl zeigen die Edition und die bekannte Dateiversion eines Basisspiels, etwa **Doom Registered 1.9** oder **The Ultimate Doom 1.9**. Der Launcher gleicht SHA-1-Prüfsummen ab und erkennt weitere Editionen anhand der für UZDoom 5.0.3 definierten Dateinamen und Inhaltsmerkmale. Eingebettete Versionsangaben ergänzen die Erkennung. Updates dieser Angaben gelten auch für bereits importierte Dateien. [UZDoom-IWAD-Definitionen](https://github.com/UZDoom/UZDoom/blob/5.0.3/wadsrc_extra/static/iwadinfo.txt) · [Doom-Utils-Prüfsummen](https://github.com/Doom-Utils/iwad-patches) · [Libretro-Prüfsummenkatalog](https://github.com/libretro/libretro-database/blob/master/dat/DOOM.dat)

Bei unbekannter Version kannst du in der Bibliothek über **Edit → Version** eine Angabe hinterlegen. Sie wird beim Übernehmen gespeichert und beim Konfigurationsexport mitgenommen. Leere das Feld, um die manuelle Angabe zu entfernen. Eine später erkannte Dateiversion hat Vorrang vor der manuellen Angabe.

## Profile und Einstellungen

- Über **+** öffnest du einen leeren Start-Tab und kannst ihm direkt einen Namen geben. Rechtsklick auf einen Tab öffnet die Option zum Umbenennen. Jeder Tab speichert seine Startoptionen und standardmäßig seine eigene Mod-Liste. Mit **×** entfernst du einen Tab.
- **Profile** öffnet eine `.zdl`-Datei als eigenen Tab mit dem Dateinamen als Titel. Speichern und der QZDL-`.ini`-Import und -Export beziehen sich auf den aktuellen Tab. Die Bibliothek sowie globale Startparameter gelten für alle Tabs. `.zdl`-Profile ordnen Port und IWAD über deren Anzeigenamen zu.
- Unter **+ Add → Zuletzt verwendet** findest du bis zu zehn Dateien und Ordner aus erfolgreichen Starts. Der Verlauf wird mit den Einstellungen gespeichert und lässt sich im Menü leeren.
- **Einstellungen** enthält globale Startparameter, die automatische Wiederherstellung der Mod-Liste und Explorer-Zuordnungen für den aktuellen Windows-Benutzer. Die `settings.json` liegt direkt neben `MicroDoomLauncher667.exe`. Kopiere beide Dateien, um die Einstellungen mitzunehmen.
- Beim ersten Start übernimmt der Launcher `%LOCALAPPDATA%\QZDL4\settings.json`, wenn neben der EXE noch keine `settings.json` liegt. Findet er auch im alten Verzeichnis keine Einstellungen, kann er eine `zdl.ini` neben der EXE einlesen. Eine bestehende Explorer-Zuordnung auf die frühere EXE im selben Ordner wird aktualisiert.
- `.ini`, `.zdl` und Mod-Pfade lassen sich auch beim Aufruf als Argumente übergeben. Bei aktiviertem Direktstart startet ein übergebener `.zdl`-Aufruf nach erfolgreichem Laden des Profils den Port sofort.

Beim Start prüft der Launcher, ob auf GitHub eine neue stabile Version bereitsteht. **Jetzt aktualisieren** lädt und prüft das Paket, installiert die EXE und startet den Launcher neu. **Später erinnern** fragt beim nächsten Start erneut. **Version überspringen** merkt sich diese Version.

| Taste | Aktion |
| --- | --- |
| F5 | Spiel starten |
| Strg+O | `.zdl` öffnen |
| Strg+S | `.zdl` speichern |
| Strg+D | Mod-Dateien hinzufügen |
| Alt+↑ / Alt+↓ | Gewählte Mods verschieben |
| Entf | Gewählte Mods entfernen |

## Bauen

```powershell
dotnet build -c Release
dotnet publish -c Release -r win-x64 -p:SelfContained=false -p:PublishSelfContained=false -p:PublishSingleFile=true -p:DebugType=None -o bin/MicroDoomLauncher667-win-x64
```

Ein Git-Tag wie `v1.3.0` veröffentlicht das passende Windows-x64-Paket auf GitHub. Die Tag-Version muss mit `<Version>` im Projekt übereinstimmen.

Der Funktionsumfang und die Dateiformate orientieren sich an [QZDL 3.1.1 im Internet Archive](https://archive.org/details/qzdl-3-1.1) und am [Quellstand von lcferrum](https://github.com/lcferrum/qzdl/tree/3-1.1). Als Gestaltungsreferenz dient [Doom Launcher 667](https://www.realm667.com/projects/tools/doom-launcher).
