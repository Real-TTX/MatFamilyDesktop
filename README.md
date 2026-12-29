<p align="center"><img src="src/MatFamilyDesktop/Assets/logo-256.png" alt="MatFamily" width="96"></p>

# MatFamily (Desktop)

[MatFamily](https://github.com/Real-TTX/MatFamily) für Windows, macOS und Linux: Kalender, Listen, Essensplan, Rezepte und Pinnwand der Familie in einem eigenen Fenster, mit Erinnerungen auch dann, wenn es geschlossen ist. Es braucht ein MatFamily, mit dem es sich verbindet.

| | |
| --- | --- |
| ![Heute: Termine, Aufgaben, Essen und Listen](docs/images/today-light.png) | ![Kalender](docs/images/calendar-light.png) |
| ![Listen](docs/images/lists-light.png) | ![Pinnwand, dunkel](docs/images/board-dark.png) |

## Varianten

| | Repo |
| --- | --- |
| Web (Server, PWA) – das Haupt-Repo | [MatFamily](https://github.com/Real-TTX/MatFamily) |
| Windows, macOS, Linux | **MatFamilyDesktop** (dieses Repo) |
| iOS, später Android | [MatFamilyMobile](https://github.com/Real-TTX/MatFamilyMobile) |

## Laden

[Neueste Version](https://github.com/Real-TTX/MatFamilyDesktop/releases/tag/release-channel): unter Windows `MatFamilySetup.exe`, auf dem Mac `MatFamily-macOS-arm64.dmg` (Apple Silicon) oder `MatFamily-macOS-x64.dmg` (Intel), unter Linux `MatFamily-linux-x64.tar.gz` mit `install.sh`. Die Mac-App ist noch nicht bei Apple beglaubigt; beim ersten Mal unter Systemeinstellungen › Datenschutz & Sicherheit „Dennoch öffnen“ wählen.

## Verbinden

Beim ersten Start die Adresse eures MatFamily eingeben. Der Browser öffnet sich, du meldest dich dort an und bestätigst den Code. Das Kennwort sieht das Programm nie; der Schlüssel dieses Computers liegt geschützt beim Betriebssystem und endet mit „Trennen“ oder am Server unter „Verbundene Apps“.

- **Live:** was jemand anderes ändert, erscheint sofort im offenen Fenster.
- **Ohne Verbindung** bleibt der letzte Stand lesbar, mit der Uhrzeit, von der er ist. Geändert wird nur mit Verbindung.
- **Erinnerungen** kommen für eigene Termine und Aufgaben und für die der ganzen Familie, aus allen Kreisen. Das Schließen des Fensters beendet das Programm nicht; das geht über das Symbol neben der Uhr.

## Bauen und ausprobieren

```powershell
dotnet run --project src/MatFamilyDesktop
```

Mit `MATFAMILY_DATA_DIR=<Ordner>` bleibt alles in einem eigenen Ordner, neben einem installierten MatFamily. Tests, Aufbau und Regeln stehen in [CLAUDE.md](CLAUDE.md).

Pakete: `dotnet publish src/MatFamilyDesktop -c Release -r win-x64 -o publish`. `publish/MatFamilyDesktop.exe` ist zugleich das Setup (`--quiet --start`, `--update`, `--uninstall --quiet` ohne Fragen). Auf dem Mac mit `-r osx-arm64` und danach `scripts/package-macos.sh`, für Linux `scripts/package-linux.sh`.

### Release

`.github/workflows/build.yml` baut, prüft und packt bei jedem Push. **Veröffentlicht wird nur von `main`**: Ein Push dorthin erneuert `release-channel` (dort sehen MatFamily und MatLauncher nach) und legt `v<Version>` an. Auf jedem anderen Branch bleiben die Pakete am Lauf der Actions hängen.
