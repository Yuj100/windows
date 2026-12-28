using System.Net;
using Servera.Core.Host;

namespace Servera.Host.Tests;

/// <summary>WSL as a test needs it: it notes what was asked of it, and has one Linux that does what the scripts say.</summary>
internal sealed class FakeWsl(HostPlace place) : IWsl
{
    public readonly List<string> Asked = [];
    public string? Folder;
    public bool Up, Hangs, LinuxHangs, FailsToMake;
    public string Version = "WSL version: 2.7.3.0\nKernel version: 6.6.114.1-1\n";
    public bool HasServera, HasEnv, Moving, Installs = true;
    /// <summary>Where its agent dials, once Servera has moved away.</summary>
    public string? Dials;
    /// <summary>Whether the join command ends well, what it prints, whether one goes on without the helper, and whether the agent was ever let in.</summary>
    public bool Joins = true, GoesOnAlone, LetIn;
    public string Says = "";
    public string? Joined;
    /// <summary>Where the installation elsewhere is, for whoever asks with its address or was joined with it.</summary>
    public string At = "";
    public int Holds, Installed;
    /// <summary>The rules that hold, the ones systemd puts up at a start, and Docker's networks as the script says them; null while it does not answer.</summary>
    public string? Wall, KeptWall, Nets = "";
    public bool WallFails, WallCutOff, Cleared;
    /// <summary>What WSL has and Servera uses, and the slice as systemd has it.</summary>
    public int Cores = 12, MemoryMB = 15800, UsedMB;
    public string? Slice;
    public bool RoomFails, LimitFails, LimitCutOff;
    public Action<string>? Before;

    private static Ran Good(string text = "") => new(0, text);
    public int Count(string what) { lock (Asked) return Asked.Count(a => a.StartsWith(what, StringComparison.Ordinal)); }

    public Task<Ran> Run(IReadOnlyList<string> args, TimeSpan limit, string? input = null, Action<string>? line = null)
    {
        var what = args[0] == "-d" ? "inside " + Name(input!) : string.Join(' ', args);
        lock (Asked) Asked.Add(what);
        Before?.Invoke(what);
        return Task.FromResult(Hangs ? new(null, "") : args[0] switch
        {
            "--version" => Version == "" ? new(1, "", "not installed") : Good(Version),
            "--list" => Up ? Good("docker-desktop\n" + place.Name + "\n") : new(-1, "There are no running distributions.\n"),
            "--install" => Make(),
            "--terminate" => Down(),
            "--unregister" => Unregister(),
            "-d" => Inside(Name(input!), input!, line),
            _ => throw new InvalidOperationException(what),
        });
    }

    private static string Name(string script) =>
        script.Contains("cat > $slice.new", StringComparison.Ordinal) ? "limit" : script.Contains("MemTotal", StringComparison.Ordinal) ? "room"
        : script.Contains("cat > $f.new", StringComparison.Ordinal) ? "wall up" : script == "nft delete table inet servera_wall\n" ? "wall down" : script.Contains("docker network ls --quiet --filter driver=bridge)", StringComparison.Ordinal) ? "networks"
        : script.Contains("is-system-running", StringComparison.Ordinal) ? "started" : script.Contains("systemctl poweroff", StringComparison.Ordinal) ? "power off"
        : script.Contains(" --join", StringComparison.Ordinal) ? "join" : script.Contains("systemd-run", StringComparison.Ordinal) ? "install"
        : script.Contains("servera-setup", StringComparison.Ordinal) ? "follow" : script.Contains("connected to control plane", StringComparison.Ordinal) ? "let in" : script.Contains("/healthz", StringComparison.Ordinal) ? "health"
        : script.Contains("mover.json", StringComparison.Ordinal) ? "look" : script.Contains("SETUP_TOKEN", StringComparison.Ordinal) ? "token" : script.StartsWith("cat ", StringComparison.Ordinal) ? "file" : throw new InvalidOperationException(script);

    private Ran Make()
    {
        if (FailsToMake) return new(1, "", "Not enough space");
        Folder = place.Linux;
        Directory.CreateDirectory(Folder);
        return Good();
    }

    private Ran Down()
    {
        Up = LinuxHangs = false;
        Wall = null;
        return Good();
    }

    private Ran Unregister()
    {
        (Folder, KeptWall, Slice) = (null, null, null);
        return Down();
    }

    private Ran Inside(string script, string input, Action<string>? line)
    {
        if (Folder == null) return new(-1, "There is no distribution with the supplied name.\n");
        Start(); // asking one that is off starts it
        if (LinuxHangs) return new(null, "");
        switch (script)
        {
            case "started": return Good();
            case "power off": return Down();
            case "install":
                Installed++;
                Assert.Contains("--private --no-firewall --node-name my-pc --yes", input, StringComparison.Ordinal);
                line?.Invoke("\u001b[1mPulling Servera\u001b[0m");
                if (!Installs) return new(1, "");
                return Good(HasServera = HasEnv = true);
            case "join":
                Joined = input;
                (HasEnv, Dials) = (true, "wss://home.example/api/agent/connect");
                line?.Invoke(Says);
                return Joins ? Good() : new(1, "");
            case "follow": return GoesOnAlone ? Good() : new(1, "");
            case "let in": return LetIn ? Good() : new(1, "");
            case "room": return RoomFails ? Good("cores 12\n") : Good($"cores {Cores}\nmemory {MemoryMB * 1024}\nused {UsedMB * 1024}\nwhole\n");
            case "limit" when LimitFails: return new(1, "");
            case "limit" when LimitCutOff: return Good();
            case "limit":
                Slice = input;
                return Good("whole\n");
            case "networks": return Good($"name 10.255.255.254\n{(Wall == null ? "" : "stands\n")}{(Nets == null ? "" : $"docker\n{Nets}\n")}{(Cleared ? "cleared\n" : "")}{(input.Contains("https://home.example", StringComparison.Ordinal) || Dials?.Contains("home.example", StringComparison.Ordinal) == true ? $"dials home.example:443\n{At}" : "")}whole\n");
            case "wall up" or "wall down" when WallFails: return new(1, "", "Error: Could not process rule");
            case "wall up" when WallCutOff: return Good();
            case "wall up":
                Wall = KeptWall = input;
                return Good("whole\n");
            case "wall down": return Good((Wall = null) == null);
            case "health": return HasServera ? Good("{\"version\":\"1\"}\n") : new(1, "");
            case "look": return Good((HasEnv ? "there\n" + (Dials == null ? "" : $"SERVERA_SERVER_URL={Dials}\n" + (Dials.StartsWith("http:", StringComparison.Ordinal) ? $"SERVERA_INSTALLATION_URL=https://k7f3q.servera.run\nSERVERA_NODE_ID={Guid.Empty}\n" : "")) : "") + (Moving ? "moving\n" : "") + "whole\n");
            case "token": return Good("0123456789abcdef0123456789abcdef\n");
            default: return Good("SERVERA_SECRET_KEY=secret\n");
        }
    }

    private static Ran Good(bool _) => Good();

    private void Start()
    {
        if (!Up) Wall = KeptWall;
        Up = true;
    }

    public IHeld Hold(string distribution)
    {
        Holds++;
        if (Folder != null) Start();
        return new Held(this);
    }

    private sealed class Held(FakeWsl wsl) : IHeld
    {
        private bool gone;
        public bool Alive => !gone && wsl.Up;
        public void Dispose() => gone = true;
    }

    public string? FolderOf(string distribution) => Folder;
}

internal sealed class FakePc(FakeWsl wsl) : IPc
{
    public DateTimeOffset Now { get; set; } = new(2026, 12, 26, 0, 0, 0, TimeSpan.Zero);
    public readonly Dictionary<int, string> Taken = [];
    public long Free = 100L << 30;
    public List<(IPAddress, int)> On = [(IPAddress.Parse("192.168.1.52"), 24)];
    public bool Awake, NoForwarding;
    /// <summary>What the dashboard answers although WSL does not.</summary>
    public string? Serves;

    public Task Wait(TimeSpan time) { Now += time; return Task.CompletedTask; }
    public string? Holder(int port) => Taken.GetValueOrDefault(port);
    public Task<string?> Health(int port) => Task.FromResult(Serves ?? (wsl is { Up: true, HasServera: true, Hangs: false, LinuxHangs: false } && !NoForwarding ? "{\"version\":\"1\"}" : null));
    public long FreeBytes(string folder) => Free;
    public IReadOnlyList<(IPAddress Address, int Bits)> Addresses() => On;
    public void KeepAwake(bool on) => Awake = on;
}

internal sealed class FakeImage(string file) : ILinuxImage
{
    public int Asked;
    public Task<string> Get(string folder, Action<double> progress)
    {
        Asked++;
        progress(1);
        return Task.FromResult(file);
    }
}
