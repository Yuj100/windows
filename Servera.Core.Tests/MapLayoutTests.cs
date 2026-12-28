using Servera.Core.Map;

namespace Servera.Core.Tests;

public class MapLayoutTests
{
    private static MapLayout.Item Item(int id, double x, double y, bool volume = false) => new(Id(id), x, y, volume);
    private static Guid Id(int id) => new(id, 0, 0, new byte[8]);

    [Fact]
    public void CardsStandWhereTheyWerePut()
    {
        var boxes = MapLayout.Boxes([Item(1, 170, 0), Item(2, 0, 460, volume: true)]);
        Assert.Equal(new MapBox(170, 0, 280, 80), boxes[Id(1)]);
        Assert.Equal(new MapBox(0, 460, 280, 113), boxes[Id(2)]);
        Assert.Equal(new MapBox(0, 0, 450, 573), MapLayout.Bounds(boxes.Values));
    }

    [Fact]
    public void CardsThatWereNeverPutAreSpreadOut()
    {
        var at = MapLayout.Positions([.. Enumerable.Range(1, 10).Select(id => Item(id, 0, 0))]);
        Assert.Equal(10, at.Values.Distinct().Count());
        Assert.Equal(new MapPoint(0, 0), at[Id(1)]);
        Assert.Equal(new MapPoint(360, 0), at[Id(2)]);
        Assert.Equal(new MapPoint(0, 180), at[Id(5)]);
    }

    [Fact]
    public void OfTwoThatOverlapTheLowerOneMovesDown()
    {
        var at = MapLayout.Positions([Item(1, 100, 60), Item(2, 0, 0)]);
        Assert.Equal(new MapPoint(0, 0), at[Id(2)]);
        // From dot to dot, until a dot is between them, whatever hangs under the upper one.
        Assert.Equal(new MapPoint(100, 140), at[Id(1)]);
    }

    [Fact]
    public void AMapWithNothingOnItHasNoSize() => Assert.Equal(default, MapLayout.Bounds([]));

    [Fact]
    public void ALineIsStraightWhereTheCardsShareEnoughOfASide()
    {
        // The demo's web above its api.
        var line = new MapLine(new(170, 0, 280, 80), new(170, 230, 280, 80), 4);
        Assert.False(line.Across);
        Assert.Equal(new MapPoint(310, 84), line.From);
        Assert.Equal(new MapPoint(310, 230), line.To);
        Assert.Equal([new MapPoint(310, 223), new MapPoint(310, 84)], line.Corners());

        // Its api above its postgres, which stands further to the left: down the middle of what they share.
        line = new MapLine(new(170, 230, 280, 80), new(0, 460, 280, 113), 4);
        Assert.Equal((225, 225), (line.From.X, line.To.X));
    }

    [Fact]
    public void ALineBendsMidwayBetweenCardsThatDoNotFaceEachOther()
    {
        var line = new MapLine(new(0, 0, 280, 80), new(600, 300, 280, 80), 4);
        Assert.True(line.Across);
        Assert.Equal(440, line.Bend);
        // The ends slide toward one another, a quarter of the side away from its corners.
        Assert.Equal(new MapPoint(284, 60), line.From);
        Assert.Equal(new MapPoint(600, 320), line.To);
        Assert.Equal([new MapPoint(593, 320), new MapPoint(440, 320), new MapPoint(440, 60), new MapPoint(284, 60)], line.Corners());
    }

    [Theory]
    [InlineData(600, 0, 1, 0)]
    [InlineData(-600, 0, -1, 0)]
    [InlineData(0, 400, 0, 1)]
    [InlineData(0, -400, 0, -1)]
    public void AnArrowPointsAtTheCardThatIsUsed(double x, double y, double dx, double dy)
    {
        var line = new MapLine(new(0, 0, 280, 80), new(x, y, 280, 80), 4);
        Assert.Equal(new MapPoint(dx, dy), line.Direction);
        var (tip, left, right) = line.Arrow(1);
        Assert.Equal(line.To, tip);
        var foot = new MapPoint((left.X + right.X) / 2, (left.Y + right.Y) / 2);
        Assert.Equal(new MapPoint(tip.X - dx * 7, tip.Y - dy * 7), foot);
    }
}
