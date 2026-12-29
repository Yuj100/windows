using System.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Servera.Core;
using Servera.Core.Map;
using Servera.Look;

namespace Servera.Map;

/// <summary>What a service is, as a picture: a logo that comes with the app (<c>Assets/logos</c>), or an icon of Lucide.</summary>
internal static class Marks
{
    public const string HardDrive = """<path d="M10 16h.01"/><path d="M2.212 11.577a2 2 0 0 0-.212.896V18a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2v-5.527a2 2 0 0 0-.212-.896L18.55 5.11A2 2 0 0 0 16.76 4H7.24a2 2 0 0 0-1.79 1.11z"/><path d="M21.946 12.013H2.054"/><path d="M6 16h.01"/>""";

    private static readonly Dictionary<(CardMark, double), SvgImageSource> Pictures = [];

    /// <summary>The logo as it is, or null: then <see cref="Icon"/> has one in the text's colour.</summary>
    public static string? Logo(CardMark mark)
    {
        var name = mark switch
        {
            CardMark.Docker => "docker.svg",
            CardMark.Nginx => "nginx.svg",
            CardMark.Postgres => "postgresql.svg",
            CardMark.Redis => "redis.svg",
            _ => null,
        };
        if (name == null) return null;
        using var file = new StreamReader(typeof(Marks).Assembly.GetManifestResourceStream(name)!);
        return file.ReadToEnd();
    }

    public static string Icon(CardMark mark) => mark switch
    {
        CardMark.Code => """<path d="M8 3H7a2 2 0 0 0-2 2v5a2 2 0 0 1-2 2 2 2 0 0 1 2 2v5c0 1.1.9 2 2 2h1"/><path d="M16 21h1a2 2 0 0 0 2-2v-5c0-1.1.9-2 2-2a2 2 0 0 1-2-2V5a2 2 0 0 0-2-2h-1"/>""",
        CardMark.Database => """<ellipse cx="12" cy="5" rx="9" ry="3"/><path d="M3 5v14a9 3 0 0 0 18 0V5"/><path d="M3 12a9 3 0 0 0 18 0"/>""",
        CardMark.Bucket => """<rect x="2" y="3" width="20" height="5" rx="1"/><path d="M4 8v11a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8"/><path d="M10 12h4"/>""",
        CardMark.Globe => """<circle cx="12" cy="12" r="10"/><path d="M12 2a14.5 14.5 0 0 0 0 20 14.5 14.5 0 0 0 0-20"/><path d="M2 12h20"/>""",
        CardMark.Repository => """<path d="M15 6a9 9 0 0 0-9 9V3"/><circle cx="18" cy="6" r="3"/><circle cx="6" cy="18" r="3"/>""",
        _ => """<path d="M21 8a2 2 0 0 0-1-1.73l-7-4a2 2 0 0 0-2 0l-7 4A2 2 0 0 0 3 8v8a2 2 0 0 0 1 1.73l7 4a2 2 0 0 0 2 0l7-4A2 2 0 0 0 21 16Z"/><path d="m3.3 7 8.7 5 8.7-5"/><path d="M12 22V12"/>""",
    };

    /// <summary>The same for a page.</summary>
    public static FrameworkElement Shown(CardMark mark, double size, Ground on = Ground.Page)
    {
        if (Logo(mark) is not { } svg) return new Grid { Width = size, Height = size, Children = { Icons.Drawn(Icon(mark), size * 0.75, Inks.Of("fg", on)) } };
        var image = new Image { Width = size, Height = size };
        image.Loaded += (_, _) => image.Source = Picture(mark, svg, Math.Round(size * image.XamlRoot.RasterizationScale));
        return image;
    }

    /// <summary>
    /// A logo with as many points as it fills on the screen: one that is made smaller afterwards is jagged. What was drawn once is
    /// there at once the next time.
    /// </summary>
    private static SvgImageSource Picture(CardMark mark, string svg, double points)
    {
        if (Pictures.TryGetValue((mark, points), out var picture)) return picture;
        Pictures[(mark, points)] = picture = new() { RasterizePixelWidth = points, RasterizePixelHeight = points };
        _ = picture.SetSourceAsync(new MemoryStream(Encoding.UTF8.GetBytes(svg)).AsRandomAccessStream());
        return picture;
    }

    /// <summary>An icon as a picture of its own, its lines in a colour.</summary>
    public static string Drawn(string icon, uint argb) =>
        $"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24"><g fill="none" stroke="#{argb & 0xFFFFFF:X6}" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round">{icon}</g></svg>""";
}
