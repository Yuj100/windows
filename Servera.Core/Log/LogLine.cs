using System.Text.RegularExpressions;
using Servera.Core.Model;

namespace Servera.Core.Log;

/// <summary>A line of a log as it is shown.</summary>
/// <param name="Id">Every line has a higher one than the line before it.</param>
/// <param name="Fails">It is an error.</param>
/// <param name="Under">Printed under a line that says more: in a build, what each command wrote.</param>
public sealed partial record LogLine(long Id, DateTimeOffset At, string Text, bool Fails = false, bool Under = false)
{
    /// <summary>
    /// A line of a deployment, without the marks the server sets for a terminal: the log has its own. Servera's own lines stand
    /// out from what the build and the app print under them.
    /// </summary>
    public static LogLine Of(DeploymentLine line)
    {
        var says = Escapes().Replace(line.Line, "").Replace("\r", "").Replace("\t", "    ");
        var fails = line.Level == "error" || says.StartsWith('✖');
        var under = !fails && says.Length > 0 && char.IsWhiteSpace(says[0]);
        if (says.Length > 1 && says[0] is '▸' or '✖' or '✔' && says[1] == ' ') says = says[2..];
        else if (says.StartsWith("  │ ", StringComparison.Ordinal)) says = "  " + says[4..];
        return new(line.Seq, line.Ts, says, fails, under);
    }

    /// <summary>Those with a word in them, whatever its capitals.</summary>
    public static IReadOnlyList<LogLine> With(string word, IReadOnlyList<LogLine> lines) => word == "" ? lines : [.. lines.Where(line => line.Text.Contains(word, StringComparison.OrdinalIgnoreCase))];

    /// <summary>As it is read aloud.</summary>
    public string Spoken => $"{(Fails ? "Error, " : "")}{Format.Time(At)}, {Text.Trim()}";

    /// <summary>What a program sends a terminal for its colours.</summary>
    [GeneratedRegex(@"\x1b\[[0-9;?]*[ -/]*[@-~]|\x1b\][^\x07\x1b]*(?:\x07|\x1b\\)?|\x1b[@-Z\\-_]")]
    private static partial Regex Escapes();
}
