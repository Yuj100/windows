using System.Net.Http.Json;
using Servera.Core.Map;
using Servera.Core.Model;

namespace Servera;

/// <summary>Asks the demo as an installation is asked.</summary>
internal sealed class DemoClient
{
    private readonly HttpClient _http = new(new DemoHandler(new Demo(typeof(DemoClient).Assembly.GetManifestResourceStream("demo.json")!))) { BaseAddress = new(Demo.Address, "/api/v1/") };

    /// <param name="services">So many services instead of the project's own.</param>
    public async Task<MapScene> Scene(string project, int? services = null)
    {
        var projects = await _http.GetFromJsonAsync("projects", Answers.Default.IReadOnlyListProjectSummary) ?? [];
        var open = projects.FirstOrDefault(one => one.Name == project) ?? projects[0];
        var environment = open.Environments![0].Id;
        var canvas = await _http.GetFromJsonAsync($"projects/{open.Id}/canvas?environment={environment}", Answers.Default.Canvas);
        var observed = await _http.GetFromJsonAsync($"projects/{open.Id}/observability?environment={environment}&metric=requests&since=1h", Answers.Default.Observed);
        var pulses = MapScene.Pulses(observed);
#if DEBUG || MEASURE
        if (services is { } count) return Map.ManyServices.Scene(canvas!, pulses, count);
#endif
        return new MapScene(canvas!, pulses);
    }
}
