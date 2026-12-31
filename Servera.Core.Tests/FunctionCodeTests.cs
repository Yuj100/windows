using System.Net.Http.Json;
using Servera.Core.Model;

namespace Servera.Core.Tests;

public class FunctionCodeTests
{
    private static FunctionCode Of(params string[] paths) => new([.. paths.Select(path => new CodeFile(path, ""))]);

    [Fact]
    public void TheFileItStartsFromIsFirst()
    {
        Assert.Equal(["index.ts", "10.ts", "lib/db.ts", "package.json"], Of("package.json", "lib/db.ts", "10.ts", "index.ts").Ordered.Select(one => one.Path));
        Assert.Equal(["main.py", "a2.py", "A10.py"], Of("A10.py", "a2.py", "main.py").Ordered.Select(one => one.Path));
        // One in a folder is a file like any other.
        Assert.Equal(["a.ts", "lib/index.ts"], Of("lib/index.ts", "a.ts").Ordered.Select(one => one.Path));
        Assert.Empty(new FunctionCode(null).Ordered);
    }

    [Fact]
    public void ManyStandByTheirFolders()
    {
        var folders = Of("lib/b.ts", "index.ts", "lib/a.ts", "docs/x/y.md", "z.ts").Folders;
        Assert.Equal(["", "docs/x", "lib"], folders.Select(one => one.Key));
        Assert.Equal(["index.ts,z.ts", "y.md", "a.ts,b.ts"], folders.Select(one => string.Join(',', one.Select(file => file.Name))));
    }

    [Theory]
    [InlineData("acme/functions", "functions/hello", "a1b2c3d", "acme/functions/functions/hello", "https://github.com/acme/functions/tree/a1b2c3d/functions/hello")]
    [InlineData("https://github.com/acme/functions.git", "/", "main", "acme/functions", "https://github.com/acme/functions/tree/main")]
    [InlineData("https://gitlab.com/acme/functions.git", "hello", "a1b2c3d", "gitlab.com/acme/functions/hello", "https://gitlab.com/acme/functions/-/tree/a1b2c3d/hello")]
    [InlineData("https://codeberg.org/acme/functions", "/a b/#c/", "a1b2c3d", "codeberg.org/acme/functions/a b/#c", "https://codeberg.org/acme/functions/src/commit/a1b2c3d/a%20b/%23c")]
    // Before anything was fetched it is the repository, and nothing where the server is not known.
    [InlineData("acme/functions", "hello", null, "acme/functions/hello", "https://github.com/acme/functions")]
    [InlineData("https://gitlab.com/acme/functions.git", "hello", null, "gitlab.com/acme/functions/hello", null)]
    [InlineData("https://code.acme.dev/team/functions.git", "hello", "a1b2c3d", "code.acme.dev/team/functions/hello", null)]
    [InlineData("file://gitlab/team/functions", null, "a1b2c3d", "file://gitlab/team/functions", null)]
    public void TheFolderOfARepositoryLeadsThere(string repo, string? dir, string? commit, string name, string? address)
    {
        var (said, uri) = new FunctionCode([], repo, dir, commit).Source!.Value;
        Assert.Equal((name, address), (said, uri?.AbsoluteUri));
    }

    [Fact]
    public async Task TheDemosFunctionSaysItsCode()
    {
        using var client = new HttpClient(new DemoHandler(new(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "demo.json"))))) { BaseAddress = new(Demo.Address, "/api/v1/") };
        var code = await client.GetFromJsonAsync("services/01a2835f-a3f6-7c4d-8e62-1f71c7968eac/code?environment=01a2835f-a3ca-72bd-be9f-250757ee5905", Answers.Default.FunctionCode, TestContext.Current.CancellationToken);
        Assert.Null(code!.Source);
        var file = Assert.Single(code.Ordered);
        Assert.Equal(("index.ts", "index.ts", ""), (file.Path, file.Name, file.Folder));
        Assert.StartsWith("// A function answers", file.Content);
        Assert.Equal(CodeKind.Comment, Syntax.File(file.Path, file.Content)[0].Kind);
    }
}
