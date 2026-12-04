# Nimbus: A Roblox Launcher

Nimbus is a Windows launcher for Roblox, similar to Bloxstrap. It makes it easier to browse games, manage settings, customize your experience, and launch Roblox from one place.

Nimbus downloads and installs the official Roblox client directly from Roblox's servers. It does not modify or patch the game, and it does not inject anything into the Roblox process. All tweaks are handled through FastFlags or Windows settings.

## Features

- **Home:** Browse Roblox charts, search for games, view your favorites and recently played games, and launch games directly from the home page.
- **Quick Play:** A shortcut bar that lets you launch your favorite and recently played games with one click.
- **Server Picker:** Find servers based on ping, player count, FPS, or random selection. You can also browse available servers and join them directly.
- **FPS & Tweaks:** Customize Roblox using easy-to-understand FastFlag options, presets, and Windows performance settings such as CPU priority, dedicated GPU preference, and fullscreen optimizations.
- **Mods:** Change your cursor, shift-lock cursor, and death sound. You can restore the original files at any time using Reset.
- **Keystrokes Overlay:** Displays WASD, Space, left and right mouse clicks, and clicks per second. The overlay can be moved, resized, and set to click-through mode.
- **Friends:** View your avatar, stats, and friends list, including who's online or currently playing. You can join friends using their Roblox username without needing their user ID.
- **Ambience:** Includes an autumn-themed railway scene, falling leaves, and background music. Nimbus comes with an original lo-fi track called "Maple Drift" (`Assets/maple-drift.mp3`), but you can also use your own music. The music automatically fades out when you join a game.
- **Launch System:** Handles Roblox installation and updates, applies your settings, and launches the game.

When joining a game, Nimbus uses Roblox's own launch protocol:

`roblox://experiences/start?placeId=...&gameInstanceId=...`

Roblox handles your login, so Nimbus never needs access to your password or account credentials.

## What's New in v0.5

Version 0.5 adds several new features and improvements:

- **System Tray:** Closing the window now minimizes Nimbus to the system tray. Right-click the tray icon to access Quick Play, music controls, the overlay, or Exit.
- **Single Instance:** Opening Nimbus again, or clicking Play on the Roblox website, brings up the existing Nimbus window instead of starting another copy.
- **Fix Roblox:** A new option under Settings → Maintenance that completely reinstalls Roblox by clearing its installation and cache.
- **Multiple Roblox Windows:** Allows multiple Roblox game windows to run at the same time. Enable this under Settings → Gameplay while all Roblox windows are closed.
- **Discord Status:** Shows your current Roblox game on Discord.
- **Server Location:** Displays server location information using data from Roblox's local log files (`%LOCALAPPDATA%\Roblox\logs`).
- **Play Time:** A new tab that tracks your playtime today, this week, and overall, along with your most-played games.
- **Per-Game Tweaks:** Choose a different settings preset for individual games. Nimbus automatically applies the selected preset when you launch that game.
- **Friend Notifications:** Get notified when a friend starts playing, with an option to join them.
- **Private Servers:** Save private server links on the Home page for quick access later.
- **Keyboard Shortcuts:** Use Ctrl+Shift+O for the overlay, Ctrl+Shift+B for the server browser, Ctrl+Shift+M for music, and Ctrl+K to search.
- **Share Codes:** Export and import tweak configurations using codes that start with `NIMBUS-`.
- **Start with Windows:** Optionally launch Nimbus when Windows starts.
- **Seasonal Themes:** Choose between Auto, Autumn, and Winter themes. Winter also includes falling snow.

### Setting Up Discord Status

Discord status requires a one-time setup:

1. Visit https://discord.com/developers/applications.
2. Create a new application and name it **Nimbus**.
3. Copy the Application ID.
4. Open Nimbus → Settings and paste it into the Discord Application ID field.
5. Make sure the Discord desktop application is running.

Discord will display your activity as "Playing Nimbus".

### Setting Up Automatic Updates

Nimbus can check for new versions and install updates automatically.

To set this up:

1. Upload the project to GitHub.
2. Open `Services/Updater.cs` and change the repository setting to your GitHub username and repository name: `your-name/Nimbus`.
3. Whenever you release a new version, update the version number in `Nimbus.csproj`.
4. Build the release using the publishing command below.
5. Create a GitHub release with a version tag, such as `v0.6.0`, and attach the published `Nimbus.exe`.

Nimbus checks for updates when it starts and through Settings → Maintenance. When an update is available, it replaces the old version and restarts.

## Building and Running

Nimbus requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) and Windows.

To run the project locally:

```bash
cd Nimbus
dotnet run
```

To publish a standalone executable:

```bash
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true
```

The published executable will be located in:

`bin\Release\net8.0-windows\win-x64\publish\`

## Mac Version

Nimbus also has a separate Mac version located in `NimbusMac/`. It uses Avalonia instead of WPF but includes the same main screens and most of the same features.

There are a few differences:

- No built-in FPS counter. Use Roblox's own counter with Shift+F5.
- Windows-specific performance settings and renderer selection are not available.
- Macs use Metal automatically.
- The keystrokes overlay requires Input Monitoring permission.
- Keyboard shortcuts use Control + Shift + O, B, or M.

To build Nimbus on a Mac with the .NET 8 SDK:

```bash
cd NimbusMac
bash build-mac.sh
```

The build script targets Apple Silicon by default. You can also use:

```bash
bash build-mac.sh x64
```

for Intel Macs, or:

```bash
bash build-mac.sh all
```

to build both versions.

Once the build finishes, open `dist/Nimbus.app`.

**Don't have a Mac?**

You can build it through GitHub Actions instead:

1. Open the repository on GitHub.
2. Go to Actions.
3. Select "Build Nimbus for Mac".
4. Click Run workflow.
5. Download the generated ZIP files.

The Mac application is not notarized. The first time you open it, right-click `Nimbus.app`, select Open, and confirm.

For Mac automatic updates, attach `Nimbus-mac-arm64.zip` and `Nimbus-mac-x64.zip` to your GitHub release.

## How Nimbus Works

Nimbus handles the installation and launch process without modifying the official Roblox client.

| Step | What happens |
|---|---|
| Launch from Roblox website | If enabled in Settings, Windows opens Nimbus through the registered `roblox-player:` protocol. |
| Check for updates | Nimbus contacts `clientsettingscdn.roblox.com` to check the latest Roblox client version. |
| Install Roblox | If an update is needed, Nimbus downloads the required packages from `setup.rbxcdn.com`, verifies their MD5 hashes, and extracts them into `%LOCALAPPDATA%\Nimbus\Versions\`. |
| Apply settings | Nimbus writes the selected FastFlags to `ClientSettings\ClientAppSettings.json` beside `RobloxPlayerBeta.exe`. |
| Start the game | Nimbus launches `RobloxPlayerBeta.exe` with the appropriate game join link or through the application launch option. |

## Project Structure

Here's a quick overview of where the main parts of the project are located:

```text
Games/RobloxApi.cs          - Roblox APIs for search, charts, icons, and servers
Games/GameModels.cs         - Game and server models, including sorting options

Tweaks/TweakCatalog.cs      - Available tweaks and presets
Tweaks/Tweak.cs             - Tweak and option definitions

Services/RobloxInstaller.cs - Roblox installation and updates
Services/GameLauncher.cs    - Game launching
Services/ProtocolRegistrar.cs - Protocol registration
Services/SettingsStore.cs   - Saves settings to LocalAppData

Views/ShellWindow.xaml      - Main window and navigation
Views/HomeView.xaml         - Home page
Views/GameDetailsView.xaml  - Game details and server browser
Views/ModsView.xaml         - Mods page
Views/OverlayView.xaml      - Overlay settings
Views/LaunchWindow.xaml     - Launch progress window

Services/ModManager.cs      - Handles custom mods
Services/SystemTweaks.cs    - Windows performance settings
Overlay/                    - Keystrokes overlay implementation
```

## Adding a New Tweak

Adding a tweak is straightforward. You only need to add an entry to `TweakCatalog.All`. The interface automatically builds the appropriate setting from the list.

For example:

```csharp
Tweak.Toggle("my_id", "Rendering", "Friendly name",
    "A short description explaining what this setting does.",
    F(("FFlagSomethingOnTheAllowlist", "True")),
),
```

This makes it easy to add new settings without having to manually create another interface element for each one.

Only flags on Roblox's FastFlag allowlist do anything. Roblox silently ignores every other flag.

## Notes

- If you run the normal Roblox launcher again, it may take back the `roblox-player` link.
  Turn **Use Nimbus when I click Play** off and back on in Settings to fix that.
- Logs: `%LOCALAPPDATA%\Nimbus\nimbus.log`
