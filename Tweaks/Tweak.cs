using System.Collections.Generic;

namespace Nimbus.Tweaks;

public enum TweakKind
{
    Toggle,   // on/off switch (exactly two options: [0] = off, [1] = on)
    Choice    // dropdown
}

/// <summary>One selectable state of a tweak and the raw FastFlags it writes.</summary>
public sealed record TweakOption(string Label, IReadOnlyDictionary<string, string> Flags)
{
    public static TweakOption Default(string label = "Automatic") =>
        new(label, new Dictionary<string, string>());
}

/// <summary>
/// A user-friendly setting (e.g. "Gray sky") that maps to one or more raw FastFlags.
/// The user only ever sees Name / Description / option labels.
/// </summary>
public sealed class Tweak
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required string Category { get; init; }
    public required TweakKind Kind { get; init; }
    public required IReadOnlyList<TweakOption> Options { get; init; }

    /// <summary>Optional warning shown under the description.</summary>
    public string? Warning { get; init; }

    public static Tweak Toggle(string id, string category, string name, string description,
        IReadOnlyDictionary<string, string> flagsWhenOn, string? warning = null) => new()
    {
        Id = id,
        Category = category,
        Name = name,
        Description = description,
        Warning = warning,
        Kind = TweakKind.Toggle,
        Options = new[] { TweakOption.Default("Off"), new TweakOption("On", flagsWhenOn) }
    };

    public static Tweak Choice(string id, string category, string name, string description,
        IReadOnlyList<TweakOption> options, string? warning = null) => new()
    {
        Id = id,
        Category = category,
        Name = name,
        Description = description,
        Warning = warning,
        Kind = TweakKind.Choice,
        Options = options
    };
}
