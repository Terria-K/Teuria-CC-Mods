using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Teuria.OnlineCoOp;

public enum AddressKind
{
    Tailscale,
    Vpn,
    Lan
}

public readonly record struct HostAddress(AddressKind Kind, IPAddress Address, bool OutboundOnly = false);

public static class HostAddresses
{
    private static readonly string[] VpnNameHints =
    [
        "vpn", "tun", "tap", "wg", "wireguard", "zerotier", "radmin", "hamachi",
        "warp", "cloudflare", "nordlynx", "mullvad", "proton", "netbird", "headscale"
    ];

    private static readonly string[] OutboundOnlyHints = ["warp", "cloudflare"];

    public static List<HostAddress> Find()
    {
        var found = new List<HostAddress>();
        try
        {
            foreach (var network in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (network.OperationalStatus is not (OperationalStatus.Up or OperationalStatus.Unknown)
                    || network.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                {
                    continue;
                }

                bool tailscale = NameMentions(network, "tailscale");
                bool vpn = !tailscale && IsVpnInterface(network);
                bool outboundOnly = OutboundOnlyHints.Any(hint => NameMentions(network, hint));

                foreach (var unicast in network.GetIPProperties().UnicastAddresses)
                {
                    var address = unicast.Address;
                    if (address.AddressFamily != AddressFamily.InterNetwork || IsLoopbackOrLinkLocal(address))
                    {
                        continue;
                    }

                    if (tailscale)
                    {
                        found.Add(new HostAddress(AddressKind.Tailscale, address));
                    }
                    else if (vpn || IsSharedRange(address))
                    {
                        found.Add(new HostAddress(AddressKind.Vpn, address, outboundOnly));
                    }
                    else if (IsPrivateRange(address))
                    {
                        found.Add(new HostAddress(AddressKind.Lan, address));
                    }
                }
            }
        }
        catch (NetworkInformationException)
        {
        }

        found.Sort((a, b) => a.OutboundOnly != b.OutboundOnly ? a.OutboundOnly.CompareTo(b.OutboundOnly) : a.Kind.CompareTo(b.Kind));
        return found;
    }

    private static bool IsVpnInterface(NetworkInterface network)
    {
        if (network.NetworkInterfaceType is NetworkInterfaceType.Tunnel or NetworkInterfaceType.Ppp)
        {
            return true;
        }

        foreach (var hint in VpnNameHints)
        {
            if (NameMentions(network, hint))
            {
                return true;
            }
        }
        return false;
    }

    private static bool NameMentions(NetworkInterface network, string text)
    {
        return network.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
            || network.Description.Contains(text, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSharedRange(IPAddress address)
    {
        Span<byte> bytes = stackalloc byte[4];
        address.TryWriteBytes(bytes, out _);
        return bytes[0] == 100 && (bytes[1] & 0xC0) == 64;
    }

    private static bool IsLoopbackOrLinkLocal(IPAddress address)
    {
        Span<byte> bytes = stackalloc byte[4];
        address.TryWriteBytes(bytes, out _);
        return bytes[0] == 127 || (bytes[0] == 169 && bytes[1] == 254);
    }

    private static bool IsPrivateRange(IPAddress address)
    {
        Span<byte> bytes = stackalloc byte[4];
        address.TryWriteBytes(bytes, out _);
        return bytes[0] == 10
            || (bytes[0] == 172 && (bytes[1] & 0xF0) == 16)
            || (bytes[0] == 192 && bytes[1] == 168);
    }
}
