namespace Servera.Core.Tests;

public class CodeTextTests
{
    [Fact]
    public void KnowsItsLinesHoweverTheyEnd()
    {
        var code = new CodeText("one\r\ntwo\n\nfour");
        Assert.Equal("one\ntwo\n\nfour", code.Text);
        Assert.Equal(4, code.Lines);
        Assert.Equal([0, 0, 1, 1, 2, 3, 3], new[] { 0, 3, 4, 7, 8, 9, 13 }.Select(code.Line));
    }

    /// <summary>None of these is left to the screen: a line that ended there alone would move the numbers.</summary>
    [Theory]
    [InlineData("\r")]
    [InlineData("\f")]
    [InlineData("\u0085")]
    [InlineData("\u2028")]
    [InlineData("\u2029")]
    public void OtherEndsAreEndsToo(string end)
    {
        var code = new CodeText($"one{end}two\r\nthree");
        Assert.Equal("one\ntwo\nthree", code.Text);
        Assert.Equal(3, code.Lines);
    }

    [Fact]
    public void AnEmptyFileHasOneLine()
    {
        var code = new CodeText("");
        Assert.Equal(1, code.Lines);
        Assert.Equal(0, code.Line(0));
        Assert.Equal("", code.Text[code.Of(0, 30)]);
        Assert.Empty(code.Places("a", ..));
    }

    [Theory]
    [InlineData(0, 0, "one\n")]
    [InlineData(1, 2, "two\n\n")]
    [InlineData(3, 3, "four")]
    [InlineData(-5, 1, "one\ntwo\n")]
    [InlineData(2, 90, "\nfour")]
    [InlineData(80, 90, "four")]
    public void TakesTheLinesInView(int first, int last, string text)
    {
        var code = new CodeText("one\ntwo\n\nfour");
        Assert.Equal(text, code.Text[code.Of(first, last)]);
    }

    [Fact]
    public void FindsAWordWhateverItsLetters()
    {
        var code = new CodeText("url URL\nUrl curl");
        Assert.Equal([0, 4, 8, 13], code.Places("uRl", ..));
        Assert.Equal([0, 13], code.Places("url", .., exact: true));
        Assert.Equal([8, 13], code.Places("url", code.Of(1, 1)));
        Assert.Empty(code.Places("url ", code.Of(1, 1), exact: true));
        Assert.Empty(code.Places("", ..));
        // One that begins in view and ends after it is not all in view.
        Assert.Empty(code.Places("URL\nUrl", code.Of(0, 0)));
    }

    [Fact]
    public void PlacesDoNotLieOverEachOther() => Assert.Equal([0, 2], new CodeText("aaaaa").Places("aa", ..));

    [Fact]
    public void StopsWhereNobodyCountsAnyMore() => Assert.Equal(CodeText.Many, new CodeText(new('a', CodeText.Many * 2)).Places("a", ..).Count);

    [Theory]
    [InlineData("createHmac", true)]
    [InlineData("$_a1", true)]
    [InlineData("größe", true)]
    [InlineData("", false)]
    [InlineData("two words", false)]
    [InlineData("a.b", false)]
    public void OnlyAWordHasOtherPlaces(string marked, bool word) => Assert.Equal(word, CodeText.IsWord(marked));

    [Fact]
    public void ALongOneIsNoWord()
    {
        Assert.True(CodeText.IsWord(new('a', 60)));
        Assert.False(CodeText.IsWord(new('a', 61)));
    }

    /// <summary>A packed file is one line. It goes on in the next, and is still the same file.</summary>
    [Fact]
    public void ALineThatIsTooLongGoesOn()
    {
        var (first, second) = (new string('a', CodeText.Long), new string('b', CodeText.Long));
        var code = new CodeText($"x\n{first}{second}cd\ny");
        Assert.Equal($"x\n{first}\n{second}\ncd\ny", code.Text);
        Assert.Equal($"x\n{first}{second}cd\ny", code.Whole);
        Assert.Equal(["1", "2", "", "", "3"], Enumerable.Range(0, code.Lines).Select(code.Number));
        Assert.Equal(code.Whole, code.Written(0, code.Text.Length));
        // From the end of one to the beginning of another.
        Assert.Equal("abbb", code.Written(2 + CodeText.Long - 1, 2 + CodeText.Long + 4));
        Assert.Equal("bcd\ny", code.Written(code.Text.Length - 6, code.Text.Length));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ALineThatJustFitsIsNotBroken(int more)
    {
        var code = new CodeText(new string('a', CodeText.Long + more) + "\nb");
        Assert.Equal(2 + more, code.Lines);
        Assert.Equal("2", code.Number(1 + more));
    }

    [Fact]
    public void AShortFileIsShownAsItIs()
    {
        var code = new CodeText("one\ntwo\n");
        Assert.Same(code.Whole, code.Text);
        Assert.Equal(["1", "2", "3"], Enumerable.Range(0, code.Lines).Select(code.Number));
        Assert.Equal("e\nt", code.Written(2, 5));
        var parts = new[] { new CodePart(0, 3, CodeKind.Key) };
        Assert.Same(parts, code.Shown(parts));
    }

    /// <summary>What was read in the file as it is has its place in what is shown, and lines that were broken have none.</summary>
    [Fact]
    public void ColoursAreWhereTheLettersAre()
    {
        var tooLong = new string('a', CodeText.Long * 2 + 5);
        var whole = $"one\ntwo{tooLong}two\nthree\n{tooLong}\nfour";
        var code = new CodeText(whole);
        CodePart Of(string word, int from = 0) => new(whole.IndexOf(word, from), word.Length, CodeKind.Key);
        var inside = new CodePart(CodeText.Long, 3, CodeKind.Key);
        // One that begins before such a line and ends in it has none either.
        var shown = code.Shown([Of("one"), new(2, 4, CodeKind.Comment), Of("two"), inside, Of("two", 20), Of("three"), Of("four")]);
        Assert.Equal(["one", "three", "four"], shown.Select(one => code.Text.Substring(one.Start, one.Length)));
    }

    [Fact]
    public void ASignOfTwoHalvesStaysWhole()
    {
        var code = new CodeText(new string('a', CodeText.Long - 1) + "😀b");
        Assert.Equal(new string('a', CodeText.Long - 1) + "\n😀b", code.Text);
        Assert.Equal(code.Whole, code.Written(0, code.Text.Length));
    }
}
