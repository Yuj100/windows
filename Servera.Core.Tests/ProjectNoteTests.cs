using System.Text.Json;
using Servera.Core.Model;

namespace Servera.Core.Tests;

/// <summary>The cases of the dashboard's <c>projectNote.test.ts</c>, and the order projects stand in.</summary>
public class ProjectNoteTests
{
    private static string Environment(string name = "production", int services = 3, int running = 3, int failing = 0, int deploying = 0, bool preview = false) =>
        $$"""{"id":"{{Guid.NewGuid()}}","name":"{{name}}","services":{{services}},"running":{{running}},"failing":{{failing}},"deploying":{{deploying}},"preview":{{(preview ? "true" : "false")}} }""";

    private static string Service(string name, string status = "active", string state = "online") =>
        $$"""{"id":"{{Guid.NewGuid()}}","name":"{{name}}","kind":"app","template":"","icon":"","sourceType":"image","status":"{{status}}","state":{"is":"{{state}}"} }""";

    private static ProjectSummary Project(string name, string[] environments, string[] services, string more = "") => JsonSerializer.Deserialize(
        $$"""[{"id":"{{Guid.NewGuid()}}","name":"{{name}}","services":0,"running":0,"failing":0,"deploying":0,"environments":[{{string.Join(',', environments)}}],"preview":[{{string.Join(',', services)}}]{{more}}}]""",
        Answers.Default.IReadOnlyListProjectSummary)![0];

    private static ProjectNote Note(string[] environments, params string[]? services) =>
        ProjectNote.Of(Project("p", environments, services is { Length: > 0 } ? services : [Service("api"), Service("web"), Service("db")]));

    [Fact]
    public void HasNoWordsWhenWellOrNothingWasMeantToRun()
    {
        Assert.Equal(new(Tone.Success, "Online", null, "Online"), Note([Environment()]));
        Assert.Equal(new(Tone.Neutral, "Stopped", null, "Stopped"), Note([Environment(running: 0)]));
        Assert.Equal(new(Tone.Neutral, "Not deployed", null, "Not deployed"), Note([Environment(running: 0)], Service("api", "", "none")));
        Assert.Equal(new(Tone.Neutral, "Empty", null, "Empty"), ProjectNote.Of(Project("p", [Environment(services: 0, running: 0)], [])));
    }

    [Fact]
    public void SaysTroubleInAWord()
    {
        Assert.Equal(new(Tone.Danger, "Down", "Down", "api is down"), Note([Environment(running: 2, failing: 1)], Service("api", "crashed", "down"), Service("db")));
        Assert.Equal("2 are down", Note([Environment(running: 1, failing: 2)]).Whole);
        Assert.Equal(new(Tone.Warning, "Deploying", "Deploying", "cms is deploying", true), Note([Environment(deploying: 1)], Service("cms", "building")));
    }

    [Fact]
    public void NamesAnEnvironmentTheCardDoesNotDraw()
    {
        var note = Note([Environment(), Environment("staging", running: 2, failing: 1)], Service("api", "crashed", "down"));
        Assert.Equal(("Down in staging", "1 service is down in staging"), (note.Text, note.Whole));
    }

    [Fact]
    public void IsNotGreenWhileAPartDoesNotRun()
    {
        Assert.Equal(new(Tone.Neutral, "2 of 3 online", "2 of 3 online", "2 of 3 online"), Note([Environment(running: 2)]));
        Assert.Equal(new(Tone.Neutral, "Cannot reach", "Cannot reach", "Cannot reach, 2 of 3 online"), Note([Environment(running: 2)], Service("api", "active", "unknown")));
    }

    [Fact]
    public void DoesNotCountAPreview() => Assert.Equal(Tone.Success, Note([Environment(), Environment("pr-12", running: 0, failing: 3, preview: true)]).Tone);

    [Fact]
    public void HoldsItsOrder()
    {
        ProjectSummary a = Project("a", [], [], ""","updatedAt":"2026-12-01T10:00:00Z" """), b = Project("b", [], [], ""","updatedAt":"2026-12-02T10:00:00Z" """);
        var star = Project("star", [], [], ""","favorite":true """);
        // Its service was deployed after it was made.
        var used = Project("used", [], [$$"""{"id":"{{Guid.NewGuid()}}","name":"x","kind":"app","at":"2026-12-03T10:00:00Z"}"""], ""","updatedAt":"2026-11-01T10:00:00Z" """);
        ProjectSummary[] all = [a, b, star, used];
        Assert.Equal(["star", "used", "b", "a"], all.ByUse().Select(one => one.Name));
        Assert.Equal(["star", "used", "b", "a"], all.Held([]).Select(one => one.Name));
        Assert.Equal(["star", "a", "b", "used"], all.Held([a.Id, b.Id]).Select(one => one.Name));
    }

    /// <summary>An installation from before the server said how a service is leaves it to its newest deployment.</summary>
    [Theory]
    [InlineData("active", "Online")]
    [InlineData("crashed", "Down")]
    [InlineData("removed", "Stopped")]
    [InlineData("building", "Building")]
    [InlineData("", "Not deployed")]
    public void AnOlderInstallationsServicesHaveAWordToo(string status, string word) =>
        Assert.Equal(word, Project("p", [], [$$"""{"id":"{{Guid.NewGuid()}}","name":"x","kind":"app","status":"{{status}}"}"""]).Preview![0].Word.Label);
}
