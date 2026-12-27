using System.Diagnostics;
using Servera.Core.Host;

namespace Servera.Core.Tests;

/// <summary>How much of WSL what runs in Servera may take.</summary>
public sealed class HostLimitTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("servera-room ").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Theory]
    [InlineData(4, 8192, 12, 15800, 4, 8)]
    [InlineData(4, 11264, 4, 15800, 4, 0)] // not said: three quarters, in whole GB
    [InlineData(2, 5120, 2, 7763, 4, 0)]
    [InlineData(4, 5120, 12, 7763, 4, 7)] // all WSL has would leave nothing for the others
    [InlineData(4, 6144, 12, 7763, 4, 6)]
    [InlineData(4, 5120, 12, 7763, 4, 64)]
    [InlineData(2, 1458, 4, 1945, 2, 2)] // a PC with 4 GB
    public void ItGetsWhatItWasGivenOrThreeQuarters(int cores, int memoryMB, int hasCores, int hasMB, int cpus, int memoryGB) =>
        Assert.Equal(new(cores, memoryMB), HostShare.Of(new(cpus, memoryGB, 100), new(hasCores, hasMB, 0)));

    [Fact]
    public void TheSliceSaysIt()
    {
        Assert.EndsWith("[Slice]\nMemoryMax=5120M\nMemorySwapMax=0\nAllowedCPUs=0-3", new HostShare(4, 5120).Unit, StringComparison.Ordinal);
        Assert.EndsWith("\nAllowedCPUs=0", new HostShare(1, 2048).Unit, StringComparison.Ordinal);
    }

    [Fact]
    public void WhatTheLinuxSaysIsRead()
    {
        Assert.Equal(new LinuxRoom(12, 7763, 1024), LinuxRoom.Read("cores 12\nmemory 7949312\nused 1048576\nwhole\n"));
        Assert.Equal(new LinuxRoom(12, 7763, 0), LinuxRoom.Read("cores 12\nmemory 7949312\nwhole\n"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("cores 12\nmemory 7949312\n")]
    [InlineData("cores 12\nwhole\n")]
    [InlineData("cores \nmemory 7949312\nwhole\n")]
    [InlineData("memory 0\ncores 0\nwhole\n")]
    public void AnAnswerThatIsNotWholeIsNone(string answer) => Assert.Null(LinuxRoom.Read(answer));

    /// <summary>The question itself, asked by the shell that comes with Git over files of the test.</summary>
    [Fact]
    public void ItCountsWhatIsUsedWithoutWhatTheKernelTakesBack()
    {
        Write("proc/meminfo", "MemTotal:        7949312 kB\nMemFree:         4713472 kB\n");
        var room = Ask()!;
        Assert.Equal((7763, 0), (room.MemoryMB, room.UsedMB));
        Assert.True(room.Cores > 0);
        // More than 2 GB, which some kinds of awk write as 5.36871e+09.
        Write("sys/fs/cgroup/servera.slice/memory.current", "5368709120\n");
        Write("sys/fs/cgroup/servera.slice/memory.stat", "anon 3221225472\nfile 1610612736\ninactive_file 1073741824\nactive_file 536870912\nslab_reclaimable 268435456\nslab 300000000\nworkingset_refault_file 99\n");
        Assert.Equal(3328, Ask()!.UsedMB);
    }

    private void Write(string path, string text)
    {
        var file = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    private LinuxRoom? Ask()
    {
        var bash = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "bin", "bash.exe");
        Assert.SkipUnless(File.Exists(bash), "Git for Windows is not here");
        using var shell = Process.Start(new ProcessStartInfo(bash, "-s") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
        shell.StandardInput.Write(LinuxRoom.Command(root.Replace('\\', '/')));
        shell.StandardInput.Close();
        return LinuxRoom.Read(shell.StandardOutput.ReadToEnd());
    }
}
