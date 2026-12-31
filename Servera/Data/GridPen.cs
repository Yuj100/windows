using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.UI.Text;
using Servera.Core;
using Servera.Core.Data;
using Servera.Log;
using Servera.Look;
using Windows.Foundation;
using Windows.UI.ViewManagement;

namespace Servera.Data;

/// <summary>What of a grid the pointer and the keys are on.</summary>
/// <param name="Row">The row under the pointer.</param>
/// <param name="Name">The name under it, and the one whose end is.</param>
/// <param name="Open">The name whose card is open.</param>
/// <param name="Taken">The name the keys are on.</param>
internal readonly record struct GridNear(int Row = -1, int Name = -1, int Edge = -1, int Open = -1, int Taken = -1);

/// <summary>Draws the names, the rows and what stands in them, and knows how wide their letters are.</summary>
internal sealed class GridPen
{
    private readonly CanvasTextFormat _value, _word, _name, _type;
    private readonly Dictionary<(string, bool Type), double> _widths = [];

    public GridPen()
    {
        // As large as the person set letters in Windows.
        var grown = (float)new UISettings().TextScaleFactor;
        float caption = (float)DesignTokens.Type("caption") * grown, micro = (float)DesignTokens.Type("micro") * grown;
        _value = Written(LogPen.Face, caption);
        _word = Written(Text.InterFile, micro);
        _word.FontStyle = Windows.UI.Text.FontStyle.Italic;
        _name = Written(Text.InterFile, caption);
        _name.FontWeight = FontWeights.Medium;
        _type = Written(Text.InterFile, micro);
        Row = 16 + Math.Round(20 * grown);
        Letter = Width(new('0', 100), _value) / 100;
    }

    /// <summary>So high is a row, and so wide a letter of a value.</summary>
    public double Row { get; }
    public double Letter { get; }

    private static CanvasTextFormat Written(string face, float size) => new()
    {
        FontFamily = face,
        FontSize = size,
        WordWrapping = CanvasWordWrapping.NoWrap,
        VerticalAlignment = CanvasVerticalAlignment.Center,
        TrimmingGranularity = CanvasTextTrimmingGranularity.Character,
        TrimmingSign = CanvasTrimmingSign.Ellipsis,
    };

    private static double Width(string text, CanvasTextFormat format)
    {
        using var written = new CanvasTextLayout(CanvasDevice.GetSharedDevice(), text, format, float.MaxValue, 0);
        return written.LayoutBoundsIncludingTrailingWhitespace.Width;
    }

    private double Width(string text, bool type) => _widths.TryGetValue((text, type), out var known) ? known : _widths[(text, type)] = Width(text, type ? _type : _name);

    /// <summary>So wide are a column's name and its type beside each other.</summary>
    public double Head(GridColumn column) => Width(column.Name, false) + (column.Type is { } type ? Width(type, true) + 6 : 0);

    /// <summary>The capsule a name stands in, which is its button.</summary>
    public Rect Capsule(GridLayout layout, GridColumn column, int col, double x, bool sorted)
    {
        double left = col == 0 ? GridLayout.Gutter : layout.Left(col, x), right = layout.Right(col, x), height = Math.Min(layout.Head - 8, 28 * Math.Max(1, layout.Head / 44));
        var width = Math.Min(Math.Ceiling(Head(column) + (sorted ? 20 : 0) + 20), right - left - 4);
        return new(column.End ? right - 2 - width : left + 2, (layout.Head - 1 - height) / 2, Math.Max(0, width), height);
    }

    // MARK: The names

    public void Names(CanvasDrawingSession to, GridLayout layout, IReadOnlyList<GridColumn> columns, (int Col, bool Desc)? sort, GridNear near, double x, double width)
    {
        to.Clear(Inks.Colour("bg"));
        using (to.CreateLayer(1, new Rect(layout.Frozen, 0, Math.Max(0, width - layout.Frozen), layout.Head)))
        {
            foreach (var col in layout.Seen(x, width)) Name(to, layout, columns[col], col, sort, near, x);
        }
        if (columns.Count > 0) Name(to, layout, columns[0], 0, sort, near, x);
        if (x > 0) Line(to, layout.Frozen - 1, 0, 1, layout.Head, "border-strong");
        Line(to, 0, layout.Head - 1, width, 1, "border");
    }

    private void Name(CanvasDrawingSession to, GridLayout layout, GridColumn column, int col, (int Col, bool Desc)? sort, GridNear near, double x)
    {
        var sorted = sort?.Col == col;
        var box = Capsule(layout, column, col, x, sorted);
        var round = (float)box.Height / 2;
        if (near.Open == col || near.Name == col || near.Taken == col) to.FillRoundedRectangle(box, round, round, Inks.Colour("surface-2"));
        if (near.Taken == col) Ring(to, box, round - 1);
        double from = box.X + 10, until = box.Right - 10;
        if (sorted)
        {
            Arrow(to, new((float)until - 14, (float)(box.Y + box.Height / 2) - 7), 14, sort!.Value.Desc);
            until -= 20;
        }
        var wide = Math.Min(until - from, Width(column.Name, false));
        // What it is cut to is a little more than it needs, or its last letter would go.
        if (wide > 0) to.DrawText(column.Name, new Rect(from, box.Y, wide + 1, box.Height), Inks.Colour("fg"), _name);
        if (column.Type is { } type && until - from - wide > 24) to.DrawText(type, new Rect(from + wide + 6, box.Y, until - from - wide - 5, box.Height), Inks.Colour("fg-subtle"), _type);
        if (near.Edge == col) to.FillRoundedRectangle(new Rect(layout.Right(col, x) - 2, 8, 2, layout.Head - 17), 1, 1, Inks.Colour("border-strong"));
    }

    // MARK: The rows

    /// <param name="top">Where it stands in the window.</param>
    /// <param name="spot">What is chosen in the grid, here or elsewhere.</param>
    public void Line(CanvasDrawingSession to, GridLayout layout, IReadOnlyList<GridColumn> columns, GridRow? row, int index, GridSpot? spot, bool near, bool opens, double x, double top, double width)
    {
        var chosen = spot is { Whole: false } one && one.Row == index ? one.Col : -1;
        to.FillRectangle(new Rect(0, top, width, layout.Row), Inks.Colour(spot?.Holds(index) == true ? "surface-2" : chosen >= 0 || near ? "bg-subtle" : "bg"));
        using (to.CreateLayer(1, new Rect(layout.Frozen, top, Math.Max(0, width - layout.Frozen), layout.Row)))
        {
            foreach (var col in layout.Seen(x, width)) Cell(to, layout, columns[col], row, col, chosen == col, x, top);
        }
        if (columns.Count > 0) Cell(to, layout, columns[0], row, 0, chosen == 0, x, top);
        if (opens && row != null && (near || chosen >= 0)) Corners(to, new(15, (float)(top + (layout.Row - 1) / 2) - 7), 14);
        if (x > 0) Line(to, layout.Frozen - 1, top, 1, layout.Row, "border-strong");
        Line(to, 0, top + layout.Row - 1, width, 1, "border");
    }

    private void Cell(CanvasDrawingSession to, GridLayout layout, GridColumn column, GridRow? row, int col, bool chosen, double x, double top)
    {
        double left = col == 0 ? GridLayout.Gutter : layout.Left(col, x), right = layout.Right(col, x), height = layout.Row - 1;
        double from = left + GridLayout.Pad, wide = right - left - 2 * GridLayout.Pad;
        if (row == null)
        {
            // On its way.
            if (col < 8) to.FillRoundedRectangle(new Rect(from, top + height / 2 - 4, wide / 2, 8), 4, 4, Inks.Colour("surface-2"));
        }
        else if (GridText.Line(row, col, column.Kind) is var (text, word) && wide > 0)
        {
            var format = word ? _word : _value;
            // More letters than fit cost time, and nobody sees them.
            if (!word && text.Length > 2 * wide / Letter + 2) text = text[..(int)(2 * wide / Letter + 2)];
            format.HorizontalAlignment = column.End ? CanvasHorizontalAlignment.Right : CanvasHorizontalAlignment.Left;
            to.DrawText(text, new Rect(from, top, wide, height), Inks.Colour(word ? "fg-subtle" : "fg"), format);
        }
        if (chosen) Ring(to, new(left, top, right - left, height), DesignTokens.Corner("xs"));
    }

    // MARK: Lines and signs

    /// <summary>A line on whole points of the screen, or it would be a grey one of two.</summary>
    private static void Line(CanvasDrawingSession to, double x, double y, double width, double height, string ink)
    {
        var scale = to.Dpi / 96;
        double Whole(double at) => Math.Round(at * scale) / scale;
        double thin = Math.Max(1, Math.Floor(scale)) / scale;
        to.Antialiasing = CanvasAntialiasing.Aliased;
        to.FillRectangle(new Rect(Whole(x), Whole(y), width == 1 ? thin : width, height == 1 ? thin : height), Inks.Colour(ink));
        to.Antialiasing = CanvasAntialiasing.Antialiased;
    }

    private static void Ring(CanvasDrawingSession to, Rect box, double round) =>
        to.DrawRoundedRectangle(new Rect(box.X + 0.75, box.Y + 0.75, Math.Max(0, box.Width - 1.5), Math.Max(0, box.Height - 1.5)), (float)round, (float)round, Inks.Colour("fg"), 1.5f);

    private static readonly CanvasStrokeStyle Round = new() { StartCap = CanvasCapStyle.Round, EndCap = CanvasCapStyle.Round, LineJoin = CanvasLineJoin.Round };

    /// <summary>Lucide's arrow-down, or arrow-up.</summary>
    private static void Arrow(CanvasDrawingSession to, Vector2 at, float size, bool down)
    {
        Vector2 On(float x, float y) => at + new Vector2(x, down ? y : 24 - y) * size / 24;
        Sign(to, size, "fg", path =>
        {
            path.BeginFigure(On(12, 5));
            path.AddLine(On(12, 19));
            path.EndFigure(CanvasFigureLoop.Open);
            path.BeginFigure(On(19, 12));
            path.AddLine(On(12, 19));
            path.AddLine(On(5, 12));
            path.EndFigure(CanvasFigureLoop.Open);
        });
    }

    /// <summary>Lucide's maximize: what opens a row.</summary>
    private static void Corners(CanvasDrawingSession to, Vector2 at, float size) => Sign(to, size, "fg-subtle", path =>
    {
        foreach (var (right, below) in new[] { (false, false), (true, false), (false, true), (true, true) })
        {
            Vector2 On(float x, float y) => at + new Vector2(right ? 24 - x : x, below ? 24 - y : y) * size / 24;
            path.BeginFigure(On(8, 3));
            path.AddLine(On(5, 3));
            path.AddQuadraticBezier(On(3, 3), On(3, 5));
            path.AddLine(On(3, 8));
            path.EndFigure(CanvasFigureLoop.Open);
        }
    });

    private static void Sign(CanvasDrawingSession to, float size, string ink, Action<CanvasPathBuilder> draw)
    {
        using var path = new CanvasPathBuilder(to);
        draw(path);
        using var shape = CanvasGeometry.CreatePath(path);
        to.DrawGeometry(shape, Inks.Colour(ink), 1.75f * size / 24, Round);
    }
}
