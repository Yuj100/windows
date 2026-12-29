using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Servera.Core.Model;

/// <summary>
/// Changes in words: a setting's path as Settings names it, and its values as a person reads them
/// (<c>web/src/lib/changes.ts</c>).
/// </summary>
public static partial class ChangeWords
{
    private static readonly Dictionary<string, string> Labels = new()
    {
        ["volume"] = "Volume",
        ["source.type"] = "Source",
        ["source.repo"] = "Repository",
        ["source.branch"] = "Branch",
        ["source.rootDir"] = "Root directory",
        ["source.watchPaths"] = "Watch paths",
        ["source.autoDeploy"] = "Deploy on push",
        ["source.waitForCI"] = "Wait for checks",
        ["source.image"] = "Image",
        ["source.request.url"] = "URL",
        ["source.request.method"] = "Method",
        ["source.request.headers"] = "Headers",
        ["source.request.body"] = "Body",
        ["source.request.retries"] = "Retries",
        ["source.request.timeoutSeconds"] = "Timeout",
        ["source.runtime"] = "Runtime",
        ["source.runtimeVersion"] = "Runtime version",
        ["source.mode"] = "Runs",
        ["source.bundle"] = "Code",
        ["build.builder"] = "Builder",
        ["build.dockerfilePath"] = "Dockerfile path",
        ["build.buildCommand"] = "Build command",
        ["build.staticDir"] = "Directory to serve",
        ["build.spaFallback"] = "Single-page app",
        ["build.buildServer"] = "Build on a build server",
        ["deploy.startCommand"] = "Start command",
        ["deploy.user"] = "User",
        ["deploy.workingDir"] = "Working directory",
        ["deploy.shmSizeMB"] = "Shared memory",
        ["deploy.preDeployCommand"] = "Pre-deploy command",
        ["deploy.healthcheckPath"] = "Health check path",
        ["deploy.healthcheckTimeout"] = "Health check timeout",
        ["deploy.healthcheckCommand"] = "Health check command",
        ["deploy.liveness"] = "Keep checking",
        ["deploy.restartPolicy"] = "Restart policy",
        ["deploy.maxRestarts"] = "Maximum restarts",
        ["deploy.replicas"] = "Replicas",
        ["deploy.cronSchedule"] = "Cron schedule",
        ["deploy.resources.cpus"] = "CPU limit",
        ["deploy.resources.memoryMB"] = "Memory limit",
        ["deploy.drainSeconds"] = "Draining",
        ["deploy.overlapSeconds"] = "Overlap",
        ["deploy.pageCheck"] = "Check pages before going live",
        ["networking.port"] = "Port",
        ["networking.aliases"] = "Private names",
        ["deploy.scale.minInstances"] = "Scale to zero",
        ["deploy.scale.maxInstances"] = "At most",
        ["deploy.scale.concurrency"] = "Requests per instance",
        ["deploy.scale.pauseAfterSeconds"] = "Pause after",
        ["deploy.scale.stopAfterSeconds"] = "Stop after",
        ["deploy.scale.timeoutSeconds"] = "Request timeout",
    };

    private static readonly Dictionary<string, string> Units = new()
    {
        ["deploy.shmSizeMB"] = " MB",
        ["deploy.resources.memoryMB"] = " MB",
        ["deploy.resources.cpus"] = " vCPU",
        ["deploy.healthcheckTimeout"] = " s",
        ["deploy.drainSeconds"] = " s",
        ["deploy.overlapSeconds"] = " s",
        ["deploy.scale.pauseAfterSeconds"] = " s",
        ["deploy.scale.stopAfterSeconds"] = " s",
        ["deploy.scale.timeoutSeconds"] = " s",
        ["source.request.timeoutSeconds"] = " s",
    };

    /// <summary>What Servera does with a setting that is left alone, in the words its empty field has.</summary>
    private static readonly Dictionary<string, string> LeftAlone = new()
    {
        ["source.branch"] = "Default branch",
        ["source.rootDir"] = "/",
        ["build.builder"] = "Automatic",
        ["build.dockerfilePath"] = "Dockerfile",
        ["build.buildCommand"] = "Automatic",
        ["build.staticDir"] = "Automatic",
        ["deploy.startCommand"] = "Automatic",
        ["deploy.user"] = "Automatic",
        ["deploy.workingDir"] = "Automatic",
        ["deploy.shmSizeMB"] = "64 MB",
        ["deploy.preDeployCommand"] = "None",
        ["deploy.healthcheckPath"] = "None",
        ["deploy.healthcheckCommand"] = "None",
        ["deploy.restartPolicy"] = "On failure",
        ["deploy.maxRestarts"] = "10",
        ["deploy.replicas"] = "1",
        ["deploy.cronSchedule"] = "None",
        ["deploy.resources.cpus"] = "No limit",
        ["deploy.resources.memoryMB"] = "No limit",
        ["deploy.drainSeconds"] = "10 s",
        ["networking.port"] = "Automatic",
        ["source.request.method"] = "GET",
        ["source.request.headers"] = "None",
        ["source.request.body"] = "None",
        ["source.request.retries"] = "0",
        ["source.request.timeoutSeconds"] = "30 s",
    };

    /// <summary>A setting's name; one this app does not know yet reads as its path.</summary>
    public static string Label(string path) => Labels.GetValueOrDefault(path, path);

    /// <summary>What a setting without a value comes to: "No limit", "1", or "Not set" where that is all there is to say.</summary>
    public static string Unset(string path) => LeftAlone.GetValueOrDefault(path, "Not set");

    /// <summary>A setting's value in words; null when it is not set.</summary>
    public static string? Value(string path, JsonElement? value)
    {
        var to = value is { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined } set ? set : (JsonElement?)null;
        var text = to?.ValueKind == JsonValueKind.String ? to.Value.GetString() : null;
        double? number = to?.ValueKind == JsonValueKind.Number ? to.Value.GetDouble() : null;
        // On when it is not set (ADR 0105).
        if (path == "deploy.pageCheck") return to?.ValueKind == JsonValueKind.False ? "off" : "on";
        // The server sends an unset one as null, which for these means off.
        if (path is "source.autoDeploy" or "source.waitForCI" or "build.spaFallback" or "build.buildServer" or "deploy.liveness") return to?.ValueKind == JsonValueKind.True ? "on" : "off";
        if (Choice(path, text ?? "") is { } choice) return choice;
        var unit = Units.GetValueOrDefault(path, "");
        if (unit == " MB" && number is { } size) return Format.Bytes(size * 1024 * 1024);
        // Without a number of instances that always run it does not scale at all: that is the switch.
        if (path == "deploy.scale.minInstances") return number is { } least ? least == 0 ? "on" : $"{Plain(least)} always running" : "off";
        return to?.ValueKind switch
        {
            null => null,
            JsonValueKind.True => "on",
            JsonValueKind.False => "off",
            JsonValueKind.Number => Plain(number!.Value) + unit,
            JsonValueKind.String => text is "" ? null : text,
            JsonValueKind.Array => Words(path, [.. to.Value.EnumerateArray().Select(one => one.ValueKind == JsonValueKind.String ? one.GetString()! : one.GetRawText())]),
            _ => to.Value.GetRawText(),
        };
    }

    /// <summary>What a choice is called where it is set. Where leaving it alone is a choice too, that has a name.</summary>
    private static string? Choice(string path, string value) => (path, value) switch
    {
        ("source.type", "repo") => "Repository",
        ("source.type", "image") => "Image",
        ("source.type", "code") => "Code",
        ("source.type", "http") => "Request",
        ("source.mode", "" or "http") => "On requests",
        ("source.mode", "worker") => "Always",
        ("build.builder", "") => "Automatic",
        ("build.builder", "railpack") => "Railpack",
        ("build.builder", "dockerfile") => "Dockerfile",
        ("build.builder", "static") => "Static files",
        ("deploy.restartPolicy", "on-failure") => "On failure",
        ("deploy.restartPolicy", "always") => "Always",
        ("deploy.restartPolicy", "never") => "Never",
        _ => null,
    };

    /// <summary>A program and its arguments are the line they would be typed as (ADR 0132), any other list is one.</summary>
    private static string? Words(string path, string[] items) => items.Length == 0 ? null : path == "deploy.startCommand" ? Typed(items) : string.Join(", ", items);

    /// <summary>Arguments in one line, as a shell would be given them. A <c>${{NAME}}</c> is the variable a shell reads.</summary>
    public static string Typed(IEnumerable<string> args) => string.Join(' ', args.Select(arg =>
    {
        var names = Variable().Matches(arg);
        if (names.Count == 0) return Quoted(arg);
        var line = "";
        var from = 0;
        foreach (Match name in names)
        {
            if (name.Index > from) line += Quoted(arg[from..name.Index]);
            line += $"\"${name.Groups[1].Value}\"";
            from = name.Index + name.Length;
        }
        return from < arg.Length ? line + Quoted(arg[from..]) : line;
    }));

    private static string Quoted(string text) => OneWord().IsMatch(text) ? text : $"'{text.Replace("'", @"'\''")}'";

    private static string Plain(double n) => n.ToString(CultureInfo.InvariantCulture);

    /// <summary>What a shell takes as one word as it stands.</summary>
    [GeneratedRegex("""^[^\s\v\uFEFF'"\\$`!*?\[\]{}()<>|&;#~]+\z""")]
    private static partial Regex OneWord();

    [GeneratedRegex(@"\$\{\{\s*([A-Za-z_][A-Za-z0-9_]*)\s*\}\}")]
    private static partial Regex Variable();
}
