using System.Text.RegularExpressions;

namespace Servera.Core.Model;

/// <summary>A repository as a service names it: "acme/storefront" on GitHub, or an address.</summary>
internal sealed partial class Repository
{
    private readonly string _bare;
    private readonly string? _provider;

    private Repository(string said)
    {
        _bare = said.EndsWith(".git", StringComparison.Ordinal) ? said[..^4] : said;
        var github = OnGitHub().IsMatch(said) ? _bare.Replace("https://github.com/", "") : null;
        Name = Scheme().Replace(github ?? _bare, "");
        if (github != null) (_provider, _bare) = ("github", $"https://github.com/{github}"); else _provider = Kind(said);
    }

    public static Repository? Of(string? said) => string.IsNullOrEmpty(said) ? null : new(said);

    /// <summary>How people name it: "acme/storefront" where it is GitHub's, or else its address.</summary>
    public string Name { get; }

    /// <summary>Where a commit can be read, on servers whose address says which kind they are.</summary>
    public Uri? Commit(string commit) => Link(_provider switch { "github" or "gitea" or "forgejo" => $"/commit/{commit}", "gitlab" => $"/-/commit/{commit}", _ => null });

    /// <summary>Where the checks of a commit are.</summary>
    public Uri? Checks(string commit) => Link(_provider switch { "github" => $"/commit/{commit}/checks", "gitlab" => $"/-/commit/{commit}/pipelines", "gitea" or "forgejo" => $"/commit/{commit}", _ => null });

    /// <summary>Where a folder of it can be read as it was at a commit. Before anything was fetched, on GitHub, the repository.</summary>
    public Uri? Folder(string? commit, string path)
    {
        if (string.IsNullOrEmpty(commit)) return Link(_provider == "github" ? "" : null);
        var at = commit + string.Concat(path.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(part => $"/{Uri.EscapeDataString(part)}"));
        return Link(_provider switch { "github" => $"/tree/{at}", "gitlab" => $"/-/tree/{at}", "gitea" or "forgejo" => $"/src/commit/{at}", _ => null });
    }

    private Uri? Link(string? way) => way != null && Uri.TryCreate(_bare + way, UriKind.Absolute, out var uri) ? uri : null;

    private static string? Kind(string address)
    {
        // Only what a browser opens: an address comes from whoever set up the service.
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http")) return null;
        if (uri.Host == "codeberg.org") return "forgejo";
        var names = uri.Host.Split('.', '-');
        return new[] { "gitlab", "forgejo", "gitea" }.FirstOrDefault(names.Contains);
    }

    [GeneratedRegex(@"github\.com|^[\w.-]+/[\w.-]+\z")]
    private static partial Regex OnGitHub();

    [GeneratedRegex("^https?://")]
    private static partial Regex Scheme();
}
