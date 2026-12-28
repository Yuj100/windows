using System.Text;
using System.Text.RegularExpressions;

namespace Servera.Core.Host;

/// <summary>
/// The command that makes a machine a server of an installation: what its dashboard shows under Add Server, and what
/// <c>POST /nodes</c> answers with. It runs in the Linux as it is, so nothing is made of it here but what the helper has to know
/// before. It holds the server's token, and none of these answers repeat it.
/// </summary>
public static partial class HostJoin
{
    public const string NotTheCommand = "This is not the command that adds a server. The dashboard of the other Servera shows it under Servers, Add Server, Computer.";
    public const string ForAPublicServer = "This command is for a server that the internet reaches. In the dashboard of the other Servera, choose Computer under Add Server, and take the command shown then.";

    /// <summary>
    /// Why this PC cannot join with it, or null. One for a server with a public address would ask for ports 80 and 443, and the
    /// other servers would call this PC where nothing of it answers (ADR 0085).
    /// </summary>
    public static string? Refusal(string command)
    {
        var words = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // On one line, or what the helper adds at its end would not get to the installer.
        if (words.Length == 0 || words[0] != "curl" || !words.Contains("bash") || command.Any(char.IsControl)) return NotTheCommand;
        if (After(words, "--join") is { } url) return !Url().IsMatch(url) ? NotTheCommand : words.Contains("--no-public-address") ? null : ForAPublicServer;
        if (After(words, "--join-code") is not { } code || Fields(code) is not { Length: > 1 } fields) return NotTheCommand;
        // What a newer one says is for the installer to read.
        return fields[0] != "1" || fields.Length > 3 && fields[3] == "-" ? null : ForAPublicServer;
    }

    /// <summary>The installation's address, without a path. Null for one that is reached through the mesh alone (ADR 0115), and says where that is in a code.</summary>
    public static string? Address(string command) => After(command.Split(' ', StringSplitOptions.RemoveEmptyEntries), "--join") is { } url && Url().Match(url) is { Success: true } match ? match.Groups[1].Value : null;

    private static string? After(string[] words, string option) => Array.IndexOf(words, option) is >= 0 and var at && at + 1 < words.Length ? words[at + 1] : null;

    /// <summary>The code is a line of words in base64, as addresses on the web have it.</summary>
    private static string[]? Fields(string code)
    {
        var text = code.Replace('_', '/').Replace('-', '+');
        try { return Encoding.UTF8.GetString(Convert.FromBase64String(text.PadRight((text.Length + 3) / 4 * 4, '='))).Split(' '); }
        catch (FormatException) { return null; }
    }

    [GeneratedRegex(@"^(https?://[A-Za-z0-9.-]+(:[0-9]{1,5})?)(/\S*)?$")]
    private static partial Regex Url();

    /// <summary>A line of the installer's, without what nobody may have who reads the log.</summary>
    public static string Clean(string line) => Secret().Replace(line, "$1…");

    [GeneratedRegex(@"(srvnode_|--join-code )[A-Za-z0-9_-]+")]
    private static partial Regex Secret();
}
