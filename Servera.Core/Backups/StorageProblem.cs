using System.Text.RegularExpressions;

namespace Servera.Core.Backups;

/// <summary>
/// What a storage elsewhere answers when it does not take a copy, in words a person can act on: the same as the dashboard's
/// (<c>web/src/features/settings/backups/problems.ts</c> in the main repository).
/// </summary>
/// <param name="Fix">What to do about it, where there is something.</param>
public sealed partial record StorageProblem(string Summary, string? Fix = null)
{
    private static readonly IReadOnlyList<(Regex Pattern, string Summary, string? Fix)> Known =
    [
        Rule("does not match the pinned key", "It shows another identity than the one you trusted", "If it was reinstalled or moved, that is why. Otherwise somebody else may be answering for it."),
        Rule("no key found|passphrase protected|cannot decode|private key: ", "The private key cannot be read", "Paste all of it, in OpenSSH or PEM form and without a passphrase."),
        Rule("unable to authenticate", "It refuses this user or password", "Check both. A private key has to be known there first."),
        Rule("no such host|server misbehaving", "There is no server with this name", "Check how it is written."),
        Rule("connection refused", "It refuses the connection", "Check that it is switched on there, and the port."),
        Rule("i/o timeout|deadline exceeded|no route to host|network is unreachable", "It does not answer", "Check the address, and that it lets this server in."),
        Rule("region '[^']*' is wrong; expecting '([^']+)'", "The bucket is in $1", "Enter that as its region."),
        Rule("bucket does not exist|NoSuchBucket", "There is no bucket with this name", "Create it there first, or check its name and region."),
        Rule("access key id you provided does not exist|InvalidAccessKeyId", "It does not know this access key", "Check it, and that it has not been deleted there."),
        Rule("signature we calculated does not match|SignatureDoesNotMatch", "The secret key is not the one of this access key", "Enter it again."),
        Rule("access denied|AccessDenied", "The key may not use this bucket", "It has to read, write, list and delete there."),
        Rule("permission denied", "The user may not write to this folder", "Choose another one under Advanced, or let the user write there."),
        Rule("no space left|quota", "It is full", "Make room there, or keep backups for fewer days."),
        Rule("reduce your request rate|slow ?down|service unavailable|too many requests", "It is too busy right now"),
        Rule("HTTP response to HTTPS client", "It does not speak HTTPS", "Turn on Plain HTTP under Advanced if it stands on your own network. The access key then travels in the open."),
        Rule("x509|certificate", "Its certificate is not valid", "Check the address: the certificate has to be for it."),
    ];

    private static (Regex, string, string?) Rule(string pattern, string summary, string? fix = null) => (new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), summary, fix);

    /// <summary>A known one; null for an answer nobody has put into words yet.</summary>
    public static StorageProblem? Of(string answer)
    {
        foreach (var (pattern, summary, fix) in Known)
        {
            if (pattern.Match(answer) is { Success: true } said) return new(summary.Replace("$1", said.Groups[1].Value), fix);
        }
        return null;
    }

    /// <summary>What is wrong and what to do about it, where nothing before it names the storage: "The storage does not answer. …".</summary>
    public static string Reason(string answer)
    {
        if (Of(answer) is not { } known) return WithoutFiles(answer);
        var summary = known.Summary;
        if (summary.StartsWith("It ", StringComparison.Ordinal)) summary = $"The storage {summary[3..]}";
        else if (summary.StartsWith("Its ", StringComparison.Ordinal)) summary = $"The storage’s {summary[4..]}";
        return known.Fix == null ? $"{summary}." : $"{summary}. {known.Fix}";
    }

    /// <summary>An error without the names of the files a storage was asked for: they say nothing to a person.</summary>
    public static string WithoutFiles(string error) => Spaces().Replace(Asked().Replace(Copied().Replace(error, ""), ""), " ");

    [GeneratedRegex(@"^(upload \S+|binlog\.\d+): ", RegexOptions.IgnoreCase)]
    private static partial Regex Copied();

    [GeneratedRegex(@"\b(s3|sftp) (put|get|open) \S+: ", RegexOptions.IgnoreCase)]
    private static partial Regex Asked();

    [GeneratedRegex(" {2,}")]
    private static partial Regex Spaces();
}
