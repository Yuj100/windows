using System.Net;
using System.Text;
using System.Text.Json;
using Servera.Core.Data;
using Servera.Core.Log;

namespace Servera.Core.Tests;

/// <summary>What a database's columns hold and how its values are written. The first ones are the dashboard's own cases.</summary>
public class DataTests
{
    [Theory]
    [InlineData("bigint", DataKind.Number)]
    [InlineData("numeric(10,2)", DataKind.Number)]
    [InlineData("double precision", DataKind.Number)]
    [InlineData("int unsigned", DataKind.Number)]
    [InlineData("tinyint(1)", DataKind.Number)]
    [InlineData("integer[]", DataKind.Other)]
    [InlineData("interval", DataKind.Other)]
    [InlineData("boolean", DataKind.Boolean)]
    [InlineData("timestamp with time zone", DataKind.Time)]
    [InlineData("datetime(6)", DataKind.Time)]
    [InlineData("date", DataKind.Time)]
    [InlineData("jsonb", DataKind.Json)]
    [InlineData("jsonpath", DataKind.Other)]
    [InlineData("bytea", DataKind.Binary)]
    [InlineData("longblob", DataKind.Binary)]
    [InlineData("varbinary(16)", DataKind.Binary)]
    [InlineData("enum('a','b')", DataKind.Choice)]
    [InlineData("character varying(80)", DataKind.Text)]
    [InlineData("varchar(255)", DataKind.Text)]
    [InlineData("text", DataKind.Text)]
    [InlineData("uuid", DataKind.Other)]
    [InlineData("order_status", DataKind.Other)]
    [InlineData(null, DataKind.Other)]
    public void ReadsWhatAColumnHoldsFromItsType(string? type, DataKind kind) => Assert.Equal(kind, DataTypes.Kind(type));

    [Theory]
    [InlineData("timestamp with time zone", "timestamptz")]
    [InlineData("timestamp(3) without time zone", "timestamp")]
    [InlineData("time with time zone", "timetz")]
    [InlineData("time(6) without time zone", "time")]
    [InlineData("character varying(80)", "varchar(80)")]
    [InlineData("character(2)", "char(2)")]
    [InlineData("character varying(20)[]", "varchar(20)[]")]
    [InlineData("double precision", "double")]
    [InlineData("bit varying(8)", "varbit(8)")]
    [InlineData("public.order_status", "order_status")]
    [InlineData("billing.\"Kind\"", "Kind")]
    [InlineData("\"Kind\"[]", "Kind[]")]
    [InlineData("enum('open','it''s')", "enum")]
    [InlineData("numeric(10,2)", "numeric(10,2)")]
    [InlineData("vector(3)", "vector(3)")]
    [InlineData("bigint unsigned", "bigint unsigned")]
    public void WritesTypesInAsManyLettersAsTheyNeed(string type, string text) => Assert.Equal(text, DataTypes.Short(type));

    [Fact]
    public void FindsTheChoicesOfAColumn()
    {
        Assert.Equal(["open", "it's, paid", ""], DataTypes.Choices("enum('open','it''s, paid','')"));
        Assert.Equal(["true", "false"], DataTypes.Choices("boolean"));
        Assert.Null(DataTypes.Choices("varchar(20)"));
        Assert.Null(DataTypes.Choices(null));
    }

    [Theory]
    [InlineData("postgres", "postgres")]
    [InlineData("postgres-ha", "postgres")]
    [InlineData("mariadb", "mysql")]
    [InlineData("MySQL", "mysql")]
    [InlineData("valkey", "redis")]
    [InlineData("mongodb", "mongo")]
    [InlineData("clickhouse", null)]
    [InlineData(null, null)]
    public void KnowsWhatATemplateSpeaks(string? template, string? engine) => Assert.Equal(engine, DataEngine.Of(template));

    [Fact]
    public void ATablesOwnNameAndWord()
    {
        Assert.Equal("public.orders", new DataTable("public", "orders").Id);
        Assert.Equal([null, null, "view", "view", "foreign"], new[] { "table", "partitioned", "view", "materialized", "foreign" }.Select(kind => new DataTable("a", "b", kind).Word));
        Assert.Equal("users", DataTable.First([new("public", "_migrations"), new("public", "users"), new("public", "zones")])?.Name);
        Assert.Equal("_migrations", DataTable.First([new("public", "_migrations")])?.Name);
        Assert.Null(DataTable.First([]));
    }

    [Fact]
    public void SaysWhatHoldsForAColumn()
    {
        Assert.Equal("Primary key · generated", new DataColumn("id", Nullable: false, Default: "x", Pk: true, Generated: true).Facts);
        Assert.Equal("Not NULL · default now()", new DataColumn("at", Nullable: false, Default: "now()").Facts);
        Assert.Equal("Default 0", new DataColumn("n", Nullable: true, Default: "0").Facts);
        Assert.Equal("", new DataColumn("note", Nullable: true).Facts);
    }

    private static string Hex(string start, int bytes) => $"\\x{start}{new string('0', 2 * bytes - start.Length)}";

    [Fact]
    public void KnowsBytesByTheirFirst()
    {
        Assert.Equal(new DataBytes("PNG image · 24 KB", "png", true), DataBytes.Of(Hex("89504e470d0a1a0a", 24 * 1024)));
        Assert.Equal(new DataBytes("JPEG image · 100 B", "jpg", true), DataBytes.Of("0x" + Hex("FFD8FF", 100)[2..]));
        Assert.Equal(new DataBytes("WebP image · 40 B", "webp", true), DataBytes.Of(Hex("524946460000000057454250", 40)));
        Assert.Equal(new DataBytes("Binary · 40 B", "bin", false), DataBytes.Of(Hex("524946460000000057415645", 40)));
        Assert.Equal(new DataBytes("gzip archive · 33 B", "gz", false), DataBytes.Of(Hex("1f8b", 33)));
        // What was cut has no size.
        Assert.Equal(new DataBytes("Binary", "bin", false), DataBytes.Of("\\x00", cut: true));
        // An id or a hash is read as it is, and so is what is no hex.
        Assert.Null(DataBytes.Of(Hex("ab", 32)));
        Assert.Null(DataBytes.Of($"\\x{new string('z', 200)}"));
        Assert.Null(DataBytes.Of(new string('0', 200)));
        Assert.Equal([0x1f, 0x8b, 0xff], DataBytes.Read("\\x1f8bFF"));
        Assert.Equal([0x1f], DataBytes.Read("0x1f8"));
        Assert.Empty(DataBytes.Read("hello"));
    }

    [Fact]
    public void AsksWhatAColumnCanAnswer()
    {
        Assert.Equal(["null", "notnull"], DataFilter.Conditions(DataKind.Binary));
        Assert.Equal("eq", DataFilter.Conditions(DataKind.Number)[0]);
        Assert.Equal("gt", DataFilter.Conditions(DataKind.Time)[0]);
        Assert.Equal("contains", DataFilter.Conditions(DataKind.Text)[0]);
        Assert.Equal("contains", DataFilter.Conditions(DataKind.Json)[0]);
        Assert.Equal("eq", DataFilter.Conditions(DataKind.Other)[0]);
        Assert.Equal(4, DataFilter.Conditions(DataKind.Boolean).Count);
        Assert.Equal("is after", DataFilter.Word("gt", DataKind.Time));
        Assert.Equal("is less than", DataFilter.Word("lt", DataKind.Number));
        Assert.Equal("status is paid", new DataFilter("status", "eq", "paid").Says(DataKind.Text));
        Assert.Equal("status is not empty", new DataFilter("status", "neq", "").Says(DataKind.Text));
        Assert.Equal("paid_at is NULL", DataFilter.Same("paid_at", null).Says(DataKind.Time));
        Assert.Equal(new DataFilter("id", "eq", "3"), DataFilter.Same("id", "3"));
    }

    [Fact]
    public void ANewConditionTakesTheOldOnesPlace()
    {
        DataFilter a = new("a", "gt", "1"), b = new("b", "eq", "2"), next = new("a", "gt", "5");
        Assert.Equal([next, b], DataFilters.With([a, b], next));
        Assert.Equal([a, b, new("a", "lt", "9")], DataFilters.With([a, b], new("a", "lt", "9")));
        // One that is changed into something else stays where it stands.
        Assert.Equal([a, new("b", "neq", "2")], DataFilters.With([a, b], new("b", "neq", "2"), instead: b));
        // And is there only once.
        Assert.Equal([a], DataFilters.With([a, b], a, instead: b).Distinct());
        Assert.Single(DataFilters.With([b, a], a, instead: b));
    }

    private static readonly GridColumn[] Columns = [new("id", "bigint", DataKind.Number), new("name", "text", DataKind.Text), new("tags", "jsonb", DataKind.Json), new("logo", "bytea", DataKind.Binary)];
    private static GridRow Row(params string?[] cells) => new([.. cells.Select(GridCell.Of)]);

    [Fact]
    public void WritesACellInOneLine()
    {
        Assert.Equal(("12", false), GridText.Line(Row("12"), 0, DataKind.Number));
        Assert.Equal(("NULL", true), GridText.Line(Row([null]), 0, DataKind.Text));
        Assert.Equal(("empty", true), GridText.Line(Row(""), 0, DataKind.Text));
        Assert.Equal(("one two three four", false), GridText.Line(Row("one\n  two \r\n three\tfour"), 0, DataKind.Text));
        Assert.Equal(("Binary · 40 B", true), GridText.Line(Row(Hex("00", 40)), 0, DataKind.Binary));
        // A text that looks like bytes is a text.
        Assert.Equal((Hex("00", 40), false), GridText.Line(Row(Hex("00", 40)), 0, DataKind.Text));
        Assert.Equal(200, GridText.Line(Row(new string('a', 500)), 0, DataKind.Text)?.Text.Length);
        Assert.Equal(199, GridText.Line(Row(new string('a', 199) + "😀" + new string('a', 9)), 0, DataKind.Text)?.Text.Length);
        Assert.Null(GridText.Line(new([new GridCell(null)]), 0, DataKind.Text));
        Assert.Null(GridText.Line(Row("a"), 1, DataKind.Text));
        Assert.Equal(("PNG image · 1 KB", true), GridText.Line(new([new GridCell(null, "PNG image · 1 KB")]), 0, DataKind.Text));
    }

    [Fact]
    public void ReadsARowOut()
    {
        Assert.Equal("id: 1, name: NULL, tags: [], logo: empty", GridText.Spoken(Columns, Row("1", null, "[]", "")));
        Assert.Equal("Loading", GridText.Spoken(Columns, null));
    }

    [Fact]
    public void WritesRowsAsASheetTakesThem()
    {
        Assert.Equal("id\tname\ttags\tlogo\n1\tAda\t\t\n2\t\"a\tb\"\t\"say \"\"hi\"\"\"\t\"x\ny\"", GridText.Sheet(Columns, [Row("1", "Ada", null, ""), Row("2", "a\tb", "say \"hi\"", "x\ny")]));
    }

    [Fact]
    public void WritesARowAsJsonDigitForDigit()
    {
        Assert.Equal("{\n  \"id\": 12345678901234567890.10,\n  \"name\": \"12\",\n  \"tags\": {\n    \"a\": [\n      1.0,\n      \"é\"\n    ],\n    \"b\": {}\n  },\n  \"logo\": null\n}",
            GridText.Json(Columns, Row("12345678901234567890.10", "12", """{"a":[1.0,"\u00e9"],"b":{}}""", null)));
        // A number that is none, as NaN, is a text. What is not there is left out.
        Assert.Equal("{\n  \"id\": \"NaN\",\n  \"tags\": true\n}", GridText.Json(Columns, new([new("NaN"), new(null), new("true"), new(null, "PDF · 1 KB")])));
        Assert.Equal("{}", GridText.Json(Columns, new([new(null)])));
    }

    [Fact]
    public void ReadsOnlyAnObjectOrAListAsJson()
    {
        Assert.NotNull(JsonText.Parse(" {\"a\":1} "));
        Assert.NotNull(JsonText.Parse("[]"));
        Assert.Null(JsonText.Parse("12"));
        Assert.Null(JsonText.Parse("{a}"));
        Assert.Null(JsonText.Parse("[1] and [2]"));
        Assert.Null(JsonText.Parse(new string('[', 900) + new string(']', 900)));
        Assert.NotNull(JsonText.Parse("12", any: true));
        Assert.Equal("\"a\\\"b\\\\c\\n\\u0001é😀\"", JsonText.Quote("a\"b\\c\n\u0001é😀"));
        // Half of a letter cannot be read, and stays as it is written.
        Assert.Equal("[\n  \"\\ud800\"\n]", JsonText.Pretty(JsonText.Parse("[\"\\ud800\"]")!.Value));
    }

    [Fact]
    public void ReadsJsonAsATree()
    {
        var read = JsonText.Parse("""{"a":[1,"x"],"b-c":{"d":null},"a":true}""")!.Value;
        Assert.Equal(["a", "b-c", "a"], JsonText.Parts(read)!.Select(one => one.Name));
        Assert.Equal(["0", "1"], JsonText.Parts(read.EnumerateObject().First().Value)!.Select(one => one.Name));
        Assert.Null(JsonText.Parts(JsonText.Parse("1", any: true)!.Value));
        Assert.Equal(("a_1", "\"b-c\"", "\"\"", "\"1a\""), (JsonText.Bare("a_1"), JsonText.Bare("b-c"), JsonText.Bare(""), JsonText.Bare("1a")));
    }

    [Theory]
    [InlineData("""["admin","billing"]""", true)]
    [InlineData("[]", false)]
    [InlineData("[1,[2]]", false)]
    [InlineData("[{}]", false)]
    [InlineData("""{"a":1}""", false)]
    [InlineData("""["1234567890123456789012345678","1234567890123456789012345678"]""", true)]
    [InlineData("""["1234567890123456789012345678","12345678901234567890123456789"]""", false)]
    public void AShortListStandsInOneLine(string text, bool fits) => Assert.Equal(fits, JsonText.IsShort(JsonText.Parse(text)!.Value));

    /// <summary>Answers everything the same, and remembers what it was asked.</summary>
    private sealed class Server(string says, HttpStatusCode code = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
        {
            Asked.Add(Uri.UnescapeDataString(request.RequestUri!.PathAndQuery));
            return Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(says, Encoding.UTF8, "application/json") });
        }
    }

    private static readonly Guid Service = Guid.Parse("01a2835f-a319-7ae6-949e-0fb9034254d2"), Environment = Guid.Parse("01a2835f-8abb-71c3-90ee-8fac8151cd1e");
    private static DataSource Source(Server server) => new(new(server) { BaseAddress = new("https://servera.example/api/v1/") }, Service, Environment);

    [Fact]
    public async Task AsksForRowsAsTheServerReadsThem()
    {
        var server = new Server("""{"columns":[{"name":"id","type":"bigint","nullable":false,"pk":true}],"rows":[["1"],[null]],"cut":[[0,0]],"total":2,"exact":true}""");
        var page = await Source(server).Rows(new("public.orders", 200, 100, new("id", Desc: true), [new("a b", "contains", "x=1"), new("paid", "null")], Counts: false), TestContext.Current.CancellationToken);
        Assert.Equal(new DataColumn("id", "bigint", Nullable: false, Pk: true), page.Columns[0]);
        Assert.Equal([["1"], [null]], page.Rows);
        Assert.Equal([[0, 0]], page.Cut!);
        await Source(server).Rows(new("public.orders", 0, 1, Full: true), TestContext.Current.CancellationToken);
        var at = $"/api/v1/services/{Service}/database/rows?table=public.orders";
        Assert.Equal(
        [
            $$"""{{at}}&offset=200&limit=100&sort=id&desc=true&filters=[{"c":"a b","op":"contains","v":"x=1"},{"c":"paid","op":"null"}]&count=false&environment={{Environment}}""",
            $"{at}&offset=0&limit=1&full=true&environment={Environment}",
        ], server.Asked);
    }

    [Fact]
    public async Task AsksForTablesAndKeys()
    {
        var server = new Server("""[{"schema":"public","name":"orders","kind":"table","estimate":3,"bytes":8192,"hasPk":true}]""");
        Assert.Equal([new DataTable("public", "orders")], await Source(server).Tables(TestContext.Current.CancellationToken));
        server = new("""{"cursor":"12","total":3,"keys":[{"key":{"kind":"text","bytes":1,"text":"a"},"hex":"61","type":"hash","ttl":-1,"size":2,"preview":{"kind":"text","bytes":0,"text":""}}]}""");
        var keys = await Source(server).Keys("*a*", "0", 300, TestContext.Current.CancellationToken);
        Assert.Equal(("12", 3, new DataKey(new("text", 1, "a"), "61", "hash")), (keys.Cursor, keys.Total, keys.Keys[0]));
        Assert.Equal($"/api/v1/services/{Service}/database/keys?pattern=*a*&cursor=0&limit=300&environment={Environment}", server.Asked[0]);
    }

    [Fact]
    public async Task AsksWhichDatabaseItIs()
    {
        var server = new Server("""{"id":"x","name":"postgres","database":{"engine":"mysql","version":"11"}}""");
        Assert.Equal("mysql", await Source(server).Engine(TestContext.Current.CancellationToken));
        Assert.Equal([$"/api/v1/services/{Service}?environment={Environment}"], server.Asked);
        // An app is none.
        Assert.Null(await Source(new("""{"id":"x","name":"web"}""")).Engine(TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<LogUnread>(() => Source(new("null")).Engine(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SaysWhyADatabaseRefuses()
    {
        var said = JsonSerializer.Serialize(new { error = "invalid input syntax for type integer: \"abc\"\nLINE 1: select * from orders\nHINT: none" });
        var refused = await Assert.ThrowsAsync<LogUnread>(() => Source(new(said, HttpStatusCode.BadRequest)).Tables(TestContext.Current.CancellationToken));
        Assert.Equal(("Invalid input syntax for type integer: \"abc\"", true), (refused.Message, refused.Refused));
        var away = await Assert.ThrowsAsync<LogUnread>(() => Source(new("<html>", HttpStatusCode.BadGateway)).Tables(TestContext.Current.CancellationToken));
        Assert.Equal((LogSource.Away, false), (away.Message, away.Refused));
        // A key goes by itself; that is no failure.
        Assert.Null(await Source(new("""{"error":"no such key"}""", HttpStatusCode.NotFound)).Key("61", TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<LogUnread>(() => Source(new("null")).Tables(TestContext.Current.CancellationToken));
        Assert.Equal("DETAIL: only this", DataSource.Refusal("DETAIL: only this"));
    }
}
