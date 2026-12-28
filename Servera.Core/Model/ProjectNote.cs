namespace Servera.Core.Model;

/// <summary>
/// How a project is, the same as on the dashboard (<c>projectNote.ts</c>): nothing when it is well, else what is wrong or
/// under way, in a word. Its card says which service; the environment is named when it is not the one that is drawn there.
/// </summary>
/// <param name="Label">How it is, in one word.</param>
/// <param name="Text">What stands beside the dot, only when there is something to say.</param>
/// <param name="Whole">All of it, where there is room: "api is down in staging".</param>
public sealed record ProjectNote(Tone Tone, string Label, string? Text, string Whole, bool Busy = false)
{
    public static ProjectNote Of(ProjectSummary project)
    {
        // A pull request's preview is listed, never counted for its project.
        EnvironmentSummary[] environments = [.. (project.Environments ?? []).Where(one => one.Preview != true)];
        var first = environments.FirstOrDefault();
        var worst = environments.OrderByDescending(one => one.Failing).ThenByDescending(one => one.Deploying).FirstOrDefault();
        var at = worst is { } bad && bad.Failing + bad.Deploying > 0 ? bad : first;
        var drawn = at?.Id == first?.Id;
        int services = at?.Services ?? project.Services, running = at?.Running ?? project.Running;
        int failing = at?.Failing ?? project.Failing, deploying = at?.Deploying ?? project.Deploying;
        var preview = project.Preview ?? [];
        var place = drawn ? "" : $" in {at?.Name}";

        if (services == 0) return new(Tone.Neutral, "Empty", null, "Empty");
        if (failing > 0) return new(Tone.Danger, "Down", $"Down{place}", Which(failing, ["failed", "crashed"], "down"));
        if (deploying > 0) return new(Tone.Warning, "Deploying", $"Deploying{place}", Which(deploying, ["queued", "building", "deploying", "waiting", "moving"], "deploying"), Busy: true);
        if (running >= services) return new(Tone.Success, "Online", null, "Online");

        var some = $"{running} of {services} online";
        if (preview.Any(one => one.State?.Is == "unknown"))
        {
            var away = Words.Service("unknown").Label;
            return new(Tone.Neutral, away, away, $"{away}, {some}");
        }
        if (running > 0) return new(Tone.Neutral, some, some, some);
        var word = Words.Service(drawn && preview.All(one => one.Word == Words.Service("none")) ? "none" : "stopped").Label;
        return new(Tone.Neutral, word, null, word);

        // "api is down", or how many are, when it is not one that the card shows.
        string Which(int n, string[] states, string does)
        {
            var hit = drawn ? preview.Where(one => states.Contains(one.Status)).ToList() : [];
            return n > 1 ? $"{n} are {does}{place}" : $"{(hit.Count == 1 ? hit[0].Name : "1 service")} is {does}{place}";
        }
    }
}
