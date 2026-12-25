using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace ZyrenHub.Core;

/// <summary>Rich Presence przez lokalne IPC Discorda. Bez logowania i bez sekretu.</summary>
public sealed class DiscordPresence : IDisposable
{
    private NamedPipeClientStream? _pipe;

    public static byte[] Frame(int op, object body)
    {
        var json = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(body));
        var frame = new byte[8 + json.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, op);
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(4), json.Length);
        json.CopyTo(frame, 8);
        return frame;
    }

    public async Task SetAsync(string appId, string? game, DateTime startUtc)
    {
        using var timeout = new CancellationTokenSource(3000);
        var ct = timeout.Token;
        try
        {
            if (_pipe is not { IsConnected: true })
            {
                Dispose();
                _pipe = new NamedPipeClientStream(".", "discord-ipc-0", PipeDirection.InOut, PipeOptions.Asynchronous);
                await _pipe.ConnectAsync(ct);
                await SendAsync(0, new { v = 1, client_id = appId }, ct);
            }
            object? activity = game is null ? null : new
            {
                details = game,
                timestamps = new { start = new DateTimeOffset(startUtc, TimeSpan.Zero).ToUnixTimeSeconds() }
            };
            await SendAsync(1, new { cmd = "SET_ACTIVITY", args = new { pid = Environment.ProcessId, activity }, nonce = Guid.NewGuid().ToString() }, ct);
        }
        catch { Dispose(); throw; }
    }

    private async Task SendAsync(int op, object body, CancellationToken ct)
    {
        await _pipe!.WriteAsync(Frame(op, body), ct);
        var header = new byte[8];
        await _pipe.ReadExactlyAsync(header, ct);
        var reply = new byte[BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4))];
        await _pipe.ReadExactlyAsync(reply, ct);
        if (BinaryPrimitives.ReadInt32LittleEndian(header) == 2) throw new IOException("Discord zamknął połączenie");
    }

    public void Dispose() { _pipe?.Dispose(); _pipe = null; }
}
