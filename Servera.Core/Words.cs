using System.Globalization;
using System.Text.Json;

namespace Servera.Core;

public enum Tone { Neutral, Success, Warning, Danger }

/// <summary>A state in a word.</summary>
/// <param name="Busy">Something is at work.</param>
public sealed record Word(string Label, Tone Tone, bool Busy = false);

/// <summary>How every Servera app says a state: <c>shared/words.json</c>.</summary>
public static class Words
{
    private static readonly Dictionary<string, Word> Services, Deployments, Need;

    public static Word LastFailed { get; }
    public static Word LastHeld { get; }

    static Words()
    {
        using var file = JsonDocument.Parse(Resource.Open("words.json"));
        Services = Group("service");
        Deployments = Group("deployment");
        Need = Group("needs");
        LastFailed = Read(file.RootElement.GetProperty("lastFailed"));
        LastHeld = Read(file.RootElement.GetProperty("lastHeld"));

        Dictionary<string, Word> Group(string name) => file.RootElement.GetProperty(name).EnumerateObject().ToDictionary(one => one.Name, one => Read(one.Value));
    }

    /// <summary>A service in one word: "Online", "Down", "Asleep".</summary>
    public static Word Service(string state) => Services.GetValueOrDefault(state) ?? new(state, Tone.Neutral);

    /// <summary>A deployment in one word: "Building", "Live", "Failed".</summary>
    public static Word Deployment(string status) => Deployments.GetValueOrDefault(status) ?? new(status, Tone.Neutral);

    /// <summary>How everything is: "All fine", "2 need you".</summary>
    /// <param name="broken">One of what needs someone is broken now.</param>
    public static Word Needs(string state, int count, bool broken)
    {
        if (state != "needs") return Need.GetValueOrDefault(state) ?? Need["unknown"];
        return new(Need[count == 1 ? "one" : "many"].Label.Replace("{n}", count.ToString(CultureInfo.InvariantCulture)), broken ? Tone.Danger : Tone.Warning);
    }

    private static Word Read(JsonElement word) => new(
        word.GetProperty("label").GetString()!,
        word.GetProperty("tone").GetString() switch { "success" => Tone.Success, "warning" => Tone.Warning, "danger" => Tone.Danger, _ => Tone.Neutral },
        word.TryGetProperty("busy", out var busy) && busy.GetBoolean());
}
