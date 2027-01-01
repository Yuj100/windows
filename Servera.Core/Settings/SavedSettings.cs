using System.Globalization;
using System.Text.Json;
using Servera.Core.Model;

namespace Servera.Core.Settings;

/// <summary>
/// The settings of a service as they are saved, read by path as the server names one in a change ("deploy.resources.memoryMB"),
/// and what of them is not deployed yet (<c>web/src/features/service/settings/config.ts</c>).
/// </summary>
/// <param name="deployed">Those of the deployment that runs, or of the one on its way; none before the first.</param>
public sealed class SavedSettings(JsonElement saved, JsonElement? deployed = null)
{
    /// <summary>Where a set value says the same as none.</summary>
    private static readonly Dictionary<string, JsonElement> Defaults = JsonDocument.Parse("""
        {
          "deploy.replicas": 1, "deploy.restartPolicy": "on-failure", "deploy.maxRestarts": 10, "deploy.healthcheckTimeout": 300,
          "deploy.drainSeconds": 10, "deploy.shmSizeMB": 64, "deploy.pageCheck": true, "source.mode": "http",
          "source.request.method": "GET", "source.request.timeoutSeconds": 30
        }
        """).RootElement.EnumerateObject().ToDictionary(one => one.Name, one => one.Value);

    /// <summary>The deployed ones, read in the same way.</summary>
    public SavedSettings? Deployed { get; } = deployed is { } runs ? new(runs) : null;

    /// <summary>Null where nothing is there.</summary>
    public JsonElement? this[string path]
    {
        get
        {
            var at = saved;
            foreach (var part in path.Split('.')) if (at.ValueKind != JsonValueKind.Object || !at.TryGetProperty(part, out at)) return null;
            return at.ValueKind == JsonValueKind.Null ? null : at;
        }
    }

    /// <summary>Empty where there is none.</summary>
    public string Text(string path) => this[path] is { ValueKind: JsonValueKind.String } text ? text.GetString()! : "";

    /// <summary>Only one of its own: a default that somebody wrote down is none.</summary>
    public double? Number(string path) => IsSet(path) && this[path] is { ValueKind: JsonValueKind.Number } number ? number.GetDouble() : null;

    /// <summary>One that is on by itself needs nobody to say so.</summary>
    public bool On(string path) => this[path] switch
    {
        { ValueKind: JsonValueKind.True } => true,
        { ValueKind: JsonValueKind.False } => false,
        _ => OnByItself(path),
    };

    public IReadOnlyList<string> List(string path) =>
        this[path] is { ValueKind: JsonValueKind.Array } list ? [.. list.EnumerateArray().Where(one => one.ValueKind == JsonValueKind.String).Select(one => one.GetString()!)] : [];

    /// <summary>It has a value of its own.</summary>
    public bool IsSet(string path) => this[path] is { } value && !Unset(path, value) && !(Defaults.TryGetValue(path, out var usual) && JsonElement.DeepEquals(value, usual));

    /// <summary>
    /// What the mark beside settings says that are saved and not deployed yet; null when they are. Before the first deployment
    /// everything waits, so nothing stands out.
    /// </summary>
    public string? Waiting(params IReadOnlyList<string> paths)
    {
        if (Deployed == null) return null;
        string[] waiting = [.. paths.Where(path => !Same(path))];
        return waiting.Length == 0 ? null : NotDeployed(waiting.Length == 1 ? ChangeWords.Value(waiting[0], Deployed[waiting[0]]) : null);
    }

    /// <param name="now">What runs, where that is one value.</param>
    public static string NotDeployed(string? now)
    {
        if (now == null) return "Not deployed yet";
        // A note beside the pointer, not a page.
        const int most = 200;
        now = string.Join(' ', now.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return $"Not deployed yet · now {(now.Length > most ? now[..most] + "…" : now)}";
    }

    /// <summary>A program and its arguments run without a shell (ADR 0132).</summary>
    public bool StartsAList => List("deploy.startArgs").Count > 0;

    /// <summary>What it starts with, in one line; empty when that is its image's own.</summary>
    public string Start => Text("deploy.startCommand") is { Length: > 0 } command ? command : ChangeWords.Typed(List("deploy.startArgs"));

    /// <summary>Plain, without a group of digits: what it is compared with is typed like this.</summary>
    public static string Plain(double n) => n.ToString("0.######", CultureInfo.InvariantCulture);

    private bool Same(string path) => (!IsSet(path) && !Deployed!.IsSet(path)) || (this[path], Deployed![path]) switch
    {
        (null, null) => true,
        ({ } one, { } other) => JsonElement.DeepEquals(one, other),
        _ => false,
    };

    private static bool OnByItself(string path) => Defaults.TryGetValue(path, out var usual) && usual.ValueKind == JsonValueKind.True;

    private static bool Unset(string path, JsonElement value) => value.ValueKind switch
    {
        // One that is on by itself says something when it is off.
        JsonValueKind.False => !OnByItself(path),
        JsonValueKind.String => value.GetString() == "",
        // No overlap at all is a choice; any other zero is none.
        JsonValueKind.Number => value.GetDouble() == 0 && path != "deploy.overlapSeconds",
        JsonValueKind.Array => value.GetArrayLength() == 0,
        // A function that scales to zero says so with an object, however little is in it.
        JsonValueKind.Object => !value.EnumerateObject().Any() && path != "deploy.scale",
        _ => false,
    };
}
