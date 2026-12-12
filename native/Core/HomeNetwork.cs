using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace HomeControl.Core;

/// <summary>What drivers need to know about the home network, and sockets that behave on Windows.</summary>
public static class HomeNetwork
{
    /// <summary>A UDP socket on a free port that can broadcast.</summary>
    public static Socket UdpSocket()
    {
        var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { EnableBroadcast = true };
        // Windows otherwise fails the next receive when any target answers "port unreachable".
        const int SIO_UDP_CONNRESET = unchecked((int)0x9800000C);
        try { s.IOControl(SIO_UDP_CONNRESET, [0, 0, 0, 0], null); } catch (Exception) { }
        s.Bind(new IPEndPoint(IPAddress.Any, 0));
        return s;
    }

    /// <summary>This PC's address and network mask on each network that leads somewhere.</summary>
    public static IEnumerable<(IPAddress Addr, IPAddress Mask)> LocalSubnets()
    {
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            var props = nic.GetIPProperties();
            if (props.GatewayAddresses.Count == 0) continue; // virtual switches, VPN adapters without a route out
            foreach (var u in props.UnicastAddresses)
                if (u.Address.AddressFamily == AddressFamily.InterNetwork && u.IPv4Mask != null)
                    yield return (u.Address, u.IPv4Mask);
        }
    }

    /// <summary>The addresses that reach every device: the general broadcast, and each local network's own.</summary>
    public static IReadOnlyList<IPAddress> Broadcasts()
    {
        var all = new List<IPAddress> { IPAddress.Broadcast };
        foreach (var (addr, mask) in LocalSubnets()) all.Add(FromUInt(ToUInt(addr) | ~ToUInt(mask)));
        return all.Distinct().ToList();
    }

    public static uint ToUInt(IPAddress a)
    {
        var b = a.GetAddressBytes();
        return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]);
    }

    public static IPAddress FromUInt(uint v) => new([(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v]);
}
