using System.Text.RegularExpressions;

namespace Servera.Core.Variables;

/// <summary>A row of the list: a variable, or one that was deleted and is still in what runs.</summary>
public sealed record VariableRow(string Key, ListedVariable? Variable, VariableChange? Gone = null)
{
    /// <summary>By its name, or by what it leads to. A value that is hidden is never searched.</summary>
    public bool Found(string looked) => VariableList.Named(Key, looked)
        || Variable is { Sealed: false } own && VariableList.Leads(own.Value) && own.Value.Contains(looked.Trim(), StringComparison.OrdinalIgnoreCase);
}

/// <summary>What stands where a value would.</summary>
public enum ValueLook { Sealed, Empty, Hidden, Plain, Leads }

/// <param name="Text">The value, where it stands in the open.</param>
/// <param name="From">What it comes from, when it is nothing else than that.</param>
/// <param name="Parts">Where it leads, with what is beside that behind dots.</param>
/// <param name="Hint">What it is now, without what lets someone in.</param>
/// <param name="Note">Why nobody can say what it is now.</param>
public sealed record ShownValue(ValueLook Look, string Text = "", Reference? From = null, IReadOnlyList<ReferencePart>? Parts = null, string? Hint = null, string? Note = null);

/// <summary>The variables of a service, and what it gets besides them. The dashboard's rules (<c>web/src/features/variables/model.ts</c>): change both together.</summary>
public sealed partial class VariableList
{
    private const string Dots = "••••";
    private readonly IReadOnlyDictionary<string, string> _resolved;
    private readonly HashSet<string> _unreadable;
    private readonly Dictionary<string, VariableChange> _changes = [];

    public VariableList(ServiceVariables held, WaitingVariables? waiting = null)
    {
        (Variables, _resolved, _unreadable) = (held.Variables, held.Resolved ?? new Dictionary<string, string>(), [.. held.Sealed ?? []]);
        (Provided, Warnings, Extensions) = (held.Provided ?? [], held.Warnings ?? [], held.Extensions ?? []);
        foreach (var one in waiting?.Variables ?? []) _changes[one.Key] = one;
        var own = Variables.Select(one => one.Key).ToHashSet();
        var all = Variables.Select(one => new VariableRow(one.Key, one));
        if (waiting?.VariablesRestorable == true) all = all.Concat(_changes.Values.Where(one => one.Removed && !own.Contains(one.Key)).Select(one => new VariableRow(one.Key, null, one)));
        Rows = [.. ByName(all, one => one.Key)];
        // One it has itself, or had until the next deployment, stands among its own.
        var others = Rows.Select(one => one.Key).Concat(own).Concat(Provided).Concat(Extensions.Select(one => one.Key)).ToHashSet();
        Shared = [.. ByName(_resolved.Keys.Union(_unreadable).Where(one => !others.Contains(one)), one => one)];
    }

    public IReadOnlyList<ListedVariable> Variables { get; }

    /// <summary>By name, with the deleted ones among them where they can be put back.</summary>
    public IReadOnlyList<VariableRow> Rows { get; }

    /// <summary>The names of those its project shares with it.</summary>
    public IReadOnlyList<string> Shared { get; }

    /// <summary>The names of those that Servera gives to it.</summary>
    public IReadOnlyList<string> Provided { get; }

    public IReadOnlyList<ExtensionVariable> Extensions { get; }

    /// <summary>What the server could not follow, in its words.</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>What waits for a deployment.</summary>
    public VariableChange? Change(string key) => _changes.GetValueOrDefault(key);

    private static IEnumerable<T> ByName<T>(IEnumerable<T> all, Func<T, string> name) => all.OrderBy(name, StringComparer.InvariantCulture).ThenBy(name, StringComparer.Ordinal);

    /// <summary>A value follows others, and does not stand for itself.</summary>
    public static bool Leads(string value) => Reference.Split(value).Any(one => one.To != null);

    /// <summary>A name is looked for: "api key" finds API_KEY.</summary>
    public static bool Named(string name, string looked) => name.Contains(Between().Replace(looked.Trim(), "_"), StringComparison.OrdinalIgnoreCase);

    /// <summary>Servera's own facts about a service are no secret; the address of a pooler and the keys of a bucket are.</summary>
    public static bool IsFact(string name) => name.StartsWith("SERVERA_", StringComparison.Ordinal) || name.StartsWith("RAILWAY_", StringComparison.Ordinal);

    // ---- What is copied

    /// <summary>A value as the service gets it, or null when nobody may read it or it is empty.</summary>
    public string? Copied(ListedVariable one)
    {
        if (one.Sealed || _unreadable.Contains(one.Key)) return null;
        var value = _resolved.GetValueOrDefault(one.Key, one.Value);
        return value == "" ? null : value;
    }

    /// <summary>All of them as the service gets them, as .env text, and how many are sealed and left out.</summary>
    public (string Text, int Count, int Left) All()
    {
        var readable = Variables.Where(one => !one.Sealed && !_unreadable.Contains(one.Key)).ToArray();
        return (Dotenv.Write(readable.Select(one => KeyValuePair.Create(one.Key, _resolved.GetValueOrDefault(one.Key, one.Value)))), readable.Length, Variables.Count - readable.Length);
    }

    // ---- What is shown

    /// <summary>What stands in a variable's row. Where it leads is no secret, and never hidden.</summary>
    /// <param name="open">Someone wants to read it.</param>
    public ShownValue Shown(ListedVariable one, References? refs, Guid own, bool open)
    {
        if (one.Sealed) return new(ValueLook.Sealed);
        if (one.Value == "") return new(ValueLook.Empty);
        var parts = Reference.Split(one.Value);
        if (!parts.Any(part => part.To != null)) return open ? new(ValueLook.Plain, one.Value) : new(ValueLook.Hidden);
        var now = Broken(parts, refs, own) ? null : _resolved.GetValueOrDefault(one.Key);
        if (open && now != null) return new(now == "" ? ValueLook.Empty : ValueLook.Plain, now, parts is [{ To: { } from }] ? from : null);
        var closed = _unreadable.Contains(one.Key);
        return new(ValueLook.Leads, Parts: open ? parts : [.. parts.Select(part => part.To == null ? new(Veiled(part.Text)) : part)],
            Hint: closed ? "Sealed" : now is null or "" ? null : Hushed(now), Note: closed && open ? "Leads to a sealed value" : null);
    }

    /// <summary>It says something else once it is open.</summary>
    public bool Opens(ListedVariable one, References? refs, Guid own)
    {
        var (shut, open) = (Shown(one, refs, own, open: false), Shown(one, refs, own, open: true));
        return shut.Look != open.Look || open.Note != null || !(shut.Parts ?? []).SequenceEqual(open.Parts ?? []);
    }

    /// <summary>What stands in the row of one that comes from elsewhere. A name or an address is in the open; what lets someone in is not.</summary>
    public ShownValue Given(string name, bool open)
    {
        if (_unreadable.Contains(name)) return new(ValueLook.Sealed);
        if (_resolved.GetValueOrDefault(name, "") is not { Length: > 0 } value) return new(ValueLook.Empty);
        return open || !Secret(name) ? new(ValueLook.Plain, value) : new(ValueLook.Hidden);
    }

    /// <summary>What a given one is, or null when nobody may read it or it is empty.</summary>
    public string? Copied(string name) => _unreadable.Contains(name) || _resolved.GetValueOrDefault(name, "") is not { Length: > 0 } value ? null : value;

    /// <summary>It lets someone in, or it may: what the project shares can be anything.</summary>
    public bool Secret(string name) => !(Provided.Contains(name) && IsFact(name));

    private static bool Broken(IEnumerable<ReferencePart> parts, References? refs, Guid own) => refs != null && parts.Any(part => part.To is { } to && refs.Gap(to, own) != null);

    /// <summary>A value with its secret hidden: the password of an address, or all but its first few letters.</summary>
    public static string Hushed(string value)
    {
        if (Address().IsMatch(value)) return Password().Replace(value, "$1•••@");
        return value.Length > 6 ? $"{value[..(char.IsHighSurrogate(value[3]) ? 3 : 4)]}•••" : "•••";
    }

    /// <summary>
    /// What stands beside a reference, with all of it that could be a secret behind dots: the scheme of an address and what only
    /// separates give nothing away.
    /// </summary>
    public static string Veiled(string text)
    {
        var scheme = Scheme().Match(text).Value;
        var rest = text[scheme.Length..];
        return scheme + (rest.Any(one => char.IsLetter(one) || char.IsNumber(one) || char.IsSurrogate(one)) ? Dots : rest);
    }

    /// <summary>What a person hears where another sees dots, a sign or a lock.</summary>
    public static string Spoken(ShownValue shown) => shown.Look switch
    {
        ValueLook.Sealed => "sealed",
        ValueLook.Empty => "empty",
        ValueLook.Hidden => "hidden",
        ValueLook.Plain => shown.Text,
        _ => string.Join(' ', shown.Parts!.Select(part => part.To?.Path ?? part.Text.Replace(Dots, " hidden").Trim()).Where(part => part != "")),
    };

    [GeneratedRegex(@"[\s-]+")]
    private static partial Regex Between();

    [GeneratedRegex("^[a-zA-Z][a-zA-Z0-9+.-]*://")]
    private static partial Regex Address();

    [GeneratedRegex("^[a-zA-Z][a-zA-Z0-9+.:-]*://")]
    private static partial Regex Scheme();

    [GeneratedRegex("(://[^:/@]*:).*@", RegexOptions.Singleline)]
    private static partial Regex Password();
}
