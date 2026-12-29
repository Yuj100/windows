namespace Servera.Core.Map;

/// <summary>
/// The eye on the map. It moves frame by frame rather than by an animation, so a hand can take over at any moment from
/// exactly what is seen. It has no clock of its own: whoever draws asks it before each frame (<see cref="Tick"/>).
///
/// Text is laid out for the size it is seen at. While the scale changes it is laid out again every few hundredths of it,
/// and stretched by the little in between.
/// </summary>
public sealed class MapEye
{
    /// <summary>How long the scale stays the same before everything is laid out for it.</summary>
    private const double Rest = 0.09;
    private const double Slowing = 0.5;

    public MapCamera Camera { get; private set; } = new(0, 0, 1);
    /// <summary>The scale the cards are laid out for: the camera's, whenever it rests.</summary>
    public double Drawn { get; private set; } = 1;
    /// <summary>It has been pointed at something: before that there is nothing to show.</summary>
    public bool Ready { get; private set; }
    /// <summary>Less motion was asked for: it is there at once.</summary>
    public bool Still { get; set; }
    public double Width { get; private set; }
    public double Height { get; private set; }
    public MapRoom Room { get; private set; }
    /// <summary>What there is to see, in the world's units.</summary>
    public MapBox Bounds { get; set; }

    /// <summary>Where the last fit put it: while it is still there, nobody has looked around.</summary>
    private MapCamera? _fitted;
    private Glide? _glide;
    private Run? _run;
    private double? _scaledAt;
    private double? _refitAt;

    private readonly record struct Glide(MapCamera From, MapCamera To, double Start, double Seconds);
    private readonly record struct Run(MapPoint From, double VX, double VY, double Start);

    private MapCamera Goal => _glide?.To ?? Camera;

    /// <summary>The next frame, seen at <paramref name="now"/> (seconds). Whether there is more to come after it.</summary>
    public bool Tick(double now)
    {
        if (_refitAt <= now) { _refitAt = null; ShowAll(0.28, now); }
        if (_glide is { } glide)
        {
            var t = Math.Clamp((now - glide.Start) / glide.Seconds, 0, 1);
            Set(t >= 1 ? glide.To : glide.From.Towards(glide.To, Curve.OutSoft.At(t)), now, free: true);
            if (t >= 1) { _glide = null; Settle(); }
        }
        else if (_run is { } run)
        {
            var left = Math.Exp(-Math.Max(now - run.Start, 0) / Slowing);
            var share = Slowing * (1 - left);
            var next = Camera with { X = run.From.X + run.VX * share, Y = run.From.Y + run.VY * share };
            Set(next, now);
            if (Hypot(run.VX, run.VY) * left <= 8 || Camera != next) _run = null;
        }
        if (_scaledAt is { } at && now - at >= Rest) Settle();
        return _glide != null || _run != null || _scaledAt != null || _refitAt != null;
    }

    /// <summary>
    /// The window's size, and what its bars cover. A window a fifth larger or smaller shows everything again; a smaller
    /// change does while nobody has looked around.
    /// </summary>
    public void See(double width, double height, MapRoom room, double now)
    {
        if (width <= 0 || height <= 0) return;
        double wasWidth = Width, wasHeight = Height;
        var same = wasWidth == width && wasHeight == height && Room == room;
        (Width, Height, Room) = (width, height, room);
        if (!Ready) { ShowAll(0, now); Ready = true; return; }
        if (same) return;
        if (_fitted == Goal) { ShowAll(0, now); return; }
        // What was in the middle stays there.
        Set(Camera with { X = Camera.X + (width - wasWidth) / 2, Y = Camera.Y + (height - wasHeight) / 2 }, now);
        if (Math.Abs(width / wasWidth - 1) > 0.2 || Math.Abs(height / wasHeight - 1) > 0.2) _refitAt = now + 0.15;
    }

    public void ShowAll(double seconds, double now)
    {
        var target = MapCamera.Fitting(Bounds, Width, Height, Room);
        _fitted = target;
        GlideTo(target, seconds, now);
    }

    public void ZoomBy(double factor, double now) => ZoomTo(Goal.Scale * factor, new(Width / 2, Height / 2), 0.22, now);

    public void ZoomTo(double scale, MapPoint about, double seconds, double now) => GlideTo(Camera.Zoomed(scale, about), seconds, now);

    /// <summary>A notch of a wheel: it goes on to where the notches before it were leading.</summary>
    public void Slide(double dx, double dy, double seconds, double now)
    {
        var goal = Goal;
        GlideTo(Kept(goal with { X = goal.X + dx, Y = goal.Y + dy }), seconds, now);
    }

    /// <summary>Brings a card out from under the bars and the window's edges, by the shortest way.</summary>
    public void Reveal(MapBox card, double seconds, double now)
    {
        var at = Goal.Screen(card);
        double dx = Into(at.X, at.Right, Room.Left, Width - Room.Right), dy = Into(at.Y, at.Bottom, Room.Top, Height - Room.Bottom);
        if (dx != 0 || dy != 0) Slide(dx, dy, seconds, now);

        // Of one that is larger than the room its beginning is seen.
        static double Into(double from, double to, double start, double end) => from < start ? start - from : to > end ? Math.Max(start - from, end - to) : 0;
    }

    /// <summary>The same for coming closer, about a point of the screen.</summary>
    public void SlideCloser(double factor, MapPoint about, double seconds, double now) => ZoomTo(Goal.Scale * factor, about, seconds, now);

    /// <summary>A finger on the glass, or the pointer pressed: whatever moves stops there.</summary>
    public void Hold()
    {
        if (_glide == null && _run == null) return;
        (_glide, _run) = (null, null);
        Settle();
    }

    /// <summary>Stands still for someone who has to know where a card is. What was about to be shown anew is shown before that.</summary>
    public void Stand(double now)
    {
        if (_refitAt != null) { _refitAt = null; ShowAll(0, now); }
        Hold();
    }

    public void Pan(double dx, double dy, double now)
    {
        Hold();
        Set(Camera with { X = Camera.X + dx, Y = Camera.Y + dy }, now);
    }

    public void Pinch(double factor, MapPoint about, double now)
    {
        Hold();
        Set(Camera.Zoomed(Camera.Scale * factor, about), now);
    }

    /// <summary>Let go in motion, in units a second: it runs on and slows down as a page does.</summary>
    public void Fling(double vx, double vy, double now)
    {
        if (Still || Hypot(vx, vy) <= 60) return;
        _run = new(new(Camera.X, Camera.Y), vx, vy, now);
    }

    private void GlideTo(MapCamera target, double seconds, double now)
    {
        _run = null;
        if (seconds <= 0 || Still || !Ready || Camera == target)
        {
            _glide = null;
            Set(target, now, free: true);
            Settle();
            return;
        }
        _glide = new(Camera, target, now, seconds);
    }

    /// <param name="free">For a move that knows where it goes; a hand cannot push everything out of the window.</param>
    private void Set(MapCamera next, double now, bool free = false)
    {
        if (!free) next = Kept(next);
        if (next == Camera) return;
        var scaled = next.Scale != Camera.Scale;
        Camera = next;
        if (!scaled) return;
        if (Math.Abs(Math.Log(next.Scale / Drawn)) > 0.04 || CardSizes.DistanceAt(next.Scale) != CardSizes.DistanceAt(Drawn)) Drawn = next.Scale;
        _scaledAt = now;
    }

    /// <summary>With some of the map left in the window.</summary>
    private MapCamera Kept(MapCamera next)
    {
        if (Bounds.Width <= 0) return next;
        const double edge = 72;
        var seen = next.Screen(Bounds);
        return next with
        {
            X = next.X + Math.Max(0, edge - seen.Right) - Math.Max(0, seen.X - (Width - edge)),
            Y = next.Y + Math.Max(0, Room.Top + 8 - seen.Bottom) - Math.Max(0, seen.Y - (Height - Room.Bottom - 8)),
        };
    }

    private void Settle()
    {
        _scaledAt = null;
        Drawn = Camera.Scale;
    }

    private static double Hypot(double x, double y) => Math.Sqrt(x * x + y * y);
}
