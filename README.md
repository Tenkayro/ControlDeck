# ControlDeck

Ein lokales Touch-Deck für Windows und Android. Der Windows-Editor verwaltet Profile, Seiten und Aktionen. Android zeigt das aktuelle 5×3-Deck und die Live-Auslastung von CPU, GPU und RAM. Die Apps kommunizieren direkt über TLS im lokalen Netz.

## Einrichten

1. Installiere [ControlDeck-Setup.exe](dist/ControlDeck-Setup.exe) unter Windows 10 ab Version 2004 oder Windows 11 (x64) und [ControlDeck.apk](dist/ControlDeck.apk) auf Android ab Version 7. Beide Dateien entstehen mit `bun run build:all`. Das Windows-Setup lädt fehlende Microsoft-Laufzeiten nach und bietet eine Desktop-Verknüpfung an.
2. Verbinde PC und Android mit demselben lokalen Netz. Falls die Windows-Firewall nachfragt, erlaube ControlDeck im privaten Netz. Die App verwendet eingehendes TCP auf Port `47831`.
3. Öffne im Windows-Editor **Devices**. Wähle bei mehreren Netzwerkkarten die Adresse, die Android erreichen kann. Scanne den QR-Code auf Android oder füge den über **Copy pairing link** erhaltenen Link ein. Der Code gilt zwei Minuten und lässt sich einmal verwenden.

Android verbindet sich nach einem Verbindungsabbruch automatisch erneut. Wenn sich die lokale IP des PCs ändert, kannst du sie unter **Settings → Change address** aktualisieren. Die Kopplung bleibt erhalten. Unter **Devices** kannst du einzelnen Geräten den Zugriff entziehen.

## Bedienung

- Ziehe Aktionen aus der durchsuchbaren Bibliothek auf eine Taste oder wähle eine Aktion für die markierte Taste aus. Ziehe eine belegte Taste auf eine andere, um die beiden Plätze zu tauschen. Das Kontextmenü bietet dieselben Verschiebungen per Tastatur.
- Unter dem Raster bearbeitest du die Taste. **Apply** speichert Beschriftung, Symbol oder Bild, Farbe und Aktionsparameter. Gespeicherte Änderungen erscheinen automatisch auf Android.
- Über die Menüs neben **Profile** und **Page** kannst du Einträge anlegen, umbenennen und löschen. Android wechselt über die Auswahl oberhalb des Rasters.
- Der Windows-Editor bleibt nach dem Schließen im Infobereich erreichbar. Über dessen Kontextmenü lässt sich ControlDeck beenden. Den Windows-Autostart aktivierst du in den Einstellungen.
- Beide Apps starten im dunklen Design. In **Settings** kannst du auf hell umstellen und die Akzentfarbe frei wählen, auch per Hex-Code. Android bietet außerdem haptisches Feedback und ein optional dauerhaft eingeschaltetes Display. Ein Strich im Monitor zeigt einen fehlenden Messwert an. Bei unterstützten NVIDIA-Treibern erscheint die GPU-Temperatur.

### Aktionen

- **OBS Studio** · Aktiviere in OBS **Werkzeuge → WebSocket-Servereinstellungen**. Trage denselben Port und das Passwort in den Windows-Einstellungen von ControlDeck ein. Für Szenen und Audioquellen verwendest du die Namen aus OBS. ControlDeck liest den tatsächlichen Aufnahme-, Streaming-, Szenen- und Stummzustand. [OBS-WebSocket-Protokoll](https://github.com/obsproject/obs-websocket/blob/master/docs/generated/protocol.md)
- **Audio und Medien** · Lautstärke, Stummschaltung der Standard-Audiogeräte, Wiedergabe/Pause und Titelsprung.
- **Programme und System** · Verwende vollständige lokale Pfade für Programme, Dateien und Ordner sowie HTTP- oder HTTPS-Adressen für Webseiten. Hotkeys verwenden Schreibweisen wie `Ctrl+Shift+F8`. Ein Makro enthält pro Zeile einen Hotkey oder eine Pause in Millisekunden. Tastenfolgen richten sich an das aktive Windows-Fenster.

```text
Ctrl+S
wait 250
Alt+Tab
```

## Entwickeln und bauen

Voraussetzungen sind Bun, das .NET-10-SDK und Inno Setup 7 unter Windows sowie JDK 17 oder neuer und das Android-SDK mit Plattform 36. Windows-Entwicklung benötigt außerdem Windows App Runtime 2.7.2 (x64). Setze `ANDROID_HOME` auf das SDK-Verzeichnis. Bei einer abweichenden Inno-Installation setze `CONTROLDECK_ISCC` auf den Pfad zur `ISCC.exe`. Bei mehreren ADB-Geräten kann `ANDROID_SERIAL` ein Gerät auswählen.

| Befehl | Ergebnis |
| --- | --- |
| `bun dev:windows` | Startet den nativen WinUI-3-Editor. |
| `bun dev:android` | Baut, installiert und öffnet die App auf dem ADB-Gerät. |
| `bun build:windows` | Erstellt das x64-Inno-Setup unter `dist`. |
| `bun build:android` | Erstellt die installierbare APK unter `dist`. |
| `bun build:all` | Erstellt beide Artefakte. |
| `bun run release` | Erstellt signierte APK und Windows-Setup und veröffentlicht beide auf GitHub. |

Ohne Release-Schlüssel verwendet der Android-Build die lokale Android-Debugsignatur. Für eine Release-APK setze `CONTROLDECK_KEYSTORE` auf den absoluten Keystore-Pfad und übergib `CONTROLDECK_STORE_PASSWORD`, `CONTROLDECK_KEY_ALIAS` und `CONTROLDECK_KEY_PASSWORD` als Umgebungsvariablen. Windows speichert Profile und Kopplungen pro Benutzer unter `%LOCALAPPDATA%\ControlDeck`.

## Releases und Updates

Melde dich einmal mit `gh auth login` an und hinterlege die vier Android-Signierwerte lokal. Verwende für jedes öffentliche Release denselben Android-Schlüssel und sichere ihn separat. Eine mit dem Debug-Schlüssel installierte APK kann Android nur durch ein Update mit demselben Schlüssel ersetzen.

Führe `bun run release` aus einem sauberen `main`-Checkout aus. Der Task ermittelt anhand der GitHub-Tags die nächste Hauptversion, beginnend bei `1.0.0`, gefolgt von `2.0.0`. Nach erfolgreichem Build überträgt er den Commit nach `origin/main`, lädt beide Dateien in einen Entwurf und veröffentlicht diesen anschließend als neuesten Release von [Tenkayro/ControlDeck](https://github.com/Tenkayro/ControlDeck/releases).

Beide Apps prüfen beim Start die GitHub-API und laden eine neuere Version automatisch herunter. Unter **Settings → Updates** kannst du erneut prüfen und ein vorbereitetes Update installieren. Die Apps vergleichen Größe und SHA-256 mit den Release-Metadaten. Die eigentliche Installation bestätigst du im Systeminstaller. Android verlangt gegebenenfalls einmalig die Erlaubnis zur Installation aus dieser Quelle.

[Projektspezifikation](.dev/SPEC.md)

Die englischen App-Texte und gemeinsamen Übersetzungsschlüssel stehen in [shared/localization/en.json](shared/localization/en.json). Die Android- und App-Symbole basieren auf den [Fluent UI System Icons](https://github.com/microsoft/fluentui-system-icons/tree/acc9fdaa5aa29883ff9acf9b5c944c18d2eb7331). Windows verwendet [FluentIcons.WinUI](https://www.nuget.org/packages/FluentIcons.WinUI).
