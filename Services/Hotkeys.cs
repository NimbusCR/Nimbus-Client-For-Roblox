using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Nimbus.Services;

/// <summary>System-wide keyboard shortcuts (work even while Roblox is focused).</summary>
public sealed class Hotkeys : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const int MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_NOREPEAT = 0x4000;

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd, int id, int modifiers, int vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    public sealed record Binding(string Keys, string Description, bool Registered);

    private readonly NativeHost _host;
    private readonly Dictionary<int, Action> _actions = new();
    private readonly List<Binding> _bindings = new();
    private int _nextId = 0x4E00;

    public IReadOnlyList<Binding> Bindings => _bindings;

    public Hotkeys(NativeHost host)
    {
        _host = host;
        host.Handlers.Add(OnMessage);
    }

    /// <summary>Ctrl+Shift+&lt;key&gt;. Returns false if another app already uses it.</summary>
    public bool AddCtrlShift(char key, string description, Action action)
    {
        int id = _nextId++;
        bool ok = RegisterHotKey(_host.Handle, id, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, char.ToUpperInvariant(key));
        if (ok) _actions[id] = action;
        else Paths.Log($"Hotkey Ctrl+Shift+{key} is taken by another app");
        _bindings.Add(new Binding($"Ctrl + Shift + {char.ToUpperInvariant(key)}", description, ok));
        return ok;
    }

    private bool OnMessage(int msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg != WM_HOTKEY) return false;
        if (_actions.TryGetValue(wParam.ToInt32(), out var action)) action();
        return true;
    }

    public void Dispose()
    {
        foreach (var id in _actions.Keys) UnregisterHotKey(_host.Handle, id);
        _actions.Clear();
        _host.Handlers.Remove(OnMessage);
    }
}
