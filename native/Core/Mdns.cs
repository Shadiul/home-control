using System.Net;
using System.Net.Sockets;
using System.Text;

namespace HomeControl.Core;

/// <summary>
/// Finds devices that announce a service with mDNS ("Bonjour"), such as <c>_wled._tcp.local</c>. It only tells who
/// answered: ask the device itself for the rest.
/// </summary>
public static class Mdns
{
    const int Port = 5353;
    static readonly IPAddress Group = IPAddress.Parse("224.0.0.251");

    /// <summary>The addresses that say they offer the service, within the time.</summary>
    public static async Task<List<IPAddress>> FindAsync(string service, int listenMs = 4000, CancellationToken ct = default)
    {
        var found = new HashSet<IPAddress>();
        var query = Question(service);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(listenMs);
        var sockets = new List<Socket>();
        try
        {
            foreach (var (addr, _) in HomeNetwork.LocalSubnets())
            {
                // Some devices answer to the asking port, others to the whole group: listen on both.
                if (Open(addr, 0) is { } asking) sockets.Add(asking);
                if (Open(addr, Port) is { } group) sockets.Add(group);
            }
            var listen = sockets.Select(s => ListenAsync(s, service, found, limit.Token)).ToList();
            for (int round = 0; round < 3 && !limit.IsCancellationRequested; round++)
            {
                foreach (var s in sockets)
                    try { await s.SendToAsync(query, new IPEndPoint(Group, Port)); } catch (SocketException) { }
                try { await Task.Delay(listenMs / 4, limit.Token); } catch (OperationCanceledException) { }
            }
            await Task.WhenAll(listen);
        }
        finally
        {
            foreach (var s in sockets) s.Dispose();
        }
        ct.ThrowIfCancellationRequested();
        return [.. found];
    }

    static Socket? Open(IPAddress on, int port)
    {
        var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            s.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            s.Bind(new IPEndPoint(port == 0 ? on : IPAddress.Any, port));
            s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, on.GetAddressBytes());
            s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 255);
            if (port != 0) s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, new MulticastOption(Group, on));
            return s;
        }
        catch (SocketException)
        {
            s.Dispose(); // that network can't do it: the others still count
            return null;
        }
    }

    static async Task ListenAsync(Socket s, string service, HashSet<IPAddress> found, CancellationToken ct)
    {
        var buffer = new byte[9000];
        while (true)
        {
            try
            {
                var r = await s.ReceiveFromAsync(buffer, new IPEndPoint(IPAddress.Any, 0), ct);
                if (Offers(buffer.AsSpan(0, r.ReceivedBytes), service))
                    lock (found) found.Add(((IPEndPoint)r.RemoteEndPoint).Address);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (SocketException)
            {
                // one message couldn't be read: wait for the next
            }
        }
    }

    /// <summary>Asks who offers a service, and for the answer to come straight back.</summary>
    public static byte[] Question(string service)
    {
        var b = new List<byte> { 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 }; // one question, nothing else
        foreach (var label in service.Split('.'))
        {
            b.Add((byte)label.Length);
            b.AddRange(Encoding.ASCII.GetBytes(label));
        }
        b.AddRange([0, 0, 12, 0x80, 1]); // end of the name, PTR, internet with the "unicast answer" bit
        return [.. b];
    }

    /// <summary>Whether a message is an answer that lists someone offering the service.</summary>
    public static bool Offers(ReadOnlySpan<byte> m, string service)
    {
        if (m.Length < 12 || (m[2] & 0x80) == 0) return false; // too short, or a question
        int questions = m[4] << 8 | m[5], records = (m[6] << 8 | m[7]) + (m[8] << 8 | m[9]) + (m[10] << 8 | m[11]), at = 12;
        for (int i = 0; i < questions; i++)
        {
            if (Name(m, ref at) == null) return false;
            at += 4;
        }
        for (int i = 0; i < records; i++)
        {
            string? name = Name(m, ref at);
            if (name == null || at + 10 > m.Length) return false;
            int type = m[at] << 8 | m[at + 1], length = m[at + 8] << 8 | m[at + 9];
            if (type == 12 && name.Equals(service, StringComparison.OrdinalIgnoreCase)) return true;
            at += 10 + length;
        }
        return false;
    }

    /// <summary>A domain name, following the pointers that shorten it. Moves past it. Null when it's broken.</summary>
    static string? Name(ReadOnlySpan<byte> m, ref int at)
    {
        var name = new StringBuilder();
        int p = at, hops = 0;
        bool jumped = false;
        while (true)
        {
            if (p >= m.Length) return null;
            int n = m[p];
            if (n == 0)
            {
                if (!jumped) at = p + 1;
                return name.ToString();
            }
            if ((n & 0xC0) == 0xC0)
            {
                if (p + 1 >= m.Length || ++hops > 10) return null;
                if (!jumped) at = p + 2;
                jumped = true;
                p = (n & 0x3F) << 8 | m[p + 1];
                continue;
            }
            if (n > 63 || p + 1 + n > m.Length) return null;
            if (name.Length > 0) name.Append('.');
            name.Append(Encoding.UTF8.GetString(m.Slice(p + 1, n)));
            p += 1 + n;
        }
    }
}
