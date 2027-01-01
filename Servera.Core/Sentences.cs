using System.Text.RegularExpressions;

namespace Servera.Core;

/// <summary>What the server says, as a sentence on the screen (<c>web/src/lib/sentence.ts</c> in the main repository).</summary>
public static partial class Sentences
{
    /// <summary>It begins with a capital, and "isn't" is written "isn’t" like the words around it.</summary>
    public static string Of(string message)
    {
        var text = Apostrophe().Replace(message, "’");
        return Opener().IsMatch(text) ? char.ToUpperInvariant(text[0]) + text[1..] : text;
    }

    [GeneratedRegex(@"(?<=\p{L})'(?=\p{L})")]
    private static partial Regex Apostrophe();

    /// <summary>
    /// The words its messages begin with when they do not begin with a name. One that begins with the name of a service, a host or
    /// a field keeps it as it is written.
    /// </summary>
    [GeneratedRegex(@"^(a|actor|add|already|an|another|approve|at|automatic|base|before|between|block|branch|cancel|cannot|category|change|check|checksum|choose|collection|commit|connect|connection|copy|could|cross-origin|databases|deploy|deployment|device|each|email|enter|environment|every|filters|final|from|give|grant|high|internal|invalid|it|its|joining|key|kind|login|missing|mode|name|names|no|not|nothing|one|only|open|paste|plain|point-in-time|previews|public|put|query|read|rebuilds|repo|requiring|restore|role|rows|say|send|set|setup|some|start|step|stop|streaming|table|test|that|the|there|these|this|threshold|token|too|traffic|turn|two-step|type|unknown|unreadable|until|update|upload|variable|wait|you|your)(?=[\s,:'’]|$)")]
    private static partial Regex Opener();
}
