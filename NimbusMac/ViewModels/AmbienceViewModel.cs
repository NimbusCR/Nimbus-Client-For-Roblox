using System;
using System.IO;
using Nimbus.Services;

namespace Nimbus.ViewModels;

/// <summary>Music + falling leaves settings, and the top-bar music button.</summary>
public sealed class AmbienceViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly MusicPlayer _music;

    public AmbienceViewModel(AppSettings settings, MusicPlayer music)
    {
        _settings = settings;
        _music = music;
        ThemeManager.Changed += () =>
        {
            OnPropertyChanged(nameof(ParticleTitle));
            OnPropertyChanged(nameof(ParticleHint));
        };
        _music.StateChanged += () =>
        {
            OnPropertyChanged(nameof(MusicEnabled));
            OnPropertyChanged(nameof(MusicGlyph));
            OnPropertyChanged(nameof(MusicTooltip));
            OnPropertyChanged(nameof(MusicStatus));
            OnPropertyChanged(nameof(HasMusicError));
        };
    }

    private void Save() => SettingsStore.Save(_settings);

    // ---------- seasonal particles (leaves / snow / petals / fireflies) ----------
    public string ParticleTitle => ThemeManager.ParticleTitle;
    public string ParticleHint => ThemeManager.ParticleHint;

    public bool LeavesEnabled
    {
        get => _settings.LeavesEnabled;
        set { _settings.LeavesEnabled = value; Save(); OnPropertyChanged(); }
    }

    // ---------- music ----------
    public bool MusicEnabled
    {
        get => _settings.MusicEnabled;
        set { _settings.MusicEnabled = value; Save(); _music.Update(); OnPropertyChanged(); }
    }

    public double Volume
    {
        get => _settings.MusicVolume;
        set { _settings.MusicVolume = Math.Round(value, 2); Save(); _music.Update(); OnPropertyChanged(); }
    }

    public bool PauseWhilePlaying
    {
        get => _settings.PauseMusicWhilePlaying;
        set { _settings.PauseMusicWhilePlaying = value; Save(); _music.Update(); OnPropertyChanged(); }
    }

    public string TrackName => _music.TrackName;
    public string MusicStatus => _music.Status;
    public bool HasMusicError => _music.Status.StartsWith("Couldn't", StringComparison.Ordinal);
    public bool IsCustomTrack => _settings.MusicFile is not null;

    /// <summary>Play / pause icon for the top bar (plain symbols that every Mac font has).</summary>
    public string MusicGlyph => _settings.MusicEnabled ? "Pause" : "Play";
    public string MusicTooltip => _settings.MusicEnabled ? $"Pause music · {TrackName}" : $"Play music · {TrackName}";

    public void ToggleMusic() => _music.Toggle();

    public void UseFile(string path)
    {
        // Copy into Nimbus's folder so moving or deleting the original doesn't break it.
        var dir = Path.Combine(Paths.Root, "Music");
        Directory.CreateDirectory(dir);
        var dest = Path.Combine(dir, Path.GetFileName(path));
        if (!string.Equals(Path.GetFullPath(path), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
            File.Copy(path, dest, overwrite: true);

        _settings.MusicFile = dest;
        _settings.MusicEnabled = true;
        Save();
        _music.Update();
        RaiseTrack();
    }

    public void UseDefault()
    {
        _settings.MusicFile = null;
        Save();
        _music.Update();
        RaiseTrack();
    }

    private void RaiseTrack()
    {
        OnPropertyChanged(nameof(TrackName));
        OnPropertyChanged(nameof(IsCustomTrack));
        OnPropertyChanged(nameof(MusicEnabled));
        OnPropertyChanged(nameof(MusicGlyph));
        OnPropertyChanged(nameof(MusicTooltip));
    }
}
