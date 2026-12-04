using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Nimbus.Services;
using Nimbus.Tweaks;

namespace Nimbus.ViewModels;

public sealed class ShellViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly List<TweakViewModel> _allTweaks = new();
    private bool _suspendSave;

    public ShellViewModel(AppSettings settings)
    {
        _settings = settings;

        Categories = TweakCatalog.All
            .GroupBy(t => t.Category)
            .Select(g => new TweakCategoryViewModel
            {
                Name = g.Key,
                Tweaks = g.Select(t =>
                {
                    var vm = new TweakViewModel(t, settings.Selections.GetValueOrDefault(t.Id), OnTweakChanged);
                    _allTweaks.Add(vm);
                    return vm;
                }).ToList()
            })
            .ToList();
    }

    public IReadOnlyList<TweakCategoryViewModel> Categories { get; }

    public IReadOnlyList<string> PresetNames => TweakCatalog.Presets.Keys.ToList();

    public int ActiveCount => _allTweaks.Count(t => t.IsActive);

    public string ActiveSummary => ActiveCount switch
    {
        0 => "No tweaks active - Roblox will run with its defaults.",
        1 => "1 tweak active",
        var n => $"{n} tweaks active"
    };

    public string FlagsPreview => JsonSerializer.Serialize(
        TweakCatalog.BuildFlags(_settings.Selections),
        new JsonSerializerOptions { WriteIndented = true });

    public string InstalledVersion => _settings.InstalledVersion ?? "Not installed yet (installs on first launch)";

    public bool IsDefaultLauncher
    {
        get
        {
            try { return ProtocolRegistrar.IsRegistered(); }
            catch { return false; }
        }
        set
        {
            if (value) ProtocolRegistrar.Register(_settings);
            else ProtocolRegistrar.Unregister(_settings);
            OnPropertyChanged();
        }
    }

    public AppSettings Settings => _settings;

    public void ApplyPreset(string name)
    {
        if (!TweakCatalog.Presets.TryGetValue(name, out var preset)) return;

        _suspendSave = true;
        foreach (var tweak in _allTweaks)
        {
            // Tweaks the preset doesn't mention go back to default so presets are predictable.
            if (preset.TryGetValue(tweak.Id, out var label)) tweak.TrySelect(label);
            else tweak.SelectedIndex = 0;
        }
        _suspendSave = false;
        OnTweakChanged();
    }

    /// <summary>Replaces all tweaks with the given selections (used by Import code).</summary>
    public void ApplySelections(IReadOnlyDictionary<string, int> selections)
    {
        _suspendSave = true;
        foreach (var tweak in _allTweaks)
            tweak.SelectedIndex = selections.TryGetValue(tweak.Id, out var i) ? i : 0;
        _suspendSave = false;
        OnTweakChanged();
    }

    public void ResetAll()
    {
        _suspendSave = true;
        foreach (var tweak in _allTweaks) tweak.SelectedIndex = 0;
        _suspendSave = false;
        OnTweakChanged();
    }

    public void RefreshInstallInfo() => OnPropertyChanged(nameof(InstalledVersion));

    private void OnTweakChanged()
    {
        if (_suspendSave) return;

        _settings.Selections = _allTweaks
            .Where(t => t.SelectedIndex != 0)
            .ToDictionary(t => t.Id, t => t.SelectedIndex);
        SettingsStore.Save(_settings);

        OnPropertyChanged(nameof(ActiveCount));
        OnPropertyChanged(nameof(ActiveSummary));
        OnPropertyChanged(nameof(FlagsPreview));
    }
}
