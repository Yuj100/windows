using Servera.Core;
using Servera.Core.Host;

namespace Servera.Host;

/// <summary>Keeps what runs in Servera from taking more of WSL's memory and processors than the person gave it (<see cref="HostShare"/>).</summary>
public sealed partial class HostService
{
    /// <summary>The Linux runs: sets the limit, and says when it is not the one that was asked for.</summary>
    private async Task KeepLimit()
    {
        var problem = "What runs in Servera may take all of WSL's memory: the limit could not be set";
        var size = Status.Size ?? new(4, 0, 100);
        if (await Room() is { } room)
        {
            var share = HostShare.Of(size, room);
            if (size.MemoryGB == 0) size = size with { MemoryGB = Math.Max(2, share.MemoryMB / 1024) };
            if (await Limit(share)) problem = Less(size, share, room);
        }
        Keep(size, problem);
    }

    /// <summary>What it may take from now on. Nothing is stopped for that; one that is off has it when it starts.</summary>
    private Task<string?> Resize(HostSize size) => Change(async () =>
    {
        if (Status.Size is not { } now) return NoServer;
        LinuxRoom? room = null;
        string? less = null;
        if (await Running() != false && (room = await Room()) == null) return NotChanged;
        if (size.Refusal(now, room?.Cores ?? int.MaxValue, room?.MemoryGB ?? int.MaxValue) is { } why) return why;
        if (size.DiskGB != now.DiskGB) return "The disk cannot be changed yet";
        if (room != null)
        {
            var share = HostShare.Of(size, room);
            // Linux would end programs until the rest fits.
            if (size.MemoryGB < now.MemoryGB && room.UsedMB > share.MemoryMB * 0.9) return $"What runs in Servera uses {Format.Bytes(room.UsedMB * 1048576L)} of memory now";
            if (!await Limit(share)) return NotChanged;
            less = Less(size, share, room);
        }
        Keep(size, less);
        return null;
    });

    /// <summary>WSL may have less than Servera was given: on another PC than the person thought of, or since they changed .wslconfig.</summary>
    private static string? Less(HostSize size, HostShare share, LinuxRoom room) => share.MemoryMB >= size.MemoryGB * 1024 ? null
        : $"WSL has {room.MemoryGB} GB of memory on this PC, so Servera has {Format.Bytes(share.MemoryMB * 1048576L)} and not {size.MemoryGB} GB";

    private void Keep(HostSize size, string? problem)
    {
        lock (gate)
        {
            if ((status.Size, status.SizeProblem) == (size, problem)) return;
            status = status with { Size = size, SizeProblem = problem };
            Save();
            if (status is { Mode: HostMode.Installation, Installed: true }) Write(place.Mark, HostMark.Of(status), HostJson.Default.HostMark);
        }
    }

    private async Task<LinuxRoom?> Room() => await Inside(LinuxRoom.Command(), Short) is { Ok: true } answer ? LinuxRoom.Read(answer.Text) : null;

    private async Task<bool> Limit(HostShare share) => await Inside(LinuxScripts.Limit(share), Short) is { Ok: true } ran && ran.Text.EndsWith("whole\n", StringComparison.Ordinal);
}
