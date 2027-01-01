using System.Net;
using System.Text;
using System.Text.Json;
using Servera.Core.Backups;
using Servera.Core.Log;
using Servera.Core.Model;

namespace Servera.Core.Tests;

/// <summary>What a page of backups says first: the cases of the dashboard's <c>words.test.ts</c>.</summary>
public class BackupTests
{
    // Local times, so that the words are the same wherever this runs.
    private static readonly DateTimeOffset Now = new(new DateTime(2026, 12, 22, 14, 20, 0, DateTimeKind.Local));
    private static readonly DateTimeOffset First = new(new DateTime(2026, 12, 12, 14, 2, 11, DateTimeKind.Local));

    private static DateTimeOffset Ago(double hours) => Now.AddHours(-hours);

    private static KeptBackup Backup(double hours, string kind = "logical", string status = "succeeded", string detail = "", string offsite = "uploaded", double? copied = null, string why = "", string trigger = "schedule") =>
        new($"b{hours}{kind}", kind, status, Ago(hours), Ago(hours - 0.01), detail, trigger, 1, offsite, copied is { } at ? Ago(at) : null, why);

    private static RestoreTest Test(double hours, string status, string detail = "") => new($"d{hours}", status, Ago(hours), status == "running" ? null : Ago(hours), detail);

    private static readonly RecoveryState Plain = new(Offsite: true), Any = new(Pitr: true, Earliest: First, Offsite: true);

    /// <summary>A schedule whose last run was 5 hours ago.</summary>
    private static readonly BackupRules Daily = new($"{Ago(5).UtcDateTime.Minute} {Ago(5).UtcDateTime.Hour} * * *");

    private static Protection With(RecoveryState? recovery = null, params KeptBackup[] list) => new(list, recovery ?? Plain, [], Daily);

    // Without what keeps a day and its time on one line.
    private static string Loose(string text) => text.Replace('\u00A0', ' ');
    private static string Day(double hours) => Loose(BackupWords.InSentence(Ago(hours), Now));
    private static string Since(double hours) => Loose(BackupWords.Since(Ago(hours), Now));
    private static string[] Facts(Protection what) => [.. what.Headline(Now).Facts.Select(one => Loose(one.Text))];
    private static (Tone, string) Says(Protection what) => what.Headline(Now) is var says ? (says.Tone, Loose(says.Title)) : default;

    [Fact]
    public void SaysFromWhenTheDataCanBeBroughtBack()
    {
        var any = With(Any, Backup(5)) with { Tests = [Test(48, "succeeded")] };
        // The first moment, rounded to a minute that can really be reached.
        Assert.Equal((Tone.Success, "Can go back to any second since 12 December, 14:03"), Says(any));
        Assert.Equal(["Test restore passed 2 days ago"], Facts(any));
        var whole = new DateTimeOffset(2026, 12, 12, 14, 2, 0, TimeSpan.Zero);
        Assert.Equal([whole, whole.AddMinutes(1), whole.AddMinutes(1)], new[] { whole, whole.AddTicks(1), whole.AddSeconds(59) }.Select(BackupWords.Start));
        // Today it is the time alone.
        Assert.Equal("Can go back to any second since 11:50", Says(With(Any with { Earliest = Ago(2.5) }, Backup(1))).Item2);
    }

    [Fact]
    public void AStoppedDatabaseGoesBackAsFarAsItsCopiedLog()
    {
        var log = new ChangeLog(true, Ago(3), Ago(2));
        Assert.Equal((Tone.Neutral, $"Can go back to any second from 12 December, 14:03 to {Day(3)}"), Says(With(Any with { Binlog = log }, Backup(5)) with { Running = false }));
        // PostgreSQL keeps its log with the data: without a copy elsewhere, only its backups are left.
        Assert.Null((With(Any with { Offsite = false }, Backup(5)) with { Running = false }).Reach.From);
        Assert.Null((With(Any, Backup(5)) with { Running = false }).Reach.From);
        Assert.Equal(Ago(1), (With(Any with { WalShipping = new(Ago(1), "") }, Backup(5)) with { Running = false }).Reach.To);
        // A log that ends before it begins leads nowhere.
        Assert.Null((With(Any with { Binlog = log with { Latest = First.AddDays(-1) } }, Backup(5)) with { Running = false }).Reach.From);
        // While it runs and its log is no longer copied, up to where that ended.
        Assert.Equal((First, Ago(2)), With(Any with { Binlog = log with { Error = "refused" } }, Backup(5)).Reach is { From: { } from, To: { } to } ? (from, to) : default);
        Assert.Null(With(Any with { Binlog = log }, Backup(5)).Reach.To);
    }

    [Fact]
    public void FallsBackToTheNewestGoodBackup()
    {
        Assert.Equal((Tone.Success, "Backed up 5 hr ago"), Says(With(null, Backup(5))));
        Assert.Equal(["No test restore yet"], Facts(With(null, Backup(5))));
        Assert.Equal(["Restores are not tested"], Facts(With(null, Backup(5)) with { Rules = Daily with { DrillIntervalDays = -1 } }));
        // While the tests are not known, nothing is said of them.
        Assert.Empty(Facts(With(null, Backup(5)) with { Tests = null }));
        Assert.Equal(["Testing a restore…"], Facts(With(null, Backup(5)) with { Tests = [Test(0, "running")] }));
        Assert.Equal("Backed up on 4 Mar 2026", Says(With(null, Backup((Now - new DateTimeOffset(new DateTime(2026, 3, 4, 12, 0, 0, DateTimeKind.Local))).TotalHours))).Item2);
    }

    [Fact]
    public void IsNotGreenWhenTheScheduleFellBehindIsOffOrTheDatabaseIsStopped()
    {
        var old = With(null, Backup(80));
        Assert.Equal((Tone.Warning, "Backed up 3 days ago"), Says(old));
        Assert.Matches(@"^The next one is made (at|tomorrow at) \d\d:\d\d$", Facts(old)[0]);
        // It has two hours to be made in.
        var late = With(null, Backup(5.5)) with { Rules = new($"{Ago(1.9).UtcDateTime.Minute} {Ago(1.9).UtcDateTime.Hour} * * *") };
        Assert.Equal(Tone.Success, Says(late).Item1);
        Assert.Equal(Tone.Warning, Says(late with { Rules = new($"{Ago(2.1).UtcDateTime.Minute} {Ago(2.1).UtcDateTime.Hour} * * *") }).Item1);
        // Without a schedule nothing is tested by itself either: one of the two says it.
        Assert.Equal(Tone.Neutral, Says(old with { Rules = new() }).Item1);
        Assert.Equal(["No backups are scheduled"], Facts(old with { Rules = new() }));
        Assert.Equal(Tone.Neutral, Says(old with { Running = false }).Item1);
        Assert.Equal(["The next one is made when it runs again", "No test restore yet"], Facts(old with { Running = false }));
    }

    [Fact]
    public void SaysWhenThereIsNothingYet()
    {
        Assert.Equal((Tone.Neutral, "No backup yet"), Says(With()));
        Assert.Matches("^The first one is made ", Assert.Single(Facts(With())));
        Assert.Equal(["The first one is made when it runs"], Facts(With() with { Running = false }));
        Assert.Equal("Not backed up", Says(With() with { Rules = new() }).Item2);
        Assert.Empty(Facts(With() with { Rules = new() }));
        // While it is stopped, that it has no schedule is not why.
        Assert.Equal("No backup yet", Says(With() with { Rules = new(), Running = false }).Item2);
        var making = With(null, Backup(0, status: "running")).Headline(Now);
        Assert.Equal((true, Tone.Warning, "Making the first backup…"), (making.Busy, making.Tone, making.Title));
        Assert.Empty(making.Facts);
        // A full copy is not one to restore.
        Assert.Equal("No backup yet", Says(With(null, Backup(1, "base"))).Item2);
        Assert.Equal(["Not copied elsewhere yet"], Facts(With(null, Backup(0, status: "pending", offsite: "none"), Backup(1, "base", offsite: "none"))));
    }

    [Fact]
    public void SaysThatPointInTimeRecoveryHasNothingToStartFromYet()
    {
        const string starting = "Point-in-time recovery is starting";
        var waiting = new RecoveryState(Pitr: true, Archiving: true, Offsite: true);
        Assert.Contains(starting, Facts(With(waiting, Backup(5))));
        Assert.DoesNotContain(starting, Facts(With(waiting with { Archiving = false }, Backup(5))));
        Assert.DoesNotContain(starting, Facts(With(waiting, Backup(5)) with { Running = false }));
        // The first is made at once then, not in the first night.
        Assert.Equal([starting], Facts(With(waiting)));
        // MySQL starts from a backup, and none is made.
        Assert.Equal(["No backups are scheduled"], Facts(With(waiting with { Binlog = new(true) }, Backup(5)) with { Rules = new() }));
        Assert.Empty(Facts(With(Plain with { Binlog = new(false) })));
        Assert.Matches("^The first one is made ", Facts(With(Plain with { Binlog = new(false, ShippedAt: Ago(0)) }))[0]);
    }

    [Fact]
    public void SaysWhyItReachesBackLessFarThanItIsSetTo()
    {
        var gap = Any with { Archiving = true, WholeSince = First };
        Assert.Equal(["Before that, a part of the log is missing", "Test restore passed 2 days ago"], Facts(With(gap, Backup(5)) with { Tests = [Test(48, "succeeded")] }));
        // Before what, where it reaches back to nothing?
        Assert.Equal(["Point-in-time recovery is starting again", "No test restore yet"], Facts(With(gap with { Earliest = null }, Backup(5))));
    }

    [Fact]
    public void SaysWhileACopyElsewhereIsStillMissing()
    {
        Assert.DoesNotContain("Not copied elsewhere yet", Facts(With(Plain with { Offsite = false }, Backup(5, offsite: "none"))));
        Assert.Contains("Not copied elsewhere yet", Facts(With(null, Backup(5, offsite: "none"))));
        Assert.DoesNotContain("Not copied elsewhere yet", Facts(With(null, Backup(5, offsite: "none"), Backup(29))));
    }

    // MARK: Trouble

    [Fact]
    public void TroubleLeadsWithItsReasonAndWhatStillHolds()
    {
        var failed = Backup(5, status: "failed", detail: "no space left on device");
        var says = With(null, failed, Backup(29)).Headline(Now);
        Assert.Equal((Tone.Danger, "The last backup failed", "5 hr ago"), (says.Tone, says.Title, says.Aside));
        Assert.StartsWith("The server’s disk is full", says.Trouble!.Reason);
        Assert.Equal([$"The newest good backup is from {Day(29)}."], Facts(With(null, failed, Backup(29))));
        Assert.Equal(["There is no good backup yet."], Facts(With(null, failed)));
        Assert.Equal(["You can still go back to any second since 12 December, 14:03."], Facts(With(Any, failed)));
        var full = With(Any with { Earliest = null }, Backup(5, "base", "failed"));
        Assert.Equal((Tone.Danger, "The last full copy failed"), Says(full));
        Assert.Equal(["There is no good backup yet."], Facts(full));
        // Without point-in-time recovery nobody needs one.
        Assert.Equal("Backed up 5 hr ago", Says(With(null, Backup(4, "base", "failed"), Backup(5))).Item2);
    }

    [Fact]
    public void ItIsOverOnceTheNextOneSucceededAndNotBefore()
    {
        var failed = Backup(29, status: "failed");
        Assert.Empty(With(null, Backup(5), failed).Troubles(Now));
        Assert.Single(With(null, Backup(0, status: "running"), failed).Troubles(Now));
    }

    [Fact]
    public void WhatKeepsDataFromComingBackStandsBeforeWhatKeepsItOnOneServer()
    {
        var all = With(Any with { WalShipping = new(null, "refused") }, Backup(5, offsite: "failed", why: "refused"), Backup(29, copied: 28), Backup(6, "base", "failed")) with { Tests = [Test(3, "failed", "wrong version")] };
        Assert.Equal([TroubleKind.Base, TroubleKind.Test, TroubleKind.Copy], all.Troubles(Now).Select(one => one.Kind));
        var says = all.Headline(Now);
        Assert.Equal("The last full copy failed", says.Title);
        Assert.Equal([(TroubleKind.Test, Ago(3)), (TroubleKind.Copy, Ago(28))], says.More.Select(one => (one.Kind, one.Since!.Value)));
        // One that says when it was copied, or else when it was made.
        Assert.Equal(Ago(29), With(null, Backup(5, offsite: "failed"), Backup(29)).Troubles(Now)[0].Since);
    }

    [Fact]
    public void WhatGoesOnFailingSaysSinceWhen()
    {
        var wal = With(Plain with { WalShipping = new(Ago(4), "connect box:22: i/o timeout") }, Backup(5, copied: 5));
        var says = wal.Headline(Now);
        Assert.Equal(("Copies elsewhere are failing", null, TroubleKind.Log), (says.Title, says.Aside, says.Trouble!.Kind));
        Assert.Equal("The storage does not answer. Check the address, and that it lets this server in.", says.Trouble.Reason);
        Assert.Equal([$"No changes have reached it since {Since(4)}."], Facts(wal));
        // Without a storage there is nothing that could fail.
        Assert.Empty((wal with { Recovery = wal.Recovery! with { Offsite = false } }).Troubles(Now));

        var copies = With(null, Backup(5, offsite: "failed", why: "refused"), Backup(29, copied: 28));
        Assert.Equal(["3 hr ago", $"since {Since(28)}"], (copies with { Tests = [Test(3, "failed")] }).Troubles(Now).Select(one => Loose(one.Time(Now)!)));
        Assert.Equal([$"No backup has reached it since {Since(28)}."], Facts(copies));
        Assert.Equal(["No backup has reached it yet."], Facts(With(null, Backup(5, offsite: "failed"))));
        Assert.Equal("Changes are not being copied", Says(With(Any with { Binlog = new(true, ShippedAt: Ago(2), Error: "connection refused") }, Backup(5))).Item2);
        Assert.Empty(With(Any with { Binlog = new(false, ShippedAt: Ago(2), Error: "connection refused") }, Backup(5)).Troubles(Now));
    }

    [Fact]
    public void AFailedTestNamesTheOneThatPassed()
    {
        string[] Of(params RestoreTest[] tests) => Facts(With(null, Backup(5)) with { Tests = tests });
        Assert.Equal(["One passed 8 days ago."], Of(Test(3, "failed"), Test(192, "succeeded")));
        Assert.Equal(["None has passed yet."], Of(Test(3, "failed")));
        Assert.Equal(["Testing again…"], Of(Test(0, "running"), Test(3, "failed")));
    }

    [Fact]
    public void AFailedRestoreIsNewsForADayAndForAnHourWhereNothingChanged()
    {
        Protection After(string kind, string error, double hours = 0.5) => With(Plain with { Restore = new(kind, Ago(hours), FinishedAt: Ago(hours), Error: error) }, Backup(5));
        var moment = After("moment", "node is offline").Headline(Now);
        Assert.Equal(("The last restore failed", "Its server is offline."), (moment.Title, moment.Trouble!.Reason));
        Assert.Equal(["The database itself was not changed."], Facts(After("moment", "node is offline")));
        const string refused = "pg_dump: error: connection to server at \"h\", port 1 failed: Connection refused";
        Assert.Equal("The last import failed", Says(After("import", refused)).Item2);
        Assert.Equal(["Nothing was changed."], Facts(After("import", refused)));
        Assert.Equal([$"The newest good backup is from {Day(5)}."], Facts(After("import", "ERROR:  syntax error")));
        Assert.Equal("Backed up 5 hr ago", Says(After("import", refused, 2)).Item2);
        Assert.Equal("1 hr ago", After("backup", "out of disk", 1).Headline(Now).Aside);
        Assert.Equal("The last restore failed", Says(After("backup", "out of disk", 23)).Item2);
        Assert.Equal("Backed up 5 hr ago", Says(After("backup", "out of disk", 25)).Item2);
    }

    [Fact]
    public void SaysWhereARestoreEndedThatCouldNotGoUpToItsMoment()
    {
        var early = Any with { Earliest = Ago(60), Restore = new("moment", Ago(1), Ago(2), Ago(1), Short: true, Reached: new(new DateTime(2026, 12, 22, 6, 54, 50, DateTimeKind.Local))) };
        var says = With(early, Backup(5), Backup(29, "base")).Headline(Now);
        Assert.Equal((Tone.Danger, "The last restore ended early", TroubleKind.Gap), (says.Tone, says.Title, says.Trouble!.Kind));
        Assert.Equal("The new database goes only up to today, 06:54:50: a part of the log is missing.", Loose(says.Trouble.Reason));
        Assert.Equal(["From the next full copy on, any second can be reached again."], Facts(With(early, Backup(5), Backup(29, "base"))));
        Assert.Equal([$"Any second since {Loose(BackupWords.Since(BackupWords.Start(Ago(0.49)), Now))} can be reached."], Facts(With(early, Backup(0.5, "base"), Backup(5))));
        Assert.Equal("The new database ends before the moment you chose: a part of the log is missing.", With(early with { Restore = early.Restore! with { Reached = null } }).Troubles(Now)[0].Reason);
    }

    [Fact]
    public void ARestoreLeadsWhileItRuns()
    {
        Protection Doing(string kind, DateTimeOffset? to, double began) => With(Plain with { Restore = new(kind, Ago(began), to) }, Backup(5, status: "failed", detail: "x"));
        var moment = Doing("moment", new(new DateTime(2026, 12, 22, 14, 2, 11, DateTimeKind.Local)), 0.05);
        var says = moment.Headline(Now);
        Assert.Equal((Tone.Warning, true, "Restoring…"), (says.Tone, says.Busy, says.Title));
        Assert.Equal(["A new database, as it was today, 14:02:11", "Started 3 min ago"], Facts(moment));
        // What is wrong besides is still said.
        Assert.Equal(TroubleKind.Backup, Assert.Single(says.More).Kind);
        Assert.Equal([$"The backup from {Day(30)}", "Started just now"], Facts(Doing("backup", Ago(30), 0)));
        Assert.Equal("Importing…", Says(Doing("import", null, 0)).Item2);
        Assert.Equal(["Started just now"], Facts(Doing("import", null, 0)));
    }

    [Fact]
    public void AServerThatDoesNotAnswerIsNeverGreen()
    {
        Protection Off(DateTimeOffset? since, params KeptBackup[] list) => With(Any with { Earliest = Ago(100) }, list) with { Running = false, Away = new("node2", since) };
        // It reaches up to when it was last heard.
        Assert.Equal((Tone.Neutral, $"Can go back to any second from {Since(100)} to {Day(1)}"), Says(Off(Ago(1), Backup(3))));
        Assert.Equal(["node2 does not answer", "No test restore yet"], Facts(Off(Ago(1), Backup(3))));
        // Who may not know when that was still sees the newest backup.
        Assert.Equal((Tone.Neutral, "Backed up 3 hr ago"), Says(Off(null, Backup(3))));
        Assert.Equal(["node2 does not answer", "No test restore yet"], Facts(Off(null, Backup(3))));
        Assert.Equal(["node2 does not answer: nothing can be restored until it does."], Facts(Off(Ago(1), Backup(3, status: "failed", detail: "x"))));
    }

    [Fact]
    public void AReasonIsGivenOnce()
    {
        const string gone = "the database was not running on its server";
        var says = (With(Plain with { Pitr = true }, Backup(1, status: "failed", detail: gone), Backup(2, "base", "failed", gone)) with { Tests = [Test(3, "failed", "the checksum is wrong")] }).Headline(Now);
        Assert.Equal("The database was not running on its server", says.Trouble!.Reason);
        Assert.Equal([(TroubleKind.Base, ""), (TroubleKind.Test, "The checksum is wrong")], says.More.Select(one => (one.Kind, one.Reason)));
    }

    [Fact]
    public void TheSamePageIsNotDrawnAgain()
    {
        var what = With(Any with { WalShipping = new(null, "refused") }, Backup(1, status: "failed"), Backup(5, offsite: "failed")) with { Tests = [Test(3, "failed")] };
        Assert.Equal(what.Headline(Now), what.Headline(Now.AddSeconds(20)));
        Assert.NotEqual(what.Headline(Now), what.Headline(Now.AddHours(1)));
        Assert.NotEqual(what.Headline(Now), (what with { Tests = [] }).Headline(Now));
    }

    // MARK: The list

    [Fact]
    public void ABackupSaysHowBigItIsOrWhyItFailed()
    {
        const string full = "write x: no space left on device", why = "The server’s disk is full. Make room on it, then try again.";
        var all = With(null, Backup(0, status: "running"), Backup(1, status: "failed", detail: full), Backup(2, "base"), Backup(3, status: "failed", detail: full), Backup(4, status: "failed", detail: "odd"), Backup(5, detail: "Two files were busy") with { SizeBytes = 3 * 1024 * 1024 });
        Assert.Equal(["Backing up…", "Failed", "Failed", "Failed", "3 MB"], all.Lines(leads: false).Select(one => one.Value));
        Assert.Equal([Tone.Warning, Tone.Danger, Tone.Danger, Tone.Danger, Tone.Neutral], all.Lines(leads: false).Select(one => one.Tone));
        // Its reason is told once: by a row above that failed for the same, or at the top of the page.
        Assert.Equal([null, why, null, "odd", "Two files were busy"], all.Lines(leads: false).Select(one => one.Note));
        Assert.Equal([null, null, null, "odd", "Two files were busy"], all.Lines(leads: true).Select(one => one.Note));
        Assert.Equal(Tone.Warning, all.Lines(leads: false)[^1].NoteTone);
    }

    [Fact]
    public void OneThatIsOnlyHereSaysSoWhereOthersHaveACopy()
    {
        string?[] Notes(params KeptBackup[] list) => [.. With(null, list).Lines(leads: false).Select(one => one.Note)];
        Assert.Equal([null, null], Notes(Backup(1, offsite: "none"), Backup(2, offsite: "none")));
        Assert.Equal(["On this server only", null], Notes(Backup(1, offsite: "none"), Backup(2)));
        Assert.Equal(["On this server only", "On this server only"], Notes(Backup(1, offsite: "failed"), Backup(2, offsite: "none")));
        Assert.Equal([null, null], Notes(Backup(1, offsite: "pending"), Backup(2)));
    }

    [Theory]
    [InlineData("schedule", null)]
    [InlineData("manual", "Manual")]
    [InlineData("pre-upgrade", "Before an upgrade")]
    [InlineData("pre-import", "Before an import")]
    public void ABackupSaysWhyItWasMade(string trigger, string? why) => Assert.Equal(why, Backup(1, trigger: trigger).Why);

    [Theory]
    [InlineData(28, 1330, null, "28 tables, 1,330 rows")]
    [InlineData(1, 0, "postgres", "1 table")]
    [InlineData(2, 301, "mongo", "2 collections, 301 documents")]
    [InlineData(1, 5, "redis", "5 keys")]
    [InlineData(0, 0, "redis", null)]
    public void ATestRestoreSaysWhatItCountedAsTheEngineCallsIt(int tables, int rows, string? engine, string? says) => Assert.Equal(says, (Test(1, "succeeded") with { Tables = tables, Rows = rows }).Counted(engine));

    // MARK: How it is kept

    private static CanvasService Item(string config, string engine = "postgres", bool any = true) => JsonSerializer.Deserialize(
        $$$"""{"service":{"id":"01a2835f-a319-7ae6-949e-0fb9034254d2","name":"db","kind":"database","database":{"engine":"{{{engine}}}","pointInTimeRecovery":{{{(any ? "true" : "false")}}}}},"config":{{{config}}}}""", Answers.Default.CanvasService)!;

    private static string[] Kept(CanvasService item, RecoveryState? recovery, string? failure = null, bool wide = true) =>
        [.. KeptSetting.Of(item, recovery, failure, Now, wide).Select(one => $"{one.Title}: {one.Value}{(one.Note == null ? "" : $" ({one.Note}{(one.Bad ? "!" : "")})")}")];

    [Fact]
    public void SaysHowADatabaseIsBackedUp()
    {
        var daily = $"Back up: Every day at {Format.Clock(new(2026, 12, 23, 3, 17, 0, TimeSpan.Zero))}";
        Assert.Equal([daily, "Keep for: 14 days", "Point-in-time recovery: The last 7 days", "Test a restore: Every 7 days", "Copies elsewhere: None"],
            Kept(Item("""{"backup":{"schedule":"17 3 * * *","retentionDays":14}}"""), new(Pitr: true, PitrSetting: true, Archiving: true)));
        Assert.Equal([daily, "Keep for: 1 day", "Point-in-time recovery: The last day", "Test a restore: Every day", "Copies elsewhere: Every backup, encrypted"],
            Kept(Item("""{"backup":{"schedule":"17 3 * * *","retentionDays":1,"pitrDays":1,"drillIntervalDays":1}}"""), new(Pitr: true, Offsite: true)));
        // What is not backed up by itself is not tested by itself. A Redis has only its backups.
        Assert.Equal(["Back up: Never", "Keep for: 14 days", "Copies elsewhere: "], Kept(Item("{}", "redis", any: false), null));
        Assert.Equal("Test a restore: Never", Kept(Item("""{"backup":{"schedule":"17 * * * *","drillIntervalDays":-1}}"""), null)[3]);
        Assert.Equal("Test a restore: Every 7 days", Kept(Item("""{"backup":{"schedule":"17 * * * *","drillIntervalDays":0}}"""), null)[3]);
    }

    [Theory]
    [InlineData("""{"backup":{"pitr":false}}""", true, "Off (Turns off with the next deploy)")]
    [InlineData("""{"backup":{"pitr":false}}""", false, "Off")]
    [InlineData("""{"backup":{"pitrDays":30}}""", false, "The last 30 days (Turns on with the next deploy)")]
    [InlineData("""{"backup":{"pitrDays":30}}""", null, "The last 30 days")]
    public void TurningRecoveryOnOrOffWaitsForADeploy(string config, bool? archiving, string says) => Assert.Equal($"Point-in-time recovery: {says}", Kept(Item(config), new(Pitr: true, Archiving: archiving))[2]);

    [Fact]
    public void SaysWhatKeepsADatabaseFromGoingBackToAnySecond()
    {
        Assert.Equal("Point-in-time recovery: Not available (It does not archive its log. A new PostgreSQL does: import this data there.)", Kept(Item("{}"), new(PitrSetting: true))[2]);
        Assert.Equal("Point-in-time recovery: The last 7 days (Servera did not answer!)", Kept(Item("{}"), null, "Servera did not answer")[2]);
        // One that is not meant to is simply off.
        Assert.Equal("Point-in-time recovery: Off", Kept(Item("""{"backup":{"pitr":false}}"""), new(PitrSetting: false))[2]);
        Assert.Equal("Point-in-time recovery: 7 days", Kept(Item("{}"), null, wide: false)[2]);
    }

    [Theory]
    [InlineData("{}", true, true, "As far as backups are kept")]
    [InlineData("{}", true, false, "On")]
    [InlineData("{}", false, true, "Off")]
    [InlineData("""{"deploy":{"startCommand":"mariadbd --log-bin"}}""", false, true, "As far as backups are kept (Turns on with the next deploy)")]
    [InlineData("""{"deploy":{"startCommand":"mariadbd --log-bin"}}""", true, true, "As far as backups are kept")]
    public void MySqlGoesBackAsFarAsItsBackupsAreKept(string config, bool on, bool wide, string says) =>
        Assert.Equal($"Point-in-time recovery: {says}", Kept(Item(config, "mysql"), new(Pitr: on), wide: wide)[2]);

    // MARK: Schedules

    private static string? Next(string schedule, string after = "2026-12-22T15:07:30Z") => Schedule.Next(schedule, DateTimeOffset.Parse(after, System.Globalization.CultureInfo.InvariantCulture))?.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>From a Tuesday on: the cases of the dashboard's <c>cron.test.ts</c>.</summary>
    [Theory]
    [InlineData("* * * * *", "2026-12-22 15:08")]
    [InlineData("*/15 * * * *", "2026-12-22 15:15")]
    [InlineData("7 15 * * *", "2026-12-23 15:07")]
    [InlineData("0 3 * * *", "2026-12-23 03:00")]
    [InlineData("0 3 * * 1", "2026-12-28 03:00")]
    [InlineData("0 0 1 * *", "2027-01-01 00:00")]
    [InlineData("30 6 31 jan,mar *", "2027-01-31 06:30")]
    [InlineData("0 12 29 2 *", "2028-02-29 12:00")]
    [InlineData("0 0 25 * 4", "2026-12-24 00:00")] // Either of a day and a weekday,
    [InlineData("0 0 * * 5", "2026-12-25 00:00")]
    [InlineData("0 0 */2 * 5", "2026-12-23 00:00")]
    [InlineData("0 3 13 * */2", "2026-12-24 03:00")]
    [InlineData("0 9-17/4 * * mon-fri", "2026-12-22 17:00")]
    [InlineData("5,35 2 1 jan,JUL *", "2027-01-01 02:05")]
    [InlineData("30/10 4 * * *", "2026-12-23 04:30")]
    [InlineData("@hourly", "2026-12-22 16:00")]
    [InlineData("@weekly", "2026-12-27 00:00")]
    [InlineData("@Daily", null)]
    [InlineData("0 0 31 2 *", null)] // Never.
    [InlineData("@every 90m", null)] // Only the server reads it.
    [InlineData("0 0 * * 7", null)]
    public void AScheduleSaysWhenItRunsNext(string schedule, string? at) => Assert.Equal(at, Next(schedule));

    [Fact]
    public void ARunIsNeverTheOneThatRunsNow()
    {
        Assert.Equal("2026-12-23 15:15", Next("15 15 * * *", "2026-12-22T15:15:00Z"));
        Assert.Equal("2026-12-28 09:00", Next("0 9-17/4 * * mon-fri", "2026-12-25T17:00:00Z"));
        // By UTC, wherever it is asked.
        Assert.Equal("2026-12-22 00:30", Next("30 0 * * *", "2026-12-22T01:10:00+02:00"));
        Assert.Equal("2026-12-21 23:30", Next("30 23 * * *", "2026-12-22T01:10:00+02:00"));
    }

    [Theory]
    [InlineData(" 17 */6 * * * ", "Every 6 hours")]
    [InlineData("17 * * * *", "Every hour")]
    [InlineData("0 3 * * 1", "Mondays at 03:00 UTC")]
    [InlineData("@daily", "Daily at 00:00 UTC")]
    [InlineData("30 1,13 * * 1-5", "30 1,13 * * 1-5 UTC")]
    [InlineData(null, "Never")]
    public void AScheduleOfOnesOwnIsSaidAsTheDashboardDoes(string? schedule, string says) => Assert.Equal(says, BackupWords.Schedule(schedule, Now));

    [Theory]
    [InlineData(22, "at 18:00")]
    [InlineData(23, "tomorrow at 18:00")]
    [InlineData(24, "on 24 December at 18:00")]
    public void WhatIsAheadIsSaidByItsDay(int day, string says) => Assert.Equal(says, BackupWords.Ahead(new(new DateTime(2026, 12, day, 18, 0, 0, DateTimeKind.Local)), Now));

    // MARK: The answers

    [Fact]
    public async Task AsksForWhatIsKeptOfADatabase()
    {
        var asked = new List<string>();
        using var http = new HttpClient(new Said(uri =>
        {
            asked.Add(uri.PathAndQuery);
            return uri.AbsolutePath switch
            {
                "/services/01a2835f-a319-7ae6-949e-0fb9034254d2/backups" => (HttpStatusCode.OK, """[{"id":"1","kind":"logical","status":"succeeded","statusDetail":"","trigger":"schedule","sizeBytes":50331648,"createdAt":"2026-12-22T00:21:17.411Z","finishedAt":null,"offsiteStatus":"none","offsiteAt":null}]"""),
                "/services/01a2835f-a319-7ae6-949e-0fb9034254d2/recovery" => (HttpStatusCode.OK, """{"pitr":true,"earliest":null,"walShipping":null,"offsite":false,"binlog":{"enabled":true,"latest":null,"shippedAt":"2026-12-22T00:21:17Z"},"restore":{"kind":"moment","to":"2026-12-22T00:00:00Z","startedAt":"2026-12-22T00:21:17Z","short":true}}"""),
                "/nodes" => (HttpStatusCode.OK, """[{"id":"01a2507e-bb15-7ac7-9ed5-ea6dea717b74","name":"fsn1-a","lastSeenAt":"2026-12-22T02:21:13Z"}]"""),
                _ => (HttpStatusCode.Conflict, """{"error":"the service isn't a database"}"""),
            };
        }))
        { BaseAddress = new("http://servera.test") };
        var source = new BackupSource(http, new("01a2835f-a319-7ae6-949e-0fb9034254d2"), new("01a2835f-8abb-71c3-90ee-8fac8151cd1e"));
        var one = Assert.Single(await source.Backups(TestContext.Current.CancellationToken));
        Assert.Equal((true, true, 50331648.0, null), (one.Good, one.Own, one.SizeBytes, one.FinishedAt));
        var recovery = await source.Recovery(TestContext.Current.CancellationToken);
        Assert.Equal((true, null, false, "moment", true), (recovery.Pitr, recovery.Earliest, recovery.Offsite, recovery.Restore!.Kind, recovery.Restore.Short));
        Assert.NotNull(recovery.Binlog!.ShippedAt);
        Assert.Equal("fsn1-a", (await source.Server(new("01a2507e-bb15-7ac7-9ed5-ea6dea717b74"), TestContext.Current.CancellationToken))?.Name);
        Assert.Null(await source.Server(Guid.Empty, TestContext.Current.CancellationToken));
        var unread = await Assert.ThrowsAsync<LogUnread>(() => source.Tests(TestContext.Current.CancellationToken));
        Assert.Equal("The service isn’t a database", Sentences.Of(unread.Message));
        Assert.Equal("/services/01a2835f-a319-7ae6-949e-0fb9034254d2/backups/drills?environment=01a2835f-8abb-71c3-90ee-8fac8151cd1e", asked[^1]);
    }

    private sealed class Said(Func<Uri, (HttpStatusCode, string)> say) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var (code, text) = say(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(text, Encoding.UTF8, "application/json") });
        }
    }
}
