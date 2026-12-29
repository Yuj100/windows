namespace Servera.Core.Frame;

/// <summary>A place on the screens, in their points. These are counted from the main screen's corner: on one to its left they are below zero.</summary>
public sealed record Spot(int X, int Y, int Width, int Height)
{
    /// <summary>How wide and how high the piece is that both have.</summary>
    public (int Width, int Height) Shared(Spot other) =>
        (Math.Max(0, Math.Min(X + Width, other.X + other.Width) - Math.Max(X, other.X)), Math.Max(0, Math.Min(Y + Height, other.Y + other.Height) - Math.Max(Y, other.Y)));

    /// <summary>As near to where it is as all of it has room, and no larger than that.</summary>
    public Spot Inside(Spot room)
    {
        int width = Math.Min(Width, room.Width), height = Math.Min(Height, room.Height);
        return new(Math.Clamp(X, room.X, room.X + room.Width - width), Math.Clamp(Y, room.Y, room.Y + room.Height - height), width, height);
    }
}

/// <param name="Room">What the taskbar leaves of it.</param>
/// <param name="Scale">1.5 is 150%.</param>
public sealed record Screen(Spot Room, double Scale);

/// <summary>Where a window is, so that it comes back there.</summary>
/// <param name="On">The screen that most of it is on.</param>
/// <param name="Fills">It fills that screen. Its own place is then the one it goes back to from there.</param>
public sealed record WindowSpot(Spot At, Screen On, bool Fills = false)
{
    /// <summary>The Mac app's first window.</summary>
    private const double FirstWidth = 1440, FirstHeight = 900;

    /// <summary>
    /// Where a window opens. On a screen that is still there as it was, that is where it was, even if it hung over the edge, as
    /// long as its title bar can be taken there. If not, all of it is on the screen it would lie on most, as large as it was to
    /// the eye.
    /// </summary>
    /// <param name="was">Where the last one was, or null before the first.</param>
    /// <param name="screens">Those there are, the main one first.</param>
    public static WindowSpot Again(WindowSpot? was, IReadOnlyList<Screen> screens)
    {
        if (was is not { At: { Width: > 0, Height: > 0 } at, On: { Scale: > 0, Room: not null } on }) return First(screens[0]);
        if (screens.Contains(on)) return was.InReach(screens) ? was : was.To(on);
        return was.To(screens.MaxBy(screen => { var (width, height) = at.Shared(screen.Room); return (long)width * height; })!);
    }

    /// <summary>At least half as high as it is, the title bar lies on a screen: it can have been on another one that is gone.</summary>
    private bool InReach(IReadOnlyList<Screen> screens)
    {
        var bar = At with { Height = (int)(BarRoom.Line * On.Scale) };
        return screens.Any(screen => bar.Shared(screen.Room) is { Width: > 0 } part && part.Height >= bar.Height / 2);
    }

    /// <summary>It fills this screen now, which can be another one than the one its place is on.</summary>
    public WindowSpot Filling(Screen screen) => (screen == On ? this : To(screen)) with { Fills = true };

    private WindowSpot To(Screen screen)
    {
        var larger = screen.Scale / On.Scale;
        var at = At with { Width = (int)Math.Round(At.Width * larger), Height = (int)Math.Round(At.Height * larger) };
        return this with { At = at.Inside(screen.Room), On = screen };
    }

    /// <summary>In the middle of the screen, with a little of it around.</summary>
    private static WindowSpot First(Screen screen)
    {
        var room = screen.Room;
        int width = (int)Math.Min(FirstWidth * screen.Scale, room.Width * 0.9), height = (int)Math.Min(FirstHeight * screen.Scale, room.Height * 0.9);
        return new(new(room.X + (room.Width - width) / 2, room.Y + (room.Height - height) / 2, width, height), screen);
    }
}
