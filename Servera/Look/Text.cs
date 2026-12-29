using System.Text.RegularExpressions;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Servera.Core;
using Windows.UI.Text;
using Windows.UI.ViewManagement;

namespace Servera.Look;

/// <summary>Text in the steps of the type scale.</summary>
internal static partial class Text
{
    /// <summary>Inter comes with the app: Windows does not have it.</summary>
    public static FontFamily Inter { get; } = new("ms-appx:///Assets/fonts/Inter.ttf#Inter");
    /// <summary>The same for the map. Win2D knows the app's own addresses only in a package, and takes the file.</summary>
    public static string InterFile { get; } = new Uri(Path.Combine(AppContext.BaseDirectory, "Assets", "fonts", "Inter.ttf")).AbsoluteUri + "#Inter";

    /// <param name="step">"body", "lead": its size is in the design tokens.</param>
    public static TextBlock Say(string text, string step = "body", string ink = "fg", FontWeight? weight = null, Ground on = Ground.Page) => new()
    {
        Text = text,
        FontFamily = Inter,
        FontSize = DesignTokens.Type(step),
        FontWeight = weight ?? FontWeights.Normal,
        // Large text stands closer, as on the dashboard.
        CharacterSpacing = step switch { "subtitle" => -10, "title" => -15, "heading" => -25, "display" or "hero" => -30, _ => 0 },
        Foreground = Inks.Of(ink, on),
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>
    /// A long address goes on in the next line between its parts: before a dot, a colon, a slash or an at sign, and after a
    /// hyphen.
    /// </summary>
    public static string Breaking(this string address) => Parted().Replace(address, "\u200B");

    [GeneratedRegex(@"(?<=[^\s/:])(?=[.:/@][\w*])|(?<=\w[-_+])(?=\w)")]
    private static partial Regex Parted();

    /// <summary>What a program printed, letter under letter. Windows has both.</summary>
    public static FontFamily Code { get; } = new("Cascadia Mono, Consolas");

    /// <summary>A number that changes: its digits have one width.</summary>
    public static TextBlock Digits(this TextBlock text)
    {
        Microsoft.UI.Xaml.Documents.Typography.SetNumeralAlignment(text, FontNumeralAlignment.Tabular);
        return text;
    }

    /// <summary>
    /// A word of the bar. The bar keeps its height, so its words grow with the size set in Windows only as far as they stay
    /// in it.
    /// </summary>
    public static TextBlock InBar(this TextBlock text)
    {
        text.IsTextScaleFactorEnabled = false;
        text.FontSize *= Math.Min(new UISettings().TextScaleFactor, 1.3);
        return text;
    }
}
