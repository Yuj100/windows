namespace Servera.Core.Host;

// On the Mac Servera has a VM of its own, and that has a size. Here all distributions share the processors and the memory WSL has.
// Servera gets a slice of its own in systemd, for Docker and every container, and that has the limit (docs/this-pc.md). Here is
// what it says; setting it is the helper's part.

/// <summary>What WSL has for all distributions together, and what runs in Servera uses of it, as the Linux says it.</summary>
/// <param name="UsedMB">Without what the kernel takes back when it is needed. 0 while nothing runs.</param>
public sealed record LinuxRoom(int Cores, int MemoryMB, int UsedMB)
{
    /// <summary>In whole GB, as the person gives it.</summary>
    public int MemoryGB => MemoryMB / 1024;

    /// <summary>Run as root inside: says what <see cref="Read"/> reads, and changes nothing.</summary>
    /// <param name="root">Where the files are looked for: a test has a folder of its own.</param>
    public static string Command(string root = "") => $$"""
        echo "cores $(nproc --all)"
        sed -n 's/^MemTotal: *\([0-9]*\) kB/memory \1/p' '{{root}}/proc/meminfo'
        cd '{{root}}/sys/fs/cgroup/{{HostShare.Slice}}' 2>/dev/null && awk '
          FILENAME == "memory.current" { used += $1 }
          $1 ~ /^(active_file|inactive_file|slab_reclaimable)$/ { used -= $2 }
          END { printf "used %.0f\n", used / 1024 }' memory.current memory.stat
        echo whole

        """.ReplaceLineEndings("\n");

    /// <summary>Null when the answer did not come whole.</summary>
    public static LinuxRoom? Read(string answer)
    {
        var lines = answer.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0 || lines[^1] != "whole") return null;
        long? Of(string name) => lines.Select(l => l.Split(' ')).FirstOrDefault(w => w.Length == 2 && w[0] == name) is { } words && long.TryParse(words[1], out var number) ? number : null;
        return Of("cores") is > 0 and var cores && Of("memory") is > 0 and var memory ? new((int)cores, (int)(memory / 1024), (int)(Math.Max(0, Of("used") ?? 0) / 1024)) : null;
    }
}

/// <summary>What Servera gets of it.</summary>
public sealed record HostShare(int Cores, int MemoryMB)
{
    /// <summary>Not system.slice: all distributions share one tree of cgroups, and a limit there would hold for the others too.</summary>
    public const string Slice = "servera.slice";

    /// <summary>
    /// What the person gave it. Where they did not say how much memory, or WSL has no more than that, it is three quarters of what
    /// WSL has. The rest is for the other distributions, and for WSL itself.
    /// </summary>
    public static HostShare Of(HostSize size, LinuxRoom room)
    {
        var most = room.MemoryMB * 3 / 4;
        if (most >= 2048) most -= most % 1024;
        return new(Math.Min(size.Cpus, room.Cores), size.MemoryGB > 0 && size.MemoryGB < room.MemoryGB ? size.MemoryGB * 1024 : most);
    }

    /// <summary>As the kernel lists them. All there are is said too: a slice that runs would keep the fewer it had.</summary>
    public string Processors => Cores == 1 ? "0" : $"0-{Cores - 1}";

    /// <summary>
    /// The slice as systemd reads it. Swap is WSL's, and all distributions share it as well: with it, a program that wants ever more
    /// gets it all, and everything else waits for the disk. Without, Linux ends that program at once. By a set of processors and not
    /// a share of their time, programs see how many they have.
    /// </summary>
    public string Unit => $"""
        # Written by Servera Host. Servera takes no more than this, with all that runs in it.
        [Unit]
        Description=Servera and what runs in it
        [Slice]
        MemoryMax={MemoryMB}M
        MemorySwapMax=0
        AllowedCPUs={Processors}
        """.ReplaceLineEndings("\n");
}
