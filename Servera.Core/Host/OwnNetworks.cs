using System.Net;
using System.Net.Sockets;

namespace Servera.Core.Host;

/// <summary>
/// The networks this PC is in, for the wall around its apps (ADR 0114). Most have private addresses, which the wall names anyway.
/// A VPN may give out any others, and with IPv6 every device at home has a public one: what is there is no more for a visitor
/// than the rest. HostShared/OwnNetworks.swift is the same for the Mac, without IPv6.
/// </summary>
public static class OwnNetworks
{
    /// <summary>Private, shared (Tailscale) and link-local addresses.</summary>
    public static readonly IReadOnlyList<IPNetwork> Known =
        [.. new[] { "10.0.0.0/8", "100.64.0.0/10", "169.254.0.0/16", "172.16.0.0/12", "192.168.0.0/16", "fc00::/7", "fe80::/10" }.Select(n => IPNetwork.Parse(n))];

    private static readonly IPNetwork[] Loopback = [IPNetwork.Parse("127.0.0.0/8"), IPNetwork.Parse("::1/128")];

    /// <summary>
    /// Some VPN programs answer every name on the PC with an address from here: without them an app would be without internet.
    /// Only the PC's own address among them is kept from it.
    /// </summary>
    private static readonly IPNetwork StandIns = IPNetwork.Parse("198.18.0.0/15");

    /// <summary>What is beyond the known ones, none inside another.</summary>
    /// <param name="addresses">The PC's own, each with the length of its network's prefix.</param>
    public static IReadOnlyList<IPNetwork> Beyond(IEnumerable<(IPAddress Address, int Bits)> addresses)
    {
        IPNetwork[] covered = [.. Known, .. Loopback];
        var found = new List<IPNetwork>();
        foreach (var (address, bits) in addresses)
        {
            var v6 = address.AddressFamily == AddressFamily.InterNetworkV6;
            if (address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any)) continue;
            var own = Around(address, v6 ? 128 : 32);
            // A prefix of a few bits is a way to the internet, and not a network the PC is in. With IPv6 a network at home is a
            // /64, also where the PC was told its own address only.
            var net = bits < (v6 ? 16 : 8) ? own : Around(address, v6 ? Math.Min(bits, 64) : bits);
            found.Add(Holds(net, StandIns) || Holds(StandIns, net) || covered.Any(c => Holds(net, c)) ? own : net);
        }
        return Widest(found.Where(net => !covered.Any(c => Holds(c, net))));
    }

    /// <summary>The same without those that lie inside another: nftables refuses a set with such a pair.</summary>
    public static IReadOnlyList<IPNetwork> Widest(IEnumerable<IPNetwork> networks)
    {
        var kept = new List<IPNetwork>();
        foreach (var net in networks.OrderBy(n => n.PrefixLength)) if (!kept.Any(k => Holds(k, net))) kept.Add(net);
        return [.. kept.OrderBy(n => Convert.ToHexString(n.BaseAddress.GetAddressBytes()), StringComparer.Ordinal)];
    }

    private static bool Holds(IPNetwork outer, IPNetwork inner) => outer.PrefixLength <= inner.PrefixLength && outer.Contains(inner.BaseAddress);

    private static IPNetwork Around(IPAddress address, int bits)
    {
        var bytes = address.GetAddressBytes();
        for (var i = 0; i < bytes.Length; i++) bytes[i] &= (byte)(0xFF00 >> Math.Clamp(bits - i * 8, 0, 8));
        return new(new IPAddress(bytes), bits);
    }
}
