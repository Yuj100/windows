using Microsoft.UI.Xaml.Media;
using Servera.Core;
using Windows.UI;

namespace Servera.Look;

/// <summary>
/// The dashboard's colours as brushes. There is one for each colour and what it lies on, and it changes by itself when the
/// app turns light or dark.
/// </summary>
internal static class Inks
{
    private static readonly Dictionary<(string Name, Ground On), SolidColorBrush> Made = [];

    public static bool Dark { get; private set; }

    public static void Wear(bool dark)
    {
        Dark = dark;
        foreach (var ((name, on), brush) in Made) brush.Color = Colour(name, on);
    }

    public static SolidColorBrush Of(string name, Ground on = Ground.Page)
    {
        if (!Made.TryGetValue((name, on), out var brush)) Made[(name, on)] = brush = new(Colour(name, on));
        return brush;
    }

    public static Color Colour(string name, Ground on = Ground.Page)
    {
        var argb = DesignTokens.Color(name, Dark, on);
        return Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
    }

    /// <summary>The dot of a state.</summary>
    public static string Dot(Tone tone) => tone switch { Tone.Success => "live", Tone.Warning => "work", Tone.Danger => "failed", _ => "fg-subtle" };

    /// <summary>Its words.</summary>
    public static string Words(Tone tone) => tone switch { Tone.Success => "success", Tone.Warning => "warning", Tone.Danger => "danger", _ => "fg-muted" };
}
