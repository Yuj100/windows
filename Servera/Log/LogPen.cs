using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using Servera.Core;
using Servera.Core.Log;
using Servera.Look;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace Servera.Log;

/// <summary>Writes the lines of a log, and knows how wide their letters are.</summary>
internal sealed class LogPen
{
    /// <summary>The terminal's own letters come with it, and not every Windows has them.</summary>
    private static readonly string Face = CanvasFontSet.GetSystemFontSet().GetMatchingFonts([new(CanvasFontPropertyIdentifier.FamilyName, "Cascadia Mono", "")]).Fonts.Count > 0 ? "Cascadia Mono" : "Consolas";
    private readonly CanvasTextFormat _row = Written(CanvasWordWrapping.NoWrap), _rows = Written(CanvasWordWrapping.Wrap);

    public LogPen()
    {
        // As large as the person set letters in Windows.
        var grown = new UISettings().TextScaleFactor;
        (Row, _row.FontSize) = (Math.Round(20 * grown), (float)(DesignTokens.Type("caption") * grown));
        using var sample = LayOut(new('0', 100), _row, float.MaxValue);
        Letter = sample.LayoutBoundsIncludingTrailingWhitespace.Width / 100;
        var line = sample.LineMetrics[0];
        foreach (var format in new[] { _row, _rows }) (format.FontSize, format.LineSpacing, format.LineSpacingBaseline) = (_row.FontSize, (float)Row, (float)(Row - line.Height) / 2 + line.Baseline);
    }

    public double Letter { get; }
    public double Row { get; }

    private static CanvasTextFormat Written(CanvasWordWrapping wraps) => new() { FontFamily = Face, WordWrapping = wraps };

    private static CanvasTextLayout LayOut(string text, CanvasTextFormat format, float width) => new(CanvasDevice.GetSharedDevice(), text, format, width, float.MaxValue);

    // MARK: Letters of other widths

    /// <summary>The rows of a text whose letters are not all one wide.</summary>
    public IReadOnlyList<Range> Rows(string text, double width)
    {
        using var all = LayOut(text, _rows, (float)width);
        var (rows, at) = (new List<Range>(), 0);
        foreach (var line in all.LineMetrics)
        {
            rows.Add(at..(at + line.CharacterCount - line.TrailingWhitespaceCount));
            at += line.CharacterCount;
        }
        return rows;
    }

    /// <summary>The letter of a row that is closest to a place in it.</summary>
    public int Closest(LogItem item, Range row, double x)
    {
        using var written = LayOut(item.Line.Text[row], _row, float.MaxValue);
        written.HitTest((float)x, (float)Row / 2, out var letter, out var after);
        return letter.CharacterIndex + (after ? letter.CharacterCount : 0);
    }

    // MARK: Writing

    /// <param name="seen">From which height to which it is in sight.</param>
    /// <param name="word">What was searched for.</param>
    /// <param name="marked">What is marked of it, to be copied.</param>
    public void Write(CanvasDrawingSession to, LogLayout layout, LogItem item, (double Top, double Bottom) seen, string word, Range? marked)
    {
        var (line, inset) = (item.Line, (float)layout.Inset);
        if (line.Fails) to.FillRectangle(inset / 2 - (inset > 24 ? 0 : 2), (float)item.Y, 3, (float)item.Height, Inks.Colour("danger"));
        var y = (float)LogLayout.RowsY(item);
        // Several lines of one second say it once.
        if (!item.SameTime) to.DrawText(Format.Time(line.At), inset, y, Inks.Colour("fg-subtle"), _row);
        var ink = Inks.Colour(line.Under ? "fg-muted" : "fg");
        var (first, count) = layout.InSight(item, seen.Top, seen.Bottom).GetOffsetAndLength(item.Rows.Count);
        if (count == 0) return;
        var hits = LogLayout.Hits(line.Text, word, item.Rows[first].Start..item.Rows[first + count - 1].End).ToArray();
        y += first * (float)Row;
        for (var i = first; i < first + count; i++)
        {
            var row = item.Rows[i];
            using var other = item.Even ? null : LayOut(line.Text[row], _row, float.MaxValue);
            foreach (var hit in hits) Fill(row, hit, Inks.Colour("fg"), 0.15);
            if (marked is { } part)
            {
                // An empty line is marked too.
                if (line.Text == "") to.FillRectangle((float)layout.TextX, y, (float)Letter, (float)Row, Faint(Marks, 0.4));
                else Fill(row, part, Marks, 0.4);
            }
            if (other != null) to.DrawTextLayout(other, (float)layout.TextX, y, ink);
            else to.DrawText(line.Text[row], (float)layout.TextX, y, ink, _row);
            y += (float)Row;

            void Fill(Range row, Range part, Color color, double strength)
            {
                int start = row.Start.Value, from = Math.Max(part.Start.Value, start), end = Math.Min(part.End.Value, row.End.Value);
                if (from >= end) return;
                var (a, b) = (X(from - start), X(end - start));
                to.FillRectangle((float)(layout.TextX + a), y, (float)(b - a), (float)Row, Faint(color, strength));
            }

            double X(int at) => other == null ? at * Letter : at == 0 ? 0 : other.GetCaretPosition(at - 1, true).X;
        }
    }

    /// <summary>What Windows marks things with.</summary>
    private static Color Marks => new UISettings().GetColorValue(UIColorType.Accent);

    private static Color Faint(Color color, double strength) => Color.FromArgb((byte)(255 * strength), color.R, color.G, color.B);
}
