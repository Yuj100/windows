using System.Diagnostics;
using System.Net;
using Servera.Core.Host;

namespace Servera.Core.Tests;

/// <summary>The wall around what runs on this PC: which networks it names, and what it lets through (OwnNetworksTests.swift on the Mac).</summary>
public class HostWallTests
{
    private static string[] Beyond(params string[] on) =>
        [.. OwnNetworks.Beyond(on.Select(a => a.Split('/')).Select(a => (IPAddress.Parse(a[0]), int.Parse(a[1], null)))).Select(n => n.ToString())];

    [Fact]
    public void WhatTheWallNamesAnywayIsLeftOut() =>
        Assert.Empty(Beyond("127.0.0.1/8", "192.168.1.52/24", "10.8.0.2/24", "100.101.4.5/32", "169.254.7.7/16", "::1/128", "fe80::1c2b%7/64", "fd12:3456::2/64", "0.0.0.0/0", "::/0"));

    [Fact]
    public void TheNetworkOfAVpnWithOtherAddressesIsNamed()
    {
        Assert.Equal(["26.0.0.0/8"], Beyond("192.168.1.52/24", "26.12.13.14/8"));
        Assert.Equal(["25.1.2.3/32"], Beyond("25.1.2.3/32"));
        Assert.Equal(["84.1.2.0/23"], Beyond("84.1.3.3/23"));
    }

    [Fact]
    public void NoneLiesInsideAnother()
    {
        Assert.Equal(["26.0.0.0/8", "84.1.2.0/24"], Beyond("26.12.13.14/32", "26.9.9.9/8", "26.12.13.1/24", "84.1.2.3/24", "84.1.2.3/24"));
        // Around a known one, only the address itself.
        Assert.Equal(["172.8.0.1/32"], Beyond("172.8.0.1/8"));
    }

    /// <summary>Their VPN answers names with these: closed, an app would have no internet.</summary>
    [Fact]
    public void TheStandInsStayOpen() => Assert.Equal(["198.18.0.1/32"], Beyond("198.18.0.1/16"));

    [Fact]
    public void AWayToTheInternetIsNoNetwork() => Assert.Equal(["2001:db8::1/128", "84.1.2.3/32", "85.1.2.3/32"], Beyond("84.1.2.3/1", "85.1.2.3/0", "2001:db8::1/3"));

    /// <summary>The router's own page is in the same /64, and Windows may know no more than its own address.</summary>
    [Fact]
    public void WithIPv6TheWholeNetworkAtHomeIsNamed()
    {
        Assert.Equal(["2001:db8:0:7::/64"], Beyond("2001:db8:0:7:a1b2::5/64", "2001:db8:0:7::9/128"));
        Assert.Equal(["2001:db8::/48"], Beyond("2001:db8:0:7::9/48", "2001:db8:0:8::1/64"));
    }

    // What the Linux says of its networks

    private const string Answer = "name 10.255.255.254\nname 127.0.0.53\nname fe80::1%2\nstands\ndocker\nnet docker0\nnet br-7d283a5a45ad\nnet br-41b337127906\nwhole\n";

    [Fact]
    public void TheNetworksAreReadFromDocker()
    {
        var linux = LinuxNetworks.Read(Answer)!;
        Assert.Equal(["docker0", "br-7d283a5a45ad", "br-41b337127906"], linux.Bridges);
        Assert.Equal([IPAddress.Parse("10.255.255.254")], linux.Names);
        Assert.Equal((true, false), (linux.Stands, linux.Cleared));
        Assert.True(LinuxNetworks.Read("docker\ncleared\nwhole")!.Cleared);
    }

    /// <summary>No networks and no answer are two things: the wall keeps what it knew.</summary>
    [Fact]
    public void ADockerThatDoesNotAnswerSaysNothing()
    {
        Assert.Null(LinuxNetworks.Read("stands\nwhole")!.Bridges);
        Assert.Empty(LinuxNetworks.Read("docker\nwhole")!.Bridges!);
        foreach (var part in new[] { "", "stands", Answer.Replace("whole\n", "", StringComparison.Ordinal) }) Assert.Null(LinuxNetworks.Read(part));
    }

    [Fact]
    public void OnlyWhatNftablesUnderstandsGetsIntoTheRules()
    {
        var linux = LinuxNetworks.Read("docker\nnet a\"}accept\nnet br-1\nnet br-2 accept\nname 1.1.1.1}\nwhole")!;
        Assert.Equal(["br-1"], linux.Bridges);
        Assert.Empty(linux.Names);
    }

    // The wall

    /// <summary>As tried on WSL 2.7.3. Whoever changes a rule tries it there again: nothing here says that nftables does what is meant.</summary>
    [Fact]
    public void TheWallIsThis()
    {
        var linux = LinuxNetworks.Read(Answer)!;
        Assert.Equal("""
            # Written by Servera Host. What runs in Servera does not reach this PC or its network.
            table inet servera_wall
            delete table inet servera_wall
            table inet servera_wall {
              chain leaving {
                type filter hook forward priority -10;
                iifname { "br-41b337127906", "br-7d283a5a45ad", "docker0" } goto beyond
                iifname "br-*" ip saddr 10.128.0.0/9 goto beyond
              }
              chain arriving {
                type filter hook input priority -10;
                iifname { "br-41b337127906", "br-7d283a5a45ad", "docker0" } goto here
                iifname "br-*" ip saddr 10.128.0.0/9 goto here
              }
              chain beyond {
                ct direction reply return
                # Its services among themselves, also on its other servers. What may be is for Docker's rules and Servera's to say.
                oifname { "servera0", "br-41b337127906", "br-7d283a5a45ad", "docker0" } return
                oifname "br-*" ip daddr 10.128.0.0/9 return
                ip daddr { 10.255.255.254 } meta l4proto { tcp, udp } th dport 53 return
                ip daddr { 10.0.0.0/8, 26.0.0.0/8, 100.64.0.0/10, 169.254.0.0/16, 172.16.0.0/12, 192.168.0.0/16 } reject with icmpx type admin-prohibited
                ip6 daddr { 2001:db8:0:7::/64, fc00::/7, fe80::/10 } reject with icmpx type admin-prohibited
              }
              # The Linux itself: whatever another distribution listens on is here too.
              chain here {
                ct direction reply return
                icmpv6 type { nd-neighbor-solicit, nd-neighbor-advert, nd-router-solicit, mld-listener-report, mld2-listener-report } return
                ip daddr { 10.255.255.254 } meta l4proto { tcp, udp } th dport 53 return
                reject with icmpx type admin-prohibited
              }
            }

            """.ReplaceLineEndings("\n"), HostWall.Rules(linux.Bridges!, linux.Names, [IPNetwork.Parse("26.0.0.0/8"), IPNetwork.Parse("2001:db8:0:7::/64")], linux.Dials));
    }

    /// <summary>So it stands before Docker starts for the first time.</summary>
    [Fact]
    public void WithoutDockerItHoldsForWhatServeraWillMake()
    {
        var rules = HostWall.Rules([], [], [], []);
        Assert.Contains("iifname \"br-*\" ip saddr 10.128.0.0/9 goto here\n", rules, StringComparison.Ordinal);
        Assert.Contains("oifname { \"servera0\" } return\n", rules, StringComparison.Ordinal);
        Assert.DoesNotContain("{  }", rules, StringComparison.Ordinal); // nftables refuses an empty set
    }

    /// <summary>Behind the wall and on that port alone. The internet is open anyway, and its addresses change all the time.</summary>
    [Fact]
    public void TheInstallationAtHomeIsOpen()
    {
        var linux = LinuxNetworks.Read("dials b.example:8443\nat b.example:8443 192.168.1.20\nat b.example:8443 2001:db8:0:7::5\nat b.example:8443 203.0.113.9\nat c.example:443 10.0.0.1\ndials a.example:443\ndials d.example:99999\nwhole")!;
        Assert.Equal([("b.example:8443", 8443, 3), ("a.example:443", 443, 0)], linux.Dials.Select(d => (d.Name, d.Port, d.At.Count)));
        var rules = HostWall.Rules([], [], [IPNetwork.Parse("2001:db8:0:7::/64")], linux.Dials);
        Assert.Contains("""
                oifname "br-*" ip daddr 10.128.0.0/9 return
                # The installation this PC is a server of.
                ip daddr 192.168.1.20 tcp dport 8443 return
                ip6 daddr 2001:db8:0:7::5 tcp dport 8443 return
                ip daddr { 10.0.0.0/8,
            """.ReplaceLineEndings("\n"), rules, StringComparison.Ordinal);
        Assert.DoesNotContain("203.0.113.9", rules, StringComparison.Ordinal);
        Assert.DoesNotContain("installation", HostWall.Rules([], [], [], [new("a.example:443", 443, [IPAddress.Parse("203.0.113.9")])]), StringComparison.Ordinal);
    }
}

/// <summary>The question itself, asked by the shell that comes with Git, with stand-ins for Docker and the kernel's rules.</summary>
public class LinuxNetworksCommandTests
{
    private static LinuxNetworks? Ask(string docker, string rules = "", string nft = "return 1", string[]? joining = null, string root = "/nowhere")
    {
        var bash = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "bin", "bash.exe");
        Assert.SkipUnless(File.Exists(bash), "Git for Windows is not here");
        using var shell = Process.Start(new ProcessStartInfo(bash, "-s") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
        shell.StandardInput.Write($"timeout() {{ shift; \"$@\"; }}\ndocker() {{ {docker}; }}\niptables-save() {{ echo '{rules}'; }}\nnft() {{ {nft}; }}\ngetent() {{ case $2 in *.gone) return 2;; *) echo \"192.168.1.20 STREAM $2\"; echo \"192.168.1.20 DGRAM\";; esac; }}\n{LinuxNetworks.Command(joining, root)}");
        shell.StandardInput.Close();
        return LinuxNetworks.Read(shell.StandardOutput.ReadToEnd());
    }

    private const string Docker = "case $2 in ls) echo 7d283a5a45ad;; inspect) printf 'net docker0\\nnet br-7d283a5a45ad\\n';; esac";

    /// <summary>The Docker of another distribution puts the rules of docker0 back, and those are not ours.</summary>
    [Theory]
    [InlineData("-A POSTROUTING -s 10.200.0.0/24 ! -o br-7d283a5a45ad -j MASQUERADE", false)]
    [InlineData("-A POSTROUTING -s 172.17.0.0/16 ! -o docker0 -j MASQUERADE", true)]
    [InlineData("", true)]
    public void ItSaysWhenDockersRulesAreGone(string rules, bool cleared)
    {
        var linux = Ask(Docker, rules)!;
        Assert.Equal(["docker0", "br-7d283a5a45ad"], linux.Bridges);
        Assert.Equal((false, cleared), (linux.Stands, linux.Cleared));
    }

    /// <summary>Docker may keep its rules in a table of nftables instead.</summary>
    [Fact]
    public void RulesInNftablesCountAsWell()
    {
        var linux = Ask(Docker, nft: "echo 'oifname != \"br-7d283a5a45ad\" ip saddr 10.200.0.0/24 masquerade'")!;
        Assert.Equal((true, false), (linux.Stands, linux.Cleared));
    }

    /// <summary>What it was joined with, and where it followed one that moved. One in the mesh is not behind the wall.</summary>
    [Fact]
    public void ItSaysWhereItsAgentDials()
    {
        var root = Directory.CreateTempSubdirectory("servera-dials ").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "opt", "servera"));
            Directory.CreateDirectory(Path.Combine(root, "var", "lib", "servera"));
            File.WriteAllText(Path.Combine(root, "opt", "servera", ".env"), "SERVERA_SERVER_URL=wss://a.example/api/agent/connect\nSERVERA_NODE_TOKEN=x\n");
            File.WriteAllText(Path.Combine(root, "var", "lib", "servera", "server-url.json"), "{\"url\": \"ws://10.127.0.2:51880/api/agent/connect\", \"fallback\":\"wss://b.gone:8443/api\"}");
            string[] Dials(params string[] joining) => [.. Ask("return 1", joining: joining, root: root.Replace('\\', '/'))!.Dials.Select(d => $"{d.Name} {string.Join(' ', d.At)}")];
            Assert.Equal(["a.example:443 192.168.1.20", "b.gone:8443 "], Dials().Order());
            Assert.Equal(["a.example:443 192.168.1.20", "b.gone:8443 ", "c.example:80 192.168.1.20"], Dials("http://c.example", "https://a.example", "https://x.example/$(touch gone)", "'; exit 1; '").Order());
            Assert.Empty(Ask("return 1")!.Dials);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>As its agent has it (<c>loadServerURLs</c>): the old name is given up while the server is the one that was joined with it.</summary>
    [Theory]
    [InlineData("https://old.example", "\"envOff\":true,", "new.example:443")]
    [InlineData("https://old.example", "\"envOff\": true,", "new.example:443")]
    [InlineData("https://old.example", "", "new.example:443 old.example:443")]
    [InlineData("https://old.example", "\"envOff\":false,", "new.example:443 old.example:443")]
    [InlineData("https://other.example", "\"envOff\":true,", "new.example:443 other.example:443")]
    [InlineData("https://old.example.org", "\"envOff\":true,", "new.example:443 old.example.org:443")]
    [InlineData("https://new.example", "\"envOff\":true,", "new.example:443")]
    public void AnAddressThatWasGivenUpIsNotDialled(string joined, string off, string dials)
    {
        var root = Directory.CreateTempSubdirectory("servera-dials ").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "opt", "servera"));
            Directory.CreateDirectory(Path.Combine(root, "var", "lib", "servera"));
            var was = joined == "https://new.example" ? "new" : "old";
            File.WriteAllText(Path.Combine(root, "opt", "servera", ".env"), $"SERVERA_SERVER_URL={joined.Replace("https:", "wss:", StringComparison.Ordinal)}/api/agent/connect\nSERVERA_NODE_TOKEN=x\n");
            File.WriteAllText(Path.Combine(root, "var", "lib", "servera", "server-url.json"), $"{{\"url\":\"wss://new.example/api/agent/connect\",\"envAtWrite\":\"wss://{was}.example/api/agent/connect\",{off}\"at\":\"2026-12-28T10:00:00Z\"}}");
            Assert.Equal(dials, string.Join(' ', Ask("return 1", root: root.Replace('\\', '/'))!.Dials.Select(d => d.Name).Order()));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Theory]
    [InlineData("return 1")]
    [InlineData("case $2 in ls) echo 7d283a5a45ad;; *) return 1;; esac")]
    public void ADockerThatFailsHasSaidNothing(string docker)
    {
        var linux = Ask(docker)!;
        Assert.Null(linux.Bridges);
        Assert.False(linux.Cleared);
    }
}
