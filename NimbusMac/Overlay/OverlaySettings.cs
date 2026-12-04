namespace Nimbus.Overlay;

public sealed class OverlaySettings
{
    public bool Enabled { get; set; }
    public bool OnlyWithRoblox { get; set; } = true;
    public bool ShowMovement { get; set; } = true;
    public bool ShowSpace { get; set; } = true;
    public bool ShowMouse { get; set; } = true;
    public bool ShowCps { get; set; } = true;

    /// <summary>1.0 = normal size.</summary>
    public double Scale { get; set; } = 1.0;

    /// <summary>0.2 - 1.0</summary>
    public double Opacity { get; set; } = 0.9;

    /// <summary>"Nimbus" (amber when pressed) or "Classic" (white when pressed).</summary>
    public string Theme { get; set; } = "Nimbus";

    public double? Left { get; set; }
    public double? Top { get; set; }

    /// <summary>The small FPS counter (separate from the keystrokes overlay, with its own position).</summary>
    public bool ShowFps { get; set; }
    public double? FpsLeft { get; set; }
    public double? FpsTop { get; set; }

    /// <summary>Mac: "Compact" (FPS + GPU time), "FPS only" or "Full" (Apple's whole display).</summary>
    public string FpsStyle { get; set; } = "Compact";

    /// <summary>Mac: which corner of the Roblox window the counter sits in.</summary>
    public string FpsCorner { get; set; } = "Top right";
}
