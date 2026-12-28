using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Servera.Core.Map;
using Servera.Core.Model;

namespace Servera.Core.Tests;

public class DemoTests
{
    private const string Storefront = "projects/01a2835f-8abb-71ae-ba42-734f77c3e087";
    private const string Production = "environment=01a2835f-8abb-71c3-90ee-8fac8151cd1e";

    private static readonly Demo Recorded = new(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "demo.json")));
    private static readonly HttpClient Client = new(new DemoHandler(Recorded)) { BaseAddress = new(Demo.Address, "/api/v1/") };

    [Fact]
    public async Task AProjectsMapIsAnsweredWithoutAServer()
    {
        var projects = await Client.GetFromJsonAsync("projects", Answers.Default.IReadOnlyListProjectSummary, TestContext.Current.CancellationToken);
        Assert.Equal(["docs", "analytics", "storefront"], projects!.Select(one => one.Name));

        var canvas = await Client.GetFromJsonAsync($"{Storefront}/canvas?{Production}", Answers.Default.Canvas, TestContext.Current.CancellationToken);
        var observed = await Client.GetFromJsonAsync($"{Storefront}/observability?metric=requests&since=1h&{Production}", Answers.Default.Observed, TestContext.Current.CancellationToken);
        var scene = new MapScene(canvas!, MapScene.Pulses(observed));

        Assert.Equal(["api", "postgres", "redis", "web", "worker"], scene.Cards.Select(card => card.Face.Name).Order());
        Assert.Equal(3, scene.Links.Count);
        var web = scene.Cards.Single(card => card.Face.Name == "web");
        Assert.Equal((CardMark.Nginx, "web-storefront.acme.example", LineTone.Quiet), (web.Face.Mark, web.Face.Line!.Text, web.Face.Line.Tone));
        Assert.Equal("web, Online, web-storefront.acme.example", web.Face.Spoken);
        Assert.Equal(1, MapScene.Smooth(web.Face.Pulse!).Max());
        var postgres = scene.Cards.Single(card => card.Face.Name == "postgres");
        Assert.Equal((CardMark.Postgres, null, "postgres-volume", 113), (postgres.Face.Mark, postgres.Face.Line, postgres.Face.Disk, postgres.Box.Height));
        Assert.Equal(CardMark.Docker, scene.Cards.Single(card => card.Face.Name == "worker").Face.Mark);
        Assert.Same(web, scene.Hit(new(200, 40)));
        Assert.Null(scene.Hit(new(-10, 40)));
    }

    [Fact]
    public async Task IdsMayHaveCapitalsAndAnotherTimeRangeGetsTheClosest()
    {
        async Task<string> Get(string address) => await Client.GetStringAsync(address, TestContext.Current.CancellationToken);
        Assert.Equal(JsonDocument.Parse(await Get($"{Storefront}/canvas?{Production}")).RootElement.GetProperty("services").GetArrayLength(),
            JsonDocument.Parse(await Get($"{Storefront.ToUpperInvariant().Replace("PROJECTS", "projects")}/canvas?{Production.ToUpperInvariant().Replace("ENVIRONMENT", "environment")}")).RootElement.GetProperty("services").GetArrayLength());
        // Three days were not recorded; what was asked for otherwise still counts.
        var closest = JsonDocument.Parse(await Get($"{Storefront}/observability?metric=requests&since=3d&{Production}")).RootElement;
        Assert.Equal("requests", closest.GetProperty("metric").GetString());
    }

    [Fact]
    public async Task NothingInItChanges()
    {
        var answer = await Client.PostAsync($"{Storefront}/arrange", null, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, answer.StatusCode);
        Assert.Equal(Demo.Refusal, JsonDocument.Parse(await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement.GetProperty("error").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync("nowhere", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public void EveryTimeIsAsFarInThePastAsWhenItWasRecorded()
    {
        static DateTimeOffset Created(Demo.Answer? answer) => JsonDocument.Parse(answer!.Body!).RootElement[0].GetProperty("createdAt").GetDateTimeOffset();
        var recordedAt = DateTimeOffset.Parse("2026-12-22T02:21:17Z", System.Globalization.CultureInfo.InvariantCulture);
        var address = new Uri(Demo.Address, "/api/v1/projects");
        var then = Created(Recorded.Get(address, recordedAt));
        Assert.Equal(DateTimeOffset.Parse("2026-12-22T01:31:05.295Z", System.Globalization.CultureInfo.InvariantCulture), then);
        Assert.Equal(then.AddDays(40), Created(Recorded.Get(address, recordedAt.AddDays(40))));
    }
}
