using System;
using System.IO;
using Avalonia.Threading;
using Nimbus.Mac;

namespace Nimbus.Services;

/// <summary>
/// Background music while the Nimbus window is open. Loops one track (the built-in
/// "Maple Drift" or the user's own file) and fades out while you're in a Roblox game.
/// Uses macOS's own audio player (AVAudioPlayer), so mp3, m4a, aac and wav all work.
/// </summary>
public sealed class MusicPlayer
{
    public static readonly string DefaultTrack = Path.Combine(AppContext.BaseDirectory, "Assets", "maple-drift.mp3");
    public const string DefaultTrackName = "Maple Drift (Nimbus original)";

    private readonly DispatcherTimer _fade = new() { Interval = TimeSpan.FromMilliseconds(40) };
    private readonly AppSettings _settings;
    private IntPtr _player; // AVAudioPlayer*
    private string? _loadedFile;
    private float _volume;
    private float _fadeTarget;
    private bool _robloxRunning;
    private bool _windowOpen;
    private bool _playing;
    private string _status = "Off";

    public event Action? StateChanged;

    public MusicPlayer(AppSettings settings)
    {
        _settings = settings;
        _fade.Tick += (_, _) => FadeStep();
        if (OperatingSystem.IsMacOS()) ObjC.LoadFramework("AVFoundation");
    }

    public bool IsPlaying { get; private set; }

    /// <summary>Shown in Settings so problems are visible instead of silent.</summary>
    public string Status
    {
        get => _status;
        private set { _status = value; StateChanged?.Invoke(); }
    }

    public string TrackName => _settings.MusicFile is { } f ? Path.GetFileNameWithoutExtension(f) : DefaultTrackName;

    private string CurrentFile => _settings.MusicFile is { } f && File.Exists(f) ? f : DefaultTrack;

    public void WindowOpened() { _windowOpen = true; Update(); }

    public void WindowClosed()
    {
        _windowOpen = false;
        Unload();
    }

    /// <summary>Called when you enter / leave an actual game (not just the Roblox app's home screen).</summary>
    public void SetInGame(bool inGame)
    {
        if (_robloxRunning == inGame) return;
        _robloxRunning = inGame;
        Update();
    }

    /// <summary>The play/pause button in the top bar.</summary>
    public void Toggle()
    {
        _settings.MusicEnabled = !_settings.MusicEnabled;
        SettingsStore.Save(_settings);
        Update();
    }

    /// <summary>Call after any music setting changes.</summary>
    public void Update()
    {
        bool pausedForGame = _settings.PauseMusicWhilePlaying && _robloxRunning;
        bool shouldPlay = _windowOpen && _settings.MusicEnabled && !pausedForGame;

        if (shouldPlay)
        {
            try
            {
                if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException("Music plays on macOS only.");
                if (_loadedFile != CurrentFile) Load(CurrentFile);
                if (!_playing) { ObjC.Send(_player, ObjC.Sel("play")); _playing = true; }
                IsPlaying = true;
                FadeTo((float)Math.Clamp(_settings.MusicVolume, 0, 1));
                Status = $"Playing · {TrackName}";
            }
            catch (Exception ex)
            {
                Paths.Log($"Music failed: {ex}");
                Unload();
                Status = $"Couldn't play music: {ex.Message}";
            }
        }
        else
        {
            if (IsPlaying)
            {
                IsPlaying = false;
                FadeTo(0); // pauses when the fade finishes
            }
            Status = !_settings.MusicEnabled ? "Off"
                   : pausedForGame ? "Paused while you're in a game (comes back when you leave)"
                   : "Off";
        }

        StateChanged?.Invoke();
    }

    private void Load(string file)
    {
        Unload();
        if (!File.Exists(file))
            throw new FileNotFoundException($"Music file not found: {file}");

        var url = ObjC.Send(ObjC.Class("NSURL"), ObjC.Sel("fileURLWithPath:"), ObjC.NSString(file));
        var alloc = ObjC.Send(ObjC.Class("AVAudioPlayer"), ObjC.Sel("alloc"));
        if (alloc == IntPtr.Zero) throw new InvalidOperationException("macOS audio isn't available.");

        _player = ObjC.Send(alloc, ObjC.Sel("initWithContentsOfURL:error:"), url, out _);
        if (_player == IntPtr.Zero) throw new InvalidDataException("macOS couldn't open that audio file.");

        ObjC.SendLong(_player, ObjC.Sel("setNumberOfLoops:"), -1); // loop forever
        SetVolume(0f);
        ObjC.Send(_player, ObjC.Sel("prepareToPlay"));
        _loadedFile = file;
        Paths.Log($"Music loaded: {file}");
    }

    private void Unload()
    {
        _fade.Stop();
        try
        {
            if (_player != IntPtr.Zero)
            {
                ObjC.Send(_player, ObjC.Sel("stop"));
                ObjC.Send(_player, ObjC.Sel("release"));
            }
        }
        catch (Exception ex)
        {
            Paths.Log($"Music cleanup: {ex.Message}");
        }
        _player = IntPtr.Zero;
        _loadedFile = null;
        _playing = false;
        IsPlaying = false;
    }

    private void SetVolume(float v)
    {
        _volume = v;
        if (_player != IntPtr.Zero) ObjC.SendFloat(_player, ObjC.Sel("setVolume:"), v);
    }

    private void FadeTo(float target)
    {
        _fadeTarget = target;
        _fade.Start();
    }

    private void FadeStep()
    {
        if (_player == IntPtr.Zero) { _fade.Stop(); return; }

        const float step = 0.02f;
        if (Math.Abs(_volume - _fadeTarget) <= step)
        {
            SetVolume(_fadeTarget);
            _fade.Stop();
            if (_fadeTarget == 0 && !IsPlaying && _playing)
            {
                ObjC.Send(_player, ObjC.Sel("pause"));
                _playing = false;
            }
            return;
        }
        SetVolume(_volume + (_volume < _fadeTarget ? step : -step));
    }
}
