using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;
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
        Swatch = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(ThemeManager.C(p.RailBg[0]), 0), new GradientStop(ThemeManager.C(p.Bg), 1) },
        };
        Accent = new SolidColorBrush(ThemeManager.C(p.Pop));
        Glow = new SolidColorBrush(ThemeManager.C(look.RailGlow));
        Ink = new SolidColorBrush(ThemeManager.C(p.Text));
    }

    public string Name { get; }
    public string Tagline { get; }
    public IBrush Swatch { get; }
    public IBrush Accent { get; }
    public IBrush Glow { get; }
    public IBrush Ink { get; }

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
        ThemeManager.Changed += () => Dispatcher.UIThread.Post(MarkSelected);
    }

    public IReadOnlyList<ThemeCard> Cards { get; }

    public void Select(string name)
    {
        _s.Theme = name;
        SettingsStore.Save(_s);
        ThemeManager.Apply(name);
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
        : "None. Pick any picture from your Mac, like your favourite character or game.";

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

    /// <summary>Copies the picture in. Throws if it can't be read, so the page can say so.</summary>
    public void ChooseBackground(string file)
    {
        _s.BackgroundImage = ThemeManager.ImportBackground(file);
        SettingsStore.Save(_s);
        Paths.Log("Background picture set");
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
