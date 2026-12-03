using System;
using System.IO;
using System.Windows.Threading;
using NAudio.Wave;

namespace Nimbus.Services;

/// <summary>
/// Background music while the Nimbus window is open. Loops one track (the built-in
/// "Maple Drift" or the user's own file) and fades out while a Roblox game is running.
/// Uses NAudio (plain Windows audio output) instead of WPF's MediaPlayer, which silently
/// fails on PCs without the Windows Media Player components.
/// </summary>
public sealed class MusicPlayer
{
    public static readonly string DefaultTrack = Path.Combine(AppContext.BaseDirectory, "Assets", "maple-drift.mp3");
    public const string DefaultTrackName = "Maple Drift (Nimbus original)";

    private readonly DispatcherTimer _fade = new() { Interval = TimeSpan.FromMilliseconds(40) };
    private readonly AppSettings _settings;
    private WaveOutEvent? _output;
    private AudioFileReader? _reader;
    private string? _loadedFile;
    private float _fadeTarget;
    private bool _robloxRunning;
    private bool _windowOpen;
    private string _status = "Off";

    public event Action? StateChanged;

    public MusicPlayer(AppSettings settings)
    {
        _settings = settings;
        _fade.Tick += (_, _) => FadeStep();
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
                if (_loadedFile != CurrentFile) Load(CurrentFile);
                if (_output!.PlaybackState != PlaybackState.Playing) _output.Play();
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

        _reader = new AudioFileReader(file) { Volume = 0f };
        _output = new WaveOutEvent { DesiredLatency = 200 };
        _output.Init(new LoopStream(_reader));
        _loadedFile = file;
        Paths.Log($"Music loaded: {file}");
    }

    private void Unload()
    {
        _fade.Stop();
        try
        {
            _output?.Stop();
            _output?.Dispose();
            _reader?.Dispose();
        }
        catch (Exception ex)
        {
            Paths.Log($"Music cleanup: {ex.Message}");
        }
        _output = null;
        _reader = null;
        _loadedFile = null;
        IsPlaying = false;
    }

    private void FadeTo(float target)
    {
        _fadeTarget = target;
        _fade.Start();
    }

    private void FadeStep()
    {
        if (_reader is null || _output is null) { _fade.Stop(); return; }

        const float step = 0.02f;
        var v = _reader.Volume;
        if (Math.Abs(v - _fadeTarget) <= step)
        {
            _reader.Volume = _fadeTarget;
            _fade.Stop();
            if (_fadeTarget == 0 && !IsPlaying) _output.Pause();
            return;
        }
        _reader.Volume = v + (v < _fadeTarget ? step : -step);
    }

    /// <summary>Plays a stream forever by jumping back to the start when it ends.</summary>
    private sealed class LoopStream : WaveStream
    {
        private readonly WaveStream _source;

        public LoopStream(WaveStream source) => _source = source;

        public override WaveFormat WaveFormat => _source.WaveFormat;
        public override long Length => _source.Length;

        public override long Position
        {
            get => _source.Position;
            set => _source.Position = value;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = _source.Read(buffer, offset + total, count - total);
                if (read == 0)
                {
                    if (_source.Position == 0) break; // empty file: avoid spinning
                    _source.Position = 0;
                    continue;
                }
                total += read;
            }
            return total;
        }
    }
}
