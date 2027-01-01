using System.Globalization;
using System.Text.RegularExpressions;
using Servera.Core.Model;

namespace Servera.Core.Settings;

/// <summary>The settings of an app, part by part. What does nothing for its kind is only there when it is set.</summary>
public static partial class AppSettings
{
    /// <summary>The logos of known images; every template brings its own.</summary>
    private static readonly Logo[] Known = [new("postgres", "PostgreSQL"), new("mysql", "MySQL"), new("mariadb", "MariaDB"), new("mongo", "MongoDB"), new("redis", "Redis")];

    /// <summary>What it is called, and its logo: that of what it runs, unless another is chosen.</summary>
    public static SettingGroup Head(KnownSettings known) => new(
        Name(known), new SettingLine("Icon", Known.Concat(known.Logos ?? []).FirstOrDefault(one => one.Icon == known.Item.Service.Icon)?.Name ?? "Automatic") { Id = "icon", Sign = SettingSign.Service });

    public static SettingLine Name(KnownSettings known) => new("Name", known.Item.Service.Name) { Id = "name", Typed = true };

    // ---- Source

    /// <summary>Where the code or the image comes from, and how it becomes a deployment.</summary>
    public static SettingGroup Source(KnownSettings known) => known.Saved.Text("source.type") switch
    {
        "code" => new([.. Function(known)]),
        "repo" => FromRepository(known),
        "image" => new([.. Image(known)]),
        "http" => new([.. Request(known.Saved)]),
        _ when known.Latest?.Source?.Upload is { Length: > 0 } => SettingGroup.Of([new("Deployed from a computer")], Root(known.Saved), Builder(known)),
        _ => new(new SettingLine("Source", "None")),
    };

    /// <summary>What runs a function, and when. Its files are in Code, or in a repository.</summary>
    private static IEnumerable<SettingLine> Function(KnownSettings known)
    {
        var saved = known.Saved;
        var key = saved.Text("source.runtime");
        var name = known.Runtimes?.FirstOrDefault(one => one.Key == key)?.Name ?? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(key);
        // "1.3.0" of "1.3.0-2": without the number of Servera's build of it.
        yield return new("Runtime", $"{name} {Build().Replace(saved.Text("source.runtimeVersion"), "")}".Trim()) { Waits = saved.Waiting("source.runtimeVersion") };
        yield return saved.IsSet("deploy.cronSchedule") ? new("Runs", "On a schedule") { Way = SettingWay.Schedule } : saved.Chosen("source.mode");
        if (Repository.Of(saved.Text("source.repo")) is not { } repo) yield break;
        yield return new("Repository", string.Join(" · ", new[] { repo.Name, saved.Text("source.rootDir"), saved.Text("source.branch") }.Where(one => one != "")))
        {
            Hint = "Its files are changed there: a push deploys them.",
            Waits = saved.Waiting("source.repo"),
            Sign = SettingSign.Repository,
        };
    }

    private static SettingGroup FromRepository(KnownSettings known)
    {
        var (saved, branch) = (known.Saved, known.Saved.Text("source.branch"));
        List<SettingLine> first =
        [
            new("Repository", Repository.Of(saved.Text("source.repo"))?.Name ?? "None") { Id = "source.repo", Waits = saved.Waiting("source.repo"), Sign = SettingSign.Repository },
            new("Branch", branch == "" ? "Default branch" : branch) { Id = "source.branch", Waits = saved.Waiting("source.branch"), IsCode = branch != "" },
            saved.Switched("source.autoDeploy"),
        ];
        if (saved.On("source.autoDeploy")) first.Add(saved.Switched("source.waitForCI", "A push whose checks fail is not deployed."));
        return SettingGroup.Of(first, Root(saved), Builder(known), (saved.IsSet("source.watchPaths"), [Watched(saved)]));
    }

    private static (bool, IReadOnlyList<SettingLine>) Root(SavedSettings saved) =>
        (saved.IsSet("source.rootDir"), [saved.Typed("source.rootDir", "/", "The folder it is built from, for a repository with several apps.")]);

    /// <summary>How it is built, with the one or two things that way of building can be told. They stand together as soon as one is set.</summary>
    private static (bool, IReadOnlyList<SettingLine>) Builder(KnownSettings known)
    {
        var saved = known.Saved;
        List<SettingLine> all = [saved.Chosen("build.builder")];
        switch (saved.Text("build.builder"))
        {
            case "static":
                all.Add(saved.Typed("build.staticDir", "Automatic", "From the root directory. Left empty, it is public if there is one, else the root directory itself."));
                all.Add(saved.Switched("build.spaFallback", "A path without a file is answered with index.html, so an app that has its own routes loads on any of them."));
                break;
            case "dockerfile": all.Add(saved.Typed("build.dockerfilePath", "Dockerfile", "From the root directory.")); break;
            default: all.Add(saved.Typed("build.buildCommand", "Automatic", "Used in place of the command Railpack finds.", CodeLanguage.Shell)); break;
        }
        // It is offered where there is one.
        if (saved.On("build.buildServer") || known.Servers?.Any(one => one.BuildServer == true) == true) all.Add(saved.Switched("build.buildServer", "Its image is then copied to the server it runs on."));
        string[] paths = ["build.builder", "build.buildCommand", "build.dockerfilePath", "build.staticDir", "build.spaFallback", "build.buildServer"];
        return (paths.Any(saved.IsSet), all);
    }

    /// <summary>The folder that is built, as it stands in a repository: "apps/api".</summary>
    private static string Folder(SavedSettings saved) => saved.Text("source.rootDir").Trim() is var text && text.StartsWith("./", StringComparison.Ordinal) ? text[2..].Trim('/') : text.Trim('/');

    /// <summary>What its patterns do.</summary>
    public static string Watches(SavedSettings saved) =>
        $"A push is deployed only when it changes a file that matches. Without a pattern, {(Folder(saved) is { Length: > 0 } root ? $"every push that changes /\u2060{root} is" : "every push is")}.";

    private static SettingLine Watched(SavedSettings saved)
    {
        var (paths, root) = (saved.List("source.watchPaths"), Folder(saved));
        // Without a pattern it is the folder that is built.
        var only = paths.Count == 1 ? paths[0] : paths.Count == 0 && root != "" ? $"/{root}" : null;
        return new(ChangeWords.Label("source.watchPaths"), only ?? (paths.Count == 0 ? "Everything" : $"{paths.Count} patterns"))
        {
            Id = "source.watchPaths",
            IsCode = only != null,
            Waits = saved.Waiting("source.watchPaths"),
            Way = paths.Count > 1 ? SettingWay.WatchPaths : SettingWay.None,
        };
    }

    private static IEnumerable<SettingLine> Image(KnownSettings known)
    {
        var image = known.Saved.Text("source.image");
        yield return known.Saved.Typed("source.image", "None") with { Sign = SettingSign.Image };
        foreach (var line in Updates(known)) yield return line;
        // A private image without them says so in the deployment that fails (ADR 0050).
        if (known.Registries?.For(image) is { } account) yield return new("Credentials", $"{account.Username} at {account.Registry}");
    }

    /// <summary>Whether its tag has a newer image, and when that is taken by itself. This is the server's own, and never waits for a deploy.</summary>
    public static IEnumerable<SettingLine> Updates(KnownSettings known)
    {
        var window = UpdateWindow.Of(known.Saved);
        if (known.Newer is { } newer)
        {
            var hint = string.Join(' ', new[]
            {
                newer.FoundAt is { } at ? $"Found {Format.Ago(at, known.Now)}." : null,
                window != null ? $"It is deployed by itself {window.Next(known.Now)}." : null,
            }.OfType<string>());
            yield return new("Newer image", newer.Change) { Hint = hint == "" ? null : hint };
        }
        yield return SettingLines.Switched("Update automatically", window != null, "Deploys a newer image of the tag by itself.");
        if (window != null) yield return new("Update window", window.Words);
    }

    /// <summary>A job that only sends a request (ADR 0118): which one, and how hard it tries.</summary>
    private static IEnumerable<SettingLine> Request(SavedSettings saved)
    {
        const string headers = "source.request.headers";
        yield return saved.Typed("source.request.url", "None", "${{NAME}} is a variable of this service, here and in the headers and the body.", CodeLanguage.Value);
        yield return new("Method", saved.Text("source.request.method") is { Length: > 0 } method ? method : "GET") { Waits = saved.Waiting("source.request.method") };
        yield return SettingLines.Written("Headers", string.Join('\n', saved.List(headers)), "None", "One on each line. Keep a token in a variable.", saved.Waiting(headers), CodeLanguage.Headers) with { Id = headers, HasLines = true };
        yield return saved.Typed("source.request.body", "None", "Sent as JSON when it is JSON.", CodeLanguage.Value) with { HasLines = true };
        yield return saved.Counted("source.request.retries", "0", hint: "How often a request that failed is sent again: after 1 second, then 2, 4 and so on.");
        yield return saved.Counted("source.request.timeoutSeconds", "30", " s", "How long each try may take.");
    }

    // ---- Networking

    /// <summary>Nothing listens where only a request is sent, so it has no address, unless one was left from before.</summary>
    public static bool Listens(KnownSettings known) =>
        !known.OnlySends || (known.Domains ?? known.Item.Domains) is { Count: > 0 } || known.Ports is { Count: > 0 } || known.Saved.IsSet("networking.port");

    /// <summary>Where the other services reach it, and the port it listens on.</summary>
    public static SettingGroup Inside(KnownSettings known) => new(
        Private(known), known.Saved.Counted("networking.port", known.Variables?.Port is > 0 and var port ? $"Automatic, {port}" : "Automatic", hint: "The port the app listens on. Automatic gives it a PORT variable to use."));

    public static SettingLine Private(KnownSettings known)
    {
        var (host, slug) = (known.Item.PrivateHost, known.Item.PrivateHost.Split('.')[0]);
        // Others come with a compose file or a configuration file.
        string[] others = [.. known.Saved.List("networking.aliases").Where(one => one != "" && one != slug)];
        return new("Private address", host)
        {
            Id = "private",
            Hint = $"The other services in {known.Environment ?? "its environment"} reach it here, and nothing outside does. “{slug}” is enough too.",
            Note = others.Length == 0 ? null : $"Also {string.Join(", ", others)}",
            IsCode = true,
            Copies = (host, $"Copy {host}"),
        };
    }

    // ---- Running

    /// <summary>How a deployment starts, takes over from the one before it, and what happens when it stops.</summary>
    public static SettingGroup Running(KnownSettings known)
    {
        var saved = known.Saved;
        bool cron = saved.IsSet("deploy.cronSchedule"), function = saved.Text("source.type") == "code", request = saved.Text("source.type") == "http";
        // A function has a launcher of its own, which runs its code as its own user, and a request has nothing to start.
        var own = !function && !request;
        List<SettingLine> first = [];
        // It comes first, for it changes what the service is.
        if (cron) first.Add(Timed(known));
        var check = saved.IsSet("deploy.healthcheckPath") || saved.IsSet("deploy.healthcheckCommand");
        if (own || saved.Start != "") first.Add(Started(saved));
        if (own || saved.IsSet("deploy.preDeployCommand")) first.Add(saved.Typed("deploy.preDeployCommand", "None", "Runs once in the new version before it starts, for migrations.", CodeLanguage.Shell));
        if (!cron || check) first.Add(Checked(saved));

        List<(bool, IReadOnlyList<SettingLine>)> rest = [];
        if (!cron) rest.Add((false, [Timed(known)]));
        // Two versions never share a volume, so there is nothing to compare with.
        May(known.Variables is not { Public: null } && !cron && !function && known.Item.Volumes is not { Count: > 0 }, saved.Switched("deploy.pageCheck", "A new version whose pages break, or show a secret, is held back."), "deploy.pageCheck");
        var restarts = saved.IsSet("deploy.restartPolicy") || saved.IsSet("deploy.maxRestarts");
        if (restarts || !(cron || (function && saved["deploy.scale"] != null))) rest.Add((restarts, [.. Restarts(saved)]));
        May(own, saved.Typed("deploy.user", "Automatic", "Whom the process runs as, in place of the image’s own user."), "deploy.user");
        May(own, saved.Typed("deploy.workingDir", "Automatic", "Where the command starts, in place of the image’s own directory."), "deploy.workingDir");
        May(!request, saved.Counted("deploy.shmSizeMB", "64", " MB", "The size of /dev/shm. A browser like Chromium needs more than others."), "deploy.shmSizeMB");
        May(!cron, saved.Counted("deploy.overlapSeconds", SavedSettings.Plain(saved.Number("deploy.drainSeconds") ?? 10), " s", "How long the previous deployment keeps running once the new one has the traffic."), "deploy.overlapSeconds");
        May(!cron, saved.Counted("deploy.drainSeconds", "10", " s", "How long a replica that is stopped has to finish its work, from SIGTERM to SIGKILL."), "deploy.drainSeconds");
        return SettingGroup.Of(first, rest);

        void May(bool works, SettingLine line, string path) { if (works || saved.IsSet(path)) rest.Add((saved.IsSet(path), [line])); }
    }

    /// <summary>What it starts with. Arguments (ADR 0132) are shown as a shell would be given them.</summary>
    public static SettingLine Started(SavedSettings saved)
    {
        var hint = saved.StartsAList ? "Runs as it is, with no shell around it. Once you change it, the image’s own /bin/sh runs it." : null;
        var waits = saved.Waiting("deploy.startCommand", "deploy.startArgs") == null ? null : SavedSettings.NotDeployed(saved.Deployed!.Start is { Length: > 0 } runs ? runs : null);
        return SettingLines.Written("Start command", saved.Start, "Automatic", hint, waits, CodeLanguage.Shell) with { Id = "deploy.startCommand" };
    }

    private static SettingLine Checked(SavedSettings saved)
    {
        var check = Check(saved).Text;
        var time = saved.Number("deploy.healthcheckTimeout") is { } s ? $" · {SavedSettings.Plain(s)} s" : "";
        return new("Health check", (check ?? "Automatic") + time)
        {
            Id = "deploy.healthcheckPath",
            IsCode = check != null,
            Waits = saved.Waiting("deploy.healthcheckPath", "deploy.healthcheckCommand", "deploy.healthcheckTimeout", "deploy.liveness"),
            Way = check != null ? SettingWay.HealthCheck : SettingWay.None,
        };
    }

    private static (string? Text, bool IsPath) Check(SavedSettings saved) =>
        saved.Text("deploy.healthcheckCommand") is { Length: > 0 } command ? (command, false) : saved.Text("deploy.healthcheckPath") is { Length: > 0 } path ? (path, true) : (null, false);

    /// <summary>How a deployment shows that it is ready, and that it still answers (ADR 0052).</summary>
    public static IReadOnlyList<SettingLine> HealthCheck(SavedSettings saved)
    {
        var (check, path) = Check(saved);
        var (often, never) = ("Every 20 seconds. A replica that fails 3 times in a row is ", saved.Text("deploy.restartPolicy") == "never");
        return
        [
            path ? new("Path", check) { IsCode = true, Note = "It passes when it answers with a 2xx or a redirect within 5 seconds." }
                : new("Command", check) { IsCode = true, Language = CodeLanguage.Shell, Note = "Runs in the container. It passes when it exits with 0 within 10 seconds." },
            new("Give up after", $"{SavedSettings.Plain(saved.Number("deploy.healthcheckTimeout") ?? 300)} s"),
            new("Keep checking", saved.On("deploy.liveness") ? "On" : "Off") { Note = often + (never ? "marked unresponsive, and an alert goes out." : "restarted.") },
        ];
    }

    /// <summary>The row of the schedule, which others lead to.</summary>
    public const string Schedules = "deploy.cronSchedule";

    /// <summary>It starts, works and exits at its times instead of staying up (ADR 0055).</summary>
    private static SettingLine Timed(KnownSettings known)
    {
        var schedule = known.Saved.Text("deploy.cronSchedule").Trim();
        var (said, common) = (Schedule.Said(schedule), Schedule.Common(schedule) != null);
        var byHand = known.Item.OnlyByHand(known.Preview);
        // Where there is no room for the words beside the name, they stand under it, and the shorter of the two at the end.
        var both = said != null && !common;
        var under = both && !known.Wide && !byHand;
        return new("Cron schedule", schedule == "" ? "None" : under ? schedule : said ?? schedule)
        {
            Id = Schedules,
            IsCode = under || (schedule != "" && said == null),
            Waits = known.Saved.Waiting("deploy.cronSchedule"),
            Note = byHand ? "Only with Run Now in a preview" : under ? said : both ? schedule : null,
            NoteIsCode = both && !under && !byHand,
        };
    }

    /// <summary>What happens when it stops by itself, and how often. A database starts again whenever it stops, unless it was told otherwise.</summary>
    public static IEnumerable<SettingLine> Restarts(SavedSettings saved, bool database = false)
    {
        var policy = saved.Text("deploy.restartPolicy") is { Length: > 0 } set ? set : database ? "always" : "on-failure";
        yield return new("Restart policy", policy switch { "always" => "Always", "never" => "Never", _ => "On failure" }) { Id = "deploy.restartPolicy", Waits = saved.Waiting("deploy.restartPolicy") };
        if (policy == "on-failure") yield return saved.Counted("deploy.maxRestarts", "10", hint: "After so many it stays stopped.");
    }

    // ---- Scale

    /// <summary>Where it runs, how many of it, how much of the server each may take, and the volume it has there.</summary>
    public static SettingGroup Scale(KnownSettings known)
    {
        var (saved, item) = (known.Saved, known.Item);
        var cron = saved.IsSet("deploy.cronSchedule");
        var answers = saved.Text("source.type") == "code" && saved.Text("source.mode") != "worker" && !cron;
        List<SettingLine> all = [Server(known)];
        if (answers) all.AddRange(ToZero(saved));
        // A database has standbys instead, a schedule runs one at a time, and a function that scales by itself needs no number.
        if (item.Service.Kind == "app" && (!cron || saved.IsSet("deploy.replicas")) && (!answers || saved["deploy.scale"] == null))
        {
            all.Add(item.Volumes is { Count: > 0 } ? new("Replicas", "1, because of its volume") { Hint = "A volume belongs to one replica at a time." } : saved.Counted("deploy.replicas", "1"));
        }
        const string memory = "deploy.resources.memoryMB", cpus = "deploy.resources.cpus", hint = "For each replica. Without a limit it may use what the server has.";
        // A request takes next to nothing and keeps nothing: what is set is only there to be taken away.
        if (!known.OnlySends || saved.IsSet(memory) || saved.IsSet(cpus))
        {
            all.Add(saved.Counted(memory, "No limit", hint: hint, says: mb => mb >= 1024 && mb % 256 == 0 ? $"{SavedSettings.Plain(mb / 1024)} GB" : $"{SavedSettings.Plain(mb)} MB"));
            all.Add(saved.Counted(cpus, "No limit", hint: hint, says: n => $"{SavedSettings.Plain(n)} vCPU"));
        }
        if (!known.OnlySends || item.Volumes is { Count: > 0 }) all.AddRange(Volumes(known));
        return new([.. all]);
    }

    /// <summary>The server it runs on. A move shows here how far it is (ADR 0090).</summary>
    private static SettingLine Server(KnownSettings known) => Runs(known) with { Id = "server" };

    private static SettingLine Runs(KnownSettings known)
    {
        const string title = "Server";
        if (known.Servers == null) return known.ServersUnread is { } why ? SettingLine.Failed(title, why) : SettingLine.Later(title);
        var (latest, now) = (known.Latest, Names(known.Latest));
        if (latest?.Status == "moving")
        {
            var to = now == "" ? "another server" : now;
            // Most steps name the server themselves.
            return new(title, latest.StatusDetail?.Contains(to, StringComparison.Ordinal) == true ? "Moving" : $"Moving to {to}") { Note = latest.StatusDetail, Share = Moved(latest.StatusDetail) };
        }
        var before = known.Item.Next is { } next && next.NodeId != known.Item.Deployment?.NodeId ? Names(known.Item.Deployment) : "";
        return new(title, now == "" ? "Chosen when it is deployed" : now) { Note = before == "" ? null : $"It runs on {before} until the new deployment is live" };

        string Names(Deployment? deployment)
        {
            var ids = deployment?.ReplicaNodes is { Count: > 0 } spread ? spread : deployment?.NodeId is { } one ? [one] : [];
            return string.Join(", ", ids.Distinct().Select(id => known.Servers.FirstOrDefault(server => server.Id == id)?.Name).OfType<string>());
        }
    }

    /// <summary>How far the copy is, from its step ("Copying the data to mac: 72.1 MB of 118.0 MB"); null when that says no amounts.</summary>
    public static double? Moved(string? step)
    {
        if (Amounts().Match(step ?? "") is not { Success: true } match) return null;
        var (done, all) = (Size(1), Size(3));
        return all > 0 ? Math.Min(1, done / all) : null;

        double Size(int at) => double.TryParse(match.Groups[at].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) ? n * Math.Pow(1024, Array.IndexOf(Sizes, match.Groups[at + 1].Value)) : 0;
    }

    private static readonly string[] Sizes = ["bytes", "KB", "MB", "GB"];

    /// <summary>A function that runs only while someone calls it, and how many of it (ADR 0067).</summary>
    private static IEnumerable<SettingLine> ToZero(SavedSettings saved)
    {
        const string path = "deploy.scale";
        var (on, was, waits) = (saved[path] != null, saved.Deployed?[path] != null, saved.Waiting(path) != null);
        yield return SettingLines.Switched("Scale to zero", on, "An instance starts with a request and stops when nobody calls it. Otherwise it runs all the time.", waits && on != was ? SavedSettings.NotDeployed(was ? "on" : "off") : null) with { Id = path };
        if (!on) yield break;
        var (now, before) = (Instances(saved), was ? Instances(saved.Deployed!) : null);
        yield return new("Instances", now) { Way = SettingWay.Instances, Waits = waits && was ? SavedSettings.NotDeployed(before == now ? null : before!.ToLowerInvariant()) : null };
    }

    /// <summary>"Up to 3", with the server's own numbers where none is set (<c>web/src/features/service/settings/instances.ts</c>).</summary>
    private static string Instances(SavedSettings saved)
    {
        var least = saved.Number("deploy.scale.minInstances") ?? 0;
        var most = Math.Max(saved.Number("deploy.scale.maxInstances") ?? 3, least);
        return least == most ? SavedSettings.Plain(most) : least == 0 ? $"Up to {SavedSettings.Plain(most)}" : $"{SavedSettings.Plain(least)} to {SavedSettings.Plain(most)}";
    }

    /// <summary>All that is told of them, a line each.</summary>
    public static IReadOnlyList<SettingLine> EachInstance(SavedSettings saved)
    {
        return [Entry("Always running", "minInstances", "0"), Entry("At most", "maxInstances", "3"), Entry("Requests per instance", "concurrency", "50"),
            Entry("Request timeout", "timeoutSeconds", "60", " s"), Entry("Pause after", "pauseAfterSeconds", "60", " s"), Entry("Stop after", "stopAfterSeconds", "900", " s")];

        // −1 is never.
        SettingLine Entry(string title, string name, string usual, string unit = "") =>
            new(title, saved.Number($"deploy.scale.{name}") switch { -1 => "Never", { } n => SavedSettings.Plain(n) + unit, _ => usual + unit });
    }

    /// <summary>What it keeps its files on.</summary>
    private static IEnumerable<SettingLine> Volumes(KnownSettings known)
    {
        var volumes = known.Item.Volumes ?? [];
        if (volumes.Count == 0 && !known.IsDatabase) return [new("Volume", "None") { Id = "volume", Hint = "A folder that outlives deployments. Files written anywhere else are lost with each." }];
        // The server it is on is known once something was deployed with it.
        return volumes.Select(one => new SettingLine("Volume", one.MountPath ?? one.Name ?? "")
        {
            Id = "volume",
            IsCode = true,
            Aside = one.UsedBytes > 0 ? $" · {Format.Bytes(one.UsedBytes.Value)}" : null,
            Waits = known.Item.Deployment != null && one.NodeId == null ? SavedSettings.NotDeployed(null) : null,
        });
    }

    [GeneratedRegex(@"-[0-9]+\z")]
    private static partial Regex Build();

    [GeneratedRegex("([0-9.]+) (bytes|KB|MB|GB) of ([0-9.]+) (bytes|KB|MB|GB)")]
    private static partial Regex Amounts();
}
