using System.Globalization;
using System.Text.Json.Serialization;

namespace Servera.Core.Model;

/// <summary>A function's files, and where they come from: <c>GET /services/{id}/code</c>.</summary>
/// <param name="Repo">Set when they are a folder of a repository: read here, and changed there.</param>
/// <param name="Commit">What was fetched of it.</param>
public sealed record FunctionCode(IReadOnlyList<CodeFile>? Files, string? Repo = null, string? RootDir = null, string? Commit = null)
{
    /// <summary>More names than this stand in a column beside the code, and not in a line over it.</summary>
    public const int Few = 5;

    private static readonly string[] Entries = ["index.ts", "index.tsx", "index.js", "index.mjs", "main.ts", "main.js", "main.py", "main.go", "index.php"];
    /// <summary>As people count: "2.ts" stands before "10.ts".</summary>
    private static readonly StringComparer ByName = StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);

    /// <summary>Its files: the one it starts from first, the others by name.</summary>
    [JsonIgnore]
    public IReadOnlyList<CodeFile> Ordered
    {
        get
        {
            var all = Files ?? [];
            var entry = all.Where(one => Entries.Contains(one.Path)).MinBy(one => one.Path, StringComparer.Ordinal);
            return [.. all.OrderByDescending(one => one == entry).ThenBy(one => one.Path, ByName).ThenBy(one => one.Path, StringComparer.Ordinal)];
        }
    }

    /// <summary>The same by their folders, those in none first.</summary>
    [JsonIgnore]
    public IReadOnlyList<IGrouping<string, CodeFile>> Folders => [.. Ordered.GroupBy(one => one.Folder).OrderBy(one => one.Key, ByName)];

    /// <summary>The folder of a repository they are: how people name it, and its page where the address says which kind of server it is on.</summary>
    [JsonIgnore]
    public (string Name, Uri? Address)? Source
    {
        get
        {
            if (Repository.Of(Repo) is not { } repository) return null;
            var path = (RootDir ?? "").Trim('/');
            return (path == "" ? repository.Name : $"{repository.Name}/{path}", repository.Folder(Commit, path));
        }
    }
}

/// <param name="Path">From the function's root: "lib/db.ts".</param>
public sealed record CodeFile(string Path, string Content)
{
    [JsonIgnore]
    public string Name => Path[(Path.LastIndexOf('/') + 1)..];

    [JsonIgnore]
    public string Folder => Path[..Math.Max(0, Path.LastIndexOf('/'))];
}
