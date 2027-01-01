using System.Text.RegularExpressions;

namespace Servera.Core.Variables;

/// <summary>Another variable a value leads to: ${{KEY}}, ${{shared.KEY}} or ${{Service.KEY}}.</summary>
/// <param name="Scope">The service it names, "shared", or nothing for the service the value belongs to.</param>
public sealed partial record Reference(string Scope, string Key)
{
    /// <summary>What it says between its braces.</summary>
    public string Path => Scope == "" ? Key : $"{Scope}.{Key}";

    public bool Shared => Same(Scope, "shared");

    public static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    /// <summary>A value in the order it is written: its text, and the references in it.</summary>
    public static IReadOnlyList<ReferencePart> Split(string value)
    {
        var all = new List<ReferencePart>();
        var last = 0;
        foreach (Match match in Written().Matches(value))
        {
            if (match.Index > last) all.Add(new(value[last..match.Index]));
            all.Add(new(match.Value, new(Named(match.Groups[1].Value), match.Groups[2].Value)));
            last = match.Index + match.Length;
        }
        if (last < value.Length) all.Add(new(value[last..]));
        return all;
    }

    /// <summary>The name in a scope, without the quotes that Railway puts around one with dots or spaces.</summary>
    private static string Named(string raw)
    {
        var name = raw.Trim();
        return name is ['"', .., '"'] or ['\'', .., '\''] ? name[1..^1].Trim() : name;
    }

    /// <summary>The server's syntax (<c>internal/server/vars.go</c>, refRe).</summary>
    [GeneratedRegex(@"\$\{\{\s*(?:([^{}]+?)\.)?([A-Za-z_][A-Za-z0-9_]*)\s*\}\}")]
    private static partial Regex Written();
}

/// <summary>A piece of a value: text, or a reference as it is written.</summary>
public sealed record ReferencePart(string Text, Reference? To = null);

/// <summary>What a reference names that is not there.</summary>
public enum ReferenceGap { Service, Variable }

/// <summary>Every variable a value in the environment can lead to: <c>GET /projects/{id}/references</c>.</summary>
public sealed record References(IReadOnlyList<string>? Shared, IReadOnlyList<ReferenceScope>? Services)
{
    /// <summary>The service a scope names, by its name or its slug in any case, as the server looks it up.</summary>
    public ReferenceScope? Service(string scope) =>
        Services?.FirstOrDefault(one => Reference.Same(one.Name, scope)) ?? Services?.FirstOrDefault(one => Reference.Same(one.Slug, scope));

    public ReferenceScope? Service(Guid id) => Services?.FirstOrDefault(one => one.Id == id);

    /// <summary>The service a reference leads to; null for what the project shares, and where there is none.</summary>
    /// <param name="own">The service the value belongs to.</param>
    public ReferenceScope? Of(Reference to, Guid own) => to.Shared ? null : to.Scope == "" ? Service(own) : Service(to.Scope);

    /// <summary>What a reference names that is not there, or null when it leads somewhere.</summary>
    public ReferenceGap? Gap(Reference to, Guid own)
    {
        if (to.Shared) return Shared?.Contains(to.Key) == true ? null : ReferenceGap.Variable;
        if (Of(to, own) is not { } service) return ReferenceGap.Service;
        return service.Own?.Contains(to.Key) == true || service.Provided?.Contains(to.Key) == true ? null : ReferenceGap.Variable;
    }
}
