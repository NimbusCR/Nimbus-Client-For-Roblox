using System;
using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Nimbus.Services;

/// <summary>
/// Minimal Discord Rich Presence over Discord's local IPC pipe (what the official SDKs do).
/// Needs an Application ID from https://discord.com/developers/applications.
/// All work happens off the UI thread; failures just mean "no status shown".
/// </summary>
public sealed class DiscordRpc : IDisposable
{
    private static readonly JsonSerializerOptions Json = new()
    {
        // Leave out empty fields; an omitted "activity" clears the status.
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly SemaphoreSlim _lock = new(1, 1);
    private NamedPipeClientStream? _pipe;
    private string? _connectedClientId;

    public sealed record Activity(string Details, string State, DateTime Started, string? ImageUrl, string? ImageText,
        string? ButtonLabel, string? ButtonUrl);

    public Task SetAsync(string clientId, Activity activity) => SendActivityAsync(clientId, activity);

    public Task ClearAsync(string clientId) => SendActivityAsync(clientId, null);

    private async Task SendActivityAsync(string clientId, Activity? activity)
    {
        if (string.IsNullOrWhiteSpace(clientId)) return;
        await _lock.WaitAsync();
        try
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    if (_pipe is not { IsConnected: true } || _connectedClientId != clientId)
                        await ConnectAsync(clientId);

                    object? payload = activity is null ? null : new
                    {
                        details = Trim(activity.Details),
                        state = Trim(activity.State),
                        timestamps = new { start = new DateTimeOffset(activity.Started).ToUnixTimeSeconds() },
                        assets = activity.ImageUrl is null ? null : new
                        {
                            large_image = activity.ImageUrl,
                            large_text = Trim(activity.ImageText ?? activity.Details),
                            small_image = (string?)null,
                        },
                        buttons = activity.ButtonUrl is null ? null : new[]
                        {
                            new { label = Trim(activity.ButtonLabel ?? "Join", 32), url = activity.ButtonUrl }
                        },
                    };

                    await WriteFrameAsync(1, new
                    {
                        cmd = "SET_ACTIVITY",
                        args = new { pid = Environment.ProcessId, activity = payload },
                        nonce = Guid.NewGuid().ToString(),
                    });
                    // Discord always answers. An "ERROR" answer means it refused the status.
                    var reply = await ReadFrameAsync();
                    LogReply(reply, activity);
                    return;
                }
                catch (Exception ex)
                {
                    Paths.Log($"Discord status attempt {attempt + 1} failed: {ex.Message}");
                    Disconnect();
                }
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    private static string Trim(string text, int max = 128) =>
        text.Length <= max ? (text.Length < 2 ? text + "  " : text) : text[..(max - 1)] + "…";

    private async Task ConnectAsync(string clientId)
    {
        Disconnect();
        for (int i = 0; i < 10; i++)
        {
            var pipe = new NamedPipeClientStream(".", $"discord-ipc-{i}", PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                await pipe.ConnectAsync(250);
                _pipe = pipe;
                await WriteFrameAsync(0, new { v = 1, client_id = clientId });
                await ReadFrameAsync(); // READY
                _connectedClientId = clientId;
                Paths.Log($"Connected to Discord (pipe {i})");
                return;
            }
            catch
            {
                pipe.Dispose();
                _pipe = null;
            }
        }
        throw new InvalidOperationException("Discord isn't running (or blocks Rich Presence).");
    }

    private async Task WriteFrameAsync(int opcode, object body)
    {
        var json = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(body, Json));
        var frame = new byte[8 + json.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(0, 4), opcode);
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(4, 4), json.Length);
        json.CopyTo(frame, 8);
        await _pipe!.WriteAsync(frame);
        await _pipe.FlushAsync();
    }

    private async Task<string> ReadFrameAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var header = new byte[8];
        await _pipe!.ReadExactlyAsync(header, timeout.Token);
        int length = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4, 4));
        if (length is < 0 or > 1_000_000) throw new InvalidOperationException("Bad Discord frame");
        var body = new byte[length];
        await _pipe.ReadExactlyAsync(body, timeout.Token);
        return Encoding.UTF8.GetString(body);
    }

    /// <summary>Writes what Discord said to nimbus.log, so a missing status can be explained.</summary>
    private static void LogReply(string reply, Activity? activity)
    {
        try
        {
            using var doc = JsonDocument.Parse(reply);
            var root = doc.RootElement;
            if (root.TryGetProperty("evt", out var evt) && evt.ValueKind == JsonValueKind.String && evt.GetString() == "ERROR")
            {
                var message = root.TryGetProperty("data", out var data) && data.TryGetProperty("message", out var m) ? m.GetString() : reply;
                Paths.Log($"Discord refused the status: {message}");
                return;
            }
        }
        catch (JsonException) { /* not JSON: nothing useful to log */ }
        Paths.Log(activity is null ? "Discord status cleared" : $"Discord status set: {activity.Details}");
    }

    private void Disconnect()
    {
        try { _pipe?.Dispose(); } catch { }
        _pipe = null;
        _connectedClientId = null;
    }

    public void Dispose() => Disconnect();
}
