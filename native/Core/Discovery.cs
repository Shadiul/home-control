using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace HomeControl.Core;

/// <summary>
/// Finds Tuya devices by listening for the broadcasts they send every few seconds
/// (UDP 6666 plain, 6667 encrypted, 7000 for newer firmware).
/// </summary>
public static class Discovery
{
    static readonly byte[] UdpKey = MD5.HashData("yGAdlopoPVldABfn"u8);

    public sealed record Found(string Id, string Ip, string Version);

    /// <summary>Waits for one device, to notice a changed IP.</summary>
    public static async Task<Found?> FindAsync(string deviceId, int timeoutMs = 7000, CancellationToken ct = default) =>
        (await ListenAsync(f => f.Id == deviceId, timeoutMs, ct)).FirstOrDefault(f => f.Id == deviceId);

    /// <summary>Every Tuya device heard within the time.</summary>
    public static Task<List<Found>> FindAllAsync(int timeoutMs = 7000, CancellationToken ct = default) =>
        ListenAsync(_ => false, timeoutMs, ct);

    static async Task<List<Found>> ListenAsync(Func<Found, bool> enough, int timeoutMs, CancellationToken ct)
    {
        var all = new Dictionary<string, Found>();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);
        var sockets = new List<UdpClient>();
        foreach (var port in new[] { 6666, 6667, 7000 })
        {
            try
            {
                var u = new UdpClient();
                u.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                u.Client.Bind(new IPEndPoint(IPAddress.Any, port));
                sockets.Add(u);
            }
            catch (SocketException)
            {
                // Port busy (another Tuya tool running); listen on the others.
            }
        }
        try
        {
            await Task.WhenAll(sockets.Select(u => ReceiveAsync(u, f =>
            {
                lock (all) all[f.Id] = f;
                if (enough(f)) cts.Cancel();
            }, cts.Token)));
            return [.. all.Values];
        }
        finally
        {
            foreach (var u in sockets) u.Dispose();
        }
    }

    static async Task ReceiveAsync(UdpClient u, Action<Found> heard, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            UdpReceiveResult r;
            try
            {
                r = await u.ReceiveAsync(ct);
            }
            catch (Exception)
            {
                return;
            }
            var json = Decode(r.Buffer);
            if (json == null) continue;
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                string? id = root.TryGetProperty("gwId", out var g) ? g.GetString()
                           : root.TryGetProperty("devId", out var dv) ? dv.GetString() : null;
                if (string.IsNullOrEmpty(id)) continue; // the phone app asking, not a device
                string ip = root.TryGetProperty("ip", out var ipEl) ? ipEl.GetString() ?? r.RemoteEndPoint.Address.ToString()
                                                                     : r.RemoteEndPoint.Address.ToString();
                string ver = root.TryGetProperty("version", out var v) ? v.ToString() : "";
                heard(new Found(id, ip, ver));
            }
            catch (Exception)
            {
                // not JSON we understand
            }
        }
    }

    static string? Decode(byte[] data)
    {
        try
        {
            if (data.Length >= 4)
            {
                uint prefix = BinaryPrimitives.ReadUInt32BigEndian(data);
                if (prefix == TuyaProtocol.Prefix6699)
                    return TuyaProtocol.Utf8(TuyaProtocol.Unpack(data, UdpKey, stripRetcode: null).Payload).TrimEnd('\0');
                if (prefix == TuyaProtocol.Prefix55AA && data.Length >= 28)
                {
                    int len = (int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(12));
                    // header(16) | retcode(4) | payload | crc(4) | suffix(4)
                    var payload = data.AsSpan(20, Math.Min(len, data.Length - 16) - 12);
                    if (payload.Length > 0 && payload[0] == (byte)'{') return Encoding.UTF8.GetString(payload);
                    return EcbDecrypt(payload.ToArray());
                }
            }
            return EcbDecrypt(data);
        }
        catch (Exception)
        {
            return null;
        }
    }

    static string EcbDecrypt(byte[] data)
    {
        using var aes = Aes.Create();
        aes.Key = UdpKey;
        return Encoding.UTF8.GetString(aes.DecryptEcb(data, PaddingMode.PKCS7));
    }
}
