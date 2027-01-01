using System.Net;
using System.Text;
using Servera.Core.Log;
using Servera.Core.Variables;

namespace Servera.Core.Tests;

/// <summary>What the dashboard's tests of its variables say of what is read (<c>features/variables/model.test.ts</c>, <c>lib/references.test.ts</c> and <c>lib/dotenv.test.ts</c>).</summary>
public class VariableTests
{
    private static readonly Guid Api = new("11111111-0000-7000-8000-000000000001"), Pg = new("11111111-0000-7000-8000-000000000002"), Mail = new("11111111-0000-7000-8000-000000000003");

    private static ReferenceScope Scope(Guid id, string name, string slug, params string[] own) => new(id, name, slug, "app", Own: own, Provided: ["SERVERA_PRIVATE_DOMAIN"]);

    private static readonly References Refs = new(["LOG_LEVEL", "REGION"],
    [
        Scope(Api, "api", "api", "HOST", "PORT", "URL", "JWT_SECRET"),
        Scope(Pg, "Postgres", "postgres", "DATABASE_URL", "POSTGRES_PASSWORD", "PGHOST"),
        Scope(Mail, "api.example.com", "api-example-com", "URL"),
    ]);

    private static ListedVariable Variable(string key, string value) => new(key, value);

    private static ListedVariable Sealed(string key) => new(key, "", true);

    private static Dictionary<string, string> Values(params (string Key, string Value)[] all) => all.ToDictionary(one => one.Key, one => one.Value);

    // ---- References

    [Fact]
    public void AValueIsSplitIntoItsTextAndWhereItLeads()
    {
        Assert.Equal([new("http://"), new("${{ api.SERVERA_PRIVATE_DOMAIN }}", new("api", "SERVERA_PRIVATE_DOMAIN")), new(":3000")], Reference.Split("http://${{ api.SERVERA_PRIVATE_DOMAIN }}:3000"));
        Assert.Equal([new("${{A}}", new("", "A")), new("${{B}}", new("", "B"))], Reference.Split("${{A}}${{B}}"));
        Assert.Empty(Reference.Split(""));
        Assert.Equal([new("text ${{1}} $A ${B}")], Reference.Split("text ${{1}} $A ${B}"));
        // Railway's quotes around a name with dots or spaces.
        Assert.Equal(new("api.example.com", "URL"), Reference.Split("""${{"api.example.com".URL}}""")[0].To);
        Assert.Equal(new("My App", "URL"), Reference.Split("${{ 'My App'.URL }}")[0].To);
        Assert.Equal("My App.URL", new Reference("My App", "URL").Path);
        Assert.Equal("URL", new Reference("", "URL").Path);
    }

    [Fact]
    public void KnowsWhatLeadsNowhere()
    {
        static ReferenceGap?[] Gaps(string value, Guid own) => [.. Reference.Split(value).Select(part => part.To).OfType<Reference>().Select(to => Refs.Gap(to, own))];
        Assert.Equal([null, null, null], Gaps("${{Postgres.DATABASE_URL}} ${{postgres.DATABASE_URL}} ${{POSTGRES.PGHOST}}", Api));
        Assert.Equal([ReferenceGap.Variable], Gaps("${{Postgres.database_url}}", Api));
        Assert.Equal([null, null], Gaps("""${{"api.example.com".URL}} ${{api-example-com.URL}}""", Api));
        Assert.Equal([null], Gaps("${{postgres.POSTGRES_PASSWORD}}", Pg));
        Assert.Equal([null, null, ReferenceGap.Variable], Gaps("${{JWT_SECRET}} ${{SERVERA_PRIVATE_DOMAIN}} ${{LOG_LEVEL}}", Api));
        Assert.Equal([null, null, ReferenceGap.Variable], Gaps("${{shared.LOG_LEVEL}} ${{Shared.LOG_LEVEL}} ${{shared.GONE}}", Api));
        Assert.Equal([ReferenceGap.Service], Gaps("${{Mongo.URL}}", Api));
        // A name goes before another service's slug.
        var twins = new References(null, [Scope(Api, "Web", "db", "A"), Scope(Pg, "db", "db-2", "B")]);
        Assert.Equal(Pg, twins.Service("DB")!.Id);
        // What the project shares goes before a service of that name.
        Assert.Null(new References(null, [Scope(Api, "shared", "shared", "A")]).Of(new("shared", "A"), Api));
        Assert.Equal(Api, twins.Of(new("", "A"), Api)!.Id);
    }

    // ---- The list

    [Fact]
    public void HoldsTheDeletedOnesAmongTheOthersWhereTheyCanBePutBack()
    {
        ServiceVariables held = new([Variable("S", ""), Variable("DB", "${{Postgres.DATABASE_URL}}"), Variable("API_KEY", "secret")]);
        VariableChange[] changes = [new("OLD", "removed"), new("API_KEY", "edited"), new("DB", "removed"), new("NEW", "added")];
        var list = new VariableList(held, new(changes, true));
        // NEW was added after the list was read: it is not one of the deleted ones.
        Assert.Equal(["API_KEY", "DB", "OLD", "S"], list.Rows.Select(one => one.Key));
        Assert.Equal([false, false, true, false], list.Rows.Select(one => one.Gone != null));
        Assert.Equal(["API_KEY", "DB", "S"], new VariableList(held, new(changes)).Rows.Select(one => one.Key));
        Assert.Equal(("Edited", null), (list.Change("API_KEY")!.Word, list.Change("S")));
        string[] Found(string looked) => [.. list.Rows.Where(one => one.Found(looked)).Select(one => one.Key)];
        Assert.Equal(["API_KEY"], Found(" api key "));
        Assert.Equal(["API_KEY"], Found("api-key"));
        Assert.Equal(["DB"], Found("postgres"));
        Assert.Equal(["OLD"], Found("old"));
        // A hidden value is not searched.
        Assert.Empty(Found("secret"));
        Assert.Equal(4, Found("").Length);
    }

    [Fact]
    public void KnowsWhatComesFromElsewhere()
    {
        ServiceVariables held = new([Variable("A", "1"), Sealed("B")], Values(("A", "1"), ("SERVERA_ID", "x"), ("Z", "3"), ("LOG_LEVEL", "info"), ("GONE", "1"), ("EXT", "2")), ["B", "LICENSE"], Provided: ["SERVERA_ID"], Extensions: [new("EXT", "Sentry", Api)]);
        Assert.Equal(["GONE", "LICENSE", "LOG_LEVEL", "Z"], new VariableList(held).Shared);
        // One that was its own until the next deployment stands there.
        Assert.Equal(["LICENSE", "LOG_LEVEL", "Z"], new VariableList(held, new([new("GONE", "removed")], true)).Shared);
        Assert.Empty(new VariableList(new([])).Shared);
    }

    [Fact]
    public void SaysWhoChangedItAndWhen()
    {
        var now = DateTimeOffset.Now;
        Assert.Equal("Ada, 5 min ago, not deployed yet", new VariableChange("A", "added", "Ada", now.AddMinutes(-5)).Hint(now));
        Assert.Equal("Ada, not deployed yet", new VariableChange("A", "added", "Ada").Hint(now));
        Assert.Equal("5 min ago, not deployed yet", new VariableChange("A", "added", "", now.AddMinutes(-5)).Hint(now));
        Assert.Equal("Not deployed yet", new VariableChange("A", "added", "").Hint(now));
        Assert.Equal(["Added", "Edited", "Deleted", "Edited"], new[] { "added", "edited", "removed", "new one" }.Select(what => new VariableChange("A", what).Word));
    }

    // ---- What is copied

    [Fact]
    public void IsCopiedAsTheServiceGetsIt()
    {
        var list = new VariableList(new([Variable("DB", "${{Postgres.DATABASE_URL}}"), Sealed("S"), Variable("T", "${{S}}"), Variable("U", "${{gone.X}}"), Variable("V", "v")], Values(("DB", "postgres://x"), ("U", "")), ["S", "T"]));
        Assert.Equal(("DB=postgres://x\nU=\nV=v", 3, 2), list.All());
        Assert.Equal(["postgres://x", null, null, null, "v"], list.Variables.Select(list.Copied));
        Assert.Equal(("postgres://x", null, null, null), (list.Copied("DB"), list.Copied("S"), list.Copied("U"), list.Copied("nobody")));
    }

    [Fact]
    public void IsWrittenSoThatItIsReadBackTheSame()
    {
        static string Written(string value) => Dotenv.Write([KeyValuePair.Create("A", value)])[2..];
        Assert.Equal(["value", "", "\"  a  b  \"", "\"#1\"", """'{"a": "b"}'""", @"'C:\new\table'", "\"one\\ntwo\\r\\nthree\"", "\"it's \\\"so\\\" \\\\ here\"", "\"`x`\"", "${{Postgres.DATABASE_URL}}?ssl=true"],
            new[] { "value", "", "  a  b  ", "#1", """{"a": "b"}""", @"C:\new\table", "one\ntwo\r\nthree", """it's "so" \ here""", "`x`", "${{Postgres.DATABASE_URL}}?ssl=true" }.Select(Written));
        Assert.Equal("A=1\nB=2\na=3", Dotenv.Write(Values(("a", "3"), ("B", "2"), ("A", "1"))));
    }

    // ---- What is shown

    [Fact]
    public void AValueIsHiddenUntilItIsAskedFor()
    {
        var list = new VariableList(new([Variable("A", "x"), Variable("E", ""), Sealed("S")], Values(("A", "x"), ("E", "")), ["S"]));
        ShownValue Shown(int i, bool open) => list.Shown(list.Variables[i], Refs, Api, open);
        Assert.Equal((new(ValueLook.Hidden), new(ValueLook.Plain, "x")), (Shown(0, false), Shown(0, true)));
        Assert.Equal((new(ValueLook.Empty), new(ValueLook.Empty)), (Shown(1, false), Shown(1, true)));
        Assert.Equal((new(ValueLook.Sealed), new(ValueLook.Sealed)), (Shown(2, false), Shown(2, true)));
        Assert.Equal([true, false, false], list.Variables.Select(one => list.Opens(one, Refs, Api)));
    }

    [Fact]
    public void WhereItLeadsIsNeverHiddenAndOpenItSaysWhatItIsNow()
    {
        var list = new VariableList(new([Variable("DB", "${{Postgres.DATABASE_URL}}"), Variable("URL", "http://u:pw@${{HOST}}/v1"), Variable("NONE", "${{shared.LOG_LEVEL}}"), Variable("BAD", "${{Postgres.NOPE}}"), Variable("SHUT", "${{S}}"), Variable("AT", "${{HOST}}:3000")],
            Values(("AT", "web:3000"), ("DB", "postgres://app:pw@db:5432/app"), ("URL", "http://u:pw@web/v1"), ("NONE", ""), ("BAD", "")), ["SHUT"]));
        ShownValue Shown(string key, bool open, References? refs) => list.Shown(list.Variables.First(one => one.Key == key), refs, Api, open);
        var db = Shown("DB", false, Refs);
        Assert.Equal((ValueLook.Leads, "postgres://app:•••@db:5432/app", null), (db.Look, db.Hint, db.Note));
        Assert.Equal([new("${{Postgres.DATABASE_URL}}", new("Postgres", "DATABASE_URL"))], db.Parts!);
        Assert.Equal(new(ValueLook.Plain, "postgres://app:pw@db:5432/app", new("Postgres", "DATABASE_URL")), Shown("DB", true, Refs));
        // What is beside it may be a secret.
        Assert.Equal(["http://••••", "${{HOST}}", "••••"], Shown("URL", false, Refs).Parts!.Select(one => one.Text));
        Assert.Equal(new(ValueLook.Plain, "http://u:pw@web/v1"), Shown("URL", true, Refs));
        // It comes from there only when nothing stands beside it.
        Assert.Equal(new(ValueLook.Plain, "web:3000"), Shown("AT", true, Refs));
        Assert.Equal((null, new(ValueLook.Empty, From: new("shared", "LOG_LEVEL"))), (Shown("NONE", false, Refs).Hint, Shown("NONE", true, Refs)));
        // One that leads nowhere has no value to show, and without the names nobody knows that it does.
        Assert.Equal((ValueLook.Leads, null), (Shown("BAD", true, Refs).Look, Shown("BAD", true, Refs).Hint));
        Assert.Equal(ValueLook.Empty, Shown("BAD", true, null).Look);
        Assert.Equal(("Sealed", null), (Shown("SHUT", false, Refs).Hint, Shown("SHUT", false, Refs).Note));
        Assert.Equal((ValueLook.Leads, "Leads to a sealed value"), (Shown("SHUT", true, Refs).Look, Shown("SHUT", true, Refs).Note));
        Assert.Equal([true, true, true, false, true, true], list.Variables.Select(one => list.Opens(one, Refs, Api)));
        // Beside one that leads nowhere there is still something to read.
        Assert.True(list.Opens(Variable("X", "secret${{Postgres.NOPE}}"), Refs, Api));
        Assert.False(list.Opens(Variable("X", ":${{Postgres.NOPE}}"), Refs, Api));
    }

    [Fact]
    public void OfWhatIsGivenOnlyFactsStandInTheOpen()
    {
        var list = new VariableList(new([], Values(("SERVERA_NAME", "web"), ("RAILWAY_X", "x"), ("DATABASE_URL", "secret"), ("SERVERA_TOKEN", "shared"), ("SERVERA_NONE", "")), ["SHUT"], Provided: ["SERVERA_NAME", "RAILWAY_X", "DATABASE_URL", "SERVERA_NONE"]));
        Assert.Equal(["SERVERA_TOKEN", "SHUT"], list.Shared);
        Assert.Equal([ValueLook.Plain, ValueLook.Plain, ValueLook.Hidden, ValueLook.Hidden, ValueLook.Empty, ValueLook.Sealed],
            new[] { "SERVERA_NAME", "RAILWAY_X", "DATABASE_URL", "SERVERA_TOKEN", "SERVERA_NONE", "SHUT" }.Select(name => list.Given(name, open: false).Look));
        Assert.Equal(new(ValueLook.Plain, "secret"), list.Given("DATABASE_URL", open: true));
        Assert.Equal((false, true, true), (list.Secret("SERVERA_NAME"), list.Secret("DATABASE_URL"), list.Secret("SERVERA_TOKEN")));
    }

    [Theory]
    [InlineData("postgresql://app:p%40ss@db.internal:5432/app", "postgresql://app:•••@db.internal:5432/app")]
    [InlineData("redis://:p@ss@db.internal", "redis://:•••@db.internal")]
    [InlineData("redis://:p\nss@db.internal", "redis://:•••@db.internal")]
    [InlineData("https://example.com/a", "https://example.com/a")]
    [InlineData("jdbc:postgresql://db/app?password=x", "jdbc•••")]
    [InlineData("sk_live_123456", "sk_l•••")]
    [InlineData("abc😀defg", "abc•••")]
    [InlineData("short", "•••")]
    [InlineData("sixsix", "•••")]
    public void HidesWhatLetsSomeoneIn(string value, string shown) => Assert.Equal(shown, VariableList.Hushed(value));

    [Theory]
    [InlineData("https://", "https://")]
    [InlineData("jdbc:postgresql://", "jdbc:postgresql://")]
    [InlineData("postgres://app:secret@", "postgres://••••")]
    [InlineData(":", ":")]
    [InlineData(", ", ", ")]
    [InlineData(":5432/app", "••••")]
    [InlineData("şifre", "••••")]
    [InlineData("😀", "••••")]
    public void HidesWhatStandsBesideAReference(string value, string shown) => Assert.Equal(shown, VariableList.Veiled(value));

    [Fact]
    public void IsSaidAloudWithoutItsSecret()
    {
        static string Spoken(ListedVariable one, bool open) => VariableList.Spoken(new VariableList(new([one])).Shown(one, Refs, Api, open));
        Assert.Equal(("hidden", "x"), (Spoken(Variable("A", "x"), false), Spoken(Variable("A", "x"), true)));
        Assert.Equal(("empty", "sealed"), (Spoken(Variable("A", ""), false), Spoken(Sealed("A"), true)));
        Assert.Equal("http:// api.HOST hidden", Spoken(Variable("A", "http://${{api.HOST}}/v1"), false));
        Assert.Equal("pre api.HOST", Spoken(Variable("A", "pre${{api.HOST}}"), true));
    }

    // ---- What is wrong

    private static VariableProblems Problems(ListedVariable[] variables, string[] warnings, params string[] deleted) => VariableProblems.Of(new(new(variables, Warnings: warnings)), Refs, Api, deleted);

    [Fact]
    public void SaysWhatIsWrongWithEachOfThem()
    {
        var one = Problems([Variable("URL", "x${{Postgress.DATABASE_URL}}y")], ["reference to unknown service \"Postgress\""]);
        Assert.Equal(Values(("URL", "No service is called Postgress")), one.Rows);
        Assert.Empty(one.Rest);
        Assert.Equal(Values(("A", "Postgres has no variable called STRIPE_KEY"), ("B", "No variable is called NOPE"), ("C", "No shared variable is called REGON")),
            Problems([Variable("A", "${{postgres.STRIPE_KEY}}"), Variable("B", "${{NOPE}}"), Variable("C", "${{shared.REGON}}")],
                ["reference to unknown variable postgres.STRIPE_KEY", "reference to unknown variable api.NOPE", "reference to unknown variable shared.REGON"]).Rows);
        // Two of them in one value: the first is said, and neither once more.
        var both = Problems([Variable("A", "${{x.A}}${{y.B}}")], ["reference to unknown service \"x\"", "reference to unknown service \"y\""]);
        Assert.Equal(Values(("A", "No service is called x")), both.Rows);
        Assert.Empty(both.Rest);
        // The server did not say so: it answered a moment before.
        Assert.Empty(Problems([Variable("A", "${{nope.X}}")], []).Rows);
        // The server writes a quote with a slash before it.
        Assert.Equal("No service is called a\"b", Problems([Variable("A", "${{a\"b.X}}")], ["reference to unknown service \"a\\\"b\""]).Rows["A"]);
    }

    [Fact]
    public void SaysWhatLeadsBackToItself()
    {
        var circle = Problems([Variable("HOST", "${{URL}}"), Variable("URL", "${{HOST}}/${{PORT}}")], ["circular variable reference: api.HOST"]);
        Assert.Equal(Values(("HOST", "It leads back to itself")), circle.Rows);
        Assert.Empty(circle.Rest);
        var other = Problems([Variable("A", "1"), Variable("B", "${{Postgres.PGHOST}}")], ["circular variable reference: Postgres.PGHOST", "circular variable reference: Postgres.X"]);
        Assert.Equal(Values(("B", "Postgres.PGHOST leads back to itself")), other.Rows);
        Assert.Equal(["Postgres.X leads back to itself"], other.Rest);
        // A shared one of the same name is another one.
        Assert.Equal(["shared.HOST leads back to itself"], Problems([Variable("HOST", "1")], ["circular variable reference: shared.HOST"]).Rest);
        // So it is for a service that is called "shared" itself.
        var odd = VariableProblems.Of(new(new([Variable("HOST", "1")], Warnings: ["circular variable reference: shared.HOST"])), new(null, [Scope(Api, "shared", "shared", "HOST")]), Api, []);
        Assert.Empty(odd.Rows);
    }

    [Fact]
    public void SaysThatAServiceWasDeleted()
    {
        string[] said = ["reference to unknown service \"My App\""];
        Assert.Equal(Values(("URL", "my-app was deleted")), Problems([Variable("URL", "${{My App.DATABASE_URL}}")], said, "other", "my-app").Rows);
        Assert.Equal(["my-app was deleted"], Problems([], said, "my-app").Rest);
        Assert.Equal("No service is called ?", Problems([Variable("A", "${{?.X}}")], ["reference to unknown service \"?\""], "!").Rows["A"]);
    }

    [Fact]
    public void WhatIsBrokenFurtherOnBelongsToNoRow()
    {
        string[] said = ["variable references nested too deeply", "reference to unknown service \"gone\"", "something new", "reference to unknown variable Postgres.A", "reference to unknown service \"gone\""];
        string[] rest = ["A value leads to a service called gone, which does not exist", "A value leads to Postgres.A, which does not exist", "something new", "A value leads on through more than ten references"];
        var some = Problems([Variable("A", "${{Postgres.DATABASE_URL}}")], said);
        Assert.Empty(some.Rows);
        Assert.Equal(rest, some.Rest);
        // They do not change places when the server has them in another order.
        Assert.Equal(rest, Problems([Variable("A", "${{Postgres.DATABASE_URL}}")], [.. said.Reverse()]).Rest);
    }

    // ---- The answers

    private sealed class Answers(Func<string, (HttpStatusCode, string)> says) : HttpMessageHandler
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
        var answers = new Answers(path => (HttpStatusCode.OK, path switch
        {
            _ when path.Contains("/variables?") => """{"variables":[{"id":"x","serviceId":null,"key":"A","value":"1","updatedAt":"2026-12-22T01:31:04Z"},{"key":"S","value":"","sealed":true}],"resolved":{"A":"1"},"sealed":["S"],"warnings":["w"],"provided":["P"],"public":[],"extensions":[{"key":"E","extension":"Sentry","extensionId":"11111111-0000-7000-8000-000000000001","live":true}]}""",
            _ when path.Contains("/changes?") => """{"deploymentId":null,"variables":[{"key":"A","change":"edited","by":"Ada","at":"2026-12-22T01:31:04Z"}],"shared":[],"settings":[],"fields":[],"variablesRestorable":true}""",
            _ when path.Contains("/references?") => """{"shared":["LOG"],"services":[{"id":"11111111-0000-7000-8000-000000000002","name":"Postgres","slug":"postgres","kind":"database","template":"postgres","icon":"","sourceType":"image","own":["URL"],"provided":[]}]}""",
            _ => """{"keepHours":168,"items":[{"id":"11111111-0000-7000-8000-000000000003","kind":"service","name":"old","projectId":"11111111-0000-7000-8000-000000000009"},{"id":"11111111-0000-7000-8000-000000000004","kind":"service","name":"else","projectId":"11111111-0000-7000-8000-000000000008"},{"id":"11111111-0000-7000-8000-000000000009","kind":"project","name":"old project","projectId":"11111111-0000-7000-8000-000000000009"}]}""",
        }));
        var project = new Guid("11111111-0000-7000-8000-000000000009");
        var source = new VariableSource(new HttpClient(answers) { BaseAddress = new("https://x/api/v1/") }, project, Api, Mail);
        var list = new VariableList(await source.Variables(stop), await source.Waiting(stop));
        Assert.Equal([new("A", "1"), new("S", "", true)], list.Variables);
        Assert.Equal(("Ada", "1", true), (list.Change("A")!.By, list.Copied("A"), list.Extensions.Single().Live));
        Assert.Null((await source.References(stop)).Gap(new("postgres", "URL"), Api));
        Assert.Equal(["old"], await source.Deleted(stop));
        Assert.Equal([$"/api/v1/services/{Api}/variables?environment={Mail}", $"/api/v1/services/{Api}/changes?environment={Mail}", $"/api/v1/projects/{project}/references?environment={Mail}", "/api/v1/deleted"], answers.Asked);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, true, true)]
    [InlineData(HttpStatusCode.NotFound, true, false)]
    [InlineData(HttpStatusCode.InternalServerError, false, false)]
    public async Task SaysWhoMayNotKnow(HttpStatusCode status, bool refused, bool forbidden)
    {
        var source = new VariableSource(new HttpClient(new Answers(_ => (status, """{"error":"no"}"""))) { BaseAddress = new("https://x/") }, Api, Api, null);
        var why = await Assert.ThrowsAsync<LogUnread>(() => source.Variables(TestContext.Current.CancellationToken));
        Assert.Equal(("no", refused, forbidden), (why.Message, why.Refused, why.Forbidden));
    }
}
