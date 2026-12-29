using System.Diagnostics;
using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Svg;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using Microsoft.UI.Text;
using Servera.Core;
using Servera.Core.Map;
using Servera.Core.Model;
using Windows.Foundation;
using Windows.UI;

namespace Servera.Map;

/// <summary>All of a card, only what it says, or only what lies under it.</summary>
internal enum CardPart { All, Face, Under }

/// <summary>
/// Draws the map: dots, lines and cards, in one pass for each frame. What takes long to make (shadows, logos, dashes, laid
/// out text) is kept, and made again when the scale it was made for is left (<see cref="MapEye.Drawn"/>). While the map moves
/// that is done a little in each frame, so that no frame comes late for it.
/// </summary>
internal sealed partial class MapPainter : IDisposable
{
    /// <summary>How far a shadow reaches beyond its card.</summary>
    private const float Reach = 60;
    private const int TileDots = 8;
    /// <summary>How long a frame on the move may make things, in seconds.</summary>
    private const double Allowance = 0.001;
    /// <summary>How far dots and lines may be off their size on the move, where nobody can tell.</summary>
    private const double Slack = 0.15;

    private readonly CanvasDevice _device;
    private readonly MapScene _scene;
    private readonly bool _dark;
    private readonly float _dpi;
    private readonly Dictionary<Guid, CardText> _texts = [];
    private readonly Dictionary<(bool Strong, bool Wraps, bool Middle), CanvasTextFormat> _formats = [];
    private readonly Dictionary<Guid, CanvasCachedGeometry> _pulses = [];
    private readonly Dictionary<(string, int), CanvasRenderTarget> _pictures = [];
    private readonly CanvasRenderTarget _shadow, _shadowNear;
    private CanvasRenderTarget? _tile;
    private double _tileScale;
    private Lines? _quiet, _lit;
    private long _began;
    private bool _moving, _behind;
    private MapCamera _camera;

    /// <summary>The lines of a map in one colour, for the thickness they were made with.</summary>
    private sealed record Lines(Guid? Lit, double Thick, CanvasGeometry Ways, CanvasCachedGeometry? Dashes, CanvasCachedGeometry Arrows);

    /// <summary>A card's words, laid out for a scale.</summary>
    private sealed record CardText(CardSizes Sizes, CanvasTextLayout? Name, CanvasTextLayout? Line, CanvasTextLayout? Disk);

    public MapPainter(CanvasDevice device, MapScene scene, bool dark, float dpi)
    {
        (_device, _scene, _dark, _dpi) = (device, scene, dark, dpi);
        _shadow = Shadow(blur: 24, y: 8, spread: 12, near: (2, 1, 0.04f));
        _shadowNear = Shadow(blur: 36, y: 16, spread: 14, near: (4, 2, 0.05f));
    }

    /// <summary>
    /// The first map takes a fifth of a second to draw, as all that draws has to be loaded for it: long enough to be seen when it
    /// grows out of its card. So one that nobody sees is drawn before, on the side.
    /// </summary>
    public static Task Prepare() => Task.Run(() =>
    {
        var (web, store) = (Guid.NewGuid(), Guid.NewGuid());
        var online = new ServiceState("online", null, null, null);
        var services = new CanvasService[]
        {
            new(new(web, "web", "app", null, null, 0, 0), null, online, new Domain[] { new("web.example.com", "custom", new("live")) }, null, null, null, null, null),
            new(new(store, "store", "database", null, null, 0, 300), new(new("image", null, "postgres:18")), online, null, new Volume[] { new(null, "store", null) }, null, null, null, null),
        };
        var scene = new MapScene(new(services, new Connection[] { new(web, store) }), new Dictionary<Guid, IReadOnlyList<double>> { [web] = new double[] { 1, 2, 1 } });
        var eye = new MapEye { Bounds = scene.Bounds };
        eye.See(400, 400, default, 0);
        var device = CanvasDevice.GetSharedDevice();
        using var picture = new CanvasRenderTarget(device, 400, 400, 96);
        using var painter = new MapPainter(device, scene, dark: true, 96);
        using var to = picture.CreateDrawingSession();
        painter.Draw(to, eye, null, 0, moving: false);
    });

    private float Pixels => _dpi / 96;

    /// <summary>The cards that are out: until their page lands in them again, the page is the card.</summary>
    public IReadOnlyList<Guid> Away { get; set; } = Array.Empty<Guid>();

    /// <summary>What a card says, by itself, as it stands on the map.</summary>
    public CanvasImageSource Alone(MapScene.Card card, double scale)
    {
        var (camera, moving) = (_camera, _moving);
        (_camera, _moving) = (new(-card.Box.X * scale, -card.Box.Y * scale, scale), false);
        var picture = new CanvasImageSource(_device, (float)(MapLayout.CardWidth * scale), (float)(MapLayout.CardHeight * scale), _dpi);
        using (var to = picture.CreateDrawingSession(Ink("surface")))
        {
            to.TextAntialiasing = CanvasTextAntialiasing.Grayscale;
            to.Transform = Matrix3x2.CreateScale((float)scale) * Matrix3x2.CreateTranslation((float)_camera.X, (float)_camera.Y);
            DrawCard(to, card, new CardSizes(scale), near: false, CardPart.Face);
        }
        (_camera, _moving) = (camera, moving);
        return picture;
    }

    /// <param name="near">The card the pointer is on: it is lifted, and its lines are lit and run.</param>
    /// <param name="moving">On its way, text goes along smoothly instead of from pixel to pixel.</param>
    /// <returns>Whether something was left for the next frame.</returns>
    public bool Draw(CanvasDrawingSession to, MapEye eye, Guid? near, double now, bool moving)
    {
        (_began, _moving, _behind) = (Stopwatch.GetTimestamp(), moving, false);
        to.TextAntialiasing = CanvasTextAntialiasing.Grayscale;
        to.Clear(Ink("bg"));
        var camera = eye.Camera;
        // At rest it stands on whole pixels, so that its text is sharp.
        if (!moving) camera = camera with { X = Math.Round(camera.X * Pixels) / Pixels, Y = Math.Round(camera.Y * Pixels) / Pixels };
        _camera = camera;
        DrawDots(to, camera, eye);
        to.Transform = Matrix3x2.CreateScale((float)camera.Scale) * Matrix3x2.CreateTranslation((float)camera.X, (float)camera.Y);
        DrawLines(to, eye.Drawn, near, now);
        var window = new MapBox(0, 0, eye.Width, eye.Height);
        foreach (var card in _scene.Cards)
        {
            var seen = card.Box with { X = card.Box.X - Reach, Y = card.Box.Y - Reach, Width = card.Box.Width + 2 * Reach, Height = card.Box.Height + 2 * Reach };
            if (camera.Screen(seen).Meets(window)) DrawCard(to, card, new CardSizes(eye.Drawn), card.Face.Id == near, Away.Contains(card.Face.Id) ? CardPart.Under : CardPart.All);
        }
        to.Transform = Matrix3x2.Identity;
        return _behind;
    }

    /// <summary>Whether what was made for one size does for another in this frame.</summary>
    private bool Does(double made, double wanted) => Math.Abs(made / wanted - 1) < (_moving ? Slack : 0.001);

    /// <summary>Whether something may be made in this frame. If not, what there is does for one more.</summary>
    private bool May()
    {
        if (!_moving || Stopwatch.GetElapsedTime(_began).TotalSeconds < Allowance) return true;
        _behind = true;
        return false;
    }

    // MARK: The ground

    /// <summary>The dots cards stand on. They are for near: from afar the cards stand on nothing but the page.</summary>
    private void DrawDots(CanvasDrawingSession to, MapCamera camera, MapEye eye)
    {
        var strength = (float)Math.Clamp(2.5 * camera.Scale - 1, 0, 1);
        if (strength <= 0) return;
        if (_tile == null || !Does(_tileScale, eye.Drawn))
        {
            _tile?.Dispose();
            // A whole number of pixels, so that its edges meet.
            var pixels = Math.Max(1, (int)Math.Round(TileDots * MapLayout.Dot * eye.Drawn * Pixels));
            var gap = pixels / (float)TileDots;
            _tile = new CanvasRenderTarget(_device, pixels, pixels, 96);
            _tileScale = eye.Drawn;
            using var draw = _tile.CreateDrawingSession();
            draw.Clear(Colors.Transparent);
            for (var y = 0; y < TileDots; y++)
            {
                for (var x = 0; x < TileDots; x++) draw.FillCircle((x + 0.5f) * gap, (y + 0.5f) * gap, 0.75f * (float)eye.Drawn * Pixels, Ink("canvas-dot"));
            }
        }
        var side = _tile.SizeInPixels.Width;
        var scale = (float)(TileDots * MapLayout.Dot * camera.Scale / side);
        var half = (float)(MapLayout.Dot * camera.Scale / 2);
        using var brush = new CanvasImageBrush(_device, _tile)
        {
            ExtendX = CanvasEdgeBehavior.Wrap,
            ExtendY = CanvasEdgeBehavior.Wrap,
            Opacity = strength,
            Transform = Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation((float)camera.X - half, (float)camera.Y - half),
        };
        to.FillRectangle(0, 0, (float)eye.Width, (float)eye.Height, brush);
    }

    // MARK: The lines

    /// <summary>
    /// Who uses whom: dashed lines with right angles, each ending in an arrow at the service it uses. They are quiet, and
    /// those of the card that is pointed at are lit and run.
    /// </summary>
    private void DrawLines(CanvasDrawingSession to, double scale, Guid? near, double now)
    {
        var thick = Math.Max(1, 0.8 / Math.Min(1, scale));
        if (_quiet == null || _quiet.Lit != near || !Does(_quiet.Thick, thick))
        {
            Release(_quiet);
            Release(_lit);
            _quiet = Make(near, thick, lit: false);
            _lit = near == null ? null : Make(near, thick, lit: true);
        }
        // One colour of its own rather than a see-through one: lines that run together stay as light as one.
        var ink = _dark ? Color.FromArgb(255, 0x4C, 0x4C, 0x4D) : Color.FromArgb(255, 0xB3, 0xB3, 0xB3);
        to.DrawCachedGeometry(_quiet.Dashes, ink);
        to.DrawCachedGeometry(_quiet.Arrows, ink);
        if (_lit == null) return;
        using var style = Dashes(1.5f);
        style.DashOffset = (float)(now % 0.8 / 0.8 * 2 * 5 / 1.5);
        to.DrawGeometry(_lit.Ways, Ink("fg"), (float)(1.5 * thick), style);
        to.DrawCachedGeometry(_lit.Arrows, Ink("fg"));
    }

    private Lines Make(Guid? near, double thick, bool lit)
    {
        using var ways = new CanvasPathBuilder(_device);
        using var arrows = new CanvasPathBuilder(_device);
        foreach (var link in _scene.Links.Where(link => (near != null && (link.From == near || link.To == near)) == lit))
        {
            AddWay(ways, link.Way.Corners());
            var (tip, left, right) = link.Way.Arrow(thick);
            arrows.BeginFigure(At(tip));
            arrows.AddLine(At(left));
            arrows.AddLine(At(right));
            arrows.EndFigure(CanvasFigureLoop.Closed);
        }
        var all = CanvasGeometry.CreatePath(ways);
        using var heads = CanvasGeometry.CreatePath(arrows);
        using var style = Dashes(1.25f);
        return new(near, thick, all, lit ? null : CanvasCachedGeometry.CreateStroke(all, (float)(1.25 * thick), style, 0.05f), CanvasCachedGeometry.CreateFill(heads, 0.05f));
    }

    /// <summary>Dashes as long as five units, whatever the line's width.</summary>
    private static CanvasStrokeStyle Dashes(float width) => new() { CustomDashStyle = [5 / width, 5 / width] };

    /// <summary>Right angles with round corners.</summary>
    private static void AddWay(CanvasPathBuilder to, IReadOnlyList<MapPoint> corners)
    {
        to.BeginFigure(At(corners[0]));
        for (var i = 1; i < corners.Count - 1; i++)
        {
            Vector2 was = At(corners[i - 1]), corner = At(corners[i]), next = At(corners[i + 1]);
            var radius = Math.Min(12, Math.Min(Vector2.Distance(was, corner), Vector2.Distance(corner, next)) / 2);
            if (radius < 0.01f) { to.AddLine(corner); continue; }
            to.AddLine(corner + Vector2.Normalize(was - corner) * radius);
            // A quarter of a circle.
            Vector2 start = corner + Vector2.Normalize(was - corner) * radius, end = corner + Vector2.Normalize(next - corner) * radius;
            to.AddCubicBezier(Vector2.Lerp(start, corner, 0.5523f), Vector2.Lerp(end, corner, 0.5523f), end);
        }
        to.AddLine(At(corners[^1]));
        to.EndFigure(CanvasFigureLoop.Open);
    }

    // MARK: The cards

    private void DrawCard(CanvasDrawingSession to, MapScene.Card card, CardSizes wanted, bool near, CardPart part)
    {
        var face = card.Face;
        float x = (float)card.Box.X, y = (float)card.Box.Y;
        const float width = (float)MapLayout.CardWidth, height = (float)MapLayout.CardHeight, corner = 20;
        var text = Text(face, wanted);
        // Those its words are laid out for, so that all of it fits together.
        var sizes = text.Sizes;
        if (part != CardPart.Face && (text.Disk != null || face.Disk != null))
        {
            // Its upper part lies under the card.
            to.FillRoundedRectangle(x, y + 40, width, (float)MapLayout.WithVolume - 40, corner, corner, Ink("surface-2"));
            if (text.Disk != null)
            {
                DrawPicture(to, "disk", () => Marks.Drawn(Marks.HardDrive, DesignTokens.Color("fg-muted", _dark)), x + 20, y + 89.5f, 14, sizes);
                to.DrawTextLayout(text.Disk, x + 42, y + 96.5f - (float)text.Disk.LayoutBounds.Height / 2, Ink("fg-muted"));
            }
        }
        // Its page is out: only what belongs under the card stays.
        if (part == CardPart.Under) return;
        if (part == CardPart.All) Ground();
        if (face.Pulse != null && sizes.Distance >= MapDistance.Middle && Pulse(face) is { } pulse)
        {
            var ink = Ink("fg");
            ink.A = 18;
            to.DrawCachedGeometry(pulse, x, y, ink);
        }
        if (sizes.Distance != MapDistance.Names)
        {
            float mark = 28 * (float)sizes.Logo, left = sizes.Distance == MapDistance.Away ? x + width / 2 : x + 18 + 16 * (float)sizes.Logo;
            DrawPicture(to, face.Mark.ToString(), () => Marks.Logo(face.Mark) ?? Marks.Drawn(Marks.Icon(face.Mark), DesignTokens.Color("fg", _dark)), left - mark / 2, y + height / 2 - mark / 2, mark, sizes, face.Off ? 0.45f : 1);
        }
        if (text.Name != null)
        {
            var words = TextLeft(sizes);
            double nameHeight = text.Name.LayoutBounds.Height, lineHeight = text.Line == null ? 0 : text.Line.LayoutBounds.Height + 0.25 * sizes.Line;
            var top = y + height / 2 - (float)(nameHeight + lineHeight) / 2;
            to.DrawTextLayout(text.Name, x + words, top, Ink(sizes.Distance < MapDistance.Middle && face.Line?.Tone == LineTone.Change ? "change" : face.Off ? "fg-muted" : "fg"));
            if (text.Line != null) to.DrawTextLayout(text.Line, x + words, top + (float)(nameHeight + 0.25 * sizes.Line), Ink(LineInk(face.Line!.Tone)));
        }
        if (ShowsState(face, sizes))
        {
            to.FillCircle(x + width - 16 - 8 * (float)sizes.State, y + height / 2, 4 * (float)sizes.State, Ink(face.Word.Busy ? "work" : face.Word.Tone switch
            {
                Tone.Success => "live",
                Tone.Warning => "work",
                Tone.Danger => "failed",
                _ => "fg-subtle",
            }));
        }

        void Ground()
        {
            var shadow = near ? _shadowNear : _shadow;
            to.DrawImage(shadow, new Rect(x - Reach, y - Reach, width + 2 * Reach, height + 2 * Reach));
            var rim = (float)sizes.Rim;
            var loud = sizes.Distance <= MapDistance.Far && face.Trouble;
            to.FillRoundedRectangle(x - rim, y - rim, width + 2 * rim, height + 2 * rim, corner + rim, corner + rim,
                Ink(loud ? face.Line!.Tone == LineTone.Danger ? "failed" : "work" : near ? "border-strong" : "border"));
            to.FillRoundedRectangle(x, y, width, height, corner, corner, Ink("surface"));
        }
    }

    private static bool ShowsState(CardFace face, CardSizes sizes) =>
        sizes.Distance >= MapDistance.Middle || (sizes.Distance == MapDistance.Far && face.Word.Tone != Tone.Success);

    private static string LineInk(LineTone tone) => tone switch
    {
        LineTone.Work or LineTone.Warning => "warning",
        LineTone.Danger => "danger",
        LineTone.Change => "change",
        _ => "fg-muted",
    };

    private static float TextLeft(CardSizes sizes) => sizes.Distance == MapDistance.Names ? 12 : 18 + 32 * (float)sizes.Logo + 14;

    private CardText Text(CardFace face, CardSizes sizes)
    {
        if (!_texts.TryGetValue(face.Id, out var text) || (!Alike(text.Sizes, sizes) && May()))
        {
            Release(text);
            _texts[face.Id] = text = LayOut(face, sizes);
        }
        var options = _moving ? CanvasDrawTextOptions.NoPixelSnap : CanvasDrawTextOptions.Default;
        foreach (var part in new[] { text.Name, text.Line, text.Disk }) { if (part != null && part.Options != options) part.Options = options; }
        return text;
    }

    /// <summary>Near enough, a card is laid out the same at every scale.</summary>
    private static bool Alike(CardSizes a, CardSizes b) =>
        a.Distance == b.Distance && Same(a.Name, b.Name) && Same(a.Line, b.Line) && Same(a.Logo, b.Logo) && Same(a.State, b.State);

    private static bool Same(double a, double b) => Math.Abs(a - b) < 0.001;

    private CardText LayOut(CardFace face, CardSizes sizes)
    {
        var distance = sizes.Distance;
        if (distance == MapDistance.Away) return new(sizes, null, null, null);
        var right = distance == MapDistance.Names ? 12 : ShowsState(face, sizes) ? 16 + 16 * (float)sizes.State + 14 : 16;
        // Only two lines of words need to keep that far from the dot: a single one has room for an address.
        if (distance >= MapDistance.Far && !face.Trouble) right -= 10;
        var width = Math.Max(1, (float)MapLayout.CardWidth - TextLeft(sizes) - right);
        var lines = distance switch
        {
            MapDistance.Near => face.Trouble ? 1 : 2,
            MapDistance.Middle => face.Line == null ? 2 : 1,
            MapDistance.Far => sizes.Scale >= 0.42 && face.Name.AsSpan().IndexOfAny(" -_.") >= 0 ? 2 : 1,
            _ => 1,
        };
        var name = LayOut(face.Name, sizes.Name, true, width, lines, distance == MapDistance.Names);
        // One that is a few letters too long gets a little smaller before it is cut.
        if (distance == MapDistance.Far && Cut(name))
        {
            var smaller = LayOut(face.Name, sizes.Name * 0.85, true, width, lines);
            name.Dispose();
            name = smaller;
        }
        var line = face.Line != null && distance >= MapDistance.Middle ? LayOut(face.Line.Text, sizes.Line, false, width, distance == MapDistance.Near && face.Trouble ? 2 : 1) : null;
        var disk = face.Disk != null && distance >= MapDistance.Middle ? LayOut(face.Disk, sizes.Line, false, (float)MapLayout.CardWidth - 62, 1) : null;
        return new(sizes, name, line, disk);
    }

    private static bool Cut(CanvasTextLayout text) => text.LineMetrics.Any(line => line.IsTrimmed);

    private CanvasTextLayout LayOut(string text, double size, bool strong, float width, int lines, bool middle = false) =>
        new(_device, text, Format(size, strong, lines > 1, middle), width, (float)(size * 1.22 * lines + 0.5));

    /// <summary>How a line is written. Each of these opens the typeface's file, so there are few, and only their size changes.</summary>
    private CanvasTextFormat Format(double size, bool strong, bool wraps, bool middle)
    {
        if (!_formats.TryGetValue((strong, wraps, middle), out var format))
        {
            _formats[(strong, wraps, middle)] = format = new CanvasTextFormat
            {
                FontFamily = Look.Text.InterFile,
                FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
                WordWrapping = wraps ? CanvasWordWrapping.Wrap : CanvasWordWrapping.NoWrap,
                TrimmingGranularity = CanvasTextTrimmingGranularity.Character,
                TrimmingSign = CanvasTrimmingSign.Ellipsis,
                HorizontalAlignment = middle ? CanvasHorizontalAlignment.Center : CanvasHorizontalAlignment.Left,
            };
        }
        (format.FontSize, format.LineSpacing, format.LineSpacingBaseline) = ((float)size, (float)(size * 1.22), (float)(size * 0.96));
        return format;
    }

    private CanvasCachedGeometry? Pulse(CardFace face)
    {
        if (_pulses.TryGetValue(face.Id, out var kept)) return kept;
        var tops = MapScene.Smooth(face.Pulse!);
        if (tops.Length < 2) return null;
        const float width = (float)MapLayout.CardWidth, height = (float)MapLayout.CardHeight;
        using var path = new CanvasPathBuilder(_device);
        path.BeginFigure(0, height);
        for (var i = 0; i < tops.Length; i++) path.AddLine(width * i / (tops.Length - 1), height - (1 + (float)tops[i] * 13));
        path.AddLine(width, height);
        path.EndFigure(CanvasFigureLoop.Closed);
        using var shape = CanvasGeometry.CreatePath(path);
        using var card = CanvasGeometry.CreateRoundedRectangle(_device, 0, 0, width, height, 20, 20);
        using var inside = shape.CombineWith(card, Matrix3x2.Identity, CanvasGeometryCombine.Intersect);
        return _pulses[face.Id] = CanvasCachedGeometry.CreateFill(inside, 0.05f);
    }

    // MARK: What is kept

    /// <summary>A picture, kept at the size it is seen at.</summary>
    private void DrawPicture(CanvasDrawingSession to, string name, Func<string> svg, float x, float y, float size, CardSizes sizes, float opacity = 1)
    {
        var pixels = Math.Max(1, (int)Math.Ceiling(size * sizes.Scale * Pixels));
        if (!_pictures.TryGetValue((name, pixels), out var picture) && (!_moving || (picture = Closest(name, pixels)) == null))
        {
            // Those of scales that were left are not seen again soon.
            if (_pictures.Count > 64)
            {
                foreach (var old in _pictures.Values) old.Dispose();
                _pictures.Clear();
            }
            picture = _pictures[(name, pixels)] = new CanvasRenderTarget(_device, pixels, pixels, 96);
            using var draw = picture.CreateDrawingSession();
            draw.Clear(Colors.Transparent);
            using var document = CanvasSvgDocument.LoadFromXml(_device, svg());
            draw.DrawSvg(document, new Size(pixels, pixels));
        }
        var place = new Rect(x, y, size, size);
        // At rest each of its pixels is one of the screen's.
        if (!_moving) place = new(OnPixel(x, _camera.X), OnPixel(y, _camera.Y), pixels / (_camera.Scale * Pixels), pixels / (_camera.Scale * Pixels));
        to.DrawImage(picture, place, picture.Bounds, opacity, _moving ? CanvasImageInterpolation.MultiSampleLinear : CanvasImageInterpolation.NearestNeighbor);
    }

    private double OnPixel(double at, double offset) => (Math.Round((at * _camera.Scale + offset) * Pixels) / Pixels - offset) / _camera.Scale;

    /// <summary>On the move the picture of another scale does: a larger one rather than a smaller one.</summary>
    private CanvasRenderTarget? Closest(string name, int pixels) =>
        _pictures.Where(one => one.Key.Item1 == name).OrderBy(one => one.Key.Item2 >= pixels ? one.Key.Item2 - pixels : 10_000 - one.Key.Item2).Select(one => one.Value).FirstOrDefault();

    /// <summary>A card's shadow (<c>shadows</c> of the design tokens), without the card. It is soft, so one is enough for every scale.</summary>
    private CanvasRenderTarget Shadow(float blur, float y, float spread, (float Blur, float Y, float Strength) near)
    {
        const float width = (float)MapLayout.CardWidth, height = (float)MapLayout.CardHeight;
        var picture = new CanvasRenderTarget(_device, width + 2 * Reach, height + 2 * Reach, 96);
        using var draw = picture.CreateDrawingSession();
        draw.Clear(Colors.Transparent);
        Cast(blur, y, spread, _dark ? 0.8f : 0.2f);
        Cast(near.Blur, near.Y, 0, near.Strength);
        return picture;

        void Cast(float blur, float y, float spread, float strength)
        {
            using var shape = new CanvasCommandList(_device);
            using (var fill = shape.CreateDrawingSession())
            {
                var corner = Math.Max(0, 20 - spread);
                fill.FillRoundedRectangle(Reach + spread, Reach + spread + y, width - 2 * spread, height - 2 * spread, corner, corner, Color.FromArgb((byte)(strength * 255), 0, 0, 0));
            }
            using var soft = new GaussianBlurEffect { Source = shape, BlurAmount = blur / 2 };
            draw.DrawImage(soft);
        }
    }

    private Color Ink(string name)
    {
        var argb = DesignTokens.Color(name, _dark);
        return Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
    }

    private static Vector2 At(MapPoint p) => new((float)p.X, (float)p.Y);

    private static void Release(Lines? lines)
    {
        lines?.Ways.Dispose();
        lines?.Dashes?.Dispose();
        lines?.Arrows.Dispose();
    }

    private static void Release(CardText? text)
    {
        text?.Name?.Dispose();
        text?.Line?.Dispose();
        text?.Disk?.Dispose();
    }

    public void Dispose()
    {
        Release(_quiet);
        Release(_lit);
        foreach (var text in _texts.Values) Release(text);
        foreach (var format in _formats.Values) format.Dispose();
        foreach (var pulse in _pulses.Values) pulse.Dispose();
        foreach (var picture in _pictures.Values) picture.Dispose();
        _tile?.Dispose();
        _shadow.Dispose();
        _shadowNear.Dispose();
    }
}
