using Servera.Core.Model;

namespace Servera.Core.Tests;

/// <summary>Where an address leads, by its names of today and of earlier versions, and the way back from there.</summary>
public class PlaceTests
{
    private static readonly Guid Project = Guid.NewGuid(), Other = Guid.NewGuid();
    private static readonly string At = $"/projects/{Project}";

    [Fact]
    public void AnAddressLeadsToItsPlace()
    {
        foreach (var address in new[] { "/", "https://servera.example.com", "/projects" }) Assert.Equal(new Place(), Place.Of(address));
        foreach (var address in new[] { "/servers", "/nodes", $"/servers/{Other}" }) Assert.Equal(new Place(HomePlace.Servers), Place.Of(address));
        foreach (var address in new[] { "/settings", "/settings/backups", "/agents" }) Assert.Equal(new Place(HomePlace.Settings), Place.Of(address));
        Assert.Equal(new Place(Project: Project), Place.Of(At));
        Assert.Equal(new Place(Project: Project, Environment: Other), Place.Of($"{At}?tab=logs&env={Other}"));
        Assert.Equal(ProjectPlace.Logs, Place.Of($"{At}/logs?q=timeout")!.ProjectPlace);
        foreach (var name in new[] { "health", "observability" }) Assert.Equal(ProjectPlace.Health, Place.Of($"{At}/{name}")!.ProjectPlace);
        Assert.Equal(ProjectPlace.Settings, Place.Of($"{At}/settings/general#tokens")!.ProjectPlace);
    }

    [Theory]
    [InlineData("/nothing")]
    [InlineData("/projects/shop")]
    [InlineData("/login")]
    [InlineData("http://")]
    public void OthersLeadNowhere(string address) => Assert.Null(Place.Of(address));

    /// <summary>Back undoes any step, whatever it was; farther is where a thing belongs.</summary>
    [Fact]
    public void BackAndForwardUndoAnyStep()
    {
        var route = new Route();
        var steps = 0;
        route.Changed += _ => steps++;
        Assert.False(route.CanGoBack || route.CanGoForward);
        route.Home(HomePlace.Settings);
        route.Open(Project, ProjectPlace.Logs);
        route.Go(route.Place with { Environment = Other });
        route.Go(route.Place);
        Assert.Equal(3, steps);
        var deep = route.Place;
        route.Back();
        Assert.Equal((Project, null), (route.Place.Project, route.Place.Environment));
        route.Back();
        Assert.Equal(new Place(HomePlace.Settings), route.Place);
        route.Forward();
        route.Forward();
        Assert.Equal(deep, route.Place);
        Assert.False(route.CanGoForward);
        route.Farther();
        Assert.Equal((HomePlace.Projects, null, null), (route.Place.Home, route.Place.Project, route.Place.Environment));
        route.Farther();
        Assert.Null(route.Place.Farther);
        // Another way from here: what was ahead is over.
        route.Back();
        route.Home(HomePlace.Servers);
        Assert.False(route.CanGoForward);
    }

    [Fact]
    public void TheWaysOfALongDayAreNotAllKept()
    {
        var route = new Route();
        for (var i = 0; i < 100; i++) route.Open(Guid.NewGuid());
        var back = 0;
        for (; route.CanGoBack; back++) route.Back();
        Assert.Equal(60, back);
    }
}
