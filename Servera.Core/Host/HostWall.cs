using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace Servera.Core.Host;

// What runs in Servera is kept from this PC's own programs and from the network at home (ADR 0114). Here is what the wall says;
// putting it up is the helper's part. On the Mac it holds for everything that leaves the machine (Host/HostHome.swift). Here all
// distributions share one network, so it holds only for what comes from Servera's own (docs/this-pc.md).

/// <summary>What the Linux says of the network in it.</summary>
/// <param name="Bridges">The interfaces of its Docker's networks; null while Docker does not answer.</param>
/// <param name="Names">Where it looks up names.</param>
/// <param name="Stands">The wall is there.</param>
/// <param name="Cleared">Docker's own rules for these networks are not. Another distribution may clear all there are: they are shared.</param>
/// <param name="Dials">Where its agent finds the installation it is a server of, and where that is now. One in the mesh is left out.</param>
public sealed partial record LinuxNetworks(IReadOnlyList<string>? Bridges, IReadOnlyList<IPAddress> Names, bool Stands, bool Cleared, IReadOnlyList<HostEnd> Dials)
{
    /// <summary>
    /// Run as root inside: says what <see cref="Read"/> reads, and changes nothing. docker0 is among them: Servera installs the
    /// packages of functions there. The Docker of another distribution has the same one, so its rules say nothing of ours. Docker
    /// writes them with iptables, or with nftables into a table of its own. A server dials what it was joined with, and where it
    /// followed an installation that moved. Once that one gave its old name up (<c>envOff</c>), what it was joined with is never
    /// dialled again and may be somebody else's. That is said of the address in <c>envAtWrite</c>, and no longer counts when the
    /// server was joined with another since.
    /// </summary>
    /// <param name="joining">Addresses it is about to be joined with, which nothing in it knows yet.</param>
    /// <param name="root">There for the tests.</param>
    public static string Command(IEnumerable<string?>? joining = null, string root = "") => $$$"""
        sed -n 's/^nameserver[[:space:]]*/name /p' /etc/resolv.conf
        if nft list table inet {{{HostWall.Table}}} >/dev/null 2>&1; then echo stands; fi
        nets() {
          ids=$(timeout 10 docker network ls --quiet --filter driver=bridge) || return 1
          timeout 10 docker network inspect --format 'net {{or (index .Options "com.docker.network.bridge.name") (printf "br-%.12s" .Id)}}' $ids
        }
        if found=$(nets 2>/dev/null </dev/null); then
          echo docker
          echo "$found"
          own=$(echo "$found" | sed -n 's/^net br-/br-/p')
          if [ -n "$own" ] && ! { iptables-save -t nat; nft list table ip docker-bridges; } 2>/dev/null | grep -wF "$own" >/dev/null; then echo cleared; fi
        fi
        dialled() {
          echo '{{{string.Join(' ', (joining ?? []).Where(a => a != null && Address().IsMatch(a)))}}}'
          with=$(sed -n 's/^SERVERA_SERVER_URL=//p' '{{{root}}}/opt/servera/.env')
          followed=$(sed 's/": */":/g' '{{{root}}}/var/lib/servera/server-url.json')
          echo "$followed" | grep -oE '"(url|fallback)":"[^"]+"'
          case $followed in *'"envOff":true'*) case $followed in *"\"envAtWrite\":\"$with\""*) return ;; esac ;; esac
          echo "$with"
        }
        for url in $(dialled 2>/dev/null | grep -oE '(http|ws)s?://[A-Za-z0-9.-]+(:[0-9]+)?' | sort -u); do
          end=${url#*://}
          case $url in *://10.127.*) continue ;; *://*:*) ;; http:*|ws:*) end=$end:80 ;; *) end=$end:443 ;; esac
          echo "dials $end"
          timeout 3 getent ahosts "${end%:*}" | sed "s/[[:space:]].*//; s/^/at $end /" | sort -u
        done
        echo whole

        """.ReplaceLineEndings("\n");

    [GeneratedRegex("^https?://[A-Za-z0-9.-]+(:[0-9]{1,5})?$")]
    private static partial Regex Address();

    /// <summary>Null when the answer did not come whole.</summary>
    public static LinuxNetworks? Read(string answer)
    {
        var lines = answer.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0 || lines[^1] != "whole") return null;
        var bridges = new List<string>();
        var names = new List<IPAddress>();
        var ends = new Dictionary<string, List<IPAddress>>();
        foreach (var words in lines.Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)))
        {
            // One in the Linux itself or on one link is not reached from another network.
            if (words is ["name", var name] && IPAddress.TryParse(name, out var address) && !IPAddress.IsLoopback(address) && !address.IsIPv6LinkLocal) names.Add(address);
            if (words is ["net", var bridge] && Interface().IsMatch(bridge)) bridges.Add(bridge);
            if (words is ["dials", var end]) ends.TryAdd(end, []);
            if (words is ["at", var of, var ip] && ends.TryGetValue(of, out var at) && IPAddress.TryParse(ip, out var where) && !where.IsIPv6LinkLocal) at.Add(where);
        }
        return new(lines.Contains("docker") ? bridges : null, names, lines.Contains("stands"), lines.Contains("cleared"),
            [.. ends.Select(e => ushort.TryParse(e.Key.Split(':')[^1], out var port) ? new HostEnd(e.Key, port, [.. e.Value.Distinct()]) : null).OfType<HostEnd>()]);
    }

    [GeneratedRegex("^[A-Za-z0-9_.-]{1,15}$")]
    private static partial Regex Interface();
}

/// <summary>An address with its port, as a name has it.</summary>
/// <param name="At">Where that is now; empty while the name has no answer.</param>
public sealed record HostEnd(string Name, int Port, IReadOnlyList<IPAddress> At);

public static class HostWall
{
    /// <summary>The wall's table in nftables, beside Docker's.</summary>
    public const string Table = "servera_wall";

    /// <summary>Servera gives every environment a network from here (<c>ContainerRange</c> in its agent).</summary>
    private static readonly IPNetwork Apps = IPNetwork.Parse("10.128.0.0/9");

    /// <summary>
    /// The wall as nftables reads it: it takes the place of the one that stands in one step. It goes by the bridges of Servera's
    /// networks, whatever addresses they have. An app's network that was made since is known by its addresses.
    /// </summary>
    /// <param name="bridges">Of Servera's networks (<see cref="LinuxNetworks.Bridges"/>).</param>
    /// <param name="names">Where the Linux looks up names. WSL's own is an address in the Linux itself, and one of those apps may have.</param>
    /// <param name="near">The networks this PC is in, beyond the known ones (<see cref="OwnNetworks.Beyond"/>).</param>
    /// <param name="dials">
    /// Where the installation is that this PC is a server of (<see cref="LinuxNetworks.Dials"/>). In a network of the PC's it would be
    /// behind the wall, and Servera's own agent is one of those who are kept from there. That one port is open, for its buckets too.
    /// </param>
    public static string Rules(IReadOnlyList<string> bridges, IReadOnlyList<IPAddress> names, IReadOnlyList<IPNetwork> near, IReadOnlyList<HostEnd> dials)
    {
        static string Set(IEnumerable<object> of) => $"{{ {string.Join(", ", of)} }}";
        // One line for each of the two families that has any of them.
        static string Each(IEnumerable<(AddressFamily Family, string Text)> of, Func<string, string, string> line) => string.Concat(
            of.GroupBy(o => o.Family, o => o.Text).OrderBy(g => g.Key).Select(g => $"    {line(g.Key == AddressFamily.InterNetwork ? "ip" : "ip6", Set(g))}\n"));

        List<string> own = [.. bridges.Distinct().Order(StringComparer.Ordinal).Select(b => $"\"{b}\"")];
        string From(string chain) => (own.Count > 0 ? $"    iifname {Set(own)} goto {chain}\n" : "") + $"    iifname \"br-*\" ip saddr {Apps} goto {chain}\n";
        var lookup = Each(names.Distinct().Select(n => (n.AddressFamily, n.ToString())), (ip, set) => $"{ip} daddr {set} meta l4proto {{ tcp, udp }} th dport 53 return");
        var networks = OwnNetworks.Widest([.. OwnNetworks.Known, .. near]).ToList();
        var closed = Each(networks.Select(n => (n.BaseAddress.AddressFamily, n.ToString())), (ip, set) => $"{ip} daddr {set} reject with icmpx type admin-prohibited");
        var home = string.Concat(dials.SelectMany(d => d.At.Where(a => networks.Any(n => n.Contains(a))).Select(a => (ip: a.AddressFamily == AddressFamily.InterNetwork ? "ip" : "ip6", a, d.Port)))
            .Select(d => $"    {d.ip} daddr {d.a} tcp dport {d.Port} return\n").Distinct().Order(StringComparer.Ordinal));
        if (home.Length > 0) home = "    # The installation this PC is a server of.\n" + home;

        return $$"""
            # Written by Servera Host. What runs in Servera does not reach this PC or its network.
            table inet {{Table}}
            delete table inet {{Table}}
            table inet {{Table}} {
              chain leaving {
                type filter hook forward priority -10;
            {{From("beyond")}}  }
              chain arriving {
                type filter hook input priority -10;
            {{From("here")}}  }
              chain beyond {
                ct direction reply return
                # Its services among themselves, also on its other servers. What may be is for Docker's rules and Servera's to say.
                oifname {{Set(["\"servera0\"", .. own])}} return
                oifname "br-*" ip daddr {{Apps}} return
            {{lookup}}{{home}}{{closed}}  }
              # The Linux itself: whatever another distribution listens on is here too.
              chain here {
                ct direction reply return
                icmpv6 type { nd-neighbor-solicit, nd-neighbor-advert, nd-router-solicit, mld-listener-report, mld2-listener-report } return
            {{lookup}}    reject with icmpx type admin-prohibited
              }
            }

            """.ReplaceLineEndings("\n");
    }
}
