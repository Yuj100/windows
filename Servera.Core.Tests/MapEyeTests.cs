using Servera.Core.Map;

namespace Servera.Core.Tests;

public class MapEyeTests
{
    private static readonly MapRoom Room = new(24, 88, 24, 92);

    private static MapEye Eye(double width = 1200, double height = 800)
    {
        var eye = new MapEye { Bounds = new(0, 0, 2000, 1000) };
        eye.See(width, height, Room, 0);
        return eye;
    }

    /// <summary>Frame after frame, until nothing moves any more.</summary>
    private static double Run(MapEye eye, double from)
    {
        var now = from;
        while (eye.Tick(now)) { now += 1 / 144.0; Assert.True(now < from + 10, "it never rests"); }
        return now;
    }

    [Fact]
    public void ItBeginsWithAllThereIs()
    {
        var eye = Eye();
        Assert.True(eye.Ready);
        var seen = eye.Camera.Screen(eye.Bounds);
        Assert.Equal(24, seen.X, 6);
        Assert.Equal(1176, seen.Right, 6);
        Assert.Equal((88 + 708) / 2.0, seen.MidY, 6);
        // A small project is not blown up.
        Assert.Equal(1, MapCamera.Fitting(new(0, 0, 280, 80), 1200, 800, Room).Scale);
        Assert.Equal(new MapCamera(600, 398, 1), MapCamera.Fitting(default, 1200, 800, Room));
    }

    [Fact]
    public void WhatIsUnderThePointerStaysThereWhileItComesCloser()
    {
        var eye = Eye();
        var at = new MapPoint(300, 500);
        var under = eye.Camera.World(at);
        foreach (var factor in new[] { 1.1, 1.3, 0.8 })
        {
            eye.Pinch(factor, at, 1);
            var now = eye.Camera.World(at);
            Assert.Equal(under.X, now.X, 6);
            Assert.Equal(under.Y, now.Y, 6);
        }
        eye.Pinch(1000, at, 1);
        Assert.Equal(MapCamera.Largest, eye.Camera.Scale);
        eye.Pinch(0.00001, at, 1);
        Assert.Equal(MapCamera.Smallest, eye.Camera.Scale);
    }

    [Fact]
    public void AHandCannotPushEverythingOutOfTheWindow()
    {
        var eye = Eye();
        eye.Pan(-100_000, -100_000, 1);
        var seen = eye.Camera.Screen(eye.Bounds);
        Assert.Equal(72, seen.Right, 6);
        Assert.Equal(96, seen.Bottom, 6);
        eye.Pan(200_000, 200_000, 1);
        seen = eye.Camera.Screen(eye.Bounds);
        Assert.Equal(1200 - 72, seen.X, 6);
        Assert.Equal(800 - 100, seen.Y, 6);
    }

    [Fact]
    public void LetGoInMotionItRunsOnAndComesToRest()
    {
        var eye = Eye();
        eye.ZoomTo(1, new(600, 400), 0, 0);
        var from = eye.Camera.X;
        eye.Fling(-1000, 0, 1);
        Run(eye, 1);
        // Half a second of its speed, less the little that is left when it stops.
        Assert.InRange(from - eye.Camera.X, 480, 500);
        Assert.False(eye.Tick(20));

        from = eye.Camera.X;
        eye.Fling(-1000, 0, 21);
        eye.Tick(21.1);
        eye.Hold();
        var held = eye.Camera;
        Assert.NotEqual(from, held.X);
        Assert.False(eye.Tick(21.5));
        Assert.Equal(held, eye.Camera);
    }

    [Fact]
    public void NotchesOfAWheelAddUp()
    {
        var eye = Eye();
        eye.ZoomTo(1, new(600, 400), 0, 0);
        var from = eye.Camera.Y;
        eye.Slide(0, -96, 0.16, 1);
        eye.Tick(1.05);
        eye.Slide(0, -96, 0.16, 1.05);
        Run(eye, 1.05);
        Assert.Equal(from - 192, eye.Camera.Y, 6);

        var scale = eye.Camera.Scale;
        eye.SlideCloser(1.2, new(600, 400), 0.16, 5);
        eye.Tick(5.05);
        eye.SlideCloser(1.2, new(600, 400), 0.16, 5.05);
        Run(eye, 5.05);
        Assert.Equal(scale * 1.44, eye.Camera.Scale, 6);
    }

    [Fact]
    public void TextIsLaidOutAgainEveryFewHundredthsAndExactlyAtRest()
    {
        var eye = Eye();
        eye.ZoomTo(1, new(600, 400), 0, 0);
        Assert.Equal(1, eye.Drawn);
        eye.Pinch(1.02, new(600, 400), 1);
        Assert.Equal(1, eye.Drawn);
        eye.Pinch(1.03, new(600, 400), 1.01);
        Assert.Equal(eye.Camera.Scale, eye.Drawn);
        eye.Pinch(1.02, new(600, 400), 1.02);
        Assert.NotEqual(eye.Camera.Scale, eye.Drawn);
        Assert.True(eye.Tick(1.05));
        Assert.False(eye.Tick(1.12));
        Assert.Equal(eye.Camera.Scale, eye.Drawn);
    }

    [Fact]
    public void ALargerWindowShowsEverythingAgainWhileNobodyHasLookedAround()
    {
        var eye = Eye();
        eye.See(1250, 800, Room, 1);
        Assert.Equal(MapCamera.Fitting(eye.Bounds, 1250, 800, Room), eye.Camera);

        // Once someone has, what was in the middle stays there.
        eye.Pan(50, 20, 2);
        var middle = eye.Camera.World(new(625, 400));
        eye.See(1300, 820, Room, 3);
        var now = eye.Camera.World(new(650, 410));
        Assert.Equal(middle.X, now.X, 6);
        Assert.Equal(middle.Y, now.Y, 6);
        Assert.False(eye.Tick(3.2));

        // A window a fifth larger is another window.
        eye.See(1900, 1000, Room, 4);
        Run(eye, 4);
        Assert.Equal(MapCamera.Fitting(eye.Bounds, 1900, 1000, Room), eye.Camera);
    }

    /// <summary>A page goes back into its card in a window that has another size now: the card has to be where it will stay.</summary>
    [Fact]
    public void WhoAsksWhereACardIsGetsTheMapAsItWillStand()
    {
        var eye = Eye();
        eye.Pan(300, 120, 1);
        eye.See(700, 500, Room, 2);
        eye.Stand(2);
        var stands = eye.Camera;
        Assert.Equal(MapCamera.Fitting(eye.Bounds, 700, 500, Room), stands);
        Assert.False(eye.Tick(2.2));
        Assert.Equal(stands, eye.Camera);

        // With nothing due it only stops.
        eye.ZoomTo(1.5, new(350, 250), 0.3, 3);
        eye.Tick(3.1);
        var there = eye.Camera;
        eye.Stand(3.1);
        Assert.False(eye.Tick(3.3));
        Assert.Equal(there, eye.Camera);
    }

    [Fact]
    public void WithLessMotionItIsThereAtOnce()
    {
        var eye = Eye();
        eye.Still = true;
        eye.ZoomTo(1.5, new(600, 400), 0.3, 1);
        Assert.Equal(1.5, eye.Camera.Scale);
        eye.Fling(1000, 0, 1);
        Assert.False(eye.Tick(1.1));
    }

    [Fact]
    public void ComingCloserGoesStraightAtWhatIsLookedAt()
    {
        MapCamera from = new(10, 20, 0.4), to = from.Zoomed(1.6, new(300, 200));
        var fixedPoint = from.World(new(300, 200));
        foreach (var t in new[] { 0.1, 0.5, 0.9 })
        {
            var box = from.Towards(to, t).Screen(new(fixedPoint.X, fixedPoint.Y, 0, 0));
            Assert.Equal(300, box.X, 6);
            Assert.Equal(200, box.Y, 6);
        }
    }

    [Theory]
    [InlineData(1.75, MapDistance.Near)]
    [InlineData(0.8, MapDistance.Near)]
    [InlineData(0.79, MapDistance.Middle)]
    [InlineData(0.54, MapDistance.Far)]
    [InlineData(0.29, MapDistance.Names)]
    [InlineData(0.21, MapDistance.Away)]
    public void TextNeverGetsTooSmallToRead(double scale, MapDistance distance)
    {
        var sizes = new CardSizes(scale);
        Assert.Equal(distance, sizes.Distance);
        Assert.True(sizes.Name * scale >= 10.99, $"a name of {sizes.Name * scale}");
        Assert.True(sizes.Line * scale >= 11.99 || distance < MapDistance.Middle, $"a line of {sizes.Line * scale}");
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(0.25, 0.7649)]
    [InlineData(0.5, 0.9614)]
    public void TheCurveIsTheDashboards(double t, double value) => Assert.Equal(value, Curve.OutSoft.At(t), 4);

    [Fact]
    public void ACardTheKeysAreOnComesOutFromUnderTheBar()
    {
        var eye = Eye();
        eye.ZoomTo(1, new(0, 0), 0, 0);
        var now = Run(eye, 0);
        var was = eye.Camera;
        // One that is in sight stays where it is.
        eye.Reveal(new((100 - was.X), (200 - was.Y), 280, 80), 0.2, now);
        now = Run(eye, now);
        Assert.Equal(was, eye.Camera);
        eye.Reveal(new(1500, 900, 280, 80), 0.2, now);
        now = Run(eye, now);
        var seen = eye.Camera.Screen(new(1500, 900, 280, 80));
        Assert.Equal((1176, 708), (Math.Round(seen.Right, 6), Math.Round(seen.Bottom, 6)));
        eye.Reveal(new(0, 0, 280, 80), 0.2, now);
        Run(eye, now);
        seen = eye.Camera.Screen(new(0, 0, 280, 80));
        Assert.Equal((24, 88), (Math.Round(seen.X, 6), Math.Round(seen.Y, 6)));
    }
}
