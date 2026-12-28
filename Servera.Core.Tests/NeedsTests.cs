using System.Text.Json;
using Servera.Core.Model;

namespace Servera.Core.Tests;

/// <summary>The list of what needs someone, as an installation sends it.</summary>
public class NeedsTests
{
    private static readonly DateTimeOffset Now = new(new DateTime(2026, 12, 28, 15, 0, 0, DateTimeKind.Local));

    private static string Row(string id, string rank = "broken", string more = "") =>
        $$"""{"id":"{{id}}","rank":"{{rank}}","title":"{{id}} is down","snoozable":false,"action":{"label":"View Logs","url":"/projects"}{{more}}}""";

    private static NeedsList List(params string[] rows) => NeedsList.Read($$"""{"state":"needs","count":{{rows.Length}},"facts":[],"rows":[{{string.Join(',', rows)}}]}""");

    [Fact]
    public void SaysHowEverythingIs()
    {
        Assert.Equal(new Word("1 needs you", Tone.Danger), List(Row("api")).Word);
        Assert.Equal(new Word("2 need you", Tone.Warning), List(Row("a", "waiting"), Row("b", "waiting")).Word);
        Assert.Equal(new Word("All fine", Tone.Success), NeedsList.Read("""{"state":"fine","count":0,"rows":[]}""").Word);
        Assert.Equal(new Word("Cannot check", Tone.Neutral), NeedsList.Read("""{"state":"something newer","count":0,"rows":[]}""").Word);
    }

    /// <summary>A row it cannot read, of a newer server, does not hide the trouble in the others.</summary>
    [Fact]
    public void OneBadRowDoesNotHideTheOthers()
    {
        var list = NeedsList.Read($$"""
            {"state":"needs","count":3,"checkedAt":"soon","facts":[{"id":"x"},{"id":"services","text":"All online","fresh":true}],
             "rows":[{"id":"odd","rank":"broken","title":"No action"},{{Row("api", more: ""","projectId":"x" """)}},"?"]}
            """);
        Assert.Equal(["api"], list.Rows.Select(one => one.Id));
        Assert.Null(list.Rows[0].ProjectId);
        Assert.Equal(["services"], list.Facts.Select(one => one.Id));
        Assert.Equal(3, list.Count);
    }

    /// <summary>An answer that is no list at all is a failure, and not "All fine".</summary>
    [Theory]
    [InlineData("""{"state":"needs","count":1,"facts":[],"rows":{}}""")]
    [InlineData("""{"error":"no"}""")]
    [InlineData("[]")]
    public void NoListIsAFailure(string answer) => Assert.ThrowsAny<JsonException>(() => NeedsList.Read(answer));

    [Fact]
    public void WhatIsBrokenComesFirstAndTheOpenProjectBeforeTheOthers()
    {
        var project = Guid.NewGuid();
        var own = $$""","projectId":"{{project}}","where":"shop · staging","detail":"It ended with 1." """;
        var list = List(Row("later", "idea"), Row("waits", "waiting"), Row("other"), Row("own", more: own));
        Assert.Equal(["own", "other", "waits"], list.Troubles(project).Select(one => one.Id));
        Assert.Equal(["other", "own", "waits"], list.Troubles(null).Select(one => one.Id));
        Assert.Null(list.Idea);
        Assert.Equal("It ended with 1 ·\u00A0staging", list.Rows[3].Quiet(project));
        Assert.Equal("It ended with 1 ·\u00A0shop · staging", list.Rows[3].Quiet(null));
        Assert.Equal(new Place(), list.Rows[0].Action.Leads);
    }

    [Fact]
    public void AFactThatIsTooOldSaysWhenItWasSeen()
    {
        var list = NeedsList.Read($$"""
            {"state":"fine","count":0,"rows":[{{Row("copy", "idea")}}],"facts":[
             {"id":"services","text":"All online","fresh":true,"at":"2026-12-22T02:20:41Z"},{"id":"requests","text":"Many","fresh":true},
             {"id":"disks","text":"Every disk has room","fresh":false,"at":"{{Now.AddHours(-3).UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}}"}]}
            """);
        Assert.Equal(["All online", "Every disk has room, last seen 3 hr ago"], list.Proof.Select(one => one.Says(Now)));
        Assert.Equal("copy", list.Idea!.Id);
    }

    /// <summary>Tables that disappeared are one event, and its sentence says when.</summary>
    [Theory]
    [InlineData(0, false, "at\u00A014:02")]
    [InlineData(0, true, "around\u00A014:02")]
    [InlineData(1, false, "yesterday at\u00A014:02")]
    [InlineData(16, false, "on 12 December at\u00A014:02")]
    [InlineData(381, false, "on 12 December 2025 at\u00A014:02")]
    public void OneEventSaysWhen(int daysAgo, bool about, string when)
    {
        var at = new DateTimeOffset(Now.LocalDateTime.Date.AddDays(-daysAgo).AddHours(14).AddMinutes(2));
        var list = List(Row("db", more: $$""","at":"{{at.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}}","atAbout":{{(about ? "true" : "false")}} """));
        Assert.Equal($"db is down {when}", list.Rows[0].Says(Now));
    }
}
