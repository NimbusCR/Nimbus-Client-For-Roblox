using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Nimbus.Overlay;
using Nimbus.Services;

namespace Nimbus.ViewModels;

// ======================= Mods =======================

public sealed class ModSlotViewModel : ObservableObject
{
    public ModSlotViewModel(ModSlot slot) => Slot = slot;

    public ModSlot Slot { get; }
    public string Name => Slot.Name;
    public string Description => Slot.Description;
    public bool IsSet => ModManager.IsSet(Slot);
    public string Status => IsSet ? "Custom" : "Default";

    /// <summary>Preview for image mods (null for sounds or when unset).</summary>
    public string? Preview => IsSet && Slot.Extension == ".png" ? ModManager.StoredPath(Slot) : null;

    /// <summary>Shown in the preview box when there's no custom image.</summary>
    public string Icon => Slot.Id switch
    {
        "cursor" => "Cursor",
        "shiftlock" => "Lock",
        "death_sound" => "Volume",
        _ => "Color",
    };

    public bool ShowIcon => Preview is null;

    public void Choose(string file)
    {
        ModManager.Set(Slot, file);
        Changed();
    }

    public void Reset()
    {
        ModManager.Clear(Slot);
        Changed();
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(IsSet));
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(Preview));
        OnPropertyChanged(nameof(ShowIcon));
    }
}

public sealed class ModsViewModel
{
    public IReadOnlyList<ModSlotViewModel> Slots { get; } =
        ModManager.Slots.Select(s => new ModSlotViewModel(s)).ToList();
}

// ======================= Overlay =======================

public sealed class OverlayViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private bool _moving;

    public OverlayViewModel(AppSettings settings) => _settings = settings;

    private OverlaySettings O => _settings.Overlay;

    private void Set<T>(Action<OverlaySettings> apply, [CallerMemberName] string? name = null)
    {
        apply(O);
        SettingsStore.Save(_settings);
        OverlayManager.Refresh();
        OnPropertyChanged(name);
    }

    public bool Enabled { get => O.Enabled; set => Set<bool>(o => o.Enabled = value); }
    public bool OnlyWithRoblox { get => O.OnlyWithRoblox; set => Set<bool>(o => o.OnlyWithRoblox = value); }
    public bool ShowMovement { get => O.ShowMovement; set => Set<bool>(o => o.ShowMovement = value); }
    public bool ShowSpace { get => O.ShowSpace; set => Set<bool>(o => o.ShowSpace = value); }
    public bool ShowMouse { get => O.ShowMouse; set => Set<bool>(o => o.ShowMouse = value); }
    public bool ShowCps { get => O.ShowCps; set => Set<bool>(o => o.ShowCps = value); }

    /// <summary>Turns on Apple's Metal Performance HUD (FPS counter) the next time Nimbus starts Roblox.</summary>
    public bool ShowFps { get => O.ShowFps; set => Set<bool>(o => o.ShowFps = value); }

    public IReadOnlyList<string> FpsStyles => GameLauncher.FpsStyles;
    public string FpsStyle { get => O.FpsStyle; set => Set<string>(o => o.FpsStyle = value); }

    public IReadOnlyList<string> FpsCorners => GameLauncher.FpsCorners;
    public string FpsCorner { get => O.FpsCorner; set => Set<string>(o => o.FpsCorner = value); }
    public double Scale { get => O.Scale; set => Set<double>(o => o.Scale = Math.Round(value, 2)); }
    public double Opacity { get => O.Opacity; set => Set<double>(o => o.Opacity = Math.Round(value, 2)); }

    public IReadOnlyList<string> Themes { get; } = new[] { "Nimbus", "Classic" };
    public string Theme { get => O.Theme; set => Set<string>(o => o.Theme = value); }

    public bool Moving
    {
        get => _moving;
        set
        {
            _moving = value;
            OverlayManager.SetMoveMode(value);
            OnPropertyChanged();
            OnPropertyChanged(nameof(MoveButtonText));
        }
    }

    public string MoveButtonText => _moving ? "Done moving" : "Move overlay";

    public void ResetPosition()
    {
        O.Left = null;
        O.Top = null;
        SettingsStore.Save(_settings);
        OverlayManager.Refresh();
    }

    // ---------- macOS permission ----------

    /// <summary>
    /// macOS hides keys pressed in other apps (like Roblox) until you allow Nimbus under
    /// System Settings → Privacy &amp; Security → Input Monitoring.
    /// </summary>
    public bool NeedsInputMonitoring => !Nimbus.Mac.MacKeys.HasInputMonitoring;

    public void RequestInputMonitoring()
    {
        Nimbus.Mac.MacKeys.RequestInputMonitoring();
        Paths.Open("x-apple.systempreferences:com.apple.preference.security?Privacy_ListenEvent");
    }

    public void RefreshPermission() => OnPropertyChanged(nameof(NeedsInputMonitoring));
}
