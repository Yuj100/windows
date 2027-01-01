using System.Globalization;
using System.Xml.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace Servera.Look;

/// <summary>The icons of <see href="https://lucide.dev">Lucide</see> that the app's own parts use, and the mark.</summary>
internal static class Icons
{
    public const string Search = """<path d="m21 21-4.34-4.34"/><circle cx="11" cy="11" r="8"/>""";
    public const string Plus = """<path d="M5 12h14"/><path d="M12 5v14"/>""";
    public const string ChevronDown = """<path d="m6 9 6 6 6-6"/>""";
    public const string ChevronUp = """<path d="m18 15-6-6-6 6"/>""";
    public const string Check = """<path d="M20 6 9 17l-5-5"/>""";
    public const string Star = """<path d="M11.525 2.295a.53.53 0 0 1 .95 0l2.31 4.679a2.12 2.12 0 0 0 1.595 1.16l5.166.756a.53.53 0 0 1 .294.904l-3.736 3.638a2.12 2.12 0 0 0-.611 1.878l.882 5.14a.53.53 0 0 1-.771.56l-4.618-2.428a2.12 2.12 0 0 0-1.973 0L6.396 21.01a.53.53 0 0 1-.77-.56l.881-5.139a2.12 2.12 0 0 0-.611-1.879L2.16 9.795a.53.53 0 0 1 .294-.906l5.165-.755a2.12 2.12 0 0 0 1.597-1.16z"/>""";
    public const string Sun = """<circle cx="12" cy="12" r="4"/><path d="M12 2v2"/><path d="M12 20v2"/><path d="m4.93 4.93 1.41 1.41"/><path d="m17.66 17.66 1.41 1.41"/><path d="M2 12h2"/><path d="M20 12h2"/><path d="m6.34 17.66-1.41 1.41"/><path d="m19.07 4.93-1.41 1.41"/>""";
    public const string Moon = """<path d="M20.985 12.486a9 9 0 1 1-9.473-9.472c.405-.022.617.46.402.803a6 6 0 0 0 8.268 8.268c.344-.215.825-.004.803.401"/>""";
    public const string Monitor = """<rect x="2" y="3" width="20" height="14" rx="2"/><path d="M8 21h8"/><path d="M12 17v4"/>""";
    public const string ChevronLeft = """<path d="m15 18-6-6 6-6"/>""";
    public const string ChevronRight = """<path d="m9 18 6-6-6-6"/>""";
    public const string ArrowRight = """<path d="M5 12h14"/><path d="m12 5 7 7-7 7"/>""";
    public const string Copy = """<rect width="14" height="14" x="8" y="8" rx="2"/><path d="M4 16c-1.1 0-2-.9-2-2V4c0-1.1.9-2 2-2h10c1.1 0 2 .9 2 2"/>""";
    public const string ArrowDown = """<path d="M12 5v14"/><path d="m19 12-7 7-7-7"/>""";
    public const string Ellipsis = """<circle cx="12" cy="12" r="1"/><circle cx="19" cy="12" r="1"/><circle cx="5" cy="12" r="1"/>""";
    public const string ArrowUp = """<path d="m5 12 7-7 7 7"/><path d="M12 19V5"/>""";
    public const string RotateCw = """<path d="M21 12a9 9 0 1 1-9-9c2.52 0 4.93 1 6.74 2.74L21 8"/><path d="M21 3v5h-5"/>""";
    public const string Download = """<path d="M12 15V3"/><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><path d="m7 10 5 5 5-5"/>""";
    public const string X = """<path d="M18 6 6 18"/><path d="m6 6 12 12"/>""";
    public const string ArrowUpRight = """<path d="M7 7h10v10"/><path d="M7 17 17 7"/>""";

    public const string Globe = """<circle cx="12" cy="12" r="10"/><path d="M12 2a14.5 14.5 0 0 0 0 20 14.5 14.5 0 0 0 0-20"/><path d="M2 12h20"/>""";
    public const string Lock = """<circle cx="12" cy="16" r="1"/><rect x="3" y="10" width="18" height="12" rx="2"/><path d="M7 10V7a5 5 0 0 1 10 0v3"/>""";
    public const string Eye = """<path d="M2.062 12.348a1 1 0 0 1 0-.696 10.75 10.75 0 0 1 19.876 0 1 1 0 0 1 0 .696 10.75 10.75 0 0 1-19.876 0"/><circle cx="12" cy="12" r="3"/>""";
    public const string EyeOff = """<path d="M10.733 5.076a10.744 10.744 0 0 1 11.205 6.575 1 1 0 0 1 0 .696 10.747 10.747 0 0 1-1.444 2.49"/><path d="M14.084 14.158a3 3 0 0 1-4.242-4.242"/><path d="M17.479 17.499a10.75 10.75 0 0 1-15.417-5.151 1 1 0 0 1 0-.696 10.75 10.75 0 0 1 4.446-5.143"/><path d="m2 2 20 20"/>""";

    /// <summary>An icon as shapes, so that it is sharp at every scaling and changes its colour with the app.</summary>
    public static FrameworkElement Drawn(string icon, double size, Brush ink, bool filled = false)
    {
        var shapes = new Canvas { Width = 24, Height = 24 };
        foreach (var shape in XElement.Parse($"<g>{icon}</g>").Elements())
        {
            shapes.Children.Add(new Path
            {
                Data = Geometry(Way(shape)),
                Stroke = ink,
                Fill = filled ? ink : null,
                StrokeThickness = 1.75,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
            });
        }
        return new Viewbox { Width = size, Height = size, Child = shapes, IsHitTestVisible = false };
    }

    /// <summary>The Servera mark (<c>shared/logo.svg</c>).</summary>
    public static FrameworkElement Mark(double size, Brush ink)
    {
        using var file = typeof(Icons).Assembly.GetManifestResourceStream("logo.svg")!;
        var svg = XDocument.Load(file).Root!;
        double[] box = [.. svg.Attribute("viewBox")!.Value.Split(' ').Select(Number)];
        var shapes = new Canvas { Width = box[2], Height = box[3] };
        foreach (var path in svg.Descendants().Where(one => one.Name.LocalName == "path"))
        {
            shapes.Children.Add(new Path { Data = Geometry(path.Attribute("d")!.Value), Fill = ink, RenderTransform = new TranslateTransform { X = -box[0], Y = -box[1] } });
        }
        return new Viewbox { Width = size, Height = size, Child = shapes, IsHitTestVisible = false };
    }

    private static Geometry Geometry(string way) => (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), way);

    /// <summary>Every shape of an icon as the way of a pen.</summary>
    private static string Way(XElement shape)
    {
        switch (shape.Name.LocalName)
        {
            case "path": return shape.Attribute("d")!.Value;
            case "rect":
                double x = Of("x"), y = Of("y"), width = Of("width"), height = Of("height"), r = Of("rx");
                return Invariant($"M{x + r} {y}h{width - 2 * r}a{r} {r} 0 0 1 {r} {r}v{height - 2 * r}a{r} {r} 0 0 1 {-r} {r}h{2 * r - width}a{r} {r} 0 0 1 {-r} {-r}v{2 * r - height}a{r} {r} 0 0 1 {r} {-r}z");
            default:
                double rx = shape.Attribute("r") == null ? Of("rx") : Of("r"), ry = shape.Attribute("r") == null ? Of("ry") : rx;
                return Invariant($"M{Of("cx") - rx} {Of("cy")}a{rx} {ry} 0 1 0 {2 * rx} 0a{rx} {ry} 0 1 0 {-2 * rx} 0z");
        }

        double Of(string name) => Number(shape.Attribute(name)?.Value ?? "0");
    }

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);
    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);
}
