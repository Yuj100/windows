using System.Net;
using System.Text;
using System.Text.Json;
using Servera.Core.Data;
using Servera.Core.Log;
using Servera.Core.Model;
using Servera.Core.Settings;

namespace Servera.Core.Tests;

/// <summary>A service's settings. What the dashboard tests too has its cases (<c>web/src/features/service/settings</c>, <c>web/src/lib</c>).</summary>
public class SettingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 30, 0, TimeSpan.Zero);
    private static readonly Guid Here = new("11111111-0000-7000-8000-000000000001"), There = new("11111111-0000-7000-8000-000000000002"), Mail = new("11111111-0000-7000-8000-000000000003");
    private static readonly ServerName[] Servers = [new(Here, "fsn1-a"), new(There, "fsn1-b")];

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement;

    private static SavedSettings Saved(string text, string? deployed = null) => new(Json(text), deployed == null ? null : Json(deployed));

    /// <summary>A service that runs with what is deployed.</summary>
    private static KnownSettings Known(string saved, string? deployed = null, Func<Service, Service>? of = null, Func<Deployment, Deployment>? by = null, Volume[]? volumes = null, Deployment? next = null)
    {
        var service = new Service(Mail, "api", "app", null, null, null, null, "api");
        var config = JsonSerializer.Deserialize(saved, Answers.Default.ServiceConfig);
        var runs = deployed == null ? null : new Deployment(Here, "active", Now, NodeId: Here, Config: JsonSerializer.Deserialize(deployed, Answers.Default.ServiceConfig)! with { All = Json(deployed) });
        var item = new CanvasService(of?.Invoke(service) ?? service, config, null, null, volumes, null, null, null, null, runs == null ? null : by?.Invoke(runs) ?? runs, next);
        return new(item, new(Json(saved), KnownSettings.Deployed(item))) { Now = Now, Servers = Servers, Environment = "production" };
    }

    /// <summary>"Title: value", with what else there is to it in brackets.</summary>
    private static string Said(SettingLine line) => $"{line.Title}{(line.Value == null ? "" : $": {line.Value}{line.Aside}")}{(line.Note == null ? "" : $" ({line.Note})")}{(line.Waits == null ? "" : $" [{line.Waits}]")}";

    private static string[] Said(SettingGroup group) => [.. group.Lines.Select(Said), .. group.Folded.Select(one => $"- {Said(one)}")];

    private static SettingLine The(SettingGroup group, string title) => group.Lines.Concat(group.Folded).Single(one => one.Title == title);

    // ---- What is set, and what waits

    [Fact]
    public void TellsASettingFromItsDefault()
    {
        bool Set(string path, string value)
        {
            var at = value;
            foreach (var part in path.Split('.').Reverse()) at = $$"""{"{{part}}":{{at}}}""";
            return Saved(at).IsSet(path);
        }

        Assert.False(Saved("{}").IsSet("deploy.replicas"));
        foreach (var (path, value) in new[]
        {
            ("deploy.replicas", "1"), ("deploy.replicas", "1.0"), ("deploy.replicas", "null"), ("deploy.replicas", "0"), ("deploy.restartPolicy", "\"on-failure\""), ("source.watchPaths", "[]"), ("source.repo", "\"\""),
            ("deploy.pageCheck", "true"), ("deploy.liveness", "false"), ("networking.aliases", "{}"), ("source.request.method", "\"GET\""), ("source.request.timeoutSeconds", "30"), ("deploy.drainSeconds", "10"),
            ("deploy.shmSizeMB", "64"), ("deploy.maxRestarts", "10"), ("deploy.healthcheckTimeout", "300"), ("source.mode", "\"http\""),
        }) Assert.False(Set(path, value), $"{path} {value}");
        // Stopping the old version at once is a choice, not an empty field, and so is a function that may stop.
        foreach (var (path, value) in new[]
        {
            ("deploy.replicas", "3"), ("deploy.overlapSeconds", "0"), ("deploy.scale", "{}"), ("deploy.scale", "{\"minInstances\":0}"), ("deploy.pageCheck", "false"), ("deploy.liveness", "true"), ("source.watchPaths", "[\"a\"]"),
        }) Assert.True(Set(path, value), $"{path} {value}");
        // Nothing stands where a path goes through something else.
        Assert.Null(Saved("""{"deploy":"x"}""")["deploy.replicas"]);
        Assert.Null(Saved("""{"deploy":{"resources":{"memoryMB":0}}}""").Number("deploy.resources.memoryMB"));
        Assert.True(Set("source.autoUpdate", "{\"startHour\":1}"));
        Assert.Equal(("", null, 0), (Saved("""{"a":1}""").Text("a"), Saved("""{"a":"1"}""").Number("a"), Saved("""{"a":"b"}""").List("a").Count));
    }

    [Fact]
    public void KnowsASwitchThatIsOnByItself()
    {
        Assert.Equal([true, true, false], new[] { "{}", """{"deploy":{"pageCheck":true}}""", """{"deploy":{"pageCheck":false}}""" }.Select(one => Saved(one).On("deploy.pageCheck")));
        Assert.False(Saved("{}").On("deploy.liveness"));
        Assert.Equal("Not deployed yet · now on", Saved("""{"deploy":{"pageCheck":false}}""", "{}").Waiting("deploy.pageCheck"));
        Assert.Null(Saved("""{"deploy":{"pageCheck":true}}""", "{}").Waiting("deploy.pageCheck"));
    }

    [Fact]
    public void SaysWhatWaitsForADeploy()
    {
        const string changed = """{"deploy":{"startCommand":"node server.js","resources":{"memoryMB":512}}}""";
        Assert.Equal("Not deployed yet", Saved(changed, "{}").Waiting("deploy.startCommand"));
        Assert.Equal("Not deployed yet · now npm start", Saved(changed, """{"deploy":{"startCommand":"npm start"}}""").Waiting("deploy.startCommand"));
        Assert.Equal("Not deployed yet · now 1 GB", Saved(changed, """{"deploy":{"resources":{"memoryMB":1024}}}""").Waiting("deploy.resources.memoryMB"));
        Assert.Null(Saved(changed, "{}").Waiting("deploy.replicas"));
        // Nothing before the first deployment, and not a default that was edited and put back, however the deployment wrote it.
        Assert.Null(Saved(changed).Waiting("deploy.startCommand"));
        Assert.Null(Saved("{}", """{"deploy":{"maxRestarts":10}}""").Waiting("deploy.maxRestarts"));
        Assert.Null(Saved("""{"source":{"watchPaths":["a","b"]}}""", """{"source":{"watchPaths":["a","b"]}}""").Waiting("source.watchPaths"));
        Assert.Equal("Not deployed yet · now a, b", Saved("""{"source":{"watchPaths":["b","a"]}}""", """{"source":{"watchPaths":["a","b"]}}""").Waiting("source.watchPaths"));
        // With more than one there is no one value that runs.
        Assert.Equal("Not deployed yet", Saved("{}", """{"deploy":{"healthcheckPath":"/a","liveness":true}}""").Waiting("deploy.healthcheckPath", "deploy.liveness"));
        Assert.Equal("Not deployed yet · now /a", Saved("{}", """{"deploy":{"healthcheckPath":"/a"}}""").Waiting("deploy.healthcheckPath", "deploy.liveness"));
        Assert.Equal($"Not deployed yet · now a b {new string('x', 196)}…", SavedSettings.NotDeployed($"a\n  b {new string('x', 300)}"));
    }

    [Fact]
    public void MeasuresAgainstTheDeploymentOnItsWay()
    {
        const string two = """{"deploy":{"replicas":2}}""";
        Deployment With(string status, string config) => new(There, status, Now, Config: new(null) { All = Json(config) });
        Assert.Null(KnownSettings.Deployed(Known("{}").Item));
        Assert.Equal("""{"deploy":{"replicas":2}}""", KnownSettings.Deployed(Known("{}", two).Item)!.Value.GetRawText());
        Assert.Equal("{}", KnownSettings.Deployed(Known("{}", two, next: With("building", "{}")).Item)!.Value.GetRawText());
        Assert.Null(KnownSettings.Deployed(Known("{}", two, by: one => one with { Status = "removed" }).Item));
        Assert.Null(KnownSettings.Deployed(Known("{}", two, next: With("removed", "{}")).Item));
    }

    [Fact]
    public void KeepsAllThatADeploymentWasMadeWith()
    {
        var read = JsonSerializer.Deserialize("""{"id":"11111111-0000-7000-8000-000000000001","status":"active","createdAt":"2026-12-16T12:00:00Z","config":{"source":{"type":"image","image":"nginx"},"deploy":{"user":"node"}},"replicaNodes":["11111111-0000-7000-8000-000000000002"]}""", Answers.Default.Deployment)!;
        Assert.Equal(("nginx", "node", There), (read.Config!.Source!.Image, new SavedSettings(read.Config.All!.Value).Text("deploy.user"), read.ReplicaNodes!.Single()));
        Assert.Null(JsonSerializer.Deserialize("""{"id":"11111111-0000-7000-8000-000000000001","status":"active","createdAt":"2026-12-16T12:00:00Z","config":null}""", Answers.Default.Deployment)!.Config);
        Assert.Equal("nginx", JsonSerializer.Deserialize(JsonSerializer.Serialize(read, Answers.Default.Deployment), Answers.Default.Deployment)!.Config!.Source!.Image);
    }

    // ---- Where it comes from

    [Fact]
    public void ShowsARepositoryAndFoldsHowItIsBuilt()
    {
        var plain = Known("""{"source":{"type":"repo","repo":"https://github.com/acme/api.git","autoDeploy":false}}""", "{}");
        Assert.Equal(["Repository: acme/api [Not deployed yet]", "Branch: Default branch", "Deploy on push: Off", "- Root directory: /", "- Builder: Automatic", "- Build command: Automatic", "- Watch paths: Everything"], Said(AppSettings.Source(plain)));
        Assert.Equal(SettingSign.Repository, AppSettings.Source(plain).Lines[0].Sign);
        var set = Known("""{"source":{"type":"repo","repo":"git.acme.dev/x/y","branch":"main","autoDeploy":true,"waitForCI":true,"rootDir":"./apps/api/"},"build":{"buildCommand":"npm run build"}}""") with { Servers = [.. Servers, new(Mail, "builder", true)] };
        Assert.Equal(["Repository: git.acme.dev/x/y", "Branch: main", "Deploy on push: On", "Wait for checks: On", "Root directory: ./apps/api/", "Builder: Automatic", "Build command: npm run build", "Build on a build server: Off", "- Watch paths: /apps/api"], Said(AppSettings.Source(set)));
        Assert.Equal(CodeLanguage.Shell, The(AppSettings.Source(set), "Build command").Language);
        Assert.Equal((true, false), (The(AppSettings.Source(set), "Branch").IsCode, The(AppSettings.Source(plain), "Branch").IsCode));
    }

    [Fact]
    public void AsksABuilderOnlyWhatItCanBeTold()
    {
        string[] Built(string build, string watch = "[]") => [.. Said(AppSettings.Source(Known($$"""{"source":{"type":"repo","repo":"a/b","watchPaths":{{watch}}},"build":{{build}}}"""))).Skip(3)];
        Assert.Equal(["Builder: Static files", "Directory to serve: Automatic", "Single-page app: On", "- Root directory: /", "- Watch paths: Everything"], Built("""{"builder":"static","spaFallback":true}"""));
        Assert.Equal(["Builder: Dockerfile", "Dockerfile path: deploy/Dockerfile", "Watch paths: /api/**", "- Root directory: /"], Built("""{"builder":"dockerfile","dockerfilePath":"deploy/Dockerfile"}""", "[\"/api/**\"]"));
        Assert.Equal(["Builder: Railpack", "Build command: Automatic", "Build on a build server: On", "Watch paths: 2 patterns", "- Root directory: /"], Built("""{"builder":"railpack","buildServer":true}""", "[\"a\",\"b\"]"));
        Assert.Equal("A push is deployed only when it changes a file that matches. Without a pattern, every push is.", AppSettings.Watches(Saved("{}")));
        Assert.EndsWith(" Without a pattern, every push that changes /\u2060apps/api is.", AppSettings.Watches(Saved("""{"source":{"rootDir":"./apps/api"}}""")));
        SettingLine Watch(string paths) => The(AppSettings.Source(Known($$"""{"source":{"type":"repo","watchPaths":{{paths}} } }""")), "Watch paths");
        Assert.Equal("2 patterns", The(AppSettings.Source(Known("""{"source":{"type":"repo","rootDir":"apps/api","watchPaths":["a","b"]}}""")), "Watch paths").Value);
        Assert.Equal([(SettingWay.None, false), (SettingWay.None, true), (SettingWay.WatchPaths, false)], new[] { "[]", "[\"a\"]", "[\"a\",\"b\"]" }.Select(one => (Watch(one).Way, Watch(one).IsCode)));
    }

    [Fact]
    public void KnowsWhenNothingIsConnected()
    {
        Assert.Equal(["Source: None"], Said(AppSettings.Source(Known("{}"))));
        Assert.Equal(["Source: None"], Said(AppSettings.Source(Known("{}", "{}", by: one => one with { Source = new(Upload: "") }))));
        var uploaded = Known("{}", "{}", by: one => one with { Source = new(Upload: "u1") });
        Assert.Equal(["Deployed from a computer", "- Root directory: /", "- Builder: Automatic", "- Build command: Automatic"], Said(AppSettings.Source(uploaded)));
        Assert.Equal(["Deployed from a computer"], Said(AppSettings.Source(Known("{}", "{}", next: new(There, "building", Now, Source: new(Upload: "u2"))))).Take(1));
    }

    [Fact]
    public void ShowsWhatRunsAFunction()
    {
        string[] Function(string saved, string? deployed = null) => Said(AppSettings.Source(Known(saved, deployed) with { Runtimes = [new("bun", "Bun"), new("python", "Python")] }));
        Assert.Equal(["Runtime: Bun 1.3.14", "Runs: On requests"], Function("""{"source":{"type":"code","runtime":"bun","runtimeVersion":"1.3.14-1"}}"""));
        Assert.Equal(["Runtime: Python 3.13 [Not deployed yet · now 3.12-1]", "Runs: Always", "Repository: acme/jobs · mail · main"],
            Function("""{"source":{"type":"code","mode":"worker","runtime":"python","runtimeVersion":"3.13","repo":"acme/jobs","rootDir":"mail","branch":"main"}}""", """{"source":{"mode":"worker","repo":"acme/jobs","runtimeVersion":"3.12-1"}}"""));
        // One this installation does not know, with a schedule.
        var odd = AppSettings.Source(Known("""{"source":{"type":"code","runtime":"deno"},"deploy":{"cronSchedule":"0 3 * * *"}}"""));
        Assert.Equal(["Runtime: Deno", "Runs: On a schedule"], Said(odd));
        Assert.Equal(SettingWay.Schedule, odd.Lines[1].Way);
    }

    [Fact]
    public void ShowsAnImageAndHowItStaysUpToDate()
    {
        var known = Known("""{"source":{"type":"image","image":"ghcr.io/acme/api:1.2"}}""");
        Assert.Equal(["Image: ghcr.io/acme/api:1.2", "Update automatically: Off"], Said(AppSettings.Source(known)));
        var more = Known("""{"source":{"type":"image","image":"ghcr.io/acme/api:1","autoUpdate":{"startHour":2,"endHour":5,"days":[6]}}}""") with
        {
            Newer = new(Mail, CurrentVersion: "1.2", LatestVersion: "1.3", FoundAt: Now.AddHours(-2)),
            Registries = new([new("ghcr.io", "bot"), new("ghcr.io/acme", "acme-bot"), new("ghcr.io/ac", "other")]),
        };
        Assert.Equal(["Image: ghcr.io/acme/api:1", "Newer image: 1.2 → 1.3", "Update automatically: On", "Update window: Sat, 02:00–05:00 UTC", "Credentials: acme-bot at ghcr.io/acme"], Said(AppSettings.Source(more)));
        Assert.Equal("Found 2 hr ago. It is deployed by itself on Saturday 02:00 UTC.", The(AppSettings.Source(more), "Newer image").Hint);
        Assert.Null(The(AppSettings.Source(known with { Newer = new(Mail) }), "Newer image").Hint);
        Assert.Equal(["sha256:bed062421302", "1.3", "1.3", "sha256:bed0", ""], new NewerImage[]
        {
            new(Mail, LatestDigest: "sha256:bed0624213020011"), new(Mail, CurrentVersion: "1.3", LatestVersion: "1.3"), new(Mail, CurrentVersion: "", LatestVersion: "1.3"), new(Mail, LatestDigest: "sha256:bed0"), new(Mail),
        }.Select(one => one.Change));
    }

    [Theory]
    [InlineData("nginx", "docker.io")]
    [InlineData("nginx:1.27", "docker.io")]
    [InlineData("docker.io/library/nginx@sha256:abc", "docker.io")]
    [InlineData("index.docker.io/acme/api", "docker.io/acme")]
    [InlineData("acme/api:2", "docker.io/acme")]
    [InlineData("acmes/api:2", "docker.io")]
    [InlineData("GHCR.io/Acme/api", "ghcr.io/acme")]
    [InlineData("localhost:5000/api:1", "localhost:5000")]
    [InlineData("localhost/api:1", null)]
    [InlineData("my.image", "docker.io")]
    [InlineData("quay.io/acme/api", null)]
    [InlineData("", null)]
    [InlineData("ghcr.io/acme", "ghcr.io/acme")]
    public void FindsTheAccountAnImageIsPulledWith(string image, string? registry) =>
        Assert.Equal(registry, new Registries([.. new[] { "docker.io", "docker.io/acme", "ghcr.io/acme", "localhost:5000" }.Select(one => new RegistryAccount(one, "x"))]).For(image)?.Registry);

    [Fact]
    public void SaysWhenAnUpdateIsTaken()
    {
        static UpdateWindow Window(int start, int end, params int[] days) => new(start, end, days);
        static string Next(UpdateWindow window, int day, int hour) => window.Next(new(2026, 12, day, hour, 30, 0, TimeSpan.Zero));
        Assert.Equal("within minutes", Next(Window(2, 5), 16, 3));
        Assert.Equal("on Thursday 02:00 UTC", Next(Window(2, 5), 16, 12));
        Assert.Equal("on Thursday 02:00 UTC", Next(Window(2, 5), 16, 5));
        Assert.Equal("on Saturday 02:00 UTC", Next(Window(2, 5, 6), 16, 12));
        // Saturday nights: open on Sunday 01:30, as Saturday's window runs until 04:00.
        Assert.Equal("within minutes", Next(Window(22, 4, 6), 20, 1));
        Assert.Equal("on Saturday 22:00 UTC", Next(Window(22, 4, 6), 16, 12));
        Assert.Equal("within minutes", Next(Window(3, 3), 16, 12));
        Assert.Equal("never", Next(Window(2, 5, 9), 16, 12));
        // The whole of Monday, from midnight on.
        Assert.Equal("within minutes", Next(Window(3, 3, 1), 14, 1));
        Assert.Equal("on Monday 00:00 UTC", Next(Window(3, 3, 1), 15, 1));
        Assert.Equal(
            ["Every day, 02:00–05:00 UTC", "Mon, Sat, Sun, 22:00–04:00 UTC", "Every day", "Weekdays, 02:00–05:00 UTC", "Weekends", "Mon–Sat", "Mon, Tue", "Every day"],
            new[] { Window(2, 5), Window(22, 4, 0, 6, 1), Window(3, 3), Window(2, 5, 1, 2, 3, 4, 5), Window(3, 3, 0, 6), Window(3, 3, 1, 2, 3, 4, 5, 6), Window(1, 1, 2, 1), Window(1, 1, 0, 1, 2, 3, 4, 5, 6) }.Select(one => one.Words));
        Assert.Equal("Every day, 02:00–05:00 UTC", UpdateWindow.Of(Saved("""{"source":{"autoUpdate":{}}}"""))!.Words);
        Assert.Equal("Every day, 00:00–05:00 UTC", UpdateWindow.Of(Saved("""{"source":{"autoUpdate":{"startHour":0}}}"""))!.Words);
        Assert.Null(UpdateWindow.Of(Saved("""{"source":{"autoUpdate":null}}""")));
    }

    [Fact]
    public void ShowsTheRequestAJobSends()
    {
        Assert.Equal(["URL: None", "Method: GET", "Headers: None", "Body: None", "Retries: 0", "Timeout: 30 s"], Said(AppSettings.Source(Known("""{"source":{"type":"http"}}"""))));
        var all = AppSettings.Source(Known("""{"source":{"type":"http","request":{"url":"https://a.dev/${{X}}","method":"POST","headers":["A: 1","B: 2"],"body":"{}","retries":3,"timeoutSeconds":5}}}""",
            """{"source":{"request":{"url":"https://a.dev/${{X}}","headers":["A: 1"],"body":"{}","retries":3,"timeoutSeconds":5}}}"""));
        Assert.Equal(["URL: https://a.dev/${{X}}", "Method: POST [Not deployed yet]", "Headers: A: 1\nB: 2 [Not deployed yet · now A: 1]", "Body: {}", "Retries: 3", "Timeout: 5 s"], Said(all));
        Assert.Equal([CodeLanguage.Value, CodeLanguage.None, CodeLanguage.Headers, CodeLanguage.Value], all.Lines.Take(4).Select(one => one.Language));
    }

    [Fact]
    public void OnlySendsUntilAFolderIsDeployedOverIt()
    {
        const string request = """{"source":{"type":"http"}}""";
        KnownSettings Uploaded(string? upload, string saved = request) => Known(saved, "{}", by: one => one with { Source = new(Upload: upload) });
        Assert.Equal([true, true, true, false, false], new[] { Known(request), Uploaded(null), Uploaded(""), Uploaded("u1"), Uploaded(null, """{"source":{"type":"image"}}""") }.Select(one => one.OnlySends));
        // Nothing listens there, unless an address was left from before.
        Assert.False(AppSettings.Listens(Known(request)));
        Assert.True(AppSettings.Listens(Known("{}")));
        Assert.True(AppSettings.Listens(Known(request) with { Domains = [new("a.dev", null, null)] }));
        Assert.True(AppSettings.Listens(Known(request) with { Ports = [new("a.dev", 1, 2)] }));
        Assert.True(AppSettings.Listens(Known("""{"source":{"type":"http"},"networking":{"port":80}}""")));
    }

    // ---- How it is reached

    [Fact]
    public void ShowsWhereTheOthersReachIt()
    {
        var known = Known("""{"networking":{"aliases":["api","db","","cache"]}}""");
        var line = AppSettings.Inside(known).Lines[0];
        Assert.Equal("Private address: api.servera.internal (Also db, cache)", Said(line));
        Assert.Equal(("api.servera.internal", "Copy api.servera.internal"), line.Copies);
        Assert.Equal("The other services in production reach it here, and nothing outside does. “api” is enough too.", line.Hint);
        Assert.Equal(["Automatic", "Automatic, 8080", "3000"], new[] { known, known with { Variables = new([], Port: 8080) }, Known("""{"networking":{"port":3000}}""") with { Variables = new([], Port: 3000) } }.Select(one => AppSettings.Inside(one).Lines[1].Value));
    }

    private static Domain Dns(string state, string hostname = "www.acme.dev", string[]? names = null, string detail = "As the server says it.", string? host = null, string? provider = null, string[]? found = null, DateTimeOffset? until = null) =>
        new(hostname, "custom", new(state, provider, detail, found, null, until, host), Records: [.. (names ?? ["www"]).Select(name => new DnsRecord("CNAME", name, "shop.example.net"))]);

    [Fact]
    public void SaysWhatToDoWithTheRecordsOfADomain()
    {
        Assert.Equal("Make this DNS record where acme.dev is managed. Servera looks for it by itself.", Dns("missing").Advice());
        Assert.Equal("Make these DNS records where acme.dev is managed. Servera looks for them by itself.", Dns("unchecked", "acme.dev", ["@", "@"]).Advice());
        Assert.Equal("Change its DNS record to this one where acme.dev is managed. Servera looks for it by itself.", Dns("elsewhere").Advice());
        Assert.Equal("Change its DNS record to these where acme.co.uk is managed. Servera looks for them by itself.", Dns("elsewhere", "*.stores.acme.co.uk", ["*.stores", "a"]).Advice());
        Assert.Equal("Make this DNS record in Cloudflare, set to DNS only (grey cloud) until it is live. Servera looks for it by itself.", Dns("missing", host: "Cloudflare").Advice());
        Assert.Equal("The DNS lookup failed: i/o timeout. Servera asks again by itself.",
            Dns("error", detail: "The DNS lookup failed: lookup www.acme.dev on 1.1.1.1:53: read udp 172.21.0.4:47632->1.1.1.1:53: i/o timeout").Advice());
        Assert.Equal("As the server says it.", Dns("live").Advice());
        Assert.Equal("As the server says it.", Dns("elsewhere", names: []).Advice());
        Assert.Equal("Make an A record for shop.acme.dev with this server’s address.", Dns("missing", "shop.acme.dev", []).Advice());
        Assert.Equal("CNAME shop.up.railway.app · A 66.33.22.110", Dns("elsewhere", found: ["CNAME shop.up.railway.app.", "A 66.33.22.110"]).Found());
        Assert.Null(Dns("missing", found: []).Found());
        Assert.StartsWith("Make this DNS record where acme.dev is", Dns("missing", "acme.dev", ["_acme-challenge"]).Advice());
        // A record that is named like the whole domain is made in its own zone.
        Assert.StartsWith("Make this DNS record where acme.dev is", Dns("missing", "acme.dev", ["acme.dev"]).Advice());
    }

    [Fact]
    public void TellsTheWholeStoryOfADomain()
    {
        var until = new DateTimeOffset(2027, 3, 4, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal("As the server says it. It renews by itself before 4 Mar 2027.", Dns("live", until: until).Story(Now));
        Assert.Equal("As the server says it.", Dns("ready", until: until).Story(Now));
        var unknown = Dns("missing") with { Records = [new("A", "www", "this server's public IP")] };
        Assert.Equal("Servera does not know this server’s public address.", unknown.Story(Now));
        Assert.Equal(Dns("missing").Advice(), Dns("missing").Story(Now));
        Assert.Equal("As the server says it.", (Dns("live") with { Records = unknown.Records }).Story(Now));
        var made = new DomainInCloudflare(Now.AddHours(-3), [new(true)]);
        Assert.Equal("Its record is in Cloudflare. Public DNS shows it within a few minutes, and Servera looks for it by itself.", (Dns("missing") with { Cloudflare = made }).Story(Now));
        Assert.Equal("As the server says it. Its record was set up through Cloudflare 3 hr ago, proxied.", (Dns("live") with { Cloudflare = made }).Story(Now));
        Assert.Equal("As the server says it. Its record was set up through Cloudflare 3 hr ago. Cloudflare’s proxy is not back on yet. It said no.", (Dns("live") with { Cloudflare = made with { Created = [new(false)], Proxy = true, ProxyTrouble = "It said no." } }).Story(Now));
        Assert.EndsWith("Cloudflare’s proxy goes back on once the domain is live.", (Dns("ready") with { Cloudflare = made with { Proxy = true } }).Story(Now));
        Assert.EndsWith("Cloudflare’s proxy is not back on yet.", (Dns("ready") with { Cloudflare = made with { Proxy = true, ProxyHeld = true } }).Story(Now));
        // What needs nobody's hand is not asked for.
        Assert.Equal([false, true], new[] { "ready", "live" }.Select(state => (Dns(state) with { Cloudflare = new(ProxyTrouble: "no") }).IsProxyStuck()));
        Assert.Equal([1, 0, 0, 1, 1], new[] { Dns("missing"), Dns("missing") with { Cloudflare = made }, Dns("ready"), Dns("live"), Dns("live") with { Cloudflare = made } }.Select(one => one.Asked().Count));
        Assert.Equal([true, true, false, true, false, false], new[] { Dns("missing"), Dns("unchecked"), Dns("unchecked") with { Kind = "generated" }, Dns("proxied"), Dns("live"), Dns("ready") }.Select(one => one.Waits()));
    }

    [Fact]
    public void ListsTheAddressesOfAnApp()
    {
        var known = Known("{}", "{}") with
        {
            Domains =
            [
                Dns("live", until: new(2027, 3, 4, 12, 0, 0, TimeSpan.Zero)) with { Protected = true, RateLimit = new(1500, 60), TargetPort = 3000 },
                new("web.localhost", "generated", new("local")), new("new.acme.dev", "custom", null), Dns("missing", "shop.acme.dev", []), Dns("elsewhere", provider: "Vercel"), Dns("ready", provider: "Cloudflare"),
                Dns("live", "*.acme.dev") with { Cloudflare = new(ProxyTrouble: "no"), RateLimit = new(5, 1) }, Dns("error") with { RateLimit = new(7, 3600) }, Dns("proxied") with { RateLimit = new(9, 90) },
            ],
            Ports = [new("proxy.acme.dev", 10001, 5432)],
        };
        var (lines, more) = DomainWords.Of(known, all: false);
        Assert.Equal(0, more);
        Assert.Equal(
            [
                ("www.acme.dev", "Live, certificate until 4 Mar 2027", null, "Team only · 1,500/min · port 3000", null), ("web.localhost", "On this computer only", null, "", null), ("new.acme.dev", "Checking…", "Checking…", "", null),
                ("shop.acme.dev", "No DNS record", "No DNS record", "", "Details"), ("www.acme.dev", "Points to Vercel", "Points to Vercel", "", "Set Up"), ("www.acme.dev", "Waiting for Cloudflare", "Waiting for Cloudflare", "", "Details"),
                ("*.acme.dev", "Live", "Cloudflare proxy is off", "5/s", "Details"), ("www.acme.dev", "Check failed", "Check failed", "7/hr", "Details"), ("www.acme.dev", "Behind Cloudflare proxy", "Behind Cloudflare proxy", "9/90s", "Set Up"),
                ("proxy.acme.dev:10001", "Open", null, "TCP · port 5432", (string?)null),
            ],
            lines.Select(one => (one.Name, one.Dot, one.Says?.Label, one.Alone, one.Way)));
        Assert.Equal([true, false, true], new[] { lines[0], lines[1], lines[2] }.Select(one => one.Word != null));
        Assert.Equal(["https://www.acme.dev/", "http://web.localhost/", null, null], new[] { lines[0], lines[1], lines[6], lines[9] }.Select(one => one.Url?.ToString()));
        var stopped = DomainWords.Of(known with { Item = known.Item with { Deployment = null } }, all: false).Lines[^1];
        Assert.Equal(("Open, and nothing answers until the service runs", Tone.Neutral), (stopped.Dot, stopped.Word!.Tone));
    }

    [Fact]
    public void HoldsBackTheManyThatAreWell()
    {
        KnownSettings Of(int well) => Known("{}") with { Domains = [.. Enumerable.Range(0, well).Select(i => Dns("live", $"{i}.acme.dev")), Dns("missing", "lost.acme.dev")] };
        Assert.Equal((11, 0), (DomainWords.Of(Of(10), all: false).Lines.Count, DomainWords.Of(Of(10), all: false).More));
        var (lines, more) = DomainWords.Of(Of(12), all: false);
        Assert.Equal((9, 4, "lost.acme.dev"), (lines.Count, more, lines[^1].Name));
        // One that was not looked at yet is not known to be well.
        Assert.Equal(0, DomainWords.Of(Of(0) with { Domains = [.. Enumerable.Range(0, 12).Select(i => Dns("unchecked", $"{i}.acme.dev"))] }, all: false).More);
        Assert.Equal((13, 0), (DomainWords.Of(Of(12), all: true).Lines.Count, DomainWords.Of(Of(12), all: true).More));
    }

    // ---- How it runs

    [Fact]
    public void ShowsHowAnAppRuns()
    {
        Assert.Equal(
            [
                "Start command: Automatic", "Pre-deploy command: None", "Health check: Automatic", "- Cron schedule: None", "- Check pages before going live: On", "- Restart policy: On failure", "- Maximum restarts: 10",
                "- User: Automatic", "- Working directory: Automatic", "- Shared memory: 64 MB", "- Overlap: 10 s", "- Draining: 10 s",
            ], Said(AppSettings.Running(Known("{}"))));
        var set = Known("""{"deploy":{"startArgs":["/app","two words"],"preDeployCommand":"migrate","healthcheckPath":"/health","healthcheckTimeout":60,"pageCheck":false,"restartPolicy":"never","user":"node","shmSizeMB":256,"overlapSeconds":0,"drainSeconds":30}}""", "{}");
        Assert.Equal(
            [
                "Start command: /app 'two words' [Not deployed yet]", "Pre-deploy command: migrate [Not deployed yet]", "Health check: /health · 60 s [Not deployed yet]", "Check pages before going live: Off [Not deployed yet · now on]",
                "Restart policy: Never [Not deployed yet]", "User: node [Not deployed yet]", "Shared memory: 256 MB [Not deployed yet]", "Overlap: 0 s [Not deployed yet]", "Draining: 30 s [Not deployed yet]",
                "- Cron schedule: None", "- Working directory: Automatic",
            ], Said(AppSettings.Running(set)));
        Assert.Equal("30 s", The(AppSettings.Running(Known("""{"deploy":{"drainSeconds":30}}""")), "Overlap").Value);
        // With a volume there are never two versions, and an installation from before ADR 0105 opens no pages.
        foreach (var one in new[] { Known("{}", volumes: [new(null, "data", "/data")]), Known("{}") with { Variables = new([]) } }) Assert.DoesNotContain(AppSettings.Running(one).Folded, line => line.Title.StartsWith("Check pages", StringComparison.Ordinal));
        Assert.Contains(AppSettings.Running(Known("{}") with { Variables = new([], Public: []) }).Folded, line => line.Title.StartsWith("Check pages", StringComparison.Ordinal));
    }

    [Fact]
    public void ShowsNothingThatAKindHasNoUseFor()
    {
        static string[] Titles(SettingGroup group) => [.. group.Lines.Select(one => one.Title), .. group.Folded.Select(one => $"- {one.Title}")];
        Assert.Equal(["Health check", "- Cron schedule", "- Restart policy", "- Maximum restarts", "- Shared memory", "- Overlap", "- Draining"], Titles(AppSettings.Running(Known("""{"source":{"type":"code"}}"""))));
        Assert.Equal(["Health check", "- Cron schedule", "- Shared memory", "- Overlap", "- Draining"], Titles(AppSettings.Running(Known("""{"source":{"type":"code"},"deploy":{"scale":{}}}"""))));
        Assert.Equal(["Cron schedule", "- Shared memory"], Titles(AppSettings.Running(Known("""{"source":{"type":"code"},"deploy":{"cronSchedule":"0 3 * * *"}}"""))));
        Assert.Equal(["Cron schedule"], Titles(AppSettings.Running(Known("""{"source":{"type":"http"},"deploy":{"cronSchedule":"0 3 * * *"}}"""))));
        // What is set all the same is there to be seen.
        Assert.Equal(["Cron schedule", "Start command", "Pre-deploy command", "Health check", "Restart policy", "Maximum restarts", "User", "Overlap"],
            Titles(AppSettings.Running(Known("""{"source":{"type":"http"},"deploy":{"cronSchedule":"0 3 * * *","startCommand":"a","preDeployCommand":"b","healthcheckCommand":"c","maxRestarts":3,"user":"d","overlapSeconds":0}}"""))));
    }

    [Fact]
    public void KnowsACommandFromAList()
    {
        SettingLine Start(string saved, string? deployed = null) => AppSettings.Started(Saved(saved, deployed));
        var list = Start("""{"deploy":{"startArgs":["/app","-v"]}}""", """{"deploy":{"startCommand":"npm start"}}""");
        Assert.Equal(("Start command: /app -v [Not deployed yet · now npm start]", true, CodeLanguage.Shell), (Said(list), list.Hint!.StartsWith("Runs as it is", StringComparison.Ordinal), list.Language));
        // The command wins, and without either the image starts as it is.
        Assert.Equal("npm start", Start("""{"deploy":{"startCommand":"npm start","startArgs":["/app"]}}""").Value);
        Assert.Equal(("Automatic", null, null, false, CodeLanguage.None), (Start("{}").Value, Start("{}").Hint, Start("{}", "{}").Waits, Start("{}").IsCode, Start("{}").Language));
        Assert.Equal("Not deployed yet · now /app -v", Start("{}", """{"deploy":{"startArgs":["/app","-v"]}}""").Waits);
    }

    [Fact]
    public void ShowsACheckWithAllThereIsToIt()
    {
        SettingLine Check(string deploy) => The(AppSettings.Running(Known($$"""{"deploy":{{deploy}}}""")), "Health check");
        Assert.Equal((SettingWay.None, "Automatic", false), (Check("{}").Way, Check("{}").Value, Check("{}").IsCode));
        Assert.Equal((SettingWay.HealthCheck, "curl localhost", true), (Check("""{"healthcheckPath":"/h","healthcheckCommand":"curl localhost"}""").Way, Check("""{"healthcheckPath":"/h","healthcheckCommand":"curl localhost"}""").Value, Check("""{"healthcheckPath":"/h"}""").IsCode));
        Assert.Equal(["Path: /h (It passes when it answers with a 2xx or a redirect within 5 seconds.)", "Give up after: 300 s", "Keep checking: Off (Every 20 seconds. A replica that fails 3 times in a row is restarted.)"],
            AppSettings.HealthCheck(Saved("""{"deploy":{"healthcheckPath":"/h"}}""")).Select(Said));
        Assert.Equal(["Command: test -f x (Runs in the container. It passes when it exits with 0 within 10 seconds.)", "Give up after: 5 s", "Keep checking: On (Every 20 seconds. A replica that fails 3 times in a row is marked unresponsive, and an alert goes out.)"],
            AppSettings.HealthCheck(Saved("""{"deploy":{"healthcheckCommand":"test -f x","healthcheckTimeout":5,"liveness":true,"restartPolicy":"never"}}""")).Select(Said));
    }

    [Fact]
    public void SaysAScheduleInWords()
    {
        SettingLine Timed(string schedule, bool wide = true, bool preview = false, string type = "image") =>
            AppSettings.Running(Known($$"""{"source":{"type":"{{type}}"},"deploy":{"cronSchedule":"{{schedule}}"} }""") with { Wide = wide, Preview = preview }).Lines[0];
        Assert.Equal(["Cron schedule: Daily at 03:00 UTC", "Cron schedule: Every 15 minutes", "Cron schedule: Weekdays at 06:30 UTC (30 6 * * 1-5)", "Cron schedule: 1 2 3 4 *", "Cron schedule: @every 90m"],
            new[] { "0 3 * * *", " */15 * * * * ", "30 6 * * 1-5", "1 2 3 4 *", "@every 90m" }.Select(one => Said(Timed(one))));
        Assert.Equal(("Cron schedule: None", false), (Said(The(AppSettings.Running(Known("{}")), "Cron schedule")), The(AppSettings.Running(Known("{}")), "Cron schedule").IsCode));
        // What checks it stays in sight.
        Assert.Equal("Health check: /up", Said(AppSettings.Running(Known("""{"source":{"type":"image"},"deploy":{"cronSchedule":"0 3 * * *","healthcheckPath":"/up"}}""")).Lines.Single(one => one.Title == "Health check")));
        Assert.Equal([(false, false), (false, true), (true, false)], new[] { "0 3 * * *", "30 6 * * 1-5", "1 2 3 4 *" }.Select(one => (Timed(one).IsCode, Timed(one).NoteIsCode)));
        var narrow = Timed("30 6 * * 1-5", wide: false);
        Assert.Equal(("Cron schedule: 30 6 * * 1-5 (Weekdays at 06:30 UTC)", true, false), (Said(narrow), narrow.IsCode, narrow.NoteIsCode));
        Assert.Equal("Cron schedule: Daily at 03:00 UTC", Said(Timed("0 3 * * *", wide: false)));
        // A preview sends no request by itself.
        var byHand = Timed("30 6 * * 1-5", wide: false, preview: true, type: "http");
        Assert.Equal(("Cron schedule: Weekdays at 06:30 UTC (Only with Run Now in a preview)", false, false), (Said(byHand), byHand.IsCode, byHand.NoteIsCode));
        Assert.Null(Timed("0 3 * * *", preview: true).Note);
    }

    // ---- Where it runs, and how much of it

    [Fact]
    public void NamesTheServer()
    {
        static string Server(KnownSettings known) => Said(AppSettings.Scale(known).Lines[0]);
        Assert.Equal("Server: Chosen when it is deployed", Server(Known("{}")));
        Assert.Equal("Server: fsn1-a", Server(Known("{}", "{}")));
        Assert.Equal("Server: fsn1-b, fsn1-a", Server(Known("{}", "{}", by: one => one with { ReplicaNodes = [There, Here, There, Mail] })));
        Assert.Equal("Server: fsn1-b (It runs on fsn1-a until the new deployment is live)", Server(Known("{}", "{}", next: new(There, "building", Now, NodeId: There))));
        Assert.Equal("Server: fsn1-a", Server(Known("{}", "{}", next: new(There, "building", Now, NodeId: Here))));
        Assert.Equal("Server: Moving (Copying the data to fsn1-b: 1.0 GB of 2.0 GB)", Server(Known("{}", "{}", next: new(There, "moving", Now, "Copying the data to fsn1-b: 1.0 GB of 2.0 GB", NodeId: There))));
        Assert.Equal("Server: Moving to fsn1-b (Checking it)", Server(Known("{}", "{}", next: new(There, "moving", Now, "Checking it", NodeId: There))));
        Assert.Equal("Server: Moving to another server", Server(Known("{}", "{}", next: new(There, "moving", Now))));
        Assert.True(AppSettings.Scale(Known("{}") with { Servers = null }).Lines[0].Coming);
        var failed = AppSettings.Scale(Known("{}") with { Servers = null, ServersUnread = "not allowed" }).Lines[0];
        Assert.Equal(("Server (Not allowed)", true, "danger"), (Said(failed), failed.Unread, failed.Ink));
    }

    [Theory]
    [InlineData("Copying the data to mac: 72.1 MB of 118.0 MB", 0.611)]
    [InlineData("512.0 MB of 2.0 GB", 0.25)]
    [InlineData("3 GB of 2 GB", 1.0)]
    [InlineData("1 bytes of 0 bytes", null)]
    [InlineData("Checking it", null)]
    [InlineData(null, null)]
    public void SaysHowFarAMoveIs(string? step, double? share) => Assert.Equal(share, AppSettings.Moved(step) is { } n ? Math.Round(n, 3) : null);

    [Fact]
    public void ShowsHowMuchOfAServerItTakes()
    {
        static string[] Scale(KnownSettings known) => [.. Said(AppSettings.Scale(known)).Skip(1)];
        Assert.Equal(["Replicas: 1", "Memory limit: No limit", "CPU limit: No limit", "Volume: None"], Scale(Known("{}")));
        Assert.Equal(["Replicas: 3", "Memory limit: 1.5 GB", "CPU limit: 0.5 vCPU", "Volume: None"], Scale(Known("""{"deploy":{"replicas":3,"resources":{"memoryMB":1536,"cpus":0.5}}}""")));
        Assert.Equal(["1000 MB", "1100 MB", "1 GB", "128 MB", "512 MB"], new[] { 1000, 1100, 1024, 128, 512 }.Select(mb => The(AppSettings.Scale(Known($$"""{"deploy":{"resources":{"memoryMB":{{mb}} } } }""")), "Memory limit").Value));
        Assert.Equal(["Replicas: 1, because of its volume", "Memory limit: No limit", "CPU limit: No limit", "Volume: /data · 2 KB", "Volume: cache [Not deployed yet]"],
            Scale(Known("""{"deploy":{"replicas":3}}""", """{"deploy":{"replicas":3}}""", volumes: [new(Here, "data", "/data", Here, 2048), new(There, "cache", null)])));
        // Before the first deployment nothing stands out.
        Assert.Equal("Volume: cache", Scale(Known("{}", volumes: [new(There, "cache", null, UsedBytes: 0)]))[^1]);
        // A schedule runs one at a time, and a request takes nothing.
        Assert.Equal(["Memory limit: No limit", "CPU limit: No limit", "Volume: None"], Scale(Known("""{"deploy":{"cronSchedule":"0 3 * * *"}}""")));
        Assert.Equal(["Replicas: 2", "Memory limit: No limit", "CPU limit: No limit", "Volume: None"], Scale(Known("""{"deploy":{"cronSchedule":"0 3 * * *","replicas":2}}""")));
        Assert.Empty(Scale(Known("""{"source":{"type":"http"},"deploy":{"cronSchedule":"0 3 * * *"}}""")));
        Assert.Equal(["Memory limit: No limit", "CPU limit: 2 vCPU", "Volume: /d"], Scale(Known("""{"source":{"type":"http"},"deploy":{"cronSchedule":"0 3 * * *","resources":{"cpus":2}}}""", volumes: [new(Here, null, "/d")])));
        Assert.Equal(["Memory limit: 256 MB", "CPU limit: No limit"], Scale(Known("""{"source":{"type":"http"},"deploy":{"cronSchedule":"0 3 * * *","resources":{"memoryMB":256}}}""")));
        // A database has standbys instead, and no way to a volume.
        Assert.Equal(["Memory limit: No limit", "CPU limit: No limit"], Scale(Known("{}", of: one => one with { Kind = "database" })));
    }

    [Fact]
    public void ShowsAFunctionThatScales()
    {
        static string[] Scale(string saved, string? deployed = null) => [.. Said(AppSettings.Scale(Known(saved, deployed))).Skip(1).TakeWhile(one => !one.StartsWith("Memory", StringComparison.Ordinal))];
        static string Function(string deploy) => $$"""{"source":{"type":"code"},"deploy":{{deploy}}}""";
        Assert.Equal(["Scale to zero: Off", "Replicas: 1"], Scale(Function("{}"), "{}"));
        Assert.Equal(["Scale to zero: On [Not deployed yet · now off]", "Instances: Up to 3"], Scale(Function("""{"scale":{"minInstances":0}}"""), "{}"));
        Assert.Equal(["Scale to zero: Off [Not deployed yet · now on]", "Replicas: 1"], Scale(Function("{}"), Function("""{"scale":{}}""")));
        Assert.Equal(["Scale to zero: On", "Instances: 1 to 3 [Not deployed yet · now up to 5]"], Scale(Function("""{"scale":{"minInstances":1,"maxInstances":3}}"""), Function("""{"scale":{"minInstances":0,"maxInstances":5}}""")));
        Assert.Equal(["Scale to zero: On", "Instances: Up to 3 [Not deployed yet]"], Scale(Function("""{"scale":{"minInstances":0,"concurrency":9}}"""), Function("""{"scale":{"minInstances":0}}""")));
        Assert.Equal(["Scale to zero: On", "Instances: Up to 3"], Scale(Function("""{"scale":{}}""")));
        Assert.Equal(["Scale to zero: On", "Instances: Up to 3"], Scale(Function("""{"scale":{}}"""), Function("""{"scale":{}}""")));
        Assert.Equal(["Instances: 2", "Instances: 4"], new[] { """{"scale":{"minInstances":2,"maxInstances":2}}""", """{"scale":{"minInstances":4}}""" }.Select(one => Scale(Function(one))[1]));
        // A worker, and one with a schedule, run like an app.
        Assert.Equal(["Replicas: 1"], Scale("""{"source":{"type":"code","mode":"worker"}}"""));
        Assert.Empty(Scale(Function("""{"cronSchedule":"0 3 * * *"}""")));
        Assert.Equal(["Always running: 0", "At most: 3", "Requests per instance: 50", "Request timeout: 60 s", "Pause after: 60 s", "Stop after: 900 s"], AppSettings.EachInstance(Saved(Function("""{"scale":{}}"""))).Select(Said));
        Assert.Equal(["Always running: 1", "At most: 5", "Requests per instance: 10", "Request timeout: 9 s", "Pause after: Never", "Stop after: 3600 s"],
            AppSettings.EachInstance(Saved(Function("""{"scale":{"minInstances":1,"maxInstances":5,"concurrency":10,"timeoutSeconds":9,"pauseAfterSeconds":-1,"stopAfterSeconds":3600}}"""))).Select(Said));
    }

    [Fact]
    public void ShowsItsNameAndLogo()
    {
        var known = Known("{}") with { Logos = [new("n8n", "n8n")] };
        Assert.Equal(["Name: api", "Icon: Automatic"], Said(AppSettings.Head(known)));
        Assert.Equal(["Icon: n8n", "Icon: PostgreSQL"], new[] { "n8n", "postgres" }.Select(icon => Said(AppSettings.Head(known with { Item = known.Item with { Service = known.Item.Service with { Icon = icon } } }))[1]));
    }

    [Fact]
    public void LeadsToASetting()
    {
        static (string?, string?) In(string kind, string? section, string? target = null) => new SettingPlace(section, target).In(kind);
        Assert.Equal([("Source", null), ("Source", "build.builder"), ("Source", "build.buildServer"), ("Networking", "private"), ("Running", null), ("Running", "deploy.healthcheckPath"), ("Scale", "deploy.scale"), ("Scale", "volume"), ("Alerts", null), (null, null), (null, "icon"), (null, null)],
            new[]
            {
                In("app", "source"), In("app", "build"), In("app", "build", "build.buildServer"), In("app", "networking", "private"), In("app", "deploy"), In("app", "deploy", "deploy.liveness"), In("app", "scale", "deploy.scale.concurrency"), In("app", "storage"),
                In("app", "alerts"), In("app", "danger"), In("app", null, "icon"), In("app", null),
            });
        Assert.Equal([(null, "version"), (null, "public"), (null, "server"), (null, "volume"), (null, "alerts"), (null, "deploy.restartPolicy"), (null, null)],
            new[] { In("database", "database"), In("database", "networking"), In("database", "scale"), In("database", "storage"), In("database", "alerts"), In("database", "deploy", "deploy.maxRestarts"), In("database", "deploy") });
        // Every row an address can name is there.
        KnownSettings known = Known("""{"source":{"type":"repo","autoDeploy":true},"deploy":{"scale":{}}}""") with { Alerts = new([Watch("restarts", 1)], false) };
        var app = new[] { AppSettings.Head(known), AppSettings.Source(known), AppSettings.Inside(known), AppSettings.Running(known), AppSettings.Scale(known), AlertList.Of(known) }.SelectMany(one => one.Lines.Concat(one.Folded)).Select(one => one.Id).ToArray();
        foreach (var id in new[] { "name", "icon", "source.repo", "source.branch", "source.autoDeploy", "source.watchPaths", "build.builder", "private", "networking.port", "deploy.startCommand", "deploy.preDeployCommand", "deploy.healthcheckPath", "deploy.cronSchedule", "deploy.restartPolicy", "server", "deploy.replicas", "deploy.resources.memoryMB", "volume", "alerts" }) Assert.Contains(id, app);
        var database = DatabaseSettings.Of(Postgres()).SelectMany(one => one.Lines.Concat(one.Folded)).Select(one => one.Id).ToArray();
        foreach (var id in new[] { "name", "public", "pooling", "version", "extensions", "standby", "server", "volume", "alerts", "private", "deploy.restartPolicy" }) Assert.Contains(id, database);
        Assert.Equal(new SettingPlace("networking", "private"), Place.Of($"/projects/{There}?service={Mail}&section=networking&target=private")!.Setting);
        Assert.Equal(new SettingPlace(), Place.Of($"/projects/{There}?service={Mail}&section=networking")!.In(ServicePlace.Variables).Setting);
    }

    // ---- What people are told

    private static Alert Watch(string metric, double threshold, string comparison = "above", string? name = null) => new(metric, comparison, threshold, 5, Name: name);

    [Fact]
    public void SaysWhatAnAlertWatchesFor()
    {
        Assert.Equal(
            ["CPU above 80%", "Memory above 90%", "Memory above 512 MB", "Failed requests above 0.5%", "Response time above 1000 ms", "More than 2 restarts", "More than 1 restart", "Fewer than 1 request a minute", "More than 9 requests a minute", "disk above 3"],
            new[]
            {
                Watch("cpu_percent", 80), Watch("memory_percent", 90), Watch("memory_mb", 512), Watch("http_error_rate", 0.5), Watch("http_p95_ms", 1000), Watch("restarts", 2), Watch("restarts", 1), Watch("http_requests", 1, "below"), Watch("http_requests", 9), Watch("disk", 3),
            }.Select(one => one.Watches));
        Assert.Equal(["for 5 min", "in 1 hr 30 min", "in 5 min"], new[] { Watch("cpu_percent", 80), Watch("restarts", 2) with { DurationMinutes = 90 }, Watch("http_p95_ms", 1) }.Select(one => one.Span));
        // A name that only repeats it is none, also one that an older version kept after a change.
        Assert.Equal([null, null, null, null, "Checkout is slow"], new[]
        {
            Watch("cpu_percent", 80, name: "CPU above 80%"), Watch("cpu_percent", 80, name: "cpu_percent above 80"), Watch("cpu_percent", 90, name: "cpu_percent above 80"), Watch("cpu_percent", 90, name: ""), Watch("http_p95_ms", 800, name: "Checkout is slow"),
        }.Select(one => one.GivenName));
        Assert.Equal(["93%", "1.5 GB", "1 restart", "1.3 s", "0 a minute", "3"], new[] { ("cpu_percent", 93.21), ("memory_mb", 1536), ("restarts", 1), ("http_p95_ms", 1290), ("http_requests", 0), ("disk", 3) }.Select(one => Alert.Measured(one.Item1, one.Item2)));
    }

    [Fact]
    public void ListsTheAlerts()
    {
        var known = Known("{}");
        Assert.True(AlertList.Of(known).Lines.Single().Coming);
        Assert.Equal(["Alerts (Not today)"], Said(AlertList.Of(known with { AlertsUnread = "not today" })));
        Assert.Equal(["No alerts"], Said(AlertList.Of(known with { Alerts = new([], false) })));
        var hot = Watch("cpu_percent", 80, name: "Too hot") with { State = "alerting", LastValue = 93.2, StateChangedAt = Now.AddMinutes(-5) };
        var all = known with { Alerts = new([hot, hot with { Enabled = false }, Watch("restarts", 2)], false) };
        Assert.Equal(["These reach no one yet", "Too hot: for 5 min (CPU above 80% · 93% now · began 5 min ago)", "Too hot: Paused (CPU above 80%)", "More than 2 restarts: in 5 min"], Said(AlertList.Of(all)));
        Assert.Equal(["fg-muted", "danger", "fg-muted", "fg-muted"], AlertList.Of(all).Lines.Select(one => one.Ink));
        Assert.Equal(["alerts", null, null, null], AlertList.Of(all).Lines.Select(one => one.Id));
        Assert.Equal(["Too hot (for 5 min · CPU above 80% · 93% now · began 5 min ago)", "Too hot (Paused · CPU above 80%)", "More than 2 restarts (in 5 min)"], Said(AlertList.Of(all with { Wide = false, Alerts = all.Alerts! with { Heard = null } })));
    }

    // ---- A database

    private static KnownSettings Postgres(string saved = """{"source":{"image":"servera/postgres:17"}}""", DatabaseVersion? version = null, string engine = "postgres", bool runs = true) =>
        Known(saved, runs ? """{"source":{"image":"servera/postgres:17"}}""" : null, one => one with { Name = "main", Kind = "database", Template = engine, Database = new DataEngine(engine is "valkey" ? "redis" : engine), Slug = "main" }, volumes: [new(Here, null, "/data", Here)]) with
        {
            Version = version ?? new("17.12", "servera/postgres:17", new("supported", "2029-11-08"), ["18"], CodePoint: true),
            Extensions = [],
            Standby = new("none", Reason: "a standby needs a second server: add one under Servers"),
            Ports = [],
            Alerts = new([]),
        };

    [Fact]
    public void ShowsADatabaseOnOnePage()
    {
        Assert.Equal(
            [
                ["Name: main", "Public access: Off", "Connection pooling: Off"], ["Version: PostgreSQL 17.12", "Extensions: None", "Update automatically: Off"], ["Standby: Needs a second server"],
                ["Server: fsn1-a", "Memory limit: No limit", "CPU limit: No limit", "Volume: /data"], ["No alerts"],
                ["- Private address: main.servera.internal", "- Image: servera/postgres:17", "- Restart policy: Always", "- Start command: Automatic"],
            ], DatabaseSettings.Of(Postgres()).Select(Said));
        // Another engine has less of it, and a standby is its database's.
        Assert.Equal([["Name: main", "Public access: Off"], ["Version: Valkey 9.0.1", "Modules: JSON, Bloom filters, x", "Update automatically: Off"]],
            DatabaseSettings.Of(Postgres(version: new("9.0.1", Modules: ["ReJSON", "bf", "x"], Server: "valkey"), engine: "valkey")).Take(2).Select(Said));
        var standby = Postgres() with { Original = "main" };
        standby = standby with { Item = standby.Item with { Service = standby.Item.Service with { StandbyOf = Here } } };
        Assert.Equal([["Name: main", "Public access: Off"], ["Standby of: main"]], DatabaseSettings.Of(standby).Take(2).Select(Said));
        Assert.Equal(["Private address: main.servera.internal"], Said(DatabaseSettings.Of(standby)[^1]));
        Assert.Equal((SettingWay.Original, 5), (DatabaseSettings.Of(standby)[1].Lines[0].Way, DatabaseSettings.Of(standby).Count));
        Assert.Equal(("Standby of: another database", SettingWay.None), (Said(DatabaseSettings.Of(standby with { Original = null })[1].Lines[0]), DatabaseSettings.Of(standby with { Original = null })[1].Lines[0].Way));
    }

    [Fact]
    public void ShowsHowADatabaseIsReached()
    {
        static string[] Reach(KnownSettings known) => Said(DatabaseSettings.Of(known)[0]);
        var open = Postgres("""{"database":{"pooling":{"enabled":true,"poolSize":1500}}}""") with { Ports = [new("db.acme.dev", 15432, 5432, "postgres")], Reset = new("running", ["Asking", "Deploying api"]) };
        Assert.Equal(
            [
                "Name: main", "Public access: On", "Public address: db.acme.dev:15432", "Require TLS: Off (Without it, a client can send its password and data in plain text.)", "Password: Resetting… (Deploying api)",
                "Connection pooling: On", "Pooled connection: ${{main.DATABASE_POOL_URL}}", "Pool size: 1,500",
            ], Reach(open));
        Assert.Equal(("${{main.DATABASE_POOL_URL}}", "Copy Reference"), DatabaseSettings.Of(open)[0].Lines[6].Copies);
        Assert.Equal(["Require TLS: On", "Password (The last reset failed: It is down)", "Connection pooling: On", "Pooled connection", "Pool size: 20"],
            Reach(Postgres("""{"database":{"pooling":{"enabled":true}}}""") with { Wide = false, Ports = [new("db.acme.dev", 15432, 5432, "postgres", true)], Reset = new("failed", Error: "It is down") }).Skip(3));
        Assert.DoesNotContain(Reach(Postgres() with { Ports = [new("db.acme.dev", 15432, 5432)], Reset = new("succeeded") }), one => one.StartsWith("Require", StringComparison.Ordinal) || one.StartsWith("Password", StringComparison.Ordinal));
        Assert.Equal("Public access (No)", Reach(Postgres() with { Ports = null, PortsUnread = "No" })[1]);
        Assert.True(DatabaseSettings.Of(Postgres() with { Ports = null })[0].Lines[1].Coming);
    }

    [Fact]
    public void SaysWhatADatabaseRuns()
    {
        static SettingLine Version(KnownSettings known) => DatabaseSettings.Of(known)[1].Lines[0];
        var now = Postgres();
        Assert.Equal("Security fixes until 8 Nov 2029 · Sorted by code point", Version(now).Hint);
        Assert.Equal("PostgreSQL 17.12 (Security fixes until 8 Nov 2029)", Said(Version(now with { Wide = false })));
        var old = Postgres(version: new("13.2", "postgres:13", new("ended", "2025-11-13"), [], Collation: "en_US.utf8"));
        Assert.Equal(("Version: PostgreSQL 13.2 (No security fixes since 13 Nov 2025)", "warning", "Sorted as en_US.utf8"), (Said(Version(old)), Version(old).Ink, Version(old).Hint));
        Assert.Equal("Security fixes end on 1 Mar 2027", Version(Postgres(version: new("14", Support: new("ending", "2027-03-01"), Targets: []))).Note);
        Assert.Equal((null, null), (new SupportWindow("unknown", "2027-03-01").Words, new SupportWindow("supported").Words));
        // Another image waits: the same version built anew, or another one.
        Assert.Equal(("A newer image waits for a deploy", "change"), (Version(Postgres("""{"source":{"image":"servera/postgres:17-0.9.2"}}""")).Note, Version(Postgres("""{"source":{"image":"servera/postgres:17-0.9.2"}}""")).Ink));
        Assert.Equal("PostgreSQL 18 waits for a deploy", Version(Postgres("""{"source":{"image":"servera/postgres:18"}}""")).Note);
        // What does not run is told by its image.
        foreach (var stopped in new[] { Postgres(runs: false), Postgres(runs: false) with { Version = null } }) Assert.Equal("Version: PostgreSQL 17", Said(Version(stopped)));
        // Where there is no name either, the row keeps its own.
        Assert.Equal("Version", Said(Version(Postgres("{}", runs: false) with { Wide = false })));
        Assert.Equal((null, "9.0"), (new DatabaseVersion("9.0.9", Compatibility: "9.0").Unfinished, new DatabaseVersion("9.0.9", Compatibility: "8.0").Unfinished));
        Assert.Equal("Extensions: Shown while it runs", Said(DatabaseSettings.Of(Postgres(runs: false))[1].Lines[1]));
        Assert.True(Version(now with { Version = null }).Coming);
        Assert.Equal("Version (Not now)", Said(Version(now with { Version = null, VersionUnread = "not now" })));
        Assert.Equal(["MariaDB 11.8", "MySQL 9.4", "Redis 8.2", "MongoDB 8.0.1"], new DatabaseVersion[] { new("11.8", Flavor: "mariadb"), new("9.4", Flavor: "mysql"), new("8.2", Modules: [], Server: "redis"), new("8.0.1", Compatibility: "8.0") }.Select(one => one.Name));
        Assert.Equal(["Valkey 9", "PostgreSQL 17", "Redis 8.2", "MariaDB", "acme/thing", "PostgreSQL", "MongoDB 8.0.1", ""],
            new[] { "valkey/valkey-bundle:9-alpine", "localhost:5000/servera-postgres:17-0.9.1@sha256:ab", "redis:8.2-alpine", "mariadb:lts", "acme/thing:1", "localhost:5000/postgres", "mongo:8.0.1", "" }.Select(DatabaseVersion.Named));
    }

    [Fact]
    public void TellsOfAnUpgrade()
    {
        var facts = new RebuildFacts("17", "18", "17.2", 1200);
        string[] With(Rebuild rebuild) => [.. Said(DatabaseSettings.Of(Postgres(version: new("17.12", "servera/postgres:17", Targets: [], CodePoint: true, Rebuild: rebuild)))[1]).TakeWhile(one => !one.StartsWith("Extensions", StringComparison.Ordinal))];
        Assert.Equal(["Version: Upgrading to 18 (Copying every database. Reads work, writes wait.)"], With(new("running", "copying", Doc: facts)));
        Assert.Equal(["Version: Rebuilding (Starting)"], With(new("running", Doc: facts with { ToMajor = "17" })));
        Assert.Equal(["Version: Going back (Restarting on the old data)"], With(new("switched", "rolling-back", Doc: facts)));
        Assert.Equal(["Version: PostgreSQL 17.12", "Upgraded from 17.2 (All 1,200 rows are there. The old data stays until you finish.)"], With(new("switched", Doc: facts)));
        Assert.Equal(["Version: PostgreSQL 17.12", "Rebuilt 2 hr ago (It could not be finished)"], With(new("switched", "", "It could not be finished", facts with { FromMajor = "18" }, Now.AddHours(-2))));
        Assert.Equal(["Version: PostgreSQL 17.12", "Upgraded from 17 (The old data stays until you finish.)"], With(new("switched", Doc: new("17", "18"))));
        Assert.Equal(["Version: PostgreSQL 17.12 (The upgrade failed 2 hr ago: no room left. The database runs as before.)"], With(new("failed", "", "no room left.", facts, null, Now.AddHours(-2))));
        foreach (var why in new[] { "it runs as before", "going back failed" }) Assert.Equal([$"Version: PostgreSQL 17.12 (The upgrade failed 2 hr ago: {why}.)"], With(new("failed", "", why, facts, null, Now.AddHours(-2))));
        Assert.EndsWith("no.)", With(new("failed", "", "no", facts with { ReadOnly = "x" }, null, Now.AddHours(-2)))[0]);
        Assert.Equal(["Version: PostgreSQL 17.12"], With(new("failed", "", "no", facts, null, Now.AddDays(-3))));
        Assert.Equal([true, false], new[] { "running", "switched" }.Select(status => DatabaseSettings.Of(Postgres(version: new("17", Rebuild: new(status))))[1].Lines[0].Busy));
        Assert.Null(new Rebuild("failed", "copying").Working);
        Assert.Null(new Rebuild("switched", FinishedAt: Now).Failed(Now));
        Assert.Equal(["danger", "fg-muted"], new[] { "no", "" }.Select(detail => new Rebuild("switched", "", detail).Switched(Now)!.Ink));
        Assert.Equal(["Checking the image", "Pausing writes", "Counting the rows on both sides. Reads work, writes wait.", "Restarting on the copy"], new[] { "checking", "read-only", "verifying", "switching" }.Select(step => new Rebuild("running", step).Working!.Value.Step));
        // MongoDB keeps its data as the older release has it, until it is told that all is well.
        var mongo = Postgres(version: new("9.0.9", "mongo:9", Compatibility: "8.0"), engine: "mongo");
        Assert.Equal("Upgrade to 9.0 (You can go back to 8.0 until you finish it. Do that once your apps work.)", Said(DatabaseSettings.Of(mongo)[1])[1]);
        Assert.DoesNotContain("Upgrade to 9.0", string.Join(' ', Said(DatabaseSettings.Of(Postgres("""{"source":{"image":"mongo:9.1"}}""", mongo.Version, "mongo"))[1])));
    }

    private static DatabaseExtension Extension(string name, string category = "Security", string? installed = null, string? comment = null, bool declared = false) => new(name, "1.0", category, installed, comment, Declared: declared);

    [Fact]
    public void ShowsWhatAPostgresWasGiven()
    {
        string Line(bool wide, params DatabaseExtension[] all) => Said(DatabaseSettings.Of(Postgres() with { Wide = wide, Extensions = all })[1].Lines[1]);
        DatabaseExtension[] some = [Extension("pgcrypto", installed: "1"), Extension("age", installed: "1"), Extension("vector", installed: "1"), Extension("plpgsql", installed: "1"), Extension("bloom")];
        Assert.Equal("Extensions: vector and 2 more", Line(true, some));
        Assert.Equal("Extensions: 3", Line(false, some));
        Assert.Equal("Extensions: pgcrypto, age", Line(true, some[0], some[1]));
        Assert.Equal("Extensions: age", Line(false, some[1]));
        Assert.Equal("Extensions: pg_cron (pg_cron waits for a deploy)", Line(true, Extension("pg_cron", declared: true)));
        Assert.Equal("Extensions: vector and 2 more (pg_cron, a wait for a deploy)", Line(true, some[2], Extension("a", declared: true), Extension("pg_cron", declared: true)));
        Assert.Equal("Extensions (Not now)", Said(DatabaseSettings.Of(Postgres() with { Extensions = null, ExtensionsUnread = "not now" })[1].Lines[1]));
        // What it cannot be asked now, its version has said already.
        Assert.DoesNotContain(DatabaseSettings.Of(Postgres() with { Extensions = null, ExtensionsUnread = "not now", Version = null, VersionUnread = "not now" })[1].Lines, one => one.Title == "Extensions");
        Assert.True(DatabaseSettings.Of(Postgres() with { Extensions = null })[1].Lines[1].Coming);
        Assert.Equal([false, true, false], new[] { Extension("a"), Extension("a", declared: true), Extension("a", installed: "1", declared: true) }.Select(one => one.Waits));
        Assert.Equal(("Access to it", "1.2 · loads at start", "1.0"), (Extension("a", comment: "access to it.").About, new DatabaseExtension("a", "1.0", "x", "1.2", Preload: true).Facts, Extension("a").Facts));
    }

    [Fact]
    public void PutsExtensionsOnShelves()
    {
        DatabaseExtension[] all = [Extension("zhparser", "Mine"), Extension("vector", "AI & search"), Extension("bloom", "AI & search", comment: "bloom index"), Extension("pgcrypto"), Extension("age", "Graph", installed: "1"), Extension("plpgsql", "Languages & development", installed: "1"), Extension("anon", declared: true), Extension("amcheck", "Monitoring & tuning")];
        static string[] Shelves(IEnumerable<(string Title, IReadOnlyList<DatabaseExtension> Items)> shelves) => [.. shelves.Select(one => $"{one.Title}: {string.Join(' ', one.Items.Select(item => item.Name))}")];
        Assert.Equal(["Installed: age anon", "Popular: vector pgcrypto", "AI & search: bloom", "Monitoring & tuning: amcheck", "Other: zhparser"], Shelves(DatabaseExtension.Shelves(all, "")));
        // A search leaves the popular ones where they belong, and knows what else people call one.
        Assert.Equal(["AI & search: vector"], Shelves(DatabaseExtension.Shelves(all, " PGvec ")));
        Assert.Equal(["Installed: age anon", "AI & search: bloom vector", "Monitoring & tuning: amcheck", "Security: pgcrypto"], Shelves(DatabaseExtension.Shelves([.. all.Where(one => one.Name != "zhparser")], "a").Concat(DatabaseExtension.Shelves([all[3]], "crypto"))).Order(StringComparer.Ordinal).Order(Comparer<string>.Create((a, b) => Rank(a) - Rank(b))));
        Assert.Equal(["AI & search: search-x a-search"], Shelves(DatabaseExtension.Shelves([Extension("a-search", "AI & search"), Extension("search-x", "AI & search")], "search")));
        Assert.Empty(DatabaseExtension.Shelves(all, "nothing like it"));
        Assert.Empty(DatabaseExtension.Shelves(all, "plpgsql"));

        static int Rank(string shelf) => Array.FindIndex(["Installed", "AI", "Monitoring", "Security"], one => shelf.StartsWith(one, StringComparison.Ordinal));
    }

    [Fact]
    public void SaysHowAStandbyIs()
    {
        string[] Lines(Standby standby, bool wide = true) => [.. standby.Lines(Now, wide).Select(Said)];
        Assert.Equal(["Standby: None"], Lines(new("none")));
        Assert.Equal(["Standby: Needs a running database"], Lines(new("none", Reason: "the database must be running")));
        Assert.Equal(["Standby: None (Valkey keeps no standby.)"], Lines(new("none", Reason: "valkey keeps no standby")));
        Assert.Equal(["Standby: None"], Lines(new("none", Reason: "x", CanAdd: true)));
        Assert.Equal(["Standby: In sync on fsn1-b"], Lines(new("streaming", Node: "fsn1-b", Sync: "sync")));
        Assert.Equal(["Standby: Catching up on fsn1-b · 3 MB behind"], Lines(new("streaming", 3 * 1024 * 1024, "fsn1-b", Sync: "async")));
        Assert.Equal(["Standby: Catching up on fsn1-b"], Lines(new("streaming", 0, "fsn1-b", Sync: "async")));
        Assert.Equal(["Standby: Copying to another server"], Lines(new("copying")));
        Assert.Equal(["Standby (Copying to fsn1-b)"], Lines(new("copying", Node: "fsn1-b"), wide: false));
        Assert.Equal(["Standby: On fsn1-b (It is not connected, so it no longer follows the database.)"], Lines(new("disconnected", Node: "fsn1-b"), wide: false));
        Assert.Equal(["Standby: On fsn1-b (It fell too far behind. Remove it and add it again: it is copied anew.)"], Lines(new("needs-copy", Node: "fsn1-b")));
        Assert.Equal(["Standby: On fsn1-b"], Lines(new("disconnected", Node: "fsn1-b", PrimaryLost: true)));
        Assert.Equal([(true, "fg-muted"), (false, "danger"), (false, "fg-muted")], new[] { "copying", "disconnected", "none" }.Select(state => new Standby(state).Lines(Now)[0]).Select(one => (one.Busy, one.Ink)));
        var left = new Standby("none", Previous: [new("main-data", "fsn1-c", "vol1"), new("old", "", "vol2")]).Lines(Now);
        Assert.Equal(["Standby: None", "Old data on fsn1-c: main-data", "Old data on a lost server: old"], left.Select(Said));
        Assert.Equal((SettingWay.OldData, 1), (left[2].Way, left[2].Which));
        Assert.Equal("Standby (It is away)", Said(DatabaseSettings.Of(Postgres() with { Standby = null, StandbyUnread = "it is away" })[2].Lines[0]));
        Assert.True(DatabaseSettings.Of(Postgres() with { Standby = null })[2].Lines[0].Coming);
    }

    [Fact]
    public void SaysWhatKeepsAStandbyFromTakingOver()
    {
        TakeoverVoter[] voters = [new("a", true), new("b", false), new("c", false)];
        var ready = new Takeover(true, Fresh: true, Mode: "sync", Voters: [new("a", true), new("b", true), new("c", true)]);
        string? Says(Takeover takeover) => takeover.Says(Now) is { } says ? $"{says.Text}{(says.Warning ? " !" : "")}" : null;
        Assert.Equal([null, null, "Needs three servers.", null], new[] { ready, new(false, Available: true, Reason: "x"), new(false, Reason: "needs three servers"), new(false) }.Select(Says));
        Assert.Equal("Most of the servers that decide cannot be reached from here for 5 min. They still decide among themselves. !", Says(ready with { Fresh = false, ReadAt = Now.AddMinutes(-5) }));
        Assert.Equal("Most of the servers that decide cannot be reached from here. They still decide among themselves. !", Says(ready with { Fresh = false }));
        Assert.Equal("Not ready: the standby has to catch up first. !", Says(ready with { Mode = "async" }));
        Assert.Equal("b and c cannot vote. !", Says(ready with { Voters = voters }));
        Assert.Equal("a stopped its copy after it was cut off or replaced.", Says(ready with { Fenced = ["a"] }));
        var line = new Standby("streaming", Node: "b", Sync: "sync", Takeover: ready with { Mode = "async" }).Lines(Now)[1];
        Assert.Equal(("Take over automatically: On (Not ready: the standby has to catch up first.)", "warning", "a, b and c decide together that the server is lost."), (Said(line), line.Ink, line.Hint));
        // Without a standby it is only there when it is on.
        Assert.Equal([1, 2], new[] { ready with { Automatic = false }, ready }.Select(one => new Standby("none", Takeover: one).Lines(Now).Count));
        Assert.Equal("Take over automatically: Off", Said(new Standby("streaming", Takeover: ready with { Automatic = false }).Lines(Now)[1]));
        Assert.Null(new Takeover(false, Voters: voters).Decides);
    }

    [Fact]
    public void SaysFirstThatTheServerIsLost()
    {
        var lost = Postgres() with { Standby = new("disconnected", Node: "b", PrimaryNode: "a", PrimaryLost: true, Takeover: new(true, Fresh: true, Mode: "sync")) };
        Assert.Equal(["a is lost (The standby on b takes over by itself once most servers agree.)"], Said(DatabaseSettings.Of(lost)[0]));
        Assert.Equal("The standby on b can take over.", (lost.Standby with { Takeover = new(true, Mode: "sync") }).Lost!.Note);
        Assert.Equal("Its server is lost (The standby on another server can take over.)", Said(new Standby("streaming", PrimaryLost: true).Lost!));
        Assert.Null(new Standby("streaming").Lost);
    }

    [Fact]
    public void FoldsWhatHardlyAnyoneTouches()
    {
        string[] Last(string saved) => Said(DatabaseSettings.Of(Postgres(saved))[^1]);
        Assert.Equal(["Image: servera/postgres:18 [Not deployed yet · now servera/postgres:17]", "Restart policy: On failure", "Maximum restarts: 3 [Not deployed yet]", "- Private address: main.servera.internal", "- Start command: run [Not deployed yet]"],
            Last("""{"source":{"image":"servera/postgres:18"},"deploy":{"restartPolicy":"on-failure","maxRestarts":3,"startCommand":"run"}}"""));
        Assert.Equal("- Restart policy: Always [Not deployed yet]", Last("""{"deploy":{"restartPolicy":"always"}}""").Single(one => one.Contains("Restart")));
        foreach (var one in new[] { """{"deploy":{"restartPolicy":"on-failure"}}""", """{"deploy":{"maxRestarts":3}}""" }) Assert.StartsWith("Restart policy", Last(one)[1]);
        var image = The(DatabaseSettings.Of(Postgres() with { Newer = new(Mail, CurrentDigest: "sha256:ab") })[^1], "Image");
        Assert.Equal(("sha256:ab", "Copy Digest"), image.Copies);
        Assert.Null(The(DatabaseSettings.Of(Postgres(runs: false) with { Newer = new(Mail, CurrentDigest: "sha256:ab") })[^1], "Image").Copies);
    }

    // ---- The answers

    private sealed class Server(Func<string, (HttpStatusCode, string)> says) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
        {
            Asked.Add(request.RequestUri!.PathAndQuery);
            var (status, text) = says(request.RequestUri.PathAndQuery);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(text, Encoding.UTF8, "application/json") });
        }
    }

    [Fact]
    public async Task ReadsWhatTheInstallationAnswers()
    {
        var stop = TestContext.Current.CancellationToken;
        var server = new Server(path => (HttpStatusCode.OK, path switch
        {
            _ when path.Contains("/config?") => """{"deploy":{"replicas":2}}""",
            _ when path.Contains("/domains?") => """[{"id":"01a2835f-bfdf-7d53-b24f-e1a29ffadd62","hostname":"shop.acme.dev","kind":"custom","targetPort":null,"protected":true,"rateLimit":{"requests":5,"windowSeconds":60},"records":[{"type":"A","name":"shop","value":"198.51.100.24"}],"dns":{"state":"missing","detail":"d","found":["A 1.2.3.4"],"checkedAt":"2026-12-22T02:04:02.264Z","certExpiresAt":null,"dnsHost":"Cloudflare"},"cloudflare":{"appliedAt":"2026-12-22T02:04:02Z","created":[{"type":"A","content":"x","proxied":true}],"proxy":true}}]""",
            _ when path.Contains("/tcp-proxies?") => """[{"id":"01a2835f-bfdf-7d53-b24f-e1a29ffadd62","domain":"db.acme.dev","publicPort":15432,"applicationPort":5432,"protocol":"postgres","requireTls":true}]""",
            _ when path.Contains("/monitors?") => """{"monitors":[{"id":"01a2835f-bfdf-7d53-b24f-e1a29ffadd62","metric":"cpu_percent","comparison":"above","threshold":80,"durationMinutes":5,"enabled":true,"state":"alerting","lastValue":93.2,"stateChangedAt":"2026-12-16T12:25:00Z","name":"cpu_percent above 80"}],"metrics":{"cpu_percent":"x"},"heard":false}""",
            _ when path.Contains("/image-updates?") => $$"""[{"serviceId":"{{Here}}","latestVersion":"9"},{"serviceId":"{{Mail}}","image":"x","latestVersion":"2"}]""",
            _ when path.EndsWith("/nodes") => $$"""[{"id":"{{Here}}","name":"fsn1-a","status":"online","buildServer":true,"capacity":{"cpus":8} }]""",
            _ when path.EndsWith("/runtimes") => """[{"key":"bun","name":"Bun","version":"1.3.14-1","starters":[]}]""",
            _ when path.EndsWith("/stacks") => """[{"key":"n8n","name":"n8n","icon":"n8n","services":[]}]""",
            _ when path.EndsWith("/registries") => """{"registries":[{"id":"x","registry":"ghcr.io","username":"bot"}]}""",
            _ when path.Contains("/version?") => """{"major":"17","version":"17.12","image":"servera/postgres:17","support":{"cycle":"17","eol":"2029-11-08","state":"supported","latest":"17.12"},"collation":"C.UTF-8 (builtin)","codePoint":true,"keepLocale":"","targets":["18"],"updateImage":"","rebuild":{"id":"r","status":"running","step":"copying","detail":"","doc":{"fromMajor":"17","toMajor":"18","sizeBytes":1,"tables":2,"rows":3},"switchedAt":null,"finishedAt":null}}""",
            _ when path.Contains("/extensions?") => """[{"name":"age","version":"1.7.0","installed":null,"comment":"AGE","category":"Graph","preload":true,"declared":false}]""",
            _ when path.Contains("/password-rotation?") => """{"status":"running","steps":["a"],"startedAt":"2026-12-16T12:25:00Z"}""",
            _ when path.Contains("/standby?") => """{"state":"streaming","lagBytes":5,"lagSeconds":0,"node":"b","primaryNode":"a","canAdd":false,"reason":"","primaryLost":false,"previous":[{"name":"n","node":"c","docker":"d"}],"standby":{"id":null,"name":"x"},"sync":"sync","takeover":{"automatic":true,"available":true,"fresh":true,"mode":"sync","fenced":["c"],"voters":[{"nodeId":"1","name":"a","online":true,"voting":true}]}}""",
            _ => "{\"variables\":[],\"public\":[],\"port\":3000}",
        }));
        var source = new SettingSource(new HttpClient(server) { BaseAddress = new("https://x/api/v1/") }, There, Mail, Here);
        Assert.Equal(2, (await source.Config(null, stop)).Number("deploy.replicas"));
        var domain = (await source.Domains(stop)).Single();
        Assert.Equal(("shop.acme.dev", true, 5, "198.51.100.24", "Cloudflare", "A 1.2.3.4", true), (domain.Hostname, domain.Protected, domain.RateLimit!.Requests, domain.Records!.Single().Value, domain.Dns!.DnsHost, domain.Found(), domain.Cloudflare!.Created!.Single().Proxied));
        Assert.Equal(("db.acme.dev:15432", "postgres", true), ((await source.Ports(stop)).Single().Address, (await source.Ports(stop)).Single().Protocol, (await source.Ports(stop)).Single().RequireTls));
        var alerts = await source.Alerts(stop);
        Assert.Equal((false, true, "93% now · began 5 min ago"), (alerts.Heard, alerts.Monitors!.Single().IsOn, alerts.Monitors!.Single().Note(Now)));
        Assert.Equal("2", (await source.Newer(stop))!.Change);
        Assert.Equal([new(Here, "fsn1-a", true)], await source.Servers(stop));
        Assert.Equal([new("bun", "Bun")], await source.Runtimes(stop));
        Assert.Equal([new("n8n", "n8n")], await source.Logos(stop));
        Assert.Equal("bot", (await source.Registries(There, stop)).For("ghcr.io/a/b")!.Username);
        var version = await source.Version(stop);
        Assert.Equal(("PostgreSQL 17.12", "Upgrading to 18", true), (version.Name, version.Rebuild!.Working!.Value.Title, version.CodePoint));
        Assert.Equal(("AGE", true, false), ((await source.Extensions(stop)).Single().About, (await source.Extensions(stop)).Single().Preload, (await source.Extensions(stop)).Single().Chosen));
        Assert.Equal("a", (await source.Reset(stop)).Steps!.Single());
        var standby = await source.Standby(stop);
        Assert.Equal(["Standby: In sync on b", "Take over automatically: On (c stopped its copy after it was cut off or replaced.)", "Old data on c: n"], standby.Lines(Now).Select(Said));
        Assert.Equal(3000, (await source.Variables(stop)).Port);
        Assert.Equal(
            [
                $"services/{Mail}/config?environment={Here}", $"services/{Mail}/domains?environment={Here}", $"services/{Mail}/tcp-proxies?environment={Here}", $"services/{Mail}/monitors?environment={Here}", $"projects/{There}/image-updates?environment={Here}",
                "nodes", "functions/runtimes", "stacks", $"workspaces/{There}/registries", $"services/{Mail}/database/version?environment={Here}", $"services/{Mail}/database/extensions?environment={Here}", $"services/{Mail}/database/password-rotation?environment={Here}",
                $"services/{Mail}/standby?environment={Here}", $"services/{Mail}/variables?environment={Here}",
            ], server.Asked.Select(one => one["/api/v1/".Length..]).Distinct());
        var closed = new SettingSource(new HttpClient(new Server(_ => (HttpStatusCode.NotFound, """{"error":"no such service"}"""))) { BaseAddress = new("https://x/") }, There, Mail, null);
        Assert.Equal("no such service", (await Assert.ThrowsAsync<LogUnread>(() => closed.Config(null, stop))).Message);
    }
}
