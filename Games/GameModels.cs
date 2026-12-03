using System;
using System.Collections.Generic;
using System.Linq;
using Nimbus.ViewModels;

namespace Nimbus.Games;

/// <summary>A game tile. Icon and player count fill in asynchronously.</summary>
public sealed class GameInfo : ObservableObject
{
    private string? _iconUrl;
    private long _playerCount;
    private string _name = "";

    public long UniverseId { get; init; }
    public long PlaceId { get; set; }

    public string Name
    {
        get => _name;
        set { _name = value; OnPropertyChanged(); }
    }

    public long PlayerCount
    {
        get => _playerCount;
        set { _playerCount = value; OnPropertyChanged(); OnPropertyChanged(nameof(PlayerCountText)); }
    }

    public string? IconUrl
    {
        get => _iconUrl;
        set { _iconUrl = value; OnPropertyChanged(); }
    }

    public string PlayerCountText => $"{Format.Compact(PlayerCount)} playing";
}

public sealed record SavedGame(long UniverseId, long PlaceId, string Name);

public enum PingLevel { Good, Ok, Bad }

public sealed record ServerInfo(string Id, int Playing, int MaxPlayers, int Ping, double Fps)
{
    public string PlayersText => $"{Playing}/{MaxPlayers}";
    public string PingText => Ping > 0 ? $"{Ping} ms" : "-";
    public string FpsText => Fps > 0 ? $"{Math.Round(Fps)} FPS" : "-";
    public double Fill => MaxPlayers == 0 ? 0 : (double)Playing / MaxPlayers;
    public string ShortId => Id.Length > 8 ? Id[..8] : Id;
    public bool IsFull => MaxPlayers > 0 && Playing >= MaxPlayers;

    public PingLevel PingLevel => Ping switch
    {
        <= 0 => PingLevel.Ok,
        < 80 => PingLevel.Good,
        < 150 => PingLevel.Ok,
        _ => PingLevel.Bad
    };
}

public enum JoinMode
{
    Default,
    LowestPing,
    MostPlayers,
    FewestPlayers,
    BestPerformance,
    Random
}

public static class JoinModes
{
    public static readonly IReadOnlyList<(JoinMode Mode, string Label)> All = new[]
    {
        (JoinMode.Default,         "Let Roblox pick"),
        (JoinMode.LowestPing,      "Lowest ping"),
        (JoinMode.MostPlayers,     "Most players"),
        (JoinMode.FewestPlayers,   "Fewest players"),
        (JoinMode.BestPerformance, "Best performance (FPS)"),
        (JoinMode.Random,          "Random server"),
    };

    private static readonly Random Rng = new();

    /// <summary>Orders servers so the best match for the mode comes first.</summary>
    public static List<ServerInfo> Sort(IEnumerable<ServerInfo> servers, JoinMode mode)
    {
        var open = servers.Where(s => s.Playing < s.MaxPlayers);
        return mode switch
        {
            JoinMode.LowestPing => open.OrderBy(s => s.Ping <= 0 ? int.MaxValue : s.Ping).ThenByDescending(s => s.Playing).ToList(),
            JoinMode.FewestPlayers => open.Where(s => s.Playing > 0).OrderBy(s => s.Playing).ThenBy(s => s.Ping).ToList(),
            JoinMode.BestPerformance => open.OrderByDescending(s => s.Fps).ThenBy(s => s.Ping).ToList(),
            JoinMode.Random => open.OrderBy(_ => Rng.Next()).ToList(),
            _ => open.OrderByDescending(s => s.Playing).ToList(), // Default + MostPlayers
        };
    }
}

public static class Format
{
    public static string Compact(long n) => n switch
    {
        >= 1_000_000 => $"{n / 1_000_000d:0.#}M",
        >= 1_000 => $"{n / 1_000d:0.#}K",
        _ => n.ToString()
    };

    public static string LaunchLink(long placeId, string? serverId = null) =>
        serverId is null
            ? $"roblox://experiences/start?placeId={placeId}"
            : $"roblox://experiences/start?placeId={placeId}&gameInstanceId={serverId}";
}
