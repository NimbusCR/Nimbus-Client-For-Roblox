using System;
using System.Text.RegularExpressions;

namespace Nimbus.Games;

/// <summary>Turns a private server link into something Nimbus can open.</summary>
public static class PrivateServers
{
    // Old style: https://www.roblox.com/games/123456/Name?privateServerLinkCode=XXXX
    private static readonly Regex Classic = new(@"/games/(\d+)[^?]*\?.*privateServerLinkCode=([\w\-]+)", RegexOptions.IgnoreCase);

    // New style: https://www.roblox.com/share?code=XXXX&type=Server
    private static readonly Regex Share = new(@"roblox\.com/share\?code=([\w\-]+).*type=Server", RegexOptions.IgnoreCase);

    public static bool LooksValid(string link) => Classic.IsMatch(link) || Share.IsMatch(link);

    /// <summary>
    /// For classic links: a roblox:// deep link Nimbus can launch directly.
    /// Share links can only be unlocked by roblox.com while you're signed in, so those return null
    /// and should be opened in the browser (which then starts the game through Nimbus).
    /// </summary>
    public static string? ToDeepLink(string link)
    {
        var m = Classic.Match(link);
        return m.Success
            ? $"roblox://experiences/start?placeId={m.Groups[1].Value}&linkCode={m.Groups[2].Value}"
            : null;
    }
}
