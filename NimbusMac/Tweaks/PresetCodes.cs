using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Nimbus.Tweaks;

/// <summary>
/// Share tweaks as a short code like "NIMBUS-eyJ0ZXh0dXJl...". The code is just the selected
/// options (tweak id -> option index), base64-encoded; importing ignores anything unknown.
/// </summary>
public static class PresetCodes
{
    private const string Prefix = "NIMBUS-";

    public static string Encode(IReadOnlyDictionary<string, int> selections)
    {
        var json = JsonSerializer.Serialize(selections.Where(kv => kv.Value != 0).ToDictionary(kv => kv.Key, kv => kv.Value));
        var b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(json))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return Prefix + b64;
    }

    /// <summary>Returns the selections in a code, or null if it isn't a valid Nimbus code.</summary>
    public static Dictionary<string, int>? Decode(string code)
    {
        code = code.Trim();
        if (!code.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return null;

        try
        {
            var b64 = code[Prefix.Length..].Replace('-', '+').Replace('_', '/');
            b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');
            var json = Encoding.UTF8.GetString(Convert.FromBase64String(b64));
            var raw = JsonSerializer.Deserialize<Dictionary<string, int>>(json);
            if (raw is null) return null;

            // Keep only tweaks and options that exist in this version of Nimbus.
            var valid = new Dictionary<string, int>();
            foreach (var tweak in TweakCatalog.All)
                if (raw.TryGetValue(tweak.Id, out var i) && i > 0 && i < tweak.Options.Count)
                    valid[tweak.Id] = i;
            return valid;
        }
        catch
        {
            return null;
        }
    }
}
