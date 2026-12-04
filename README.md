# Nimbus: a Roblox launcher

A Bloxstrap-style launcher for Windows. It installs the **official, unmodified** Roblox client
from Roblox's own servers, writes your FastFlags, and starts the game. It never injects into
or patches Roblox, so it stays within what Roblox allows.

## Features

- **Home**: explore Roblox's charts, search, Favorites and Recently played, plus a side panel
  with the selected game and a big PLAY button
- **Quick Play bar**: one-click launch for your favorite and recent games
- **Server picker**: lowest ping, most players, fewest players, best FPS or random, plus a
  full server browser with Join buttons
- **FPS & Tweaks**: plain-English FastFlag switches, presets, and Windows-side boosts
  (high CPU priority, force the dedicated GPU, disable fullscreen optimizations)
- **Mods**: custom cursor, shift-lock cursor and death sound (originals are restored on Reset)
- **Keystrokes overlay**: WASD / Space / LMB / RMB with CPS, click-through, movable and resizable
- **Friends**: your avatar and stats, your friends list with online / in-game status, and Join
  (uses Roblox's `roblox://experiences/start?userId=` link, so it needs only your username)
- **Ambience**: autumn rail, falling leaves, and background music: "Maple Drift", an original
  lo-fi loop made for Nimbus (Assets/maple-drift.mp3), or your own track. Fades out while you're in a game.
- **Launch flow**: installs and updates the official Roblox client, applies everything, starts the game

Games launch with `roblox://experiences/start?placeId=...&gameInstanceId=...`, so Roblox's own
player handles your login. Nimbus never sees or stores your account details.

## New in v0.5

- **System tray**: closing the window hides Nimbus by the clock. Right-click for Quick Play, music, overlay, Exit.
- **Single app**: opening Nimbus again (or clicking Play on roblox.com) reuses the running copy.
- **Fix Roblox** (Settings → Maintenance): closes Roblox, wipes the install and cache, reinstalls.
- **Multiple Roblox windows** (Settings → Gameplay): turn on with all Roblox windows closed.
- **Discord status** + **server location popup**, from Roblox's own log file (`%LOCALAPPDATA%\Roblox\logs`).
- **Play time** tab: today / this week / all time, most-played games.
- **Per-game tweaks**: in the Home side panel, pick a preset that's used automatically for that game.
- **Friend notifications**: "Alex just started playing — Join?" (needs your username in Friends).
- **Private servers**: save links on Home for one-click joining.
- **Hotkeys**: Ctrl+Shift+O overlay, Ctrl+Shift+B server browser, Ctrl+Shift+M music; Ctrl+K search.
- **Share codes**: Tweaks → Share code / Import code (`NIMBUS-...`).
- **Start with Windows** and **seasonal themes** (Auto / Autumn / Winter with snow).

### One-time setup: Discord status
1. Go to https://discord.com/developers/applications → **New Application** → name it **Nimbus**
   (Discord shows this name: "Playing Nimbus").
2. Copy the **Application ID** into Nimbus → Settings → Discord Application ID.
3. Keep the Discord desktop app running.

### One-time setup: auto-update
1. Put this project on GitHub.
2. In `Services/Updater.cs`, set `Repository = "your-name/Nimbus"`.
3. For each release: bump `<Version>` in Nimbus.csproj, publish (command below), create a GitHub
   release tagged `v0.6.0` and attach the published `Nimbus.exe`.
   Nimbus checks on startup and in Settings → Maintenance, then swaps itself and restarts.

## Build & run

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows.

```
cd Nimbus
dotnet run
```

To make a single shareable .exe:

```
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true
```

The exe ends up in `bin\Release\net8.0-windows\win-x64\publish\`.

## Mac version

`NimbusMac/` is a separate Mac app (Avalonia instead of WPF) with the same screens and features.
Differences: no FPS counter (use Roblox's own, Shift+F5), no Windows-only system tweaks or
renderer choice (Macs always use Metal), and the keystrokes overlay needs Input Monitoring
permission. Hotkeys are ⌃ Control + ⇧ Shift + O / B / M.

On a Mac with the .NET 8 SDK:

```
cd NimbusMac
bash build-mac.sh          # Apple Silicon; "bash build-mac.sh x64" for Intel, "all" for both
open dist/Nimbus.app
```

No Mac? On GitHub: Actions → "Build Nimbus for Mac" → Run workflow, then download the zips.
The app isn't notarized, so the first time: right-click Nimbus.app → Open → Open.
For auto-update, attach `Nimbus-mac-arm64.zip` and `Nimbus-mac-x64.zip` to the GitHub release.

## How it works

| Step | What happens |
|---|---|
| Click **Play** on roblox.com | Windows opens `Nimbus.exe "roblox-player:..."` (after you enable it in Settings) |
| Update check | Asks `clientsettingscdn.roblox.com` for the latest version |
| Install (if needed) | Downloads the packages from `setup.rbxcdn.com`, verifies MD5s, extracts them to `%LOCALAPPDATA%\Nimbus\Versions\` |
| Apply tweaks | Writes `ClientSettings\ClientAppSettings.json` next to `RobloxPlayerBeta.exe` |
| Launch | Starts `RobloxPlayerBeta.exe` with the join link (or `--app` from the Launch button) |

## Project layout

```
Games/RobloxApi.cs         <- public Roblox APIs: search, charts, icons, servers
Games/GameModels.cs        <- game/server models + join-mode sorting
Tweaks/TweakCatalog.cs     <- every friendly tweak + presets (edit this to add tweaks)
Tweaks/Tweak.cs            <- tweak/option model
Services/RobloxInstaller.cs
Services/GameLauncher.cs
Services/ProtocolRegistrar.cs
Services/SettingsStore.cs  <- %LOCALAPPDATA%\Nimbus\settings.json
Views/ShellWindow.xaml     <- main window (Home, Tweaks, Settings)
Views/HomeView.xaml        <- home page
Views/GameDetailsView.xaml <- server browser
Views/ModsView.xaml        <- mods page          (Services/ModManager.cs)
Views/OverlayView.xaml     <- overlay settings   (Overlay/*.cs)
Services/SystemTweaks.cs   <- CPU priority / GPU preference / fullscreen optimizations
Views/LaunchWindow.xaml    <- progress popup during launch
```

## Adding a tweak

Add one entry to `TweakCatalog.All`; the UI builds itself from the list:

```csharp
Tweak.Toggle("my_id", "Rendering", "Friendly name",
    "One-line description the user sees.",
    F(("FFlagSomethingOnTheAllowlist", "True"))),
```

Only flags on Roblox's FastFlag allowlist do anything. Roblox silently ignores every other flag.

## Notes

- If you run the normal Roblox launcher again, it may take back the `roblox-player` link.
  Turn **Use Nimbus when I click Play** off and back on in Settings to fix that.
- Logs: `%LOCALAPPDATA%\Nimbus\nimbus.log`
