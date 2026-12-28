using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Servera.Core.Host;

namespace Servera.Host.Tests;

/// <summary>The helper with a WSL and a PC of the test's own: what it asks of them, and above all what it never does.</summary>
public sealed class HostServiceTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("servera-host ").FullName;
    private readonly HostPlace place;
    private readonly FakeWsl wsl;
    private readonly FakePc pc;
    private readonly FakeImage image;
    private HostService service;

    public HostServiceTests()
    {
        place = new("Servera", Path.Combine(folder, ".servera")) { Menu = Path.Combine(folder, "menu") };
        var file = Path.Combine(folder, "small.wsl");
        using (var gzip = new GZipStream(File.Create(file), CompressionLevel.Fastest))
        using (var tar = new TarWriter(gzip)) tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, "etc/"));
        (wsl, image) = (new(place), new(file));
        pc = new(wsl);
        service = Helper();
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);

    /// <summary>A new run of the helper, over what the last one left on the disk.</summary>
    private HostService Helper() => new(place, wsl, pc, image, "0.1.0");

    private static HostRequest Setup => new() { Call = HostCall.Install, Install = new() { NodeName = "My PC-".Replace(' ', '-'), Size = new(4, 8, 100) } };

    private async Task<string?> Ask(HostCall call, bool? on = null) => (await service.Answer(new() { Call = call, On = on })).Error;

    /// <summary>A step goes on after it was asked for.</summary>
    private async Task<HostStatus> Done()
    {
        await service.Stepping.WaitAsync(TimeSpan.FromSeconds(30));
        return service.Status;
    }

    private async Task<HostStatus> Install()
    {
        Assert.Null((await service.Answer(Setup)).Error);
        return await Done();
    }

    // Making it

    [Fact]
    public async Task AnInstallationIsMadeAndServes()
    {
        var status = await Install();
        Assert.Equal((HostPhase.Running, "Serving", true, HostStep.Ready), (status.Phase, status.Detail, status.Installed, status.Step));
        Assert.Equal((8080, 80, "0.1.0", ""), (status.PanelPort, status.AppsPort, status.Version, status.Log));
        Assert.Equal(1, wsl.Installed);
        Assert.True(pc.Awake);
        Assert.True(File.Exists(place.Mark));
        // Nothing is left of what it was made from, and there is a wall.
        Assert.Empty(Directory.EnumerateFiles(place.Folder, "linux-*"));
        Assert.False(File.Exists(place.Making));
        Assert.Equal((null, false), (status.HomeProblem, status.ReachesHome));
        Assert.NotNull(wsl.Wall);
        Assert.Contains(wsl.Asked, a => a.StartsWith("--install --from-file ", StringComparison.Ordinal) && a.EndsWith($" --name Servera --location {place.Linux} --vhd-size 100GB --no-launch", StringComparison.Ordinal));
        Assert.Equal("Servera is already on this PC", (await service.Answer(Setup)).Error);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheFolderWslLeavesInTheStartMenuGoesWhenItIsEmpty(bool holds)
    {
        Directory.CreateDirectory(place.Menu!);
        if (holds) File.WriteAllText(Path.Combine(place.Menu!, "a person's own.lnk"), "");
        await Install();
        Assert.Null(await Ask(HostCall.RemoveInstallation));
        Assert.Equal(HostPhase.None, (await Done()).Phase);
        Assert.Equal(holds, Directory.Exists(place.Menu));
    }

    /// <summary>The mark says from the start that there is something to lose, also when the state is gone.</summary>
    [Fact]
    public async Task TheMarkIsThereBeforeLinuxFirstRuns()
    {
        wsl.Before = what => { if (what.StartsWith("inside", StringComparison.Ordinal)) Assert.True(File.Exists(place.Mark) && !File.Exists(place.Making), what); };
        Assert.Equal(HostPhase.Running, (await Install()).Phase);
    }

    [Theory]
    [InlineData("", "wsl --install --no-distribution")]
    [InlineData("WSL-Version: 2.5.4.0\n", "2.5.4")]
    public async Task WhatIsMissingIsSaidBeforeAnythingIsChanged(string version, string said)
    {
        wsl.Version = version;
        var status = await Install();
        Assert.Equal(HostPhase.Failed, status.Phase);
        Assert.Contains(said, status.Detail, StringComparison.Ordinal);
        Assert.Equal(["--version"], wsl.Asked);
    }

    [Fact]
    public async Task PortsAndDiskAreLookedAtFirst()
    {
        (pc.Taken[80], pc.Taken[8080], pc.Taken[443]) = ("another Linux in WSL", "another Linux in WSL", "Docker Desktop");
        Assert.Equal("Servera needs ports 80 and 8080, which another Linux in WSL uses, and port 443, which Docker Desktop uses.", (await Install()).Detail);
        pc.Taken.Clear();
        pc.Free = 12L << 30;
        Assert.Equal("This PC has 12 GB of free disk space, and Servera needs 20.", (await Install()).Detail);
        Assert.Equal((0, 0), (image.Asked, wsl.Count("--install")));
        // The next try may ask for something else.
        Assert.Null((await service.Answer(Setup with { Install = Setup.Install! with { Size = new(2, 4, 40) } })).Error);
        Assert.Equal(40, (await Done()).Size!.DiskGB);
        // Nothing was made, so there is nothing to look after or to keep the PC awake for.
        await service.KeepUp();
        Assert.False(pc.Awake);
    }

    /// <summary>The guide for doing it by hand calls the distribution Servera as well.</summary>
    [Fact]
    public async Task AnotherLinuxOfThatNameIsLeftAlone()
    {
        (wsl.Folder, wsl.Up, wsl.HasEnv, wsl.HasServera) = (Path.Combine(folder, "somewhere else"), true, true, true);
        Assert.Contains("It was left alone", (await Install()).Detail, StringComparison.Ordinal);
        // Forgetting the try does not touch it either.
        Assert.Null(await Ask(HostCall.RemoveInstallation));
        Assert.Equal(HostPhase.None, (await Done()).Phase);
        Assert.All(wsl.Asked, a => Assert.True(a.StartsWith("--version", StringComparison.Ordinal) || a.StartsWith("--list", StringComparison.Ordinal), a));
        Assert.NotNull(wsl.Folder);
    }

    /// <summary>Ours was deleted with <c>wsl --unregister</c>, and the person made one by the guide since.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnotherLinuxInThePlaceOfOursIsLeftAlone(bool stopped)
    {
        await Install();
        if (stopped)
        {
            await Ask(HostCall.SetRunning, on: false);
            await Done();
        }
        (wsl.Folder, wsl.Up) = (Path.Combine(folder, "somewhere else"), true);
        var holds = wsl.Holds;
        wsl.Asked.Clear();
        // Also before the next look: the keys of that one are not given either.
        HostCall[] calls = [HostCall.Look, HostCall.SetupToken, HostCall.RecoveryFile];
        foreach (var call in calls) Assert.NotNull(await Ask(call));
        for (var i = 0; i < 3; i++)
        {
            await service.KeepUp();
            Assert.Equal((HostPhase.Failed, "The Linux Servera was in is not on this PC any more."), (service.Status.Phase, service.Status.Detail));
            pc.Now += TimeSpan.FromHours(1);
            service = Helper();
        }
        foreach (var call in calls) Assert.NotNull(await Ask(call));
        foreach (var on in new[] { false, true })
        {
            await Ask(HostCall.SetRunning, on);
            await Done();
        }
        Assert.Null(await Ask(HostCall.RemoveInstallation));
        Assert.Equal(HostPhase.None, (await Done()).Phase);
        Assert.Empty(wsl.Asked);
        Assert.Equal((true, holds), (wsl.Up, wsl.Holds));
    }

    /// <summary>The same in the middle of a step, which would hold it open, or end one that hangs.</summary>
    [Theory]
    [InlineData(true, "inside power off")]
    [InlineData(false, "inside look")]
    [InlineData(false, "--list --running --quiet")]
    public async Task OneThatTakesThePlaceOfOursMeanwhileIsLeftAlone(bool stop, string during)
    {
        await Install();
        wsl.LinuxHangs = true;
        if (during.StartsWith("--list", StringComparison.Ordinal)) service = Helper(); // which holds none yet
        var holds = wsl.Holds;
        if (during == "inside look") for (var i = 0; i < 2; i++) await service.KeepUp();
        wsl.Before = what => { if (what == during) wsl.Folder = Path.Combine(folder, "somewhere else"); };
        if (stop)
        {
            await Ask(HostCall.SetRunning, on: false);
            await Done();
        }
        else await service.KeepUp();
        Assert.Equal((during, 0, true, holds), (wsl.Asked[^1], wsl.Count("--terminate"), wsl.Up, wsl.Holds));
    }

    [Fact]
    public async Task ThePcStaysAwakeWhileItIsSetUp()
    {
        var awake = new Dictionary<string, bool>();
        wsl.Before = what => awake[what.Split(" --from")[0]] = pc.Awake;
        await Install();
        Assert.All(new[] { "--version", "--install", "inside started", "inside install" }, step => Assert.True(awake[step], step));
        await Ask(HostCall.RemoveInstallation);
        await Done();
        awake.Clear();
        (wsl.HasServera, wsl.HasEnv) = (false, false);
        await service.Answer(Setup with { Install = Setup.Install! with { KeepAwake = false } });
        await Done();
        Assert.All(new[] { "--version", "--install", "inside started", "inside install" }, step => Assert.False(awake[step], step));
    }

    [Fact]
    public async Task AnInstallThatFailedSaysWhyAndGoesOnFromThere()
    {
        wsl.Installs = false;
        Assert.Equal((HostPhase.Failed, "Servera could not be installed: Pulling Servera"), ((await Install()).Phase, service.Status.Detail));
        // It waits for the person.
        pc.Now += TimeSpan.FromHours(1);
        await service.KeepUp();
        Assert.Equal(1, wsl.Installed);
        // What the first try started has the ports by now.
        (wsl.Installs, wsl.HasEnv, pc.Taken[8080]) = (true, true, "another Linux in WSL");
        Assert.Equal(HostPhase.Running, (await Install()).Phase);
        Assert.Equal((2, 1, 0), (wsl.Installed, wsl.Count("--install"), wsl.Count("--unregister")));
    }

    [Fact]
    public async Task AServeraThatWindowsDoesNotReachIsSaid()
    {
        pc.NoForwarding = true;
        Assert.Contains("localhostForwarding", (await Install()).Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AHelperThatWasEndedGoesOnByItself()
    {
        wsl.Installs = false;
        await Install();
        // As it is on the disk while the installer runs.
        var kept = JsonSerializer.Deserialize(File.ReadAllBytes(place.State), HostJson.Default.HostKept)!;
        File.WriteAllBytes(place.State, JsonSerializer.SerializeToUtf8Bytes(kept with { Status = kept.Status! with { Phase = HostPhase.Installing } }, HostJson.Default.HostKept));
        wsl.Installs = true;
        service = Helper();
        Assert.Equal(HostPhase.Installing, service.Status.Phase);
        await service.KeepUp();
        Assert.Equal((HostPhase.Running, true), (service.Status.Phase, service.Status.Installed));
        Assert.Equal(1, wsl.Count("--install"));
    }

    [Fact]
    public async Task OneThatWasCutOffWhileItWasMadeIsMadeAgain()
    {
        Directory.CreateDirectory(place.Linux);
        File.WriteAllText(place.Making, "");
        wsl.Folder = place.Linux;
        Assert.Equal(HostPhase.Running, (await Install()).Phase);
        Assert.Equal((1, 1), (wsl.Count("--unregister"), wsl.Count("--install")));
    }

    /// <summary>State and mark are gone, and the Linux is there: only one that says it is empty may go.</summary>
    [Theory]
    [InlineData(true, null, false, "This PC has a Servera of its own")]
    [InlineData(true, "http://10.127.0.2:51880", false, "so it was kept")]
    [InlineData(false, null, true, "so it was kept")]
    [InlineData(false, null, false, null)]
    public async Task AnEarlierLinuxIsAskedFirst(bool env, string? dials, bool hangs, string? refusal)
    {
        (wsl.Folder, wsl.HasEnv, wsl.Dials, wsl.LinuxHangs) = (place.Linux, env, dials, hangs);
        Directory.CreateDirectory(place.Linux);
        var status = await Install();
        Assert.Equal(refusal == null ? 1 : 0, wsl.Count("--unregister"));
        if (refusal == null) Assert.Equal(HostPhase.Running, status.Phase); else Assert.Contains(refusal, status.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALostStateIsReadFromTheMark()
    {
        await Install();
        File.WriteAllText(place.State, "{ half of");
        service = Helper();
        Assert.Equal((HostPhase.Stopped, HostMode.Installation, true), (service.Status.Phase, service.Status.Mode, service.Status.Installed));
        await service.KeepUp();
        Assert.Equal(HostPhase.Running, service.Status.Phase);
        // Also when the mark cannot be read.
        File.Delete(place.State);
        File.WriteAllText(place.Mark, "");
        service = Helper();
        await service.KeepUp();
        Assert.Equal((HostPhase.Running, 1), (service.Status.Phase, wsl.Installed));
    }

    [Fact]
    public async Task ALinuxThatCouldNotBeMadeLeavesNothing()
    {
        wsl.FailsToMake = true;
        Assert.Equal("Linux could not be made", (await Install()).Detail);
        Assert.False(File.Exists(place.Mark));
        Assert.Null(await Ask(HostCall.RemoveInstallation));
        Assert.Equal(new HostStatus { Version = "0.1.0", ReachesHome = false }, await Done());
    }

    // Keeping it up

    [Fact]
    public async Task OneThatWentDownIsStartedAgain()
    {
        await Install();
        wsl.Up = false; // somebody's wsl --shutdown, or the PC was restarted
        await service.KeepUp();
        Assert.Equal((HostPhase.Running, true, 2), (service.Status.Phase, wsl.Up, wsl.Holds));
        service = Helper();
        await service.KeepUp();
        Assert.Equal((HostPhase.Running, 3), (service.Status.Phase, wsl.Holds));
        await service.KeepUp();
        Assert.Equal(3, wsl.Holds);
    }

    [Fact]
    public async Task OneThatWasStoppedStaysOff()
    {
        await Install();
        Assert.Null(await Ask(HostCall.SetRunning, on: false));
        Assert.Equal(HostPhase.Stopped, (await Done()).Phase);
        Assert.Equal((1, 0, false, false), (wsl.Count("inside power off"), wsl.Count("--terminate"), wsl.Up, pc.Awake));
        service = Helper();
        await service.KeepUp();
        Assert.False(wsl.Up);
        wsl.Up = true; // a person looked into it
        await service.KeepUp();
        Assert.False(wsl.Up);
        Assert.Null(await Ask(HostCall.SetRunning, on: true));
        Assert.Equal((HostPhase.Running, 1), ((await Done()).Phase, wsl.Installed));
    }

    [Fact]
    public async Task ATakenPortIsSaidAndTriedAgainLater()
    {
        await Install();
        (wsl.Up, pc.Taken[8080]) = (false, "java");
        await service.KeepUp();
        Assert.Equal((HostPhase.Failed, "Servera needs port 8080, which java uses."), (service.Status.Phase, service.Status.Detail));
        pc.Taken.Clear();
        await service.KeepUp(); // not before a minute has gone by
        Assert.False(wsl.Up);
        pc.Now += TimeSpan.FromMinutes(2);
        await service.KeepUp();
        Assert.Equal(HostPhase.Running, service.Status.Phase);
    }

    /// <summary>A wsl.exe that hangs is not yet a server that hangs.</summary>
    [Fact]
    public async Task WhileTheDashboardAnswersLinuxIsLeftAlone()
    {
        await Install();
        (wsl.Hangs, pc.Serves) = (true, "{\"version\":\"1\"}");
        for (var i = 0; i < 10; i++) await service.KeepUp();
        Assert.Equal((HostPhase.Running, 0), (service.Status.Phase, wsl.Count("--terminate")));
        Assert.Contains("WSL does not answer", service.Status.Detail, StringComparison.Ordinal);
        (wsl.Hangs, pc.Serves) = (false, null);
        await service.KeepUp();
        Assert.Equal("Serving", service.Status.Detail);
    }

    [Fact]
    public async Task ALinuxThatHangsIsStartedAgainAtTheThirdLook()
    {
        await Install();
        wsl.LinuxHangs = true;
        await service.KeepUp();
        await service.KeepUp();
        Assert.Equal((HostPhase.Running, 0), (service.Status.Phase, wsl.Count("--terminate")));
        await service.KeepUp();
        Assert.Equal((HostPhase.Running, "Serving", 1), (service.Status.Phase, service.Status.Detail, wsl.Count("--terminate")));
    }

    [Fact]
    public async Task WhenAllOfWslHangsWindowsHasToRestart()
    {
        await Install();
        wsl.Hangs = true;
        for (var i = 0; i < 3; i++) await service.KeepUp();
        Assert.Equal(HostPhase.Failed, service.Status.Phase);
        Assert.StartsWith("WSL does not answer any more. Restart Windows", service.Status.Detail, StringComparison.Ordinal);
        wsl.Hangs = wsl.Up = false;
        pc.Now += TimeSpan.FromMinutes(20);
        await service.KeepUp();
        Assert.Equal(HostPhase.Running, service.Status.Phase);
    }

    /// <summary>It may be updating itself.</summary>
    [Fact]
    public async Task ADashboardThatIsAwayIsSaidAndNothingElse()
    {
        await Install();
        wsl.HasServera = false;
        for (var i = 0; i < 10; i++) await service.KeepUp();
        Assert.Equal((HostPhase.Running, "Linux runs, but Servera does not answer", 0), (service.Status.Phase, service.Status.Detail, wsl.Count("--terminate")));
    }

    [Fact]
    public async Task ThePcMaySleepWhenThePersonSaysSo()
    {
        await Install();
        Assert.Null(await Ask(HostCall.SetKeepAwake, on: false));
        Assert.False(pc.Awake);
        await service.KeepUp();
        Assert.False(pc.Awake);
        Assert.False(Helper().Status.KeepAwake);
    }

    // The wall

    /// <summary>Before the installer, which starts the first of Servera's containers, and again with the networks Docker has then.</summary>
    [Fact]
    public async Task TheWallStandsBeforeAnythingRuns()
    {
        wsl.Before = what =>
        {
            if (what != "inside install") return;
            Assert.NotNull(wsl.Wall);
            wsl.Nets = "net br-1234567890ab";
        };
        await Install();
        Assert.Contains("iifname { \"br-1234567890ab\" } goto here", wsl.Wall, StringComparison.Ordinal);
        Assert.Contains("WantedBy=docker.service", wsl.Wall, StringComparison.Ordinal);
        Assert.Null(service.Status.HomeProblem);
    }

    [Fact]
    public async Task ItIsPutUpAgainWhereItIsGoneAndNotTouchedWhereItStands()
    {
        await Install();
        var (ups, wall) = (wsl.Count("inside wall up"), wsl.Wall);
        await service.KeepUp();
        Assert.Equal(ups, wsl.Count("inside wall up"));
        wsl.Wall = null; // another distribution's "flush ruleset"
        await service.KeepUp();
        Assert.Equal((ups + 1, wall), (wsl.Count("inside wall up"), wsl.Wall));
        // A project's network that is new, and a Docker that does not answer after that.
        wsl.Nets = "net br-1234567890ab";
        await service.KeepUp();
        wsl.Nets = null;
        await service.KeepUp();
        Assert.Contains("br-1234567890ab", wsl.Wall, StringComparison.Ordinal);
        Assert.Equal(ups + 2, wsl.Count("inside wall up"));
    }

    /// <summary>Cut off on its way into the Linux, the script ends well and has done nothing.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ItSaysWhenThereIsNoWall(bool cutOff)
    {
        await Install();
        (wsl.Wall, wsl.WallFails, wsl.WallCutOff) = (null, !cutOff, cutOff);
        await service.KeepUp();
        Assert.Contains("Apps may still reach this PC", service.Status.HomeProblem, StringComparison.Ordinal);
        Assert.Equal((HostPhase.Running, "Serving"), (service.Status.Phase, service.Status.Detail));
        wsl.WallFails = wsl.WallCutOff = false;
        await service.KeepUp();
        Assert.Null(service.Status.HomeProblem);
        Assert.NotNull(wsl.Wall);
    }

    [Fact]
    public async Task ThePcInAnotherNetworkMovesTheWall()
    {
        await Install();
        Assert.False(service.IsElsewhere);
        pc.On.Add((IPAddress.Parse("26.12.13.14"), 8));
        Assert.True(service.IsElsewhere);
        await service.KeepUp();
        Assert.Contains("26.0.0.0/8", wsl.Wall, StringComparison.Ordinal);
        Assert.False(service.IsElsewhere);
        // One that is off has nothing to change, and is not looked at sooner for it.
        await Ask(HostCall.SetRunning, on: false);
        await Done();
        pc.On.Clear();
        Assert.False(service.IsElsewhere);
    }

    [Fact]
    public async Task ThePersonOpensAndClosesIt()
    {
        await Install();
        Assert.Null(await Ask(HostCall.SetReachesHome, on: true));
        Assert.Equal((null, true, null), (wsl.Wall, service.Status.ReachesHome, service.Status.HomeProblem));
        service = Helper();
        await service.KeepUp();
        Assert.Null(wsl.Wall);
        // Whatever starts with the Linux finds it closed, until the helper has opened it.
        await Ask(HostCall.SetRunning, on: false);
        await Done();
        wsl.Before = what => { if (what == "inside started") Assert.NotNull(wsl.Wall); };
        await Ask(HostCall.SetRunning, on: true);
        Assert.Equal(HostPhase.Running, (await Done()).Phase);
        Assert.Null(wsl.Wall);
        Assert.Null(await Ask(HostCall.SetReachesHome, on: false));
        Assert.NotNull(wsl.Wall);
    }

    /// <summary>What the switch shows is what holds.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASwitchThatDidNotWorkStaysWhereItWas(bool on)
    {
        await Install();
        Assert.Null(await Ask(HostCall.SetReachesHome, !on));
        wsl.WallFails = true;
        Assert.Equal("It could not be changed in the Linux on this PC", await Ask(HostCall.SetReachesHome, on));
        Assert.Equal((!on, null), (service.Status.ReachesHome, service.Status.HomeProblem));
        wsl.WallFails = false;
        Assert.Null(await Ask(HostCall.SetReachesHome, on));
        Assert.Equal(on, service.Status.ReachesHome);
    }

    [Fact]
    public async Task ChangedWhileItIsOffItHoldsFromTheStart()
    {
        await Install();
        await Ask(HostCall.SetReachesHome, on: true);
        await Ask(HostCall.SetRunning, on: false);
        await Done();
        var asked = wsl.Count("inside");
        Assert.Null(await Ask(HostCall.SetReachesHome, on: false));
        Assert.Equal((asked, false), (wsl.Count("inside"), wsl.Up)); // asking it would have started it
        await Ask(HostCall.SetRunning, on: true);
        await Done();
        Assert.NotNull(wsl.Wall);
        Assert.Null(service.Status.HomeProblem);
    }

    [Fact]
    public async Task RulesThatAnotherLinuxClearedAreSaid()
    {
        await Install();
        wsl.Cleared = true;
        await service.KeepUp();
        Assert.Contains("another Linux on this PC cleared", service.Status.Detail, StringComparison.Ordinal);
        Assert.Equal((HostPhase.Running, 1), (service.Status.Phase, wsl.Installed));
        wsl.Cleared = false;
        await service.KeepUp();
        Assert.Equal("Serving", service.Status.Detail);
    }

    // The limit

    [Fact]
    public async Task TheLimitIsThereBeforeAnythingRuns()
    {
        wsl.Before = what => { if (what == "inside install") Assert.NotNull(wsl.Slice); };
        await Install();
        Assert.Contains("MemoryMax=8192M\nMemorySwapMax=0\nAllowedCPUs=0-3\n", wsl.Slice, StringComparison.Ordinal);
        Assert.Contains("\"cgroup-parent\": \"servera.slice\"", wsl.Slice, StringComparison.Ordinal);
        // Docker itself as well: the files of its images would fill the memory of all distributions.
        Assert.Contains("for unit in docker containerd;", wsl.Slice, StringComparison.Ordinal);
        Assert.Contains("Slice=servera.slice", wsl.Slice, StringComparison.Ordinal);
        Assert.Equal((new HostSize(4, 8, 100), null), (service.Status.Size, service.Status.SizeProblem));
    }

    /// <summary>A person who did not say how much reads what it became, and has the same after every start.</summary>
    [Fact]
    public async Task WithoutAWordItGetsWhatFitsThisPc()
    {
        wsl.MemoryMB = 7763;
        Assert.Null((await service.Answer(Setup with { Install = Setup.Install! with { Size = new(4, 0, 100) } })).Error);
        Assert.Equal((5, null), ((await Done()).Size!.MemoryGB, service.Status.SizeProblem));
        Assert.Contains("MemoryMax=5120M", wsl.Slice, StringComparison.Ordinal);
        Assert.Equal(5, JsonSerializer.Deserialize(File.ReadAllText(place.Mark), HostJson.Default.HostMark)!.Size!.MemoryGB);
        wsl.MemoryMB = 31000;
        await Restart();
        Assert.Contains("MemoryMax=5120M", wsl.Slice, StringComparison.Ordinal);
    }

    /// <summary>In .wslconfig the person may give WSL less than Servera has, and more again.</summary>
    [Fact]
    public async Task WslWithLessThanItWasGivenIsSaid()
    {
        await Install();
        wsl.MemoryMB = 7763;
        await Restart();
        Assert.Contains("MemoryMax=5120M", wsl.Slice, StringComparison.Ordinal);
        Assert.Equal((8, "WSL has 7 GB of memory on this PC, so Servera has 5 GB and not 8 GB"), (service.Status.Size!.MemoryGB, service.Status.SizeProblem));
        // Another change leaves that as it is.
        Assert.Null(await Resize(new(2, 8, 100)));
        Assert.NotNull(service.Status.SizeProblem);
        wsl.MemoryMB = 15800;
        await Restart();
        Assert.Contains("MemoryMax=8192M", wsl.Slice, StringComparison.Ordinal);
        Assert.Null(service.Status.SizeProblem);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public async Task ItSaysWhenThereIsNoLimit(bool room, bool fails, bool cutOff)
    {
        (wsl.RoomFails, wsl.LimitFails, wsl.LimitCutOff) = (room, fails, cutOff);
        await Install();
        Assert.Contains("the limit could not be set", service.Status.SizeProblem, StringComparison.Ordinal);
        Assert.Equal((HostPhase.Running, 8), (service.Status.Phase, service.Status.Size!.MemoryGB));
        (wsl.RoomFails, wsl.LimitFails, wsl.LimitCutOff) = (false, false, false);
        await Restart();
        Assert.Null(service.Status.SizeProblem);
    }

    [Fact]
    public async Task ItsSizeChangesWhileItRuns()
    {
        await Install();
        Assert.Null(await Resize(new(2, 10, 100)));
        Assert.Contains("MemoryMax=10240M\nMemorySwapMax=0\nAllowedCPUs=0-1\n", wsl.Slice, StringComparison.Ordinal);
        Assert.Null(await Resize(new(12, 10, 100)));
        Assert.Contains("\nAllowedCPUs=0-11\n", wsl.Slice, StringComparison.Ordinal);
        Assert.Null(await Resize(new(2, 10, 100)));
        Assert.Equal((HostPhase.Running, 0), (service.Status.Phase, wsl.Count("inside power off")));
        Assert.Equal(new HostSize(2, 10, 100), Helper().Status.Size);
        Assert.Equal(new HostSize(2, 10, 100), JsonSerializer.Deserialize(File.ReadAllText(place.Mark), HostJson.Default.HostMark)!.Size);
    }

    [Fact]
    public async Task ASizeThatCannotBeChangesNothing()
    {
        await Install();
        var (slice, was) = (wsl.Slice, service.Status.Size);
        Assert.Equal("WSL has 15 GB of memory on this PC", await Resize(new(4, 15, 100)));
        Assert.Equal("WSL has 12 processors on this PC", await Resize(new(13, 8, 100)));
        Assert.Equal("The disk cannot be made smaller", await Resize(new(4, 8, 50)));
        Assert.Equal("The disk cannot be changed yet", await Resize(new(4, 8, 200)));
        // Linux would end programs until the rest fits, and one of them may be a database.
        wsl.UsedMB = 3800;
        Assert.Equal("What runs in Servera uses 3.7 GB of memory now", await Resize(new(4, 4, 100)));
        wsl.LimitFails = true;
        Assert.Equal("It could not be changed in the Linux on this PC", await Resize(new(4, 6, 100)));
        (wsl.LimitFails, wsl.RoomFails) = (false, true);
        Assert.Equal("It could not be changed in the Linux on this PC", await Resize(new(4, 6, 100)));
        wsl.RoomFails = false;
        wsl.Moving = true;
        Assert.Equal(HostAsk.Moving, await Resize(new(4, 6, 100)));
        Assert.Equal((slice, was), (wsl.Slice, service.Status.Size));
    }

    [Fact]
    public async Task OneThatIsOffHasItsNewSizeFromTheStart()
    {
        await Install();
        await Ask(HostCall.SetRunning, on: false);
        await Done();
        var asked = wsl.Count("inside");
        Assert.Null(await Resize(new(4, 6, 100)));
        Assert.Equal((asked, false), (wsl.Count("inside"), wsl.Up)); // asking it would have started it
        await Ask(HostCall.SetRunning, on: true);
        await Done();
        Assert.Contains("MemoryMax=6144M", wsl.Slice, StringComparison.Ordinal);
    }

    private async Task<string?> Resize(HostSize size) => (await service.Answer(new() { Call = HostCall.Resize, Size = size })).Error;

    private async Task Restart()
    {
        await Ask(HostCall.SetRunning, on: false);
        await Done();
        await Ask(HostCall.SetRunning, on: true);
        Assert.Equal(HostPhase.Running, (await Done()).Phase);
    }

    // Joining an installation elsewhere

    private const string Token = "srvnode_abc-DEF_123";
    private static HostSetup Command => new() { JoinCommand = $"curl -fsSL https://home.example/install.sh -o install.sh && sudo bash install.sh --join https://home.example --node-token {Token} --version v0.1.0 --no-public-address", Size = new(4, 0, 60) };

    private async Task<string?> Join(HostSetup? setup = null) => (await service.Answer(new() { Call = HostCall.SetUp, SetUp = setup ?? Command })).Error;

    private HostKept Kept => JsonSerializer.Deserialize(File.ReadAllBytes(place.State), HostJson.Default.HostKept)!;

    /// <summary>The helper is ended while it is in that phase, and starts again.</summary>
    private async Task CutOff(HostPhase phase)
    {
        File.WriteAllBytes(place.State, JsonSerializer.SerializeToUtf8Bytes(Kept with { Status = Kept.Status! with { Phase = phase, Joined = false } }, HostJson.Default.HostKept));
        service = Helper();
        await service.KeepUp();
    }

    [Fact]
    public async Task ThePcJoinsAnInstallationElsewhere()
    {
        // None of them is asked for.
        foreach (var port in new[] { 80, 443, 8080 }) pc.Taken[port] = "another program";
        var phases = new List<HostPhase>();
        wsl.Before = _ => phases.Add(service.Status.Phase);
        Assert.Null(await Join());
        var status = await Done();
        Assert.Equal((HostPhase.Running, "Serving", HostMode.Node, true), (status.Phase, status.Detail, status.Mode, status.Joined));
        Assert.Equal(("home.example", null, null, false, null), (status.Elsewhere, status.PanelPort, status.AppsPort, status.PassesOn, status.Step));
        Assert.Equal([HostPhase.Creating, HostPhase.Starting, HostPhase.Joining], phases.Distinct());
        // The rules of the installer's firewall would hold for the person's other distributions too.
        Assert.Contains($"\n{Command.JoinCommand} --no-firewall --yes\n", wsl.Joined, StringComparison.Ordinal);
        // The limit and the wall are there before anything runs, and nothing says that an installation is here.
        Assert.True(wsl.Asked.IndexOf("inside limit") < wsl.Asked.IndexOf("inside join") && wsl.Asked.IndexOf("inside wall up") < wsl.Asked.IndexOf("inside join"));
        Assert.Contains(wsl.Asked, a => a.Contains("--vhd-size 60GB", StringComparison.Ordinal));
        Assert.Equal((false, false, 0, true), (File.Exists(place.Mark), File.Exists(place.Making), wsl.Installed, pc.Awake));
        Assert.Equal("This PC is already a server of home.example", await Join());
        Assert.Equal("This PC is already a server of home.example", (await service.Answer(Setup)).Error);
    }

    [Fact]
    public async Task TheTokenIsNowhereAfterwards()
    {
        wsl.Says = $"Joining with --node-token {Token}";
        wsl.Joins = false;
        await Join();
        Assert.Equal("This PC could not join: Joining with --node-token srvnode_…", (await Done()).Detail);
        Assert.DoesNotContain(Token, service.Status.ToString(), StringComparison.Ordinal);
        foreach (var file in Directory.EnumerateFiles(place.Folder, "*", SearchOption.AllDirectories)) Assert.DoesNotContain(Token, File.ReadAllText(file), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhatCannotJoinIsSaidBeforeAnythingIsChanged()
    {
        Assert.Equal(HostJoin.NotTheCommand, await Join(Command with { JoinCommand = "echo hello" }));
        Assert.Equal(HostJoin.ForAPublicServer, await Join(Command with { JoinCommand = Command.JoinCommand.Replace(" --no-public-address", "", StringComparison.Ordinal) }));
        Assert.Equal("Servera needs a disk of 20 GB or more", await Join(Command with { Size = new(4, 0, 10) }));
        Assert.Equal((HostPhase.None, 0), (service.Status.Phase, wsl.Asked.Count));
        await Install();
        Assert.Equal(HostAsk.HoldsInstallation, await Join());
        Assert.Equal((HostMode.Installation, 0), (service.Status.Mode, wsl.Count("inside join")));
    }

    /// <summary>In the same home it is behind the wall, and Servera's own agent is one of those who are kept from there.</summary>
    [Fact]
    public async Task AnInstallationAtHomeIsReachedThroughTheWall()
    {
        const string Open = "ip daddr 192.168.1.20 tcp dport 443 return\n";
        wsl.At = "at home.example:443 192.168.1.20\n";
        string? before = null;
        wsl.Before = what => before ??= what == "inside join" ? wsl.Wall : null;
        await Join();
        await Done();
        Assert.Contains(Open, before, StringComparison.Ordinal);
        Assert.Contains(Open, wsl.Wall, StringComparison.Ordinal);
        // Its name has no answer for a while, and then another.
        wsl.At = "";
        await service.KeepUp();
        Assert.Contains(Open, wsl.Wall, StringComparison.Ordinal);
        wsl.At = "at home.example:443 192.168.1.30\n";
        await service.KeepUp();
        Assert.Contains("ip daddr 192.168.1.30 tcp dport 443 return\n", wsl.Wall, StringComparison.Ordinal);
        Assert.DoesNotContain(Open, wsl.Wall, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AJoinThatFailedGoesOnInTheLinuxItMade()
    {
        (wsl.Joins, wsl.Says) = (false, "curl: (6) Could not resolve host: home.example");
        await Join();
        var status = await Done();
        Assert.Equal((HostPhase.Failed, "This PC could not join: curl: (6) Could not resolve host: home.example", false), (status.Phase, status.Detail, status.Joined));
        // It waits for the person, and nothing else takes its place.
        await service.KeepUp();
        Assert.Equal((HostPhase.Failed, 1), (service.Status.Phase, wsl.Count("inside join")));
        Assert.Equal("This PC was to become a server of home.example. Remove that first.", (await service.Answer(Setup)).Error);
        service = Helper();
        wsl.Joins = true;
        Assert.Null(await Join(Command with { Size = new(2, 3, 200) }));
        Assert.Equal((HostPhase.Running, 1, 0), ((await Done()).Phase, wsl.Count("--install"), wsl.Count("--unregister")));
        // The disk is as it was made.
        Assert.Equal(new HostSize(2, 3, 60), service.Status.Size);
    }

    /// <summary>It may hold what is nowhere else, whatever the helper forgot of it.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("wss://another.example/api/agent/connect")]
    public async Task AnEarlierLinuxIsNeitherJoinedNorDeleted(string? dials)
    {
        (wsl.Folder, wsl.HasEnv, wsl.Dials) = (place.Linux, true, dials);
        for (var i = 0; i < 2; i++)
        {
            Assert.Null(await Join());
            Assert.Equal((HostPhase.Failed, 0), ((await Done()).Phase, wsl.Count("inside join")));
        }
        Assert.Null(await Ask(HostCall.Remove));
        Assert.Equal((HostPhase.None, 0, place.Linux), ((await Done()).Phase, wsl.Count("--unregister"), wsl.Folder));
        // An empty one is made anew.
        wsl.HasEnv = false;
        await Join();
        Assert.Equal((HostPhase.Running, 1), ((await Done()).Phase, wsl.Count("--unregister")));
    }

    /// <summary>The command is not kept. Linux may have ended it without the helper, or have its key already when the PC was restarted.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task AJoinThatWasCutOffIsEndedByLinux(bool goesOnAlone, bool letIn)
    {
        await Join();
        await Done();
        (wsl.Up, wsl.GoesOnAlone, wsl.LetIn) = (!letIn, goesOnAlone, letIn);
        await CutOff(HostPhase.Joining);
        Assert.Equal((HostPhase.Running, "Serving", true, 1), (service.Status.Phase, service.Status.Detail, service.Status.Joined, wsl.Count("inside join")));
    }

    [Theory]
    [InlineData(HostPhase.Creating)]
    [InlineData(HostPhase.Starting)]
    [InlineData(HostPhase.Joining)]
    public async Task OtherwiseTheCommandIsNeededAgain(HostPhase phase)
    {
        await Join();
        await Done();
        await CutOff(phase);
        Assert.Equal((HostPhase.Failed, "Setting up was interrupted. Take the command from the dashboard of the other Servera once more."), (service.Status.Phase, service.Status.Detail));
        Assert.Null(await Join());
        Assert.Equal((HostPhase.Running, 1), ((await Done()).Phase, wsl.Count("--install")));
    }

    /// <summary>An installation of this PC's own that was cut off while it started is no setup.</summary>
    [Fact]
    public async Task AnInstallationThatWasStartingStartsAgain()
    {
        await Install();
        await CutOff(HostPhase.Starting);
        Assert.Equal((HostPhase.Running, "Serving"), (service.Status.Phase, service.Status.Detail));
    }

    /// <summary>What answers at the port of the dashboard is somebody else's: a server has none.</summary>
    [Fact]
    public async Task AServerIsLookedAfterWithoutADashboard()
    {
        await Join();
        await Done();
        wsl.Up = false;
        await service.KeepUp();
        Assert.Equal((HostPhase.Running, "Serving", true), (service.Status.Phase, service.Status.Detail, wsl.Up));
        pc.Serves = "{\"version\":\"1\"}";
        wsl.LinuxHangs = true;
        for (var i = 0; i < 3; i++) await service.KeepUp();
        Assert.Equal((1, HostPhase.Running), (wsl.Count("--terminate"), service.Status.Phase));
        wsl.Hangs = true;
        for (var i = 0; i < 3; i++) await service.KeepUp();
        Assert.Equal(HostPhase.Failed, service.Status.Phase);
        await service.KeepUp();
        Assert.Equal(HostPhase.Failed, service.Status.Phase);
    }

    [Fact]
    public async Task AServerIsRemovedAsOne()
    {
        await Join();
        await Done();
        Assert.Equal(HostAsk.Elsewhere, await Ask(HostCall.RemoveInstallation));
        Assert.Null(await Ask(HostCall.Remove));
        Assert.Equal((HostPhase.None, null), ((await Done()).Phase, wsl.Folder));
        Assert.Equal([place.State], Directory.EnumerateFileSystemEntries(place.Folder));
        Assert.Equal(new HostStatus { Version = "0.1.0", ReachesHome = false }, Helper().Status);
        Assert.False(Kept.MadeToJoin);
    }

    // Moving away, and removing

    [Fact]
    public async Task NothingTakesItAwayInTheMiddleOfAMove()
    {
        await Install();
        await Ask(HostCall.SetKeepAwake, on: false);
        wsl.Moving = true; // since the last look
        Assert.Equal(HostAsk.Moving, await Ask(HostCall.SetRunning, on: false));
        Assert.Equal(HostAsk.Moving, await Ask(HostCall.RemoveInstallation));
        Assert.Equal(HostAsk.Moving, await Ask(HostCall.RemoveUnread));
        Assert.Equal((true, 0, 0), (service.Status.Moving, wsl.Count("--unregister"), wsl.Count("inside power off")));
        await service.KeepUp();
        Assert.True(pc.Awake);
        // It hangs, and is not ended either while the move counts.
        wsl.LinuxHangs = true;
        for (var i = 0; i < 5; i++) await service.KeepUp();
        Assert.Equal(0, wsl.Count("--terminate"));
    }

    /// <summary>For us it is off, and somebody started it from outside.</summary>
    [Fact]
    public async Task AStoppedOneThatMovesIsNotPoweredOff()
    {
        await Install();
        await Ask(HostCall.SetRunning, on: false);
        await Done();
        (wsl.Up, wsl.Moving) = (true, true);
        await service.KeepUp();
        Assert.Equal((HostPhase.Running, HostAsk.Moving, true), (service.Status.Phase, service.Status.Detail, service.Status.Moving));
        Assert.Equal((1, true, true), (wsl.Count("inside power off"), wsl.Up, pc.Awake));
        // The person wanted it off, and there is nothing in the way any more.
        wsl.Moving = false;
        await service.KeepUp();
        Assert.Equal((HostPhase.Stopped, 2, false), (service.Status.Phase, wsl.Count("inside power off"), pc.Awake));
    }

    [Fact]
    public async Task OnceMovedItIsAServerAndIsNotDeletedAsAnInstallation()
    {
        await Install();
        (wsl.Dials, wsl.HasServera) = ("http://10.127.0.2:51880", false);
        Assert.Equal(HostAsk.Elsewhere, await Ask(HostCall.RemoveInstallation));
        Assert.Equal((HostMode.Node, "k7f3q.servera.run", true), (service.Status.Mode, service.Status.Elsewhere, service.Status.PassesOn));
        Assert.False(File.Exists(place.Mark));
        // It goes on as one, without a dashboard here.
        wsl.Up = false;
        service = Helper();
        await service.KeepUp();
        Assert.Equal((HostPhase.Running, "Serving"), (service.Status.Phase, service.Status.Detail));
        Assert.Null(await Ask(HostCall.Remove));
        Assert.Equal((HostPhase.None, null), ((await Done()).Phase, wsl.Folder));
    }

    [Fact]
    public async Task AMoveNobodySawTheEndOfIsAskedWhenItIsRemoved()
    {
        await Install();
        wsl.Moving = true;
        await service.KeepUp();
        (wsl.Up, wsl.Moving, wsl.Dials) = (false, false, "http://10.127.0.2:51880");
        Assert.Null(await Ask(HostCall.RemoveInstallation)); // it is off, so it is only asked by the step
        Assert.Equal((HostPhase.Running, HostAsk.Elsewhere, 0), ((await Done()).Phase, service.Status.Detail, wsl.Count("--unregister")));
    }

    [Fact]
    public async Task RemovingLeavesNothingOfItAndNothingElseGoes()
    {
        await Install();
        var other = Path.Combine(place.Folder, "linux-notes.txt"); // a person's own
        File.WriteAllText(Path.Combine(place.Folder, "linux-0123456789ab.wsl.part"), "");
        File.WriteAllText(other, "");
        Assert.Equal(HostAsk.HoldsInstallation, await Ask(HostCall.Remove));
        Assert.Equal(0, wsl.Count("--unregister"));
        Assert.Null(await Ask(HostCall.RemoveInstallation));
        Assert.Equal((HostPhase.None, false), ((await Done()).Phase, pc.Awake));
        // Shut down before it was deleted.
        Assert.True(wsl.Asked.IndexOf("inside power off") < wsl.Asked.IndexOf("--unregister Servera") && wsl.Asked.Contains("inside power off"));
        Assert.Equal([other, place.State], Directory.EnumerateFileSystemEntries(place.Folder).Order());
        Assert.Equal(new HostStatus { Version = "0.1.0", ReachesHome = false }, Helper().Status);
        Assert.Equal("This PC is not a server", await Ask(HostCall.RemoveInstallation));
    }

    [Fact]
    public async Task RemovingThatWasCutOffIsAskedForAgain()
    {
        await Install();
        var kept = JsonSerializer.Deserialize(File.ReadAllBytes(place.State), HostJson.Default.HostKept)!;
        void Cut() => File.WriteAllBytes(place.State, JsonSerializer.SerializeToUtf8Bytes(kept with { Status = kept.Status! with { Phase = HostPhase.Removing } }, HostJson.Default.HostKept));
        Cut();
        service = Helper();
        await service.KeepUp();
        Assert.Equal((HostPhase.Failed, "Removing was interrupted", 1), (service.Status.Phase, service.Status.Detail, wsl.Holds));
        // Only the last word was missing, whoever has the name now.
        foreach (var other in new[] { null, Path.Combine(folder, "somewhere else") })
        {
            Cut();
            wsl.Folder = other;
            service = Helper();
            Assert.Equal(HostPhase.None, service.Status.Phase);
            Assert.False(File.Exists(place.Mark));
        }
    }

    /// <summary>Everything the tests do is in this list. <c>--shutdown</c> would stop the person's other distributions.</summary>
    [Fact]
    public async Task ItNeverTouchesTheOtherDistributions()
    {
        await Install();
        wsl.LinuxHangs = true;
        for (var i = 0; i < 3; i++) await service.KeepUp();
        await Ask(HostCall.SetRunning, on: false);
        await Done();
        await Ask(HostCall.RemoveInstallation);
        await Done();
        Assert.All(wsl.Asked, a => Assert.True(a is "--version" or "--list --running --quiet" or "--terminate Servera" or "--unregister Servera" || a.StartsWith("inside ", StringComparison.Ordinal) || a.StartsWith("--install --from-file ", StringComparison.Ordinal), a));
    }

    // What only the app gets

    [Fact]
    public async Task TheKeysAreGivenOnlyWhenAskedForAndAreNowhereElse()
    {
        Assert.NotNull(await Ask(HostCall.SetupToken));
        await Install();
        Assert.Equal("0123456789abcdef0123456789abcdef", (await service.Answer(new() { Call = HostCall.SetupToken })).Token);
        Assert.Contains("SERVERA_SECRET_KEY=secret", (await service.Answer(new() { Call = HostCall.RecoveryFile })).File, StringComparison.Ordinal);
        await service.KeepUp();
        foreach (var file in Directory.EnumerateFiles(place.Folder, "*", SearchOption.AllDirectories))
            Assert.DoesNotMatch("secret|0123456789abcdef", File.ReadAllText(file));
    }

    [Fact]
    public async Task WhatThisVersionCannotDoIsSaid()
    {
        Assert.Equal("This version of Servera Host cannot do that yet", (await service.Answer(new())).Error);
        Assert.Equal("The request could not be read", await Ask(HostCall.SetUp));
        Assert.Equal("The request could not be read", await Ask(HostCall.SetRunning));
        Assert.Equal("The request could not be read", await Ask(HostCall.SetReachesHome));
        Assert.Equal("The request could not be read", await Ask(HostCall.Resize));
        Assert.Equal("This PC is not a server", await Ask(HostCall.SetReachesHome, on: true));
        Assert.Equal("This PC is not a server", await Resize(new(4, 8, 100)));
        Assert.Equal("Servera needs 2 GB of memory or more", (await service.Answer(Setup with { Install = Setup.Install! with { Size = new(4, 1, 100) } })).Error);
        Assert.Equal("This PC is not a server", await Ask(HostCall.SetRunning, on: true));
    }
}
