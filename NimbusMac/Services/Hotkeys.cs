using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Nimbus.Mac;

namespace Nimbus.Services;

/// <summary>
/// System-wide keyboard shortcuts that work even while Roblox is in front. Uses macOS's
/// RegisterEventHotKey, the standard way Mac apps do this; it needs no special permission.
/// </summary>
public sealed class Hotkeys : IDisposable
{
    private const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";

    private const uint ShiftKey = 0x0200, ControlKey = 0x1000;
    private const uint KeyboardClass = 0x6B657962;   // 'keyb'
    private const uint HotKeyPressedKind = 5;
    private const uint DirectObjectParam = 0x2D2D2D2D; // '----'
    private const uint HotKeyIdType = 0x686B6964;    // 'hkid'
    private const uint Signature = 0x4E494D42;       // 'NIMB'

    [StructLayout(LayoutKind.Sequential)] private struct EventTypeSpec { public uint EventClass; public uint EventKind; }
    [StructLayout(LayoutKind.Sequential)] private struct HotKeyId { public uint Signature; public uint Id; }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int EventHandler(IntPtr nextHandler, IntPtr evt, IntPtr userData);

    [DllImport(Carbon)] private static extern IntPtr GetApplicationEventTarget();
    [DllImport(Carbon)] private static extern int InstallEventHandler(IntPtr target, EventHandler handler, uint count,
        EventTypeSpec[] types, IntPtr userData, out IntPtr handlerRef);
    [DllImport(Carbon)] private static extern int RemoveEventHandler(IntPtr handlerRef);
    [DllImport(Carbon)] private static extern int RegisterEventHotKey(uint keyCode, uint modifiers, HotKeyId id,
        IntPtr target, uint options, out IntPtr hotKeyRef);
    [DllImport(Carbon)] private static extern int UnregisterEventHotKey(IntPtr hotKeyRef);
    [DllImport(Carbon)] private static extern int GetEventParameter(IntPtr evt, uint name, uint type, IntPtr actualType,
        uint size, IntPtr actualSize, out HotKeyId data);

    public sealed record Binding(string Keys, string Description, bool Registered);

    private readonly Dictionary<uint, Action> _actions = new();
    private readonly List<Binding> _bindings = new();
    private readonly List<IntPtr> _refs = new();
    private readonly EventHandler? _handler; // kept alive so macOS can keep calling it
    private IntPtr _handlerRef;
    private uint _nextId = 1;

    public IReadOnlyList<Binding> Bindings => _bindings;

    public Hotkeys()
    {
        if (!OperatingSystem.IsMacOS()) return;
        try
        {
            _handler = OnHotKey;
            var types = new[] { new EventTypeSpec { EventClass = KeyboardClass, EventKind = HotKeyPressedKind } };
            InstallEventHandler(GetApplicationEventTarget(), _handler, 1, types, IntPtr.Zero, out _handlerRef);
        }
        catch (Exception ex)
        {
            Paths.Log($"Hotkeys unavailable: {ex.Message}");
        }
    }

    /// <summary>Control+Shift+&lt;key&gt; (macOS key code). Returns false if it couldn't be set up.</summary>
    public bool AddCtrlShift(ushort keyCode, char label, string description, Action action)
    {
        bool ok = false;
        if (OperatingSystem.IsMacOS() && _handlerRef != IntPtr.Zero)
        {
            uint id = _nextId++;
            try
            {
                ok = RegisterEventHotKey(keyCode, ControlKey | ShiftKey, new HotKeyId { Signature = Signature, Id = id },
                                         GetApplicationEventTarget(), 0, out var hotKeyRef) == 0;
                if (ok) { _actions[id] = action; _refs.Add(hotKeyRef); }
            }
            catch (Exception ex)
            {
                Paths.Log($"Hotkey ⌃⇧{label} failed: {ex.Message}");
            }
        }
        if (!ok) Paths.Log($"Hotkey ⌃⇧{label} couldn't be registered");
        _bindings.Add(new Binding($"⌃ Control + ⇧ Shift + {label}", description, ok));
        return ok;
    }

    private int OnHotKey(IntPtr nextHandler, IntPtr evt, IntPtr userData)
    {
        try
        {
            if (GetEventParameter(evt, DirectObjectParam, HotKeyIdType, IntPtr.Zero, (uint)Marshal.SizeOf<HotKeyId>(),
                                  IntPtr.Zero, out var id) == 0
                && id.Signature == Signature && _actions.TryGetValue(id.Id, out var action))
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(action);
            }
        }
        catch (Exception ex)
        {
            Paths.Log($"Hotkey error: {ex.Message}");
        }
        return 0;
    }

    public void Dispose()
    {
        if (!OperatingSystem.IsMacOS()) return;
        foreach (var r in _refs) UnregisterEventHotKey(r);
        _refs.Clear();
        _actions.Clear();
        if (_handlerRef != IntPtr.Zero) RemoveEventHandler(_handlerRef);
        _handlerRef = IntPtr.Zero;
    }
}
