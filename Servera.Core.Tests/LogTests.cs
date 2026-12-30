using Servera.Core.Log;
using Servera.Core.Model;

namespace Servera.Core.Tests;

/// <summary>A log's lines: what of them is shown, and where each stands.</summary>
public class LogTests
{
    private static readonly DateTimeOffset Noon = new(2026, 3, 4, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Rows of 20 letters: 10 wide and 20 high each, 10 from the edges.</summary>
    private static LogLayout Laid(params LogLine[] lines)
    {
        var layout = new LogLayout((text, _) => [0..(text.Length / 2), (text.Length / 2)..text.Length]);
        layout.Lay(lines, width: 10 + 80 + 16 + 200 + 10, inset: 10, letter: 10, row: 20);
        return layout;
    }

    private static LogLine Line(long id, string text, double seconds = 0) => new(id, Noon.AddSeconds(seconds), text);

    private static string[] Rows(string text) => [.. Laid(Line(1, text)).Items[0].Rows.Select(row => text[row])];

    [Theory]
    [InlineData("▸ Cloning", null, "Cloning", false, false)]
    [InlineData("✔ Deployment is live", null, "Deployment is live", false, false)]
    [InlineData("✖ Build failed", null, "Build failed", true, false)]
    [InlineData("  │ npm warn", null, "  npm warn", false, true)]
    [InlineData("  │ Error: no", "error", "  Error: no", true, false)]
    [InlineData("\tat main.go:3", null, "    at main.go:3", false, true)]
    [InlineData("\u001b[32m+ ok\u001b[0m\r", null, "+ ok", false, false)]
    [InlineData("\u001b]8;;https://a.dev\u0007link", null, "link", false, false)]
    [InlineData("", null, "", false, false)]
    public void ALineWithoutTheMarksForATerminal(string line, string? level, string text, bool fails, bool under) =>
        Assert.Equal(new LogLine(7, Noon, text, fails, under), LogLine.Of(new(7, Noon, "build", level, line)));

    [Fact]
    public void ItIsReadAloudWithItsTime()
    {
        var time = Noon.LocalDateTime.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(($"{time}, ready", $"Error, {time}, no"), (Line(1, "  ready").Spoken, (Line(1, "no") with { Fails = true }).Spoken));
    }

    [Fact]
    public void ALongLineIsBrokenAtASpace()
    {
        Assert.Equal(["short"], Rows("short"));
        Assert.Equal([""], Rows(""));
        Assert.Equal(["exactly twenty of it"], Rows("exactly twenty of it"));
        Assert.Equal(["exactly twenty of it", "and more"], Rows("exactly twenty of it and more"));
        Assert.Equal(["the one before  ", "breaks-somewhere"], Rows("the one before   breaks-somewhere"));
        // A word that has no room in a row is broken where the row ends, with what stands before it.
        Assert.Equal(["at abcdefghijklmnopq", "rstuvwxyz0123456789"], Rows("at abcdefghijklmnopqrstuvwxyz0123456789"));
        // What sets a line in is no place to break it.
        Assert.Equal(["    abcdefghijklmnop", "q"], Rows("    abcdefghijklmnopq"));
        // Signs of Europe's languages and of progress bars are as wide as letters, others are measured.
        Assert.True(Laid(Line(1, "Größe │ ████ 50 % – привет")).Items[0].Even);
        Assert.Equal(["构建", "完成"], Rows("构建完成"));
        Assert.False(Laid(Line(1, "e\u0301")).Items[0].Even);
    }

    [Fact]
    public void EveryLineHasItsPlace()
    {
        var layout = Laid(Line(3, "a"), Line(5, "exactly twenty of it and more", 0.4), Line(6, "", 1.2));
        Assert.Equal([(8, 24), (32, 44), (76, 24)], layout.Items.Select(one => (one.Y, one.Height)));
        Assert.Equal([false, true, false], layout.Items.Select(one => one.SameTime));
        Assert.Equal((100, 1, null), (layout.Height, layout.Place(5), layout.Place(4)));
        Assert.Equal([0, 0, 1, 1, 2, 2], new double[] { -5, 31, 32, 75, 76, 500 }.Select(y => layout.At(y)));
        Assert.Null(Laid().At(0));
        // A row that is wider has room for what was two.
        layout.Lay([Line(5, "exactly twenty of it and more")], 1000, 10, 10, 20);
        Assert.Equal(24, layout.Items[0].Height);
    }

    [Fact]
    public void ASecondThatGoesOnIsSaidAgain()
    {
        var layout = Laid([.. Enumerable.Range(1, 18).Select(i => Line(i, "x"))]);
        Assert.Equal([0, 8, 16], Enumerable.Range(0, 18).Where(i => !layout.Items[i].SameTime));
    }

    [Fact]
    public void APointMeansALetter()
    {
        var layout = Laid(Line(1, "hello"), Line(2, "exactly twenty of it and more"), Line(3, "构建完成"));
        LogSpot? Spot(double x, double y) => layout.Spot(x, y, (_, _, x) => x > 15 ? 2 : 1);
        // The texts begin at 106, and each letter is 10 wide.
        Assert.Equal(new(1, 0), Spot(20, 15));
        Assert.Equal(new(1, 2), Spot(124, 15));
        Assert.Equal(new(1, 3), Spot(132, 15));
        Assert.Equal(new(1, 5), Spot(900, 15));
        Assert.Equal(new(2, 21), Spot(106, 60));
        Assert.Equal(new(2, 29), Spot(900, 60));
        Assert.Equal(new(3, 1), Spot(110, 80));
        Assert.Equal(new(3, 4), Spot(126, 105));
        // Above all of them is the beginning, below all the end.
        Assert.Equal((new(1, 0), new(3, 4)), (Spot(500, 0), Spot(0, 900)));
        Assert.Null(Laid().Spot(0, 0, (_, _, _) => 0));
    }

    [Fact]
    public void WhatIsMarkedIsCopiedInTheOrderItIsRead()
    {
        var layout = Laid(Line(1, "hello"), Line(2, "there"), Line(9, "you"));
        var marked = layout.Marked(new(9, 1), new(1, 3))!.Value;
        Assert.Equal(((0, 3), (2, 1)), marked);
        Assert.Equal("lo\r\nthere\r\ny", layout.Text(marked));
        Assert.Equal([3..5, 0..5, 0..1], Enumerable.Range(0, 3).Select(i => LogLayout.Marked(marked, i, layout.Items[i].Line.Text.Length)));
        Assert.Equal("ell", layout.Text(layout.Marked(new(1, 4), new(1, 1))!.Value));
        Assert.Null(LogLayout.Marked(marked, 3, 5));
        Assert.Null(LogLayout.Marked(null, 0, 5));
        // Nothing lies between, or a line is gone.
        Assert.Null(layout.Marked(new(1, 3), new(1, 3)));
        Assert.Null(layout.Marked(new(1, 3), new(4, 0)));
    }

    [Fact]
    public void AWordIsFoundWhateverItsCapitals()
    {
        Assert.Equal([0..5, 10..15], LogLayout.Hits("Error: an ERROR", "error"));
        Assert.Equal([0..2, 2..4], LogLayout.Hits("aaaaa", "aa"));
        Assert.Empty(LogLayout.Hits("Error", ""));
        Assert.Empty(LogLayout.Hits("", "x"));
        // Only those that are seen are looked for, also where only an end of one is.
        Assert.Equal([10..15], LogLayout.Hits("Error: an error, no Error", "error", 11..13));
        Assert.Equal([0..5], LogLayout.Hits("Error: an error", "error", 4..9));
        Assert.Empty(LogLayout.Hits("Error: an error", "error", 5..10));
    }

    [Fact]
    public void OnlyTheRowsInSightAreDrawn()
    {
        var layout = Laid(Line(1, new string('x', 200)));
        // Ten rows of 20, the first from 10 on.
        Assert.Equal((10, 10), (layout.Items[0].Rows.Count, LogLayout.RowsY(layout.Items[0])));
        Range InSight(double top, double bottom) => layout.InSight(layout.Items[0], top, bottom);
        Assert.Equal([0..10, 0..1, 1..3, 2..3, 9..10], [InSight(0, 900), InSight(0, 30), InSight(30, 70), InSight(69, 70), InSight(209, 900)]);
        Assert.Equal([0..0, 10..10], [InSight(0, 9), InSight(210, 900)]);
    }

    [Fact]
    public void ASearchKeepsTheLinesWithTheWord()
    {
        LogLine[] all = [Line(1, "Error: an error"), Line(2, "all is well"), Line(3, "2 ERRORS")];
        Assert.Equal([1, 3], LogLine.With("error", all).Select(line => line.Id));
        Assert.Empty(LogLine.With("warning", all));
        Assert.Same(all, LogLine.With("", all));
    }
}
