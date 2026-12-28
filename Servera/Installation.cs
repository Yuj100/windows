using System.Net.Http.Json;
using Servera.Core.Map;
using Servera.Core.Model;

namespace Servera;

/// <summary>What every page of an installation shares. For now it is the demo, which is asked as an installation is.</summary>
internal sealed class Installation
{
    private readonly HttpClient _http = new(new DemoHandler(new Demo(typeof(Installation).Assembly.GetManifestResourceStream("demo.json")!))) { BaseAddress = new(Demo.Address, "/api/v1/") };

    /// <summary>Every project the person can see.</summary>
    public IReadOnlyList<ProjectSummary> Projects { get; private set; } = [];
    /// <summary>What needs someone, or null until it is known.</summary>
    public NeedsList? Needs { get; private set; }
    public Me? Me { get; private set; }

    public ProjectSummary? Project(Guid? id) => Projects.FirstOrDefault(one => one.Id == id);

    public async Task Load()
    {
        Projects = await _http.GetFromJsonAsync("projects", Answers.Default.IReadOnlyListProjectSummary) ?? [];
        Me = await _http.GetFromJsonAsync("me", Answers.Default.Me);
        Needs = NeedsList.Read(await _http.GetStringAsync("needs"));
    }

    /// <param name="environment">Without one, the one the project opens with.</param>
    /// <param name="services">So many services instead of the project's own.</param>
    public async Task<MapScene> Scene(ProjectSummary project, Guid? environment, int? services = null)
    {
        environment ??= project.Environments?.FirstOrDefault()?.Id;
        var canvas = await _http.GetFromJsonAsync($"projects/{project.Id}/canvas?environment={environment}", Answers.Default.Canvas);
        var observed = await _http.GetFromJsonAsync($"projects/{project.Id}/observability?environment={environment}&metric=requests&since=1h", Answers.Default.Observed);
        var pulses = MapScene.Pulses(observed);
#if DEBUG || MEASURE
        if (services is { } count) return Map.ManyServices.Scene(canvas!, pulses, count);
#endif
        return new MapScene(canvas!, pulses);
    }
}
