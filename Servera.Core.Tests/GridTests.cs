using Servera.Core.Data;

namespace Servera.Core.Tests;

/// <summary>Where the columns and rows of a grid stand, and where the pointer and the keys lead in it.</summary>
public class GridTests
{
    [Fact]
    public void GivesTheRoomThatIsLeftToTheColumnsThatWereCut()
    {
        // The dashboard's own cases.
        Assert.Equal([80, 200], GridLayout.Fit([80, 200], 1000));
        Assert.Equal([80, 900], GridLayout.Fit([80, 900], 1000));
        Assert.Equal([80, 920], GridLayout.Fit([80, 2000], 1000));
        Assert.Equal([400, 400, 400], GridLayout.Fit([2000, 400, 2000], 1200));
        // It scrolls sideways instead.
        Assert.Equal([80, 320], GridLayout.Fit([80, 2000], 300));
        Assert.Empty(GridLayout.Fit([], 300));
    }

    [Fact]
    public void AColumnIsAsWideAsItsNameOrItsLongestValue()
    {
        Assert.Equal(72, GridLayout.Natural(20, 2, 7.8));
        Assert.Equal(144, GridLayout.Natural(100, 4, 7.8));
        Assert.Equal(180, GridLayout.Natural(100, 20, 7.8));
    }

    private static readonly GridColumn[] Columns = [new("id"), new("name"), new("note")];

    [Fact]
    public void KeepsTheWidthsSomebodyGave()
    {
        var own = new Dictionary<string, double> { ["name"] = 700 };
        Assert.Equal([100, 700, 320], GridLayout.Of(Columns, [100, 100, 500], own, 1000, wide: true, 8).Widths);
        // The others share what it leaves.
        Assert.Equal([100, 700, 400], GridLayout.Of(Columns, [100, 100, 500], own, 1256, wide: true, 8).Widths);
        Assert.Equal([100, 100, 500], GridLayout.Of(Columns, [100, 100, 500], new Dictionary<string, double>(), 1000, wide: true, 8).Widths);
        // On a narrow page the first column leaves room for the others, unless somebody wants it wide.
        Assert.Equal(148, GridLayout.Of(Columns, [300, 100, 100], new Dictionary<string, double>(), 400, wide: false, 8).Widths[0]);
        Assert.Equal(160, GridLayout.Of(Columns, [300, 100, 100], new Dictionary<string, double>(), 400, wide: false, 10).Widths[0]);
        Assert.Equal(320, GridLayout.Of(Columns, [500, 100, 100], new Dictionary<string, double>(), 400, wide: true, 8).Widths[0]);
        Assert.Equal(500, GridLayout.Of(Columns, [300, 100, 100], new Dictionary<string, double> { ["id"] = 500 }, 400, wide: false, 8).Widths[0]);
    }

    // The gutter to 36, the first column to 136, the others to 336 and 436.
    private static readonly GridLayout Layout = new([100, 200, 100]);

    [Fact]
    public void TheFirstColumnStaysWhileTheOthersPassUnderIt()
    {
        Assert.Equal([36, 136, 336], Layout.Lefts);
        Assert.Equal((436, 136), (Layout.Total, Layout.Frozen));
        Assert.Equal([1, 2], Layout.Seen(0, 400));
        Assert.Equal([1], Layout.Seen(0, 336));
        Assert.Equal([1, 2], Layout.Seen(199, 400));
        Assert.Equal([2], Layout.Seen(200, 400));
        Assert.Equal((0, 136), (Layout.Left(0, 50), Layout.Right(0, 50)));
        Assert.Equal((86, 286), (Layout.Left(1, 50), Layout.Right(1, 50)));
        Assert.Equal([0, 0, 1, 2, null], new double[] { 0, 135, 136, 286, 386 }.Select(at => Layout.Column(at, 50)));
        Assert.Null(new GridLayout([]).Column(3, 0));
    }

    [Fact]
    public void KnowsWhatIsUnderAPoint()
    {
        GridHit Hit(double x, double y, double left = 0, double top = 0) => Layout.Hit(x, y, left, top, 10);
        Assert.Equal(new(GridPart.Name, Col: 1), Hit(200, 10));
        Assert.Equal(new(GridPart.Edge, Col: 0), Hit(139, 10));
        Assert.Equal(new(GridPart.Edge, Col: 1), Hit(332, 10));
        Assert.Equal(new(GridPart.Name, Col: 1), Hit(331, 10));
        // An end that has passed under the first column is not there.
        Assert.Equal(new(GridPart.Name, Col: 0), Hit(116, 10, left: 220));
        Assert.Equal(default, Hit(500, 10));
        Assert.Equal(new(GridPart.Opener, 0, 0), Hit(35, 40));
        Assert.Equal(new(GridPart.Cell, 0, 0), Hit(36, 75));
        Assert.Equal(new(GridPart.Cell, 1, 1), Hit(200, 76));
        Assert.Equal(new(GridPart.Cell, 3, 2), Hit(300, 76, left: 50, top: 72));
        // Beside the last column it is still that row, and below the last row nothing.
        Assert.Equal(new(GridPart.Cell, 9, 2), Hit(700, 40 + 9 * 36));
        Assert.Equal(default, Hit(200, 40 + 10 * 36));
        Assert.Equal(default, new GridLayout([]).Hit(50, 50, 0, 0, 10));
    }

    [Fact]
    public void OnlyTheRowsInViewAreThere()
    {
        Assert.Equal((0, 10), Layout.Rows(0, 400, 1000));
        Assert.Equal((2, 13), Layout.Rows(90, 400, 1000));
        Assert.Equal((0, 15), Layout.Rows(90, 400, 1000, ahead: 2));
        Assert.Equal((998, 1000), Layout.Rows(998 * 36, 400, 1000));
        Assert.Equal((0, 0), Layout.Rows(0, 400, 0));
        Assert.Equal((3, 3), Layout.Rows(5000, 400, 3));
        // With larger letters the rows are higher, and so are the names above them.
        Assert.Equal((1, 5), (Layout with { Row = 100 }).Rows(100, 504, 1000));
        Assert.Equal(104, (Layout with { Row = 100 }).Head);
    }

    [Fact]
    public void GoesNoFartherThanACellNeeds()
    {
        // Ten rows are in the window.
        (double, double) To(int row, int col, double x = 0, double y = 0) => Layout.Reveal(row, col, x, y, 300, 400);
        Assert.Equal((0, 0), To(9, 0));
        Assert.Equal((0, 36), To(10, 0));
        Assert.Equal((0, 72), To(2, 0, y: 100));
        // The first column is always there: the window goes back to the start for it.
        Assert.Equal((0, 0), To(0, 0, x: 90));
        Assert.Equal((156, 0), To(0, 2));
        Assert.Equal((200, 0), To(0, 2, x: 250));
        // One that has no room begins in it.
        Assert.Equal((0, 0), To(0, 1));
        Assert.Equal((0, 0), Layout.Reveal(0, 1, 40, 0, 300, 400));
        // A window that shows not even a row shows its start.
        Assert.Equal((0, 180), Layout.Reveal(5, 0, 0, 0, 300, 30));
    }

    private static GridSpot Move(GridSpot? spot, GridMove move, bool further = false) => GridHand.Move(spot, move, further, 100, 5, top: 30, screen: 10);

    [Theory]
    [InlineData(GridMove.Down, 6, 2)]
    [InlineData(GridMove.Up, 4, 2)]
    [InlineData(GridMove.Left, 5, 1)]
    [InlineData(GridMove.Right, 5, 3)]
    [InlineData(GridMove.Top, 0, 2)]
    [InlineData(GridMove.Bottom, 99, 2)]
    [InlineData(GridMove.Start, 5, 0)]
    [InlineData(GridMove.End, 5, 4)]
    [InlineData(GridMove.PageDown, 15, 2)]
    [InlineData(GridMove.PageUp, 0, 2)]
    public void AKeyLeadsToAnotherCell(GridMove move, int row, int col) => Assert.Equal(new GridSpot(row, col), Move(new(5, 2), move));

    [Fact]
    public void TheFirstKeyChoosesWhereTheWindowStands()
    {
        foreach (var move in new[] { GridMove.Down, GridMove.Up, GridMove.Right, GridMove.Left }) Assert.Equal(new GridSpot(30, 0), Move(null, move));
        Assert.Equal(new GridSpot(2, 0), GridHand.Move(null, GridMove.Down, false, 3, 5, top: 30, screen: 10));
    }

    [Fact]
    public void ShiftTakesWholeRowsAlong()
    {
        var spot = Move(Move(new(5, 2), GridMove.Down, further: true), GridMove.Down, further: true);
        Assert.Equal(new GridSpot(5, 2, 7), spot);
        Assert.Equal((5, 7, true, true, false), (spot.First, spot.Last, spot.Whole, spot.Holds(7), spot.Holds(8)));
        // Upwards from there it goes past where it began.
        spot = Move(spot, GridMove.PageUp, further: true);
        Assert.Equal((0, 5, 5), (spot.First, spot.Last, spot.Row));
        Assert.Equal(new GridSpot(1, 2), Move(spot, GridMove.Down));
        Assert.Equal(new GridSpot(5, 3), Move(spot, GridMove.Right));
        Assert.False(new GridSpot(5, 2).Holds(5));
    }
}
