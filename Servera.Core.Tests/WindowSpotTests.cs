using System.Text.Json;
using Servera.Core.Frame;

namespace Servera.Core.Tests;

/// <summary>A window comes back where it was, on the screens there are now.</summary>
public class WindowSpotTests
{
    private static readonly Screen Laptop = new(new(0, 0, 1920, 1020), 1.25);
    /// <summary>To the left of the laptop, and a little higher.</summary>
    private static readonly Screen Desk = new(new(-2560, -200, 2560, 1400), 1);

    [Fact]
    public void TheFirstWindowStandsInTheMiddle()
    {
        Assert.Equal(new WindowSpot(new(96, 51, 1728, 918), Laptop), WindowSpot.Again(null, [Laptop, Desk]));
        Assert.Equal(new WindowSpot(new(-2000, 50, 1440, 900), Desk), WindowSpot.Again(null, [Desk]));
    }

    [Theory]
    [InlineData(100, 80, 1000, 700, false)]
    [InlineData(1500, 600, 1000, 700, false)] // Over the edge, where someone put it.
    [InlineData(-7, 0, 974, 1027, false)] // Snapped to the left half, with the edge that nobody sees.
    [InlineData(100, 80, 1000, 700, true)]
    public void OnTheSameScreenItIsWhereItWas(int x, int y, int width, int height, bool fills)
    {
        var was = new WindowSpot(new(x, y, width, height), Laptop, fills);
        Assert.Equal(was, WindowSpot.Again(was, [Laptop]));
        Assert.Equal(was, WindowSpot.Again(was, [Desk, Laptop]));
    }

    [Fact]
    public void WithoutItsScreenItComesToOneThatIsThere()
    {
        var was = new WindowSpot(new(-2400, -100, 1200, 900), Desk, Fills: true);
        // As large to the eye, but no larger than the screen, and it still fills it.
        Assert.Equal(new WindowSpot(new(0, 0, 1500, 1020), Laptop, Fills: true), WindowSpot.Again(was, [Laptop]));
    }

    [Fact]
    public void AScreenThatChangedHasAllOfIt()
    {
        var was = new WindowSpot(new(1500, 600, 1000, 400), Laptop);
        var smaller = new Screen(new(0, 0, 1280, 672), 1);
        Assert.Equal(new WindowSpot(new(480, 352, 800, 320), smaller), WindowSpot.Again(was, [smaller]));
        // The same points at another scale are another screen to the eye.
        var closer = Laptop with { Scale = 1.5 };
        Assert.Equal(new WindowSpot(new(720, 540, 1200, 480), closer), WindowSpot.Again(was, [closer]));
        // Of two it is the one that has most of it.
        Assert.Equal(Desk, WindowSpot.Again(new(new(-900, 0, 1000, 700), Laptop with { Scale = 2 }), [smaller, Desk]).On);
    }

    [Fact]
    public void AWindowThatFillsAnotherScreenComesBackThere()
    {
        var was = new WindowSpot(new(100, 80, 1000, 700), Laptop);
        Assert.Equal(was with { Fills = true }, was.Filling(Laptop));
        Assert.Equal(new WindowSpot(new(-800, 80, 800, 560), Desk, Fills: true), was.Filling(Desk));
    }

    /// <summary>Someone can have written anything into the file.</summary>
    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"at":{"x":5,"y":5,"width":0,"height":700},"on":{"room":{"x":0,"y":0,"width":1920,"height":1020},"scale":1.25}}""")]
    [InlineData("""{"at":{"x":5,"y":5,"width":900,"height":700}}""")]
    [InlineData("""{"at":{"x":5,"y":5,"width":900,"height":700},"on":{"scale":1.25}}""")]
    [InlineData("""{"at":{"x":5,"y":5,"width":900,"height":700},"on":{"room":{"x":0,"y":0,"width":1920,"height":1020}}}""")]
    public void WhatSaysNothingIsAsBeforeTheFirst(string kept) =>
        Assert.Equal(WindowSpot.Again(null, [Laptop]), WindowSpot.Again(JsonSerializer.Deserialize<WindowSpot>(kept, JsonSerializerOptions.Web), [Laptop]));
}
