using Servera.Core.Frame;
using Servera.Core.Map;
using Servera.Core.Model;

namespace Servera.Core.Tests;

/// <summary>How the bar shares its width, and how the projects stand under it.</summary>
public class BarTests
{
    [Theory]
    [InlineData(1400, 300, 400, 300, 500, 400)] // The places stand in the middle,
    [InlineData(1000, 360, 400, 360, 368, 400)] // make way for the path,
    [InlineData(900, 200, 520, 194, 202, 520)] // and for the actions.
    [InlineData(800, 400, 440, 174, 182, 440)] // Then the path gives way.
    public void ThePlacesStandInTheMiddle(double width, double path, double places, double fits, double start, double wide) =>
        Assert.Equal((fits, start, wide), BarRoom.Fit(width, path, places, 170));

    /// <summary>In a narrow window the places have a line of their own, and the page begins under it.</summary>
    [Theory]
    [InlineData(1400, 56, 12)]
    [InlineData(960, 56, 8)] // Half of a screen of 1920.
    [InlineData(900, 56, 5)]
    [InlineData(899, 92, 10)]
    [InlineData(485.6, 92, 10)]
    public void ANarrowWindowHasTwoLines(double width, double depth, double air) =>
        Assert.Equal((depth, air), (BarRoom.Depth(width), BarRoom.Air(4, width)));

    /// <summary>
    /// Measured in the window: the six words of a function are 402 wide, and what stands at the end of the bar 297. As long as
    /// the places are in the bar, a long name gives way before they do.
    /// </summary>
    [Theory]
    [InlineData(BarRoom.Wide)]
    [InlineData(1000)]
    public void AllWordsOfAServiceFitBesideItsName(double width) => Assert.Equal(402, BarRoom.Fit(width - 16, 320, 402, 297).Places);

    /// <summary>The path has the room of the places, but for a little to take the window by.</summary>
    [Theory]
    [InlineData(100, 100)]
    [InlineData(400, 276)]
    public void WithoutPlacesThePathHasTheirRoom(double path, double fits)
    {
        var bar = BarRoom.Fit(470, path, 0, 170);
        Assert.Equal((fits, 0), (bar.Path, bar.Places));
    }

    [Fact]
    public void NothingLeavesTheBar()
    {
        foreach (var width in new double[] { 320, 480, 640, 800, 874, 1100, 1920 })
        {
            foreach (var path in new double[] { 60, 220, 640 })
            {
                foreach (var places in new double[] { 0, 200, 520, 900 })
                {
                    var bar = BarRoom.Fit(width, path, places, 170);
                    Assert.True(bar.Path + 8 <= bar.Start && bar.Start + bar.Places <= width - 170 - 8, $"{width} {path} {places}: {bar}");
                    Assert.True(bar.Path >= Math.Min(Math.Min(path, BarRoom.LeastPath), width - 170 - (places > 0 ? 16 : BarRoom.Grip)), $"{width} {path} {places}: {bar}");
                }
            }
        }
    }

    /// <summary>The project's name gives way first and keeps enough to be known by, then the environment's, and what is open last.</summary>
    [Fact]
    public void OneNameAfterTheOtherGivesWay()
    {
        PathPart[] parts = [new(36), new(200, Turn.First, 80), new(120, Turn.Next, 80), new(220, Turn.Last)];
        Assert.Equal([36, 200, 120, 220], PathPart.Share(576, parts));
        Assert.Equal([36, 200, 120, 220], PathPart.Share(double.PositiveInfinity, parts));
        Assert.Equal([36, 124, 120, 220], PathPart.Share(500, parts));
        Assert.Equal([36, 80, 104, 220], PathPart.Share(440, parts));
        Assert.Equal([36, 80, 80, 104], PathPart.Share(300, parts));
        Assert.Equal([36, 80, 80, 0], PathPart.Share(0, parts));
        Assert.True(PathPart.Known("api", 112) < 24);
        Assert.Equal(112, PathPart.Known("commerce-platform-europe", 112));
    }

    [Theory]
    [InlineData(1, 1056, 1, 360, 348)]
    [InlineData(2, 1056, 2, 360, 158)]
    [InlineData(2, 700, 2, 340, 0)]
    [InlineData(3, 1040, 3, 1000 / 3.0, 0)]
    [InlineData(3, 736, 2, 358, 0)]
    [InlineData(13, 1080, 5, 200, 0)]
    public void ProjectsStandSideBySide(int count, double room, int columns, double width, double left)
    {
        var tiles = Tiles.Of(count, room);
        Assert.Equal((columns, width, left), (tiles.Columns, Math.Round(tiles.Width, 9), tiles.Left) with { Item2 = Math.Abs(tiles.Width - width) < 1e-6 ? width : tiles.Width });
    }

    private static ServicePreview Service(string name, double x, double y, bool volume = false) =>
        new(Guid.NewGuid(), name, "app", null, null, "image", null, "active", null, x, y, volume, new("online", null, null, null));

    [Fact]
    public void ASmallMapIsTheMapMadeSmall()
    {
        ServicePreview web = Service("web", 170, 0), api = Service("api", 170, 230), postgres = Service("postgres", 0, 460, volume: true), redis = Service("redis", 340, 460, volume: true);
        var map = new SmallMap([web, api, postgres, redis], [new(web.Id, api.Id), new(api.Id, postgres.Id), new(api.Id, Guid.NewGuid())], 340, 200);
        // As large as its height allows: 573 of the map's own in 200 less the air above and below.
        Assert.Equal(new MapBox(133, 24, 74, 21), map.Nodes[0].Box);
        Assert.Equal(map.Nodes[0].Box.X, map.Nodes[1].Box.X);
        Assert.All(map.Nodes, node => Assert.True(node.Box.X >= 24 && node.Box.Y >= 24 && node.Box.Right <= 316 && node.Box.Bottom <= 176, node.Box.ToString()));
        // A line to nowhere is none, and the others start in the middle of a point.
        Assert.Equal(2, map.Lines.Count);
        Assert.Equal([new MapPoint(170.5, 85.5), new MapPoint(170.5, 45.5)], map.Lines[0]);
        Assert.Equal(2, map.Lines[1].Count);
    }

    [Fact]
    public void AServiceAloneDoesNotFillTheCard()
    {
        Assert.Equal(new MapBox(114, 84, 112, 32), new SmallMap([Service("site", 230, 120)], [], 340, 200).Nodes[0].Box);
        Assert.Empty(new SmallMap([], [], 340, 200).Nodes);
    }

    /// <summary>"postg…" says less than the mark alone.</summary>
    [Fact]
    public void ANameIsWrittenWhereAllOfItFits()
    {
        var sizes = new NodeSizes(112, 32, false);
        Assert.Equal(16, sizes.Beside);
        Assert.Equal(11, sizes.Type([60, 52]));
        Assert.Equal(9.5, sizes.Type([85, 74]));
        Assert.Null(sizes.Type([100, 90]));
        Assert.Null(new NodeSizes(45, 13, false).Type([5, 4]));
        // Above a volume there is less room for the mark.
        Assert.Equal(23, new NodeSizes(74, 32, true).Face);
    }
}
