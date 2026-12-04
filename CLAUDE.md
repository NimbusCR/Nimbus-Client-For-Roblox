# Nimbus: project notes for Claude Code

Nimbus is a Roblox launcher for Windows (C# / WPF, .NET 8), in the spirit of Lunar Client / Feather
for Minecraft and Bloxstrap for Roblox. It was built in a claude.ai chat without a compiler, so
**the first job in any session is `dotnet build` and fixing whatever it reports.**

## Build / run
- `dotnet build` / `dotnet run` from this folder (Nimbus.csproj). NuGet: NAudio 2.2.1.
- Nimbus lives in the system tray, and closing the window only hides it. **Before rebuilding, kill it:**
  `taskkill /IM Nimbus.exe /F` (otherwise the build fails with "file is locked by Nimbus").
- Single-instance (named mutex + pipe): a second launch hands its args to the running one.
- Data: `%LOCALAPPDATA%\Nimbus\` (settings.json, stats.json, nimbus.log, Versions\, Mods\, Music\).
  **Read nimbus.log first when debugging.**

## Hard rules (decided with the user, keep them)
- Never inject into, patch, or modify the Roblox client. Only: install the official client from
  Roblox's CDN, write `ClientSettings\ClientAppSettings.json`, swap content files (mods), launch it.
- FastFlags: only flags on Roblox's allowlist (Sept 2025) do anything. Allowed set we use:
  FFlagDebugGraphicsPreferD3D11/Vulkan/OpenGL, FFlagDebugSkyGray, DFFlagDebugPauseVoxelizer,
  DFFlagTextureQualityOverrideEnabled, DFIntTextureQualityOverride, FIntDebugForceMSAASamples,
  DFFlagDisableDPIScale, FFlagHandleAltEnterFullscreenManually, DFIntDebugFRMQualityLevelOverride,
  FIntFRMMaxGrassDistance, FIntFRMMinGrassDistance, DFIntCSGLevelOfDetailSwitchingDistance(+L12/L23/L34).
  The UI shows friendly names only ("Gray sky"), never raw flag names. See Tweaks/TweakCatalog.cs.
- **No Roblox login / no .ROBLOSECURITY cookie, ever** (account-theft risk). Only public APIs.
  Joining uses deep links: `roblox://experiences/start?placeId=..[&gameInstanceId=..|&userId=..|&linkCode=..]`;
  the Roblox player handles sign-in.
- Don't ship copyrighted music/assets. The default track Assets/maple-drift.mp3 is an original
  procedurally generated lo-fi loop.

## Architecture
- App.xaml.cs: startup, single instance, theme, arg routing (roblox-player:/roblox: links â†’ LaunchWindow).
- Views/ShellWindow: main window + hub for tray (Services/TrayIcon, Win32), hotkeys (Services/Hotkeys,
  Ctrl+Shift+O/B/M), ActivityHub, friends background polling, music.
- Rail tabs: Home (HomeView + right side panel w/ big amber PLAY), Friends, Play time (Stats), FPS & Tweaks,
  Mods, Keystrokes overlay, Settings.
- Services/RobloxInstaller: downloads packages from setup.rbxcdn.com (rbxPkgManifest), manual zip
  extraction (Roblox zips use backslash/rooted paths; ZipFile.ExtractToDirectory fails on them).
- Services/GameLauncher: install/update â†’ flags (+ per-game preset via settings.GameProfiles) â†’ mods â†’
  SystemTweaks (CPU priority, GPU preference, FSO via HKCU) â†’ start RobloxPlayerBeta.exe. Also RepairAsync ("Fix Roblox").
- Services/ActivityWatcher: tails `%LOCALAPPDATA%\Roblox\logs\*Player*.log` for joins/leaves;
  ActivityHub drives Discord RPC (Services/DiscordRpc, raw IPC; needs user's Discord Application ID),
  server-region toast (ipinfo.io), play time (Services/PlaytimeStore), and music fade.
- Games/RobloxApi (search, explore sorts, icons, servers), Games/RobloxUsers (profile, friends, presence).
- Services/ThemeCatalog (same file in both apps): 4 seasons + 12 original special themes (Galaxy,
  Neon City, Cursed Flame, Kawaii Pink, ...). No real characters/brands (copyright); users can set
  their own background picture instead (Customizations, copied to Backgrounds\). ThemeManager swaps
  App.xaml brushes live; Windows XAML uses {DynamicResource} for palette brushes so this works.
  Views/LeavesBackground draws the theme's particles (leaves, petals, snow, glows, embers, hearts, rain, stars).
- Overlay/: click-through keystroke + CPS overlay (GetAsyncKeyState polling).

## Known open issues / next steps
1. **Not yet compiled since v0.5.x changes.** Build and fix errors.
2. **In-game detection from logs is unverified.** Games launched *through Nimbus* are detected
   (ActivityWatcher.NotifyLaunched). Games joined from inside the Roblox app rely on log patterns in
   ActivityWatcher (`! Joining game '<job>' place <id> at <ip>`, `game_join_loadtime ... placeid:`,
   `UDMUX Address = `, leave markers). Open a recent log in `%LOCALAPPDATA%\Roblox\logs`, check the
   real line formats, and fix the regexes. Music fade, Discord status and play time depend on this.
3. The user's Roblox friends list is private to signed-out viewers (friends/find returns 403), so the
   Friends tab uses friends added by username (settings.TrackedFriends). Presence without auth may hide
   the game a friend is in.
4. Auto-update (Services/Updater.cs) needs `Repository = "owner/repo"` and GitHub releases with Nimbus.exe.
5. Multi-instance (Services/MultiInstance.cs) holds ROBLOX_singletonMutex/Event; unverified on current Roblox.
6. (Fixed) Theme colours now switch live on Windows; new XAML must use {DynamicResource} for palette brushes.

## Mac version (NimbusMac/)
- Separate Avalonia 11 project (net8.0, AssemblyName Nimbus). Code was copied from the WPF app and
  adapted; **a fix in one app usually needs the same fix in the other.** Nimbus.csproj excludes NimbusMac\**.
- `dotnet build` in NimbusMac/ works on Windows too, and it even runs there for UI testing:
  every Mac-native call is behind `OperatingSystem.IsMacOS()`, and data goes to `%LOCALAPPDATA%\NimbusMac-dev`.
  On a Mac, data lives in `~/Library/Application Support/Nimbus`.
- Native bits: Mac/ObjC.cs (objc_msgSend, overlay window click-through, CGEventSource key state),
  Services/Hotkeys (Carbon RegisterEventHotKey), MusicPlayer (AVAudioPlayer), MacIntegration
  (LSSetDefaultHandlerForURLScheme, LaunchAgent for open-at-login), DiscordRpc (Unix socket).
- Roblox on Mac: version from clientsettingscdn `.../client-version/MacPlayer`, zip from
  `setup.rbxcdn.com/mac/[arm64/]{ver}-RobloxPlayer.zip`, flags in
  `RobloxPlayer.app/Contents/MacOS/ClientSettings/ClientAppSettings.json`, mods under
  `Contents/Resources/content/`, logs in `~/Library/Logs/Roblox`, process `RobloxPlayer`.
- FPS counter on Mac = Apple's Metal Performance HUD: GameLauncher passes `open --env MTL_HUD_ENABLED=1`
  when Overlay.ShowFps is on (macOS 13+), plus MTL_HUD_ELEMENTS/SCALE/OPACITY/ALIGNMENT from Overlay.FpsStyle/FpsCorner (it can't be dragged; 9 preset positions). Only applies when Nimbus starts the Roblox process. Unverified on a real Mac.
- Dropped on Mac: system tweaks (CPU/GPU/FSO), renderer choice, exclusive fullscreen.
- A fresh Mac install starts with the "Max FPS" preset on (user's choice: gray sky, lowest textures,
  MSAA off, quality level 1, no grass, low-detail CSG). See SettingsStore.FirstRunSettings.
- Icons: same Fluent icons as Windows, as vector shapes in Assets/Icons.axaml (Microsoft's MIT
  Fluent UI System Icons; Segoe Fluent Icons isn't on Macs and can't be shipped). Use
  `<PathIcon Data="{StaticResource Icon.Home}"/>`, or IconConverter for a bound name.
- Packaging: `bash build-mac.sh [arm64|x64|all]` on a Mac, or the manual GitHub workflow
  .github/workflows/build-mac.yml. Ad-hoc signed, not notarized.
- **Never run on a real Mac yet.** Unverified: hotkeys, overlay click-through over full-screen
  Roblox, AVAudioPlayer music, link handler registration, ClientSettings location, log line formats.

## Style
- Friendly, plain-English UI text; Lunar-inspired layout; amber "Pop" accent for primary actions.
- The user isn't an experienced developer: explain changes simply, and give exact commands to run.
