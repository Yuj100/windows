namespace Servera.Core.Settings;

/// <summary>
/// Where in a service's settings someone is led: <c>?section=networking&amp;target=private</c>. What the parts were called before
/// leads there too.
/// </summary>
/// <param name="Target">The setting itself, by its path or by a name of its own.</param>
public sealed record SettingPlace(string? Section = null, string? Target = null)
{
    /// <summary>Where a database's one page has what is a part of its own for an app.</summary>
    private static readonly Dictionary<string, string> InDatabase = new() { ["database"] = "version", ["networking"] = "public", ["scale"] = "server", ["storage"] = "volume", ["alerts"] = "alerts" };

    /// <summary>Settings that stand in one row, or only beside another.</summary>
    private static readonly Dictionary<string, string> Together = new()
    {
        ["deploy.healthcheckCommand"] = "deploy.healthcheckPath",
        ["deploy.healthcheckTimeout"] = "deploy.healthcheckPath",
        ["deploy.liveness"] = "deploy.healthcheckPath",
        ["deploy.maxRestarts"] = "deploy.restartPolicy",
        ["build.dockerfilePath"] = "build.builder",
        ["build.buildCommand"] = "build.builder",
        ["build.staticDir"] = "build.builder",
        ["build.spaFallback"] = "build.builder",
        ["source.waitForCI"] = "source.autoDeploy",
    };

    /// <summary>The part of an app's page, by its heading, and the row to light; neither leads to the page itself.</summary>
    public (string? Part, string? Row) In(string kind)
    {
        var row = Target == null ? null : Target.StartsWith("deploy.scale.", StringComparison.Ordinal) ? "deploy.scale" : Together.GetValueOrDefault(Target, Target);
        if (kind == "database") return (null, row ?? InDatabase.GetValueOrDefault(Section ?? ""));
        return Section switch
        {
            "source" => ("Source", row),
            "build" => ("Source", row ?? "build.builder"),
            "networking" => ("Networking", row),
            "deploy" => ("Running", row),
            "scale" => ("Scale", row),
            "storage" => ("Scale", row ?? "volume"),
            "alerts" => ("Alerts", row),
            _ => (null, row),
        };
    }
}
