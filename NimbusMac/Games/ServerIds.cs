using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nimbus.Games;

/// <summary>
/// Reads a server ID (Roblox calls it a JobId or gameInstanceId) out of whatever the user pastes:
/// a bare ID like "1a2b3c4d-1111-2222-3333-444455556666", a roblox:// link, a roblox.com
/// "games/start?placeId=..&amp;gameInstanceId=.." link, or a
/// Roblox.GameLauncher.joinGameInstance(placeId, "id") snippet. Links also carry the game's place ID.
/// (Same file in the Windows and Mac apps.)
/// </summary>
public static partial class ServerIds
{
    /// <param name="PlaceId">The place from the pasted link, or null when only an ID was pasted.</param>
    public sealed record Target(long? PlaceId, string JobId);

    [GeneratedRegex(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex Guid();

    [GeneratedRegex(@"(?:placeId=|joinGameInstance\(\s*|/games/)(\d{1,20})", RegexOptions.IgnoreCase)]
    private static partial Regex Place();

    /// <summary>The server to join, or null if the text has no server ID in it.</summary>
    public static Target? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var id = Guid().Match(text);
        if (!id.Success) return null;

        long? placeId = Place().Match(text) is { Success: true } p && long.TryParse(p.Groups[1].Value, out var place) && place > 0
            ? place
            : null;
        return new Target(placeId, id.Value.ToLowerInvariant());
    }

    [GeneratedRegex(@"^(?:(?:server\s*)?(?:job\s*)?id\s*[:#]?\s*)?([0-9a-f]+(?:-[0-9a-f]+)*)$", RegexOptions.IgnoreCase)]
    private static partial Regex ShortId();

    /// <summary>
    /// A shortened server ID like "9460-4c12" (some screens only show part of the ID), lowercased,
    /// or null. Needs at least 8 letters/numbers so it can't match half the server list.
    /// </summary>
    public static string? ParseShort(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var m = ShortId().Match(text.Trim());
        if (!m.Success) return null;
        var part = m.Groups[1].Value.ToLowerInvariant();
        return part.Count(char.IsAsciiHexDigit) >= 8 ? part : null;
    }

    /// <summary>True if a server's full ID contains this shortened one.</summary>
    public static bool Matches(string fullId, string shortId) =>
        fullId.Contains(shortId, StringComparison.OrdinalIgnoreCase);

    public const string HowToFind =
        "That doesn't look like a server ID. A full one has 36 letters and numbers in five groups, " +
        "like 1a2b3c4d-1111-2222-3333-444455556666. A short one like 9460-4c12 works too.";
}
