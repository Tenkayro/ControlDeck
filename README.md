# ControlDeck

ControlDeck turns your Android phone into a button panel for your Windows PC. Keep it next to your keyboard to switch OBS scenes, mute your mic, or launch an app with a tap. Your phone talks directly to your PC over your local network, and pairing takes a QR code.

[![Download for Windows](https://img.shields.io/badge/Download%20for-Windows-2563EB?style=for-the-badge)](https://github.com/Tenkayro/ControlDeck/releases)
[![Download for Android](https://img.shields.io/badge/Download%20for-Android-187653?style=for-the-badge)](https://github.com/Tenkayro/ControlDeck/releases)

The downloads will appear on the releases page once the first public version is out. Look for **ControlDeck-Setup.exe** for Windows 10 (version 2004 or later) or Windows 11 on a 64-bit PC, and **ControlDeck.apk** for Android 7 or later.

## Run from source

Run `bun install` once from the repository root.

- `bun run start:windows` builds and launches the editor. Closing this test window exits the app. Quit any existing tray instance first. The installed app still runs in the tray.
- `bun run start:android` builds and installs the debug APK on a connected device. Set `ANDROID_SERIAL` if several are connected. With no device connected it launches the first Android Studio virtual device, or the one named by `CONTROLDECK_AVD`. Close the emulator, stay on its home screen for about six seconds, or press Ctrl+C to finish. Existing emulators are left running.

The original `bun dev:windows` and `bun dev:android` commands are aliases. Builds use temporary compiler processes. The C# host loads React locally in the [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/). Use `bun run build:editor` to check and bundle just the frontend.

## Set it up

1. Install ControlDeck on your PC and phone, then connect both to the same local network.
2. Open **Devices** in the Windows app. In the Android app, choose **Pair with PC** and scan the QR code on your computer.
3. In the Windows editor, drag an action onto one of the 15 buttons. Give it a label, icon, or color and select **Apply**. The change appears on your phone.

## OBS Studio

ControlDeck discovers the built-in WebSocket connection of a standard OBS Studio installation on the same PC. If the connection is disabled, start OBS Studio 28 or newer once, close it, then choose **Settings → OBS Studio → Set up OBS connection** in ControlDeck. Start OBS again. Manual port and password settings are available for custom configurations.

Drag an **OBS Studio** action onto the deck. Use **Configure OBS action** to choose its scene, source, filter, transition, or mode. ControlDeck suggests names from OBS when it is connected. Chapter markers require a compatible OBS version and recording format such as Hybrid MP4. To save replays, enable the replay buffer in the OBS output settings and start it with **Toggle replay buffer**. Screenshots are saved to **Pictures/ControlDeck** on the PC.

## Discord

Sign in to the Discord desktop app as usual. ControlDeck uses channel links, Discord shortcuts, and Windows audio sessions. In **Discord → User Settings → Keybinds**, configure your global shortcuts for Push to Talk, Push to Mute, Toggle VAD, and any additional actions your client offers. Enter the same shortcuts on the corresponding ControlDeck tiles. Hold the talk or mute tile on Android and release it to stop. Use the built-in mute and deafen shortcuts with Discord in the foreground, or configure your own global shortcuts. The mentions/inbox shortcut also uses the foreground Discord window.

For text and voice tiles, paste the exact channel link copied from Discord. A voice link opens that channel so you can join in Discord. The soundboard tile opens the game's Discord overlay soundboard. An active server invite lets ControlDeck display approximate member counts. Volume tiles adjust Discord's Windows playback sessions, and the mixer tile opens Windows' volume and device settings. Direct server/channel enumeration, direct voice join, playing individual Discord soundboard sounds, notification data, and per-user volume require Discord-approved client access.

## Make the deck yours

- Set up a page for streaming with buttons to switch OBS scenes, start a recording, or mute an audio source.
- Make another page for everyday shortcuts. Adjust the volume, skip a track, open a folder, or run a sequence of keyboard shortcuts.
- Keep an eye on CPU, GPU, and memory usage below the buttons.

Use **Tiles** in the Windows editor to set how many tiles a page has. The **Screen** selector shows each group of up to 15 tiles. On your phone, swipe across the deck or use the page picker to move between screens.

Drag **Navigation → Folder** onto a tile and name it. Select **Open folder** to configure its tiles, including nested folders. On Android, the back button returns to the parent screen. The **Navigation** group also has tiles for switching profiles, moving between pages, jumping to a specific page, and showing the current page number.

You can switch profiles from your phone. The Windows app stays in the system tray when you close the editor, so your buttons still work. Both apps support dark and light themes with a custom accent color. When an update is ready, you can install it from **Settings → Updates**.
