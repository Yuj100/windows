using System.Diagnostics;

namespace Servera.Core.Tests;

/// <summary>What a program printed has the dashboard's own cases (<c>web/src/lib/syntax.test.ts</c>).</summary>
public class SyntaxTests
{
    private static readonly string[] Files = ["a.ts", "a.py", "a.go", "a.php", "a.json", "a.yml", "a.md", "a.css", "a.html", "a.txt", "Makefile"];

    /// <summary>The coloured parts, as kind:text.</summary>
    private static string[] Said(string text, IReadOnlyList<CodePart> parts) => [.. parts.Select(one => $"{one.Kind.ToString().ToLowerInvariant()}:{text[one.Start..one.End]}")];

    private static string[] Output(string text) => Said(text, Syntax.Output(text));

    private static string[] File(string path, string text) => Said(text, Syntax.File(path, text));

    [Fact]
    public void ReadsTheJsonInWhatAProgramPrintedAndLeavesTheRest()
    {
        Assert.Empty(Output("[INFO] started\n[2026-01-02 10:00] ok"));
        Assert.Equal(["punct:{", "key:\"sent\"", "punct::", "number:3", "punct:}"], Output("200 OK\n{\n  \"sent\": 3\n}"));
        Assert.Equal(
            ["punct:{", "key:\"a\"", "punct::", "punct:[", "number:1", "punct:,", "number:-2.5e3", "punct:,", "literal:true", "punct:],", "key:\"b\"", "punct::", "string:\"x\\\"y\"", "punct:}"],
            Output("{\"a\": [1, -2.5e3, true], \"b\": \"x\\\"y\"}"));
        Assert.Equal(["punct:{", "key:\"open\"", "punct::", "string:\"never closed"], Output("{\"open\": \"never closed"));
        // A line of it that is only text is no JSON, whatever is in it.
        Assert.Empty(Output("sent 3 mails to \"ada\", all: true"));
        Assert.Equal(["string:\"a\"", "punct:,"], Output("listening on 8080\r\n  \"a\",\r"));
    }

    [Fact]
    public void ReadsThePageAServerAnsweredWith()
    {
        Assert.Equal(["key:<p>", "key:<a", "literal:href", "string:'x'", "key:>", "key:</a></p>"], Output("<p>Don't worry, it's <a href='x'>fine</a></p>"));
        Assert.Equal(["comment:<!doctype html>", "key:<br/>", "comment:<!-- never closed"], Output("<!doctype html>\n<br/><!-- never closed"));
        Assert.Empty(Output("<3 from the build"));
    }

    private static string[] Of(CodeLanguage language, string text) => Said(text, Syntax.Of(language, text));

    [Fact]
    public void ReadsACommandAsAShellDoes()
    {
        (string Text, string[] Parts)[] cases =
        [
            ("sudo npm run build --mode=prod && PORT=80 node \"my app.js\"", ["key:sudo", "key:npm", "literal:--mode", "punct:=", "punct:&&", "literal:PORT", "punct:=", "number:80", "key:node", "string:\"my app.js\""]),
            ("curl -fsS http://localhost:3000/health", ["key:curl", "literal:-fsS", "key:http", "punct:://", "punct::", "number:3000"]),
            ("echo $HOME/a#b # note", ["key:echo", "variable:$HOME", "comment:# note"]),
            ("a \\\n  b\nc", ["key:a", "key:c"]),
            ("a && \\\n  b", ["key:a", "punct:&&", "key:b"]),
            ("A=x \\\r\n  b \\\n--c", ["literal:A", "punct:=", "key:b", "literal:--c"]),
            ("node a.js > log 2>&1", ["key:node", "punct:>", "number:2", "punct:>&", "number:1"]),
            ("sudo -u www-data -E php artisan", ["key:sudo", "literal:-u", "literal:-E", "key:php"]),
            ("sudo -u \"$U\" php", ["key:sudo", "literal:-u", "string:\"$U\"", "key:php"]),
            ("env -i A=1 node", ["key:env", "literal:-i", "literal:A", "punct:=", "number:1", "key:node"]),
            ("--port 80 -v", ["literal:--port", "number:80", "literal:-v"]),
            ("time -f %e make -j4; exec -a web node", ["key:time", "literal:-f", "key:make", "literal:-j4", "punct:;", "key:exec", "literal:-a", "key:node"]),
            ("echo \"to ${NAME}!\" '${NAME}'", ["key:echo", "string:\"to ", "variable:${NAME}", "string:!\"", "string:'${NAME}'"]),
            ("serve --port ${{PORT}} a\"b\"c", ["key:serve", "literal:--port", "punct:${{", "number:PORT", "punct:}}", "string:\"b\""]),
            ("if test -f x; then sleep 1; fi", ["key:if", "key:test", "literal:-f", "punct:;", "key:then", "key:sleep", "number:1", "punct:;", "key:fi"]),
            // What goes on right after a quote is still the same word.
            ("A=\"b\"c run", ["literal:A", "punct:=", "string:\"b\"", "key:run"]),
            ("echo \"a\"#b", ["key:echo", "string:\"a\""]),
            ("echo \"a\"-b", ["key:echo", "string:\"a\""]),
            ("echo A=b --c", ["key:echo", "literal:--c"]),
            ("echo ${{X} ${X}}", ["key:echo", "variable:${{X}", "variable:${X}}"]),
            ("", []),
        ];
        foreach (var (text, parts) in cases) Assert.Equal(parts, Of(CodeLanguage.Shell, text));
    }

    [Fact]
    public void ReadsTheRestOfWhatIsTypedIntoSettings()
    {
        Assert.Equal(["key:X-Key", "punct::", "number:1", "key:X-Team", "punct::"], Of(CodeLanguage.Headers, "X-Key: 1\r\nX-Team: shop"));
        Assert.Equal(Of(CodeLanguage.Headers, "X-Key: 1\nX-Team: shop"), Of(CodeLanguage.Headers, "X-Key: 1\r\nX-Team: shop"));
        Assert.Equal(["key:Authorization", "punct::", "punct:${{", "number:TOKEN", "punct:}}"], Of(CodeLanguage.Headers, "Authorization: Bearer ${{TOKEN}}"));
        Assert.Equal(["key:https", "punct:://${{", "number:HOST", "punct:}}", "punct:?", "literal:q", "punct:="], Of(CodeLanguage.Value, "https://${{HOST}}/jobs?q=1"));
        Assert.Equal(["punct:{", "key:\"to\"", "punct::", "string:\"", "punct:${{", "number:TO", "punct:}}", "string:\"", "punct:}"], Of(CodeLanguage.Value, "{\"to\": \"${{TO}}\"}"));
        Assert.Empty(Of(CodeLanguage.None, "a=1"));
        foreach (var part in new[] { "a", " ", "\\", "\\\n", "'", "\"", "$", "${", "${{", "}", "#", "-a ", "a=", "|", "sudo -u ", ":", "a:" })
        {
            var watch = Stopwatch.StartNew();
            foreach (var language in new[] { CodeLanguage.Shell, CodeLanguage.Headers, CodeLanguage.Value }) Syntax.Of(language, string.Concat(Enumerable.Repeat(part, 50_000 / part.Length)));
            Assert.True(watch.ElapsedMilliseconds < 3000, part);
        }
    }

    private static string[] Value(string text) => Said(text, Syntax.Value(text));

    [Fact]
    public void TellsWhatOneValueIs()
    {
        Assert.Equal(["punct:{", "key:\"job\"", "punct::", "string:\"x\"", "punct:}"], Value("{\"job\": \"x\"}"));
        Assert.Equal(["key:<a", "literal:b", "string:\"c\"", "key:/>"], Value("<a b=\"c\"/>"));
        Assert.Equal(["number:42"], Value(" 42 "));
        Assert.Equal(["number:-4.5"], Value("-4.5"));
        Assert.Equal(["literal:True"], Value("\nTrue"));
        foreach (var text in new[] { "just some text", "", "  ", "1.2.3", "trueish", "a b://c", "x://a b" }) Assert.Empty(Value(text));
        Assert.Equal(["key:https", "punct:://", "punct:?", "literal:q", "punct:=", "punct:&", "literal:r", "punct:=", "comment:#top"], Value("https://host/jobs?q=1&r=#top"));
        Assert.Equal(["key:postgresql", "punct:://", "punct::", "number:5432"], Value("postgresql://app:pw@db:5432/app"));
        Assert.Equal(["key:redis", "punct:://", "punct::", "number:6379"], Value(" redis://:1@db:6379 "));
        Assert.Equal(["key:x", "punct:://"], Value("x://db:80a"));
        foreach (var part in new[] { "a", ":", ":1", "/", "?", "&x", "#", "1", "-", "[", "{" })
        {
            var watch = Stopwatch.StartNew();
            Syntax.Value("x://" + string.Concat(Enumerable.Repeat(part, 50_000 / part.Length)) + " x");
            Syntax.Value(string.Concat(Enumerable.Repeat(part, 50_000 / part.Length)));
            Assert.True(watch.ElapsedMilliseconds < 2000, part);
        }
    }

    [Fact]
    public void ALongValueGoesOnBetweenItsPartsInItsColours()
    {
        static string Broken(string text) => Syntax.Breaking(text, []).Text.Replace('\u200B', '|');
        Assert.Equal(["postgres://|user:|pw@|host:|5432/|db?|sslmode=|disable&|a=|b-|c", "a--|b", "x=", "https://|${{HOST}}/|a,|b", ""],
            new[] { "postgres://user:pw@host:5432/db?sslmode=disable&a=b-c", "a--b", "x=", "https://${{HOST}}/a,b", "" }.Select(Broken));
        Assert.Equal(1001, Syntax.Breaking(new string('/', 1000) + "a", []).Text.Length);
        foreach (var text in new[] { "https://host:80/jobs?q=1&r=2#a/b", "{\"a/b\": \"c:d\", \"e\": 1}", "-5", "a/b" })
        {
            var parts = Syntax.Value(text);
            var (broken, moved) = Syntax.Breaking(text, parts);
            Assert.Equal(Said(text, parts), Said(broken, moved).Select(one => one.Replace("\u200B", "")));
        }
    }

    [Fact]
    public void ReadsAFileOfAFunction()
    {
        Assert.Equal(
            ["comment:// hi", "key:export", "key:default", "key:async", "literal:Request", "literal:Promise", "literal:Response", "key:const", "string:`a\n${b}`", "number:0x1F", "number:null", "comment:/* never closed"],
            File("lib/index.ts", "// hi\nexport default { async fetch(req: Request): Promise<Response> { const a = `a\n${b}` + 0x1F ?? null /* never closed"));
        // What stands after a dot is a property, but a string and a comment go before all of it.
        Assert.Equal(["string:\"http://x\"", "string:'a // b'"], File("a.js", "process.env.DATABASE_URL ?? \"http://x\" + 'a // b'"));
        Assert.Equal(["key:def", "string:f\"\"\"a\n\"b\" \"\"\"", "number:None", "comment:# x"], File("main.py", "def handler(request): f\"\"\"a\n\"b\" \"\"\" None # x"));
        Assert.Equal(["key:package", "key:func", "literal:Handle", "string:'a'", "number:nil"], File("main.go", "package main\nfunc Handle(w http.ResponseWriter) 'a' nil"));
        Assert.Equal(["key:echo", "string:'a'", "comment:# x"], File("index.php", "<?php echo $_GET['a']; # x"));
        Assert.Equal(["key:\"name\"", "string:\"a\"", "key:\"n\"", "number:-1.5", "number:true"], File("package.json", "{\"name\" : \"a\", \"n\": -1.5, \"on\" true}".Replace("\"on\" ", "")));
        Assert.Equal(["key:on", "key:  - uses", "string:\"a\"", "comment:# x", "number:yes"], File("a.yaml", "on:\n  - uses: \"a\" # x\n  yes"));
        Assert.Equal(["heading:## Title", "string:`a`"], File("README.md", "## Title\n- `a` b # c"));
        Assert.Equal(["key:color", "number:#fff", "key:margin", "comment:/* x */"], File("a.css", "a { color: #fff; margin : 0px /* x */ }"));
        Assert.Equal(["key:<b>", "key:</b>"], File("a.html", "<b>x</b>"));
        Assert.Equal((0, 0), (File("notes.txt", "const a = 1").Length, File("Makefile", "const a = 1").Length));
    }

    [Fact]
    public void KnowsAFileByWhatItsNameEndsWith()
    {
        Assert.NotEmpty(Syntax.File("src/INDEX.TS", "const a = 1;"));
        Assert.Empty(Syntax.File("LICENSE", "const a = 1;"));
        Assert.Empty(Syntax.File("notes.txt", "const a = 1;"));
    }

    [Fact]
    public void EveryPartIsInTheTextAndAfterTheOneBeforeIt()
    {
        const string all = "node a.js # note\n{\"a\": [1, -2.5e3, true], \"b\": \"x\\\"y\n<a href=\"x\">text</a><!-- note\n'''a\n/* b */ `c` # d\n  \"x\": 1,\r\n}\n…, \"name\": \"👩‍👩‍👧\" }";
        for (var i = 0; i < all.Length; i++)
        {
            // Cut anywhere, as it is while it is written.
            var text = all[i..Math.Min(all.Length, i + 60)];
            foreach (var parts in Files.Select(path => Syntax.File(path, text)).Append(Syntax.Output(text)))
            {
                var at = 0;
                foreach (var one in parts)
                {
                    Assert.True(one.Start >= at && one.Length > 0 && one.End <= text.Length, text);
                    at = one.End;
                }
            }
        }
    }

    [Fact]
    public void ReadsLongTextQuicklyAndLeavesWhatIsLongerStill()
    {
        var time = Stopwatch.StartNew();
        foreach (var one in new[] { "a", " ", "a ", "\"", "'", "\\", "1", "-", "- ", "=", "<", "<!--", "/", "/*", ":", "[", "{", "#", "`", "\r", "\n", " \n", "\"a\" ", "a\n", "a:", "_", "0_" })
        {
            var text = string.Concat(Enumerable.Repeat(one, 50_000 / one.Length));
            foreach (var path in Files)
            {
                Syntax.File(path, text);
                Assert.True(time.Elapsed < TimeSpan.FromSeconds(10), $"{path}: {one}");
            }
            Syntax.Output(text);
            Assert.True(time.Elapsed < TimeSpan.FromSeconds(10), one);
        }
        var longer = string.Concat(Enumerable.Repeat("{\"a\":1}", 10_000));
        Assert.Equal((0, 0), (Syntax.Output(longer).Count, Syntax.File("a.json", longer).Count));
    }
}
