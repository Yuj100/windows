namespace Servera.Core.Model;

/// <summary>The words in the bar while no project is open.</summary>
public enum HomePlace { Projects, Servers, Settings }

/// <summary>The words in the bar inside a project.</summary>
public enum ProjectPlace { Services, Logs, Health, Settings }

/// <summary>
/// Where a window is, the same in the dashboard and every app: every project, or one of them. So a window, a link and a row
/// of what needs someone all say it the same way.
/// </summary>
/// <param name="Environment">The environment in view; without one, the one a project opens with.</param>
public sealed record Place(HomePlace Home = HomePlace.Projects, Guid? Project = null, Guid? Environment = null, ProjectPlace ProjectPlace = ProjectPlace.Services)
{
    /// <summary>One step back, from a project to every project. Null where there is nowhere further back.</summary>
    public Place? Farther => Project == null ? null : LeaveProject();

    /// <summary>The place in the project stays as it was: the page on its way out does not change under the eye.</summary>
    public Place LeaveProject() => this with { Project = null, Environment = null };

    /// <summary>
    /// The place an address of the dashboard names (<c>web/src/app/router.tsx</c>), today's or an earlier version's. A page
    /// that is not here yet leads to the closest one that is.
    /// </summary>
    public static Place? Of(string address)
    {
        if (!Uri.TryCreate(new Uri("https://servera.example/"), address, out var uri)) return null;
        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        switch (parts.FirstOrDefault())
        {
            case null: return new();
            case "projects" when parts.Length == 1: return new();
            case "projects":
                if (!Guid.TryParse(parts[1], out var project)) return null;
                return new(Project: project, Environment: Id(uri, "env"), ProjectPlace: parts.ElementAtOrDefault(2) switch
                {
                    "logs" => ProjectPlace.Logs,
                    "health" or "observability" => ProjectPlace.Health,
                    "settings" => ProjectPlace.Settings,
                    _ => ProjectPlace.Services,
                });
            case "servers" or "nodes": return new(HomePlace.Servers);
            case "settings" or "agents": return new(HomePlace.Settings);
            default: return null;
        }
    }

    private static Guid? Id(Uri uri, string name)
    {
        foreach (var part in uri.Query.TrimStart('?').Split('&'))
        {
            if (part.Split('=') is [var key, var value] && key == name && Guid.TryParse(Uri.UnescapeDataString(value), out var id)) return id;
        }
        return null;
    }
}
