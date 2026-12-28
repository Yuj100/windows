using System.Net;
using Servera.Core.Host;

namespace Servera.Host;

/// <summary>
/// Keeps the wall up between what runs in Servera and this PC with its network (ADR 0114, <see cref="HostWall"/>). The person can
/// open it, for a model or a database on the PC. <c>Host/HostHome.swift</c> is the Mac's.
/// </summary>
public sealed partial class HostService
{
    // Of the step or look that runs.
    private IReadOnlyList<string> bridges = [];
    private IReadOnlyList<IPNetwork> near = [];
    private IReadOnlyList<HostEnd> dials = [];
    /// <summary>The address in the command it is being joined with. The app may know the installation by another.</summary>
    private string? joining;
    /// <summary>What the wall says since the Linux was started, once it was put up.</summary>
    private string? wall;
    /// <summary>Another distribution took away the rules without which nothing in Servera reaches the internet.</summary>
    private bool cleared;

    /// <summary>Whether the PC is in other networks than the wall knows of. A minute is too long to wait then.</summary>
    public bool IsElsewhere => Status is { Phase: HostPhase.Running, ReachesHome: not true } && !near.SequenceEqual(OwnNetworks.Beyond(pc.Addresses()));

    /// <summary>The person's choice; answered when it holds, or with why it does not.</summary>
    private Task<string?> SetReachesHome(bool on) => Change(async () =>
    {
        // One that is off has the wall when it starts, and is opened then.
        if (await Running() != false && !await Wall(open: on)) return NotChanged;
        lock (gate)
        {
            status = status with { ReachesHome = on, HomeProblem = null };
            Save();
        }
        return null;
    });

    /// <summary>The Linux runs: has the wall as the person wants it, and says when it is not.</summary>
    private async Task KeepHome()
    {
        var open = Status.ReachesHome == true;
        var problem = await Wall(open) || open ? null : "Apps may still reach this PC and its network: the wall could not be put up";
        lock (gate)
        {
            if (status.HomeProblem == problem) return;
            status = status with { HomeProblem = problem };
            Save();
        }
    }

    /// <summary>Puts the wall up or takes it away, where that is not so already. False when it could not, or Linux did not say.</summary>
    private async Task<bool> Wall(bool open)
    {
        near = OwnNetworks.Beyond(pc.Addresses());
        var now = Status;
        string?[] ends = now is { Mode: HostMode.Node, Joined: false } ? [joining, now.InstallationUrl?.TrimEnd('/')] : [];
        if (await Inside(LinuxNetworks.Command(ends), Short) is not { Ok: true } answer || LinuxNetworks.Read(answer.Text) is not { } linux) return false;
        cleared = linux.Cleared;
        if (open)
        {
            wall = null;
            return !linux.Stands || (await Inside(LinuxScripts.WallDown, Short)).Ok;
        }
        // While Docker does not answer, they are the ones it had.
        bridges = linux.Bridges ?? bridges;
        // While a name has no answer, it is where it was.
        dials = [.. linux.Dials.Select(end => end.At.Count > 0 ? end : dials.FirstOrDefault(d => d.Name == end.Name) ?? end)];
        var rules = HostWall.Rules(bridges, linux.Names, near, dials);
        if (linux.Stands && rules == wall) return true;
        wall = await Inside(LinuxScripts.WallUp(rules), Short) is { Ok: true } up && up.Text.EndsWith("whole\n", StringComparison.Ordinal) ? rules : null;
        return wall != null;
    }
}
