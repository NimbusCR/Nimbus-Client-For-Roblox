using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Nimbus.Services;

namespace Nimbus.ViewModels;

/// <summary>One card in the theme gallery.</summary>
public sealed class ThemeCard : ObservableObject
{
    private bool _isSelected;

    public ThemeCard(string name, string tagline, ThemeInfo look)
    {
        Name = name;
        Tagline = tagline;
        var p = look.Palette;
        Swatch = new LinearGradientBrush(ThemeManager.C(p.RailBg[0]), ThemeManager.C(p.Bg), new Point(0, 0), new Point(1, 1));
        Swatch.Freeze();
        Accent = new SolidColorBrush(ThemeManager.C(p.Pop));
        Accent.Freeze();
        Glow = new SolidColorBrush(ThemeManager.C(look.RailGlow));
        Glow.Freeze();
        Ink = new SolidColorBrush(ThemeManager.C(p.Text));
        Ink.Freeze();
    }

    public string Name { get; }
    public string Tagline { get; }
    public Brush Swatch { get; }
    public Brush Accent { get; }
    public Brush Glow { get; }
    public Brush Ink { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set { if (_isSelected != value) { _isSelected = value; OnPropertyChanged(); } }
    }
}

/// <summary>Customizations → Themes: the theme gallery and the background picture.</summary>
public sealed class ThemesViewModel : ObservableObject
{
    private readonly AppSettings _s;

    public ThemesViewModel(AppSettings settings)
    {
        _s = settings;
        Cards = new[] { new ThemeCard("Auto", "Changes with the seasons", ThemeCatalog.Resolve("Auto")) }
            .Concat(ThemeCatalog.All.Select(t => new ThemeCard(t.Name, t.Tagline, t)))
            .ToList();
        MarkSelected();
        // The Settings page has a theme picker too; keep the gallery in step with it.
        ThemeManager.Changed += () => Application.Current.Dispatcher.InvokeAsync(MarkSelected);
    }

    public IReadOnlyList<ThemeCard> Cards { get; }

    public bool NeedsRestart { get; private set; }

    public void Select(string name)
    {
        _s.Theme = name;
        SettingsStore.Save(_s);
        NeedsRestart = !ThemeManager.Apply(name) || NeedsRestart;
        OnPropertyChanged(nameof(NeedsRestart));
    }

    private void MarkSelected()
    {
        foreach (var c in Cards) c.IsSelected = c.Name == _s.Theme;
        if (!Cards.Any(c => c.IsSelected)) Cards[0].IsSelected = true;
    }

    // ---------------- Background picture ----------------

    public bool HasBackground => _s.BackgroundImage is { } p && File.Exists(p);

    public string BackgroundStatus => HasBackground
        ? "Your picture is showing behind the app."
        : "None. Pick any picture from your computer, like your favourite character or game.";

    /// <summary>The slider shows brightness as 10-100.</summary>
    public double Brightness
    {
        get => Math.Round(_s.BackgroundBrightness * 100);
        set
        {
            _s.BackgroundBrightness = Math.Clamp(value / 100.0, 0.1, 1.0);
            SettingsStore.Save(_s);
            ThemeManager.RaiseBackgroundChanged();
            OnPropertyChanged();
        }
    }

    public void ChooseBackground(string file)
    {
        try
        {
            _s.BackgroundImage = ThemeManager.ImportBackground(file);
            SettingsStore.Save(_s);
            Paths.Log("Background picture set");
        }
        catch (Exception ex)
        {
            Paths.Log($"Couldn't set background picture: {ex.Message}");
            MessageBox.Show($"Nimbus couldn't use that picture.\n\n{ex.Message}", "Nimbus");
        }
        BackgroundUpdated();
    }

    public void RemoveBackground()
    {
        _s.BackgroundImage = null;
        SettingsStore.Save(_s);
        BackgroundUpdated();
    }

    private void BackgroundUpdated()
    {
        ThemeManager.RaiseBackgroundChanged();
        OnPropertyChanged(nameof(HasBackground));
        OnPropertyChanged(nameof(BackgroundStatus));
    }
}
