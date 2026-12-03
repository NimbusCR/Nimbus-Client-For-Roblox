using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using Nimbus.Tweaks;

namespace Nimbus.ViewModels;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>One row in the tweaks list.</summary>
public sealed class TweakViewModel : ObservableObject
{
    private readonly Tweak _tweak;
    private readonly Action _changed;
    private int _selectedIndex;

    public TweakViewModel(Tweak tweak, int selectedIndex, Action changed)
    {
        _tweak = tweak;
        _changed = changed;
        _selectedIndex = Math.Clamp(selectedIndex, 0, tweak.Options.Count - 1);
    }

    public string Id => _tweak.Id;
    public string Name => _tweak.Name;
    public string Description => _tweak.Description;
    public string? Warning => _tweak.Warning;
    public bool HasWarning => !string.IsNullOrEmpty(_tweak.Warning);
    public bool IsToggle => _tweak.Kind == TweakKind.Toggle;
    public bool IsChoice => _tweak.Kind == TweakKind.Choice;
    public IReadOnlyList<string> OptionLabels => _tweak.Options.Select(o => o.Label).ToList();

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            if (value < 0 || value >= _tweak.Options.Count || value == _selectedIndex) return;
            _selectedIndex = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsOn));
            OnPropertyChanged(nameof(IsActive));
            _changed();
        }
    }

    /// <summary>For toggles: bound to the switch.</summary>
    public bool IsOn
    {
        get => _selectedIndex == 1;
        set => SelectedIndex = value ? 1 : 0;
    }

    /// <summary>True when this tweak changes something (used to highlight the card).</summary>
    public bool IsActive => _selectedIndex != 0;

    public bool TrySelect(string label)
    {
        var index = _tweak.Options.ToList().FindIndex(o => o.Label == label);
        if (index < 0) return false;
        SelectedIndex = index;
        return true;
    }
}

public sealed class TweakCategoryViewModel
{
    public required string Name { get; init; }
    public required IReadOnlyList<TweakViewModel> Tweaks { get; init; }
}
