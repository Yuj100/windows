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

    [Fact]
    public void AServiceHasAnAddressToo()
    {
        var at = new Place(Project: Project, Service: Other);
        Assert.Equal(at, Place.Of($"{At}?service={Other}"));
        Assert.Equal(at with { Environment = Project, ServicePlace = ServicePlace.Logs }, Place.Of($"{At}?env={Project}&service={Other}&tab=logs"));
        // By the names of earlier versions, and by what is open in it.
        Assert.Equal(at with { ServicePlace = ServicePlace.Deployments, Deployment = Project }, Place.Of($"{At}?service={Other}&deployment={Project}"));
        Assert.Null(Place.Of($"{At}?service={Other}&tab=logs&deployment={Project}")!.Deployment);
        foreach (var (rest, place) in new[] { ("tab=metrics", ServicePlace.Overview), ("tab=database", ServicePlace.Data), ("tab=new", ServicePlace.Overview), ("deployment=1", ServicePlace.Deployments), ("section=scale", ServicePlace.Settings), ("tab=logs&section=scale", ServicePlace.Logs) })
        {
            Assert.Equal(place, Place.Of($"{At}?service={Other}&{rest}")!.ServicePlace);
        }
        // An alert names the service it is about, and leads to the project's health.
        Assert.Equal(new Place(Project: Project, Environment: Other, ProjectPlace: ProjectPlace.Health), Place.Of($"{At}/health?env={Other}&service={Other}"));
        foreach (var name in new[] { "logs", "settings" }) Assert.Null(Place.Of($"{At}/{name}?service={Other}&tab=logs")!.Service);
        // Without a service it is the project's.
        Assert.Equal(new Place(Project: Project), Place.Of($"{At}?tab=logs&service=api"));
        foreach (var place in Enum.GetValues<ServicePlace>()) Assert.Equal(place, Place.Named(place.ToString().ToLowerInvariant()));
    }

    [Fact]
    public void AProjectAndItsServicesCanBeCalledByTheirNames()
    {
        var api = new ServicePreview(Other, "api", "app", null, null, null, null, null, null, null, null, null, null);
        var known = new[] { new ProjectSummary(Project, "my shop", null, null, null, 1, 1, 0, 0, null, new[] { api }, null) };
        Assert.Equal(new Place(Project: Project, ProjectPlace: ProjectPlace.Logs), Place.Of("/projects/my%20shop/logs", known));
        Assert.Equal(new Place(Project: Project, Service: Other, ServicePlace: ServicePlace.Logs), Place.Of("/projects/my shop?service=api&tab=logs", known));
        Assert.Equal(new Place(Project: Project), Place.Of("/projects/my shop?service=web", known));
        Assert.Null(Place.Of("/projects/other", known));
    }

    /// <summary>From a page of a service to its project, whatever word of it is open, and from there to all of them.</summary>
    [Fact]
    public void FartherLeadsOutOfAService()
    {
        var route = new Route();
        route.Start(new(Project: Project, Environment: Other, ProjectPlace: ProjectPlace.Logs));
        Assert.False(route.CanGoBack);
        route.OpenService(Other, ServicePlace.Deployments);
        Assert.Equal((ProjectPlace.Services, Other, Other), (route.Place.ProjectPlace, route.Place.Service!.Value, route.Place.Environment!.Value));
        route.Farther();
        Assert.Equal((Project, Other, null), (route.Place.Project!.Value, route.Place.Environment!.Value, route.Place.Service));
        route.Farther();
        Assert.Equal((null, null), (route.Place.Project, route.Place.Farther));
        // The mark leads to every project at once.
        route.Back();
        route.Back();
        route.Home();
        Assert.Equal((null, null), (route.Place.Project, route.Place.Service));
    }

    /// <summary>A deployment is a step closer than the list of them, which any other way leaves.</summary>
    [Fact]
    public void ADeploymentLeadsBackToAllOfThem()
    {
        var route = new Route(new(Project: Project, Service: Other));
        route.OpenDeployment(Project);
        Assert.Equal((ServicePlace.Deployments, (Guid?)Project), (route.Place.ServicePlace, route.Place.Deployment));
        Assert.Null(route.Place.LeaveService().Deployment);
        Assert.Equal((ServicePlace.Logs, (Guid?)null, (Guid?)Other), (route.Place.In(ServicePlace.Logs).ServicePlace, route.Place.In(ServicePlace.Logs).Deployment, route.Place.Service));
        route.Farther();
        Assert.Equal((ServicePlace.Deployments, (Guid?)null, (Guid?)Other), (route.Place.ServicePlace, route.Place.Deployment, route.Place.Service));
        route.Back();
        route.OpenService(Project);
        Assert.Null(route.Place.Deployment);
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
