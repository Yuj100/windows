using System.Text.RegularExpressions;

namespace Servera.Core.Variables;

/// <summary>What is wrong with the variables of a service, in words.</summary>
/// <param name="Rows">With each of them, by name.</param>
/// <param name="Rest">What the server says about none of them in particular: a reference that is broken further on, or in a sealed value.</param>
public sealed partial record VariableProblems(IReadOnlyDictionary<string, string> Rows, IReadOnlyList<string> Rest)
{
    private enum Kind { Service, Variable, Circle, Deep, Other }

    /// <summary>A warning of the server (<c>internal/server/vars.go</c>, envResolver), read back.</summary>
    private sealed record Warning(Kind Kind, string Scope = "", string Key = "")
    {
        public static Warning Read(string words)
        {
            if (UnknownService().Match(words) is { Success: true } service) return new(Kind.Service, Escaped().Replace(service.Groups[1].Value, "$1"));
            if (UnknownVariable().Match(words) is { Success: true } variable) return new(Kind.Variable, variable.Groups[1].Value, variable.Groups[2].Value);
            if (Around().Match(words) is { Success: true } circle) return new(Kind.Circle, circle.Groups[1].Value, circle.Groups[2].Value);
            return new(words == "variable references nested too deeply" ? Kind.Deep : Kind.Other);
        }
    }

    /// <param name="deleted">What services of the project were called that were deleted.</param>
    public static VariableProblems Of(VariableList list, References refs, Guid own, IReadOnlyList<string> deleted)
    {
        var (rows, rest, told, me) = (new Dictionary<string, string>(), new List<string>(), new HashSet<string>(), refs.Service(own));
        // The server has them in no order, another one each time.
        var warnings = list.Warnings.Order(StringComparer.Ordinal).Select(words => (Words: words, Is: Warning.Read(words))).ToArray();
        foreach (var one in list.Variables.Where(one => !one.Sealed))
        {
            foreach (var to in Reference.Split(one.Value).Select(part => part.To).OfType<Reference>())
            {
                if (refs.Gap(to, own) is not { } gap || !Confirmed(to, gap)) continue;
                rows.TryAdd(one.Key, gap == ReferenceGap.Service && Gone(to.Scope) is { } gone ? gone : Broken(to, gap));
            }
        }
        foreach (var (words, warning) in warnings.Where(one => !told.Contains(one.Words)))
        {
            if (warning.Kind == Kind.Circle)
            {
                var mine = !Reference.Same(warning.Scope, "shared") && me != null && refs.Service(warning.Scope)?.Id == own;
                if (list.Variables.FirstOrDefault(one => mine ? one.Key == warning.Key : Reference.Split(one.Value).Any(part => part.To?.Path == $"{warning.Scope}.{warning.Key}")) is { } here)
                {
                    rows.TryAdd(here.Key, mine ? "It leads back to itself" : $"{warning.Scope}.{warning.Key} leads back to itself");
                    continue;
                }
            }
            if (Further(warning, words) is var line && !rest.Contains(line)) rest.Add(line);
        }
        return new(rows, rest);

        // The server has to say so too: the names here may be a moment older than its answer.
        bool Confirmed(Reference to, ReferenceGap gap)
        {
            var scope = to.Scope == "" ? me?.Slug ?? "" : to.Scope;
            var same = warnings.Where(one => one.Is == (gap == ReferenceGap.Service ? new(Kind.Service, scope) : new(Kind.Variable, scope, to.Key))).ToArray();
            told.UnionWith(same.Select(one => one.Words));
            return same.Length > 0;
        }

        string? Gone(string scope) => deleted.FirstOrDefault(name => Plain(name) is { Length: > 0 } plain && plain == Plain(scope)) is { } name ? $"{name} was deleted" : null;

        string Broken(Reference to, ReferenceGap gap) => gap == ReferenceGap.Service ? $"No service is called {to.Scope}"
            : to.Scope == "" ? $"No variable is called {to.Key}"
            : to.Shared ? $"No shared variable is called {to.Key}"
            : $"{refs.Service(to.Scope)!.Name} has no variable called {to.Key}";

        string Further(Warning warning, string words) => warning.Kind switch
        {
            Kind.Service => Gone(warning.Scope) ?? $"A value leads to a service called {warning.Scope}, which does not exist",
            Kind.Variable => $"A value leads to {warning.Scope}.{warning.Key}, which does not exist",
            Kind.Circle => $"{warning.Scope}.{warning.Key} leads back to itself",
            Kind.Deep => "A value leads on through more than ten references",
            _ => words,
        };
    }

    /// <summary>A name without what people write in two ways: "My App" and "my-app" are one.</summary>
    private static string Plain(string name) => string.Concat(name.ToLowerInvariant().Where(char.IsAsciiLetterOrDigit));

    [GeneratedRegex(@"\Areference to unknown service ""(.*)""\z")]
    private static partial Regex UnknownService();

    [GeneratedRegex(@"\Areference to unknown variable (.*)\.([^.]+)\z")]
    private static partial Regex UnknownVariable();

    [GeneratedRegex(@"\Acircular variable reference: (.*)\.([^.]+)\z")]
    private static partial Regex Around();

    [GeneratedRegex("""\\(["\\])""")]
    private static partial Regex Escaped();
}
