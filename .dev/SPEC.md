# SPEC.md

# ControlDeck

## Projektziel

Entwickle eine native, moderne Stream-Deck-Alternative bestehend aus einer Android-App und einer Windows-Desktop-App.

Das Smartphone dient als frei konfigurierbares Touch-Control-Panel zur Steuerung des PCs und zur Anzeige von Live-Systeminformationen.

Das Produkt soll einfach einzurichten, zuverlässig, ressourcenschonend und vollständig lokal nutzbar sein.

ControlDeck ist der vorläufige Projektname.

## Tech-Stack

| Bereich | Technologie |
|---|---|
| Android | Kotlin |
| Android UI | Jetpack Compose / Material 3 |
| Windows | C# / .NET 10 LTS |
| Windows UI | WinUI 3 / Windows App SDK, XAML und MVVM |
| Windows-Icons | FluentIcons.WinUI |
| Kommunikation | Secure WebSocket + JSON |
| Speicherung | Lokal |
| Task-Runner | Bun |
| Distribution | Signierte APK und schlankes Inno Setup 7 für Windows x64 |

Native Desktop- und Android-Oberflächen ohne WebViews, Browser-Engine oder Cloud-Abhängigkeit.

Die Auswahl weiterer Bibliotheken, Komponenten und Implementierungsdetails erfolgt eigenständig entsprechend den Projektanforderungen.

## Projektstruktur

Beide Anwendungen befinden sich in einem gemeinsamen Repository, sind jedoch eigenständige native Projekte.

```text
ControlDeck/
├── projects/
│   ├── android/
│   └── windows/
├── shared/
│   ├── localization/
│   └── licenses/
├── .dev/scripts/     # Bun-Tasks, Release und Installer
├── package.json
├── .gitignore
├── AGENTS.md
├── .dev/SPEC.md
└── README.md
```

Organisiere beide Anwendungen intern modular nach Funktionen und Verantwortlichkeiten.

Gemeinsame Protokolldefinitionen, Ressourcen, Assets und andere sinnvoll wiederverwendbare Inhalte können unter `shared/` abgelegt werden.

## Android-App

- 15 frei konfigurierbare Touch-Tasten in einem 5×3-Raster.
- Individuelle Icons, Beschriftungen und Farben.
- Visuelles und optional haptisches Feedback.
- Live-Status zustandsabhängiger Aktionen.
- Kompakte Anzeige von CPU-, GPU- und RAM-Auslastung unter dem Tastenraster.
- Profilwechsel.
- Vollbildmodus und primäre Nutzung im Querformat.
- Optional dauerhaft eingeschaltetes Display während der Nutzung.
- Einfaches Geräte-Pairing.
- Automatische Wiederverbindung.
- Verständlicher Verbindungs- und Offline-Status.
- Dunkles Standarddesign, heller Modus und frei wählbare Akzentfarbe in den lokalen Einstellungen.

Der Fokus liegt auf dem Control-Panel. Unnötige UI-Elemente sollen vermieden werden.

## Windows-App

- Visueller Editor für das 5×3-Tastenraster.
- Individuelle Konfiguration aller Tasten.
- Drag-and-drop zum Umsortieren.
- Auswahl und Import von Icons.
- Bearbeitung von Farben und Beschriftungen.
- Erstellung und Verwaltung mehrerer Profile.
- Automatische Synchronisierung mit Android.
- Geräteverwaltung und Pairing.
- Betrieb im System-Tray.
- Optionaler Windows-Autostart.
- Hintergrundbetrieb bei geschlossenem Editorfenster.
- Einfache Einstellungen.
- Dunkles Standarddesign, heller Modus und frei wählbare Akzentfarbe in den lokalen Einstellungen.

Die Windows-App verwaltet die Konfiguration, führt Aktionen aus und stellt Systeminformationen bereit.

## Funktionen und Integrationen

### OBS Studio

- Aufnahme starten und stoppen.
- Stream starten und stoppen.
- Szenen wechseln.
- Audioquellen stummschalten.
- Tatsächliche OBS-Zustände anzeigen und synchronisieren.

### Audio und Medien

- Systemlautstärke steuern.
- Audio und Mikrofon stummschalten.
- Wiedergabe starten und pausieren.
- Nächster und vorheriger Titel.

### Programme und System

- Programme starten.
- Dateien und Ordner öffnen.
- Webseiten öffnen.
- Tastenkombinationen ausführen.
- Einfache Makros und Tastenfolgen.

### Hardware-Monitoring

- CPU-Auslastung.
- GPU-Auslastung.
- RAM-Auslastung.
- Weitere Hardwareinformationen und Temperaturen, sofern zuverlässig verfügbar.

Verwende für Integrationen bevorzugt vorhandene, etablierte Bibliotheken und offizielle Schnittstellen.

## Kommunikation und Sicherheit

Android und Windows kommunizieren direkt und verschlüsselt über das lokale Netzwerk.

- Zuverlässige Echtzeitkommunikation.
- Sicheres und einfaches Pairing, vorzugsweise per QR-Code.
- Automatische Wiederverbindung und Zustandssynchronisierung.
- Schutz vor nicht autorisierten Geräten und Aktionen.
- Keine verspätete oder doppelte Ausführung von Steuerbefehlen.
- Keine unnötigen Administratorrechte.
- Keine Cloud für Steuerung oder Nutzerdaten, keine Benutzerkonten, Telemetrie oder Router-Portfreigaben. Der Updater verwendet ausschließlich den öffentlichen GitHub-Release-Kanal.

Die konkrete Umsetzung wird eigenständig anhand etablierter Lösungen gewählt.

## Design

### Windows

- Native Windows-11-Oberfläche mit WinUI-Navigation für Deck, Geräte und Einstellungen, System-Titelleiste und Mica, soweit vom System unterstützt.
- 5×3-Tastenraster mit Profil- und Seitenauswahl.
- Durchsuchbare Aktionsbibliothek links vom Deck.
- Aufklappbare Aktionskategorien.
- Drag-and-drop von Aktionen auf Tasten.
- Kontextabhängige Tastenkonfiguration unterhalb des Rasters.
- Geräteverwaltung und Einstellungen als eigene Ansichten.
- Verwende FluentIcons.WinUI als primäre Icon-Bibliothek für Navigation, Kategorien, Aktionen und Bedienelemente. Verwende vorhandene Fluent UI System Icons für die App- und Tray-Identität.

### Android

- Fokus auf das 5×3-Tastenraster.
- Kompakter Live-Systemmonitor unterhalb der Tasten.
- Möglichst viel nutzbare Displayfläche.
- Optisch konsistent mit der Windows-App. Verwende passende originale Fluent UI System Icons für dieselben Aktionen oder Funktionen.
- Verwende neutrale dunkle Grautöne für Hintergrund, Raster und Steuerelemente.

### Designrichtung

- Native, professionelle Werkzeugoberfläche.
- Dunkles Design als Standard, optional Light Mode. Beide Apps speichern Modus und frei einstellbare Akzentfarbe lokal. Die Akzentfarbe bleibt in beiden Modi gut lesbar.
- Kompakte Abstände und dezente Trennlinien.
- Konsistente Typografie, Icons und Farben.
- Keine unnötigen Dashboard-Karten, großen Überschriften, Dekorationen oder Texte.
- Keine übertriebenen Rundungen, Schatten oder Glow-Effekte.

Bevorzuge vorhandene Fluent-Symbole. Individuelle Tastenbilder können vom Nutzer importiert werden.

## Lokalisierung

- Englisch ist die Standardsprache und die einzige initial gelieferte Übersetzung.
- App-Texte, Beschriftungen, Hilfen, Status und Fehlermeldungen beziehen beide Anwendungen aus `shared/localization/<locale>.json`. Strukturierte Schlüssel wie `devices.pair` bezeichnen dieselbe Bedeutung auf beiden Plattformen.
- Die Apps wählen vorhandene Übersetzungen anhand der Systemsprache und fallen für fehlende Schlüssel auf Englisch zurück. Neue Sprachen werden als zusätzliche Dateien ergänzt.
- Plattformseitig erforderliche Ressourcen wie der Android-App-Name verbleiben in den nativen, ebenfalls lokalisierbaren Ressourcen.
- Das Protokoll darf stabile Textschlüssel mit Platzhalterwerten mitsenden. Persönliche Profil-, Seiten- und Tastenbeschriftungen bleiben Benutzerdaten.

## Development Tooling

Verwende Bun als zentralen Task-Runner über eine `package.json` im Hauptverzeichnis.

Stelle mindestens folgende Befehle bereit:

| Befehl | Funktion |
|---|---|
| `bun dev:android` | Android-Entwicklung |
| `bun dev:windows` | Windows-Entwicklung |
| `bun build:android` | Android-APK erstellen |
| `bun build:windows` | Windows-Build erstellen |
| `bun build:all` | Beide Anwendungen bauen |
| `bun run release` | Nächste Hauptversion bauen und in Tenkayro/ControlDeck veröffentlichen |

Der Windows-Installer verwendet den dunklen Assistenten und registriert Herausgeber Tenkayro, Name und Version. Er bietet eine Desktop-Verknüpfung und lädt Microsoft-Laufzeiten bei Bedarf nach. Android-Release-Builds verkleinern Code und Ressourcen und behalten dieselbe Signatur über Updates hinweg.

Beide Apps prüfen GitHub beim Start sowie auf Anforderung, laden neuere Versionen automatisch herunter und prüfen den SHA-256-Wert des offiziellen Assets. Nach Bestätigung übergeben sie die Installation an das Betriebssystem.

Ergänze weitere Befehle nur, wenn sie tatsächlich sinnvoll sind.

Bun dient ausschließlich als Entwicklungswerkzeug. Die fertigen Anwendungen sollen keine Bun- oder Node.js-Runtime benötigen.

Nutze die vorhandenen nativen Build-Systeme der jeweiligen Plattform. Die konkrete Umsetzung der Skripte bleibt dir überlassen.

## Fertigstellung

Liefere zwei vollständig funktionsfähige native Anwendungen mit einer modularen, sauberen Codebase.

Die Anwendungen müssen zuverlässig miteinander kommunizieren, die vorgesehenen Funktionen erfüllen und sich über die bereitgestellten Bun-Befehle entwickeln und bauen lassen.

Dokumentiere die Einrichtung, Bedienung und verfügbaren Befehle kompakt in der `README.md`.

Entwickle das Produkt selbstständig. Vermeide unnötige Planungsphasen und konzentriere dich auf die tatsächliche Umsetzung.
