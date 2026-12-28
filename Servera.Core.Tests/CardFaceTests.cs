using System.Text.Json;
using Servera.Core.Map;
using Servera.Core.Model;

namespace Servera.Core.Tests;

public class CardFaceTests
{
    private static CardFace Face(string rest, string service = """ "kind":"app" """) => CardFace.Of(JsonSerializer.Deserialize(
        $$"""{"service":{"id":"01a2835f-a319-7ae6-949e-0fb9034254d2","name":"api",{{service}}},{{rest}}}""", Answers.Default.CanvasService)!);

    /// <summary>The first of these there is: at work, wrong, needs someone, waits for a deploy, how it is reached.</summary>
    [Theory]
    [InlineData(""" "state":{"is":"online"} """, null, null)]
    [InlineData(""" "state":{"is":"online"},"domains":[{"hostname":"a.example"}] """, "a.example", LineTone.Quiet)]
    [InlineData(""" "state":{"is":"online","doing":"building"},"settingsChanged":true """, "Building", LineTone.Work)]
    [InlineData(""" "state":{"is":"down"},"domains":[{"hostname":"a.example"}] """, "Down", LineTone.Danger)]
    [InlineData(""" "state":{"is":"online","lastFailed":true} """, "Last deployment failed", LineTone.Danger)]
    [InlineData(""" "state":{"is":"online","lastFailed":true,"lastHeld":true} """, "Last deployment was held back", LineTone.Warning)]
    [InlineData(""" "state":{"is":"online"},"attention":[{"title":"Later","idea":true},{"title":"See to it"}] """, "See to it", LineTone.Warning)]
    [InlineData(""" "state":{"is":"online"},"attention":[{"title":"See to it"},{"title":"Its tables are gone","broken":true}] """, "Its tables are gone", LineTone.Danger)]
    [InlineData(""" "state":{"is":"online"},"attention":[{"title":"Later","idea":true}],"settingsChanged":true """, "1 change", LineTone.Change)]
    [InlineData(""" "state":{"is":"online"},"settingsChanged":true,"variablesChanged":true,"changes":5 """, "5 changes", LineTone.Change)]
    [InlineData(""" "state":{"is":"asleep"},"domains":[{"hostname":"a.example"}] """, "Asleep", LineTone.Quiet)]
    [InlineData(""" "state":{"is":"unknown"},"settingsChanged":true """, "Cannot reach", LineTone.Quiet)]
    [InlineData(""" "deployment":null """, "Not deployed", LineTone.Quiet)]
    public void ACardSaysOneThing(string rest, string? says, LineTone? tone)
    {
        var line = Face(rest).Line;
        Assert.Equal((says, tone), (line?.Text, line?.Tone));
    }

    [Fact]
    public void AnAddressThatWorksComesBeforeOneThatDoesNot()
    {
        Assert.Equal("own.example", Face(""" "state":{"is":"online"},"domains":[{"hostname":"*.all.example","kind":"custom","dns":{"state":"live"}},{"hostname":"new.example","kind":"custom","dns":{"state":"wrong"}},{"hostname":"made.example","kind":"generated","dns":{"state":"local"}},{"hostname":"own.example","kind":"custom","dns":{"state":"live"}}] """).Line!.Text);
    }

    [Theory]
    [InlineData(""" "kind":"database","template":"postgres" """, "image", "servera/postgres:17", CardMark.Postgres)]
    [InlineData(""" "kind":"database","template":"clickhouse" """, "image2", null, CardMark.Database)]
    [InlineData(""" "kind":"bucket" """, "image", "minio", CardMark.Bucket)]
    [InlineData(""" "kind":"app" """, "image", "bitnami/redis:8", CardMark.Redis)]
    [InlineData(""" "kind":"app" """, "image", "busybox", CardMark.Docker)]
    [InlineData(""" "kind":"app" """, "code", null, CardMark.Code)]
    [InlineData(""" "kind":"app" """, "repo", null, CardMark.Repository)]
    [InlineData(""" "kind":"app" """, "", null, CardMark.Box)]
    public void ItsMarkSaysWhatItIs(string service, string type, string? image, CardMark mark) =>
        Assert.Equal(mark, Face($$""" "config":{"source":{"image":{{JsonSerializer.Serialize(image)}},"type":"{{type}}" } } """, service).Mark);

    [Fact]
    public void WordsAreTheOnesEveryAppUses()
    {
        foreach (var one in Shared.Words.Cases("service")) Assert.Equal(one.Value.GetProperty("label").GetString(), Words.Service(one.Name).Label);
        foreach (var one in Shared.Words.Cases("deployment")) Assert.Equal(one.Value.GetProperty("label").GetString(), Words.Deployment(one.Name).Label);
        Assert.Equal(new Word("something new", Tone.Neutral), Words.Service("something new"));
    }

    [Fact]
    public void AColourCanDependOnWhatItLiesOn()
    {
        Assert.Equal(0xFF19191Bu, DesignTokens.Color("surface", dark: true));
        Assert.Equal(0xFF202022u, DesignTokens.Color("surface", dark: true, Ground.Pane));
        Assert.Equal(0xFF248A3Du, DesignTokens.Color("success", dark: false, Ground.Over));
    }
}
