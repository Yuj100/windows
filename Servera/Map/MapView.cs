using System.Diagnostics;
using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Servera.Core.Map;
using Servera.Look;
using Windows.System;
using Windows.UI.ViewManagement;

namespace Servera.Map;

/// <summary>
/// A project's map in the window. It draws a frame only while something moves, and then one for each of the screen's.
/// </summary>
internal sealed partial class MapView : UserControl
{
    private readonly MapScene _scene;
    private readonly MapEye _eye = new();
    private readonly CanvasSwapChainPanel _panel = new();
    private readonly double? _scaling;
    private MapPainter? _painter;
    private bool _dark;
    private bool _runs;
    private Guid? _near;
    private Press? _press;
    private (MapPoint At, double Time)? _ground;

    /// <summary>The pointer pressed on the map, and the ways it went last.</summary>
    private sealed class Press(uint id, MapPoint at)
    {
        public uint Id { get; } = id;
        public MapPoint Start { get; } = at;
        public MapPoint Last { get; set; } = at;
        public bool Moved { get; set; }
        public Queue<(double Time, MapPoint At)> Trail { get; } = [];
    }

    /// <param name="scaling">Draws as at this scaling instead of the screen's.</param>
    public MapView(MapScene scene, bool dark, double? scaling = null)
    {
        (_scene, _dark, _scaling) = (scene, dark, scaling);
        _eye.Bounds = scene.Bounds;
        _eye.Still = !new UISettings().AnimationsEnabled;
        Content = _panel;
        IsTabStop = true;
        UseSystemFocusVisuals = false;
        ManipulationMode = ManipulationModes.TranslateX | ManipulationModes.TranslateY | ManipulationModes.Scale;
        AddKeys();
        SizeChanged += (_, _) => Fit();
        this.OnScale(_ => Fit());
        Loaded += (_, _) => Focus(FocusState.Programmatic);
        Unloaded += (_, _) => Leave();
    }

    public bool Dark
    {
        set { if (_dark != value) { _dark = value; Forget(); Wake(); } }
    }

    /// <summary>What the bar and the pills cover of a window so wide.</summary>
    public required Func<double, MapRoom> Room { get; init; }

    internal static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    // MARK: Drawing

    private float Dpi => (float)(96 * (_scaling ?? XamlRoot?.RasterizationScale ?? 1));

    /// <summary>One of the map's own units is this many of the window's: 1, but where another scaling was asked for.</summary>
    private double Unit => _scaling is { } scaling ? scaling / XamlRoot.RasterizationScale : 1;

    private void Fit()
    {
        if (XamlRoot == null || ActualWidth < 1 || ActualHeight < 1) return;
        double width = ActualWidth / Unit, height = ActualHeight / Unit;
        try
        {
            if (_panel.SwapChain is { } chain && chain.Dpi == Dpi) chain.ResizeBuffers((float)width, (float)height);
            else
            {
                Forget();
                _panel.SwapChain?.Dispose();
                _panel.SwapChain = new CanvasSwapChain(CanvasDevice.GetSharedDevice(), (float)width, (float)height, Dpi);
            }
        }
        catch (Exception e) when (Lost(e)) { return; }
        if (_scaling != null) _panel.SwapChain.TransformMatrix = Matrix3x2.CreateScale((float)(1 / XamlRoot.RasterizationScale));
        _eye.See(width, height, Room(ActualWidth), Now);
        // The new size is not seen before it is drawn.
        Draw(Now, moving: false);
        Wake();
    }

    /// <summary>Draws before each of the screen's frames from now on, until nothing moves any more.</summary>
    private void Wake()
    {
        if (_runs) return;
        _runs = true;
        CompositionTarget.Rendering += Frame;
    }

    private void Frame(object? sender, object e)
    {
        var now = Now;
        Step(now);
        var more = _eye.Tick(now);
        more |= Draw(now, more);
        // The lines of the card that is pointed at run for as long as it is.
        if (more || (_near != null && !_eye.Still) || Steps) return;
        CompositionTarget.Rendering -= Frame;
        _runs = false;
    }

    /// <returns>Whether something was left for the next frame.</returns>
    private bool Draw(double now, bool moving)
    {
        if (_panel.SwapChain is not { } chain || !_eye.Ready) return false;
        try
        {
            _painter ??= new MapPainter(chain.Device, _scene, _dark, chain.Dpi);
            bool behind;
            using (var to = chain.CreateDrawingSession(Colors.Transparent)) behind = _painter.Draw(to, _eye, _near, _eye.Still ? 0 : now, moving);
            Drawn(now);
            chain.Present();
            return behind;
        }
        catch (Exception e) when (Lost(e)) { return false; }
    }

    /// <summary>The graphics chip went away, with a new driver or a sleep: everything is made again on the next one.</summary>
    private bool Lost(Exception e)
    {
        if (_panel.SwapChain is not { } chain || !chain.Device.IsDeviceLost(e.HResult)) return false;
        Forget();
        _panel.SwapChain = null;
        DispatcherQueue.TryEnqueue(Fit);
        return true;
    }

    private void Forget()
    {
        _painter?.Dispose();
        _painter = null;
    }

    private void Leave()
    {
        if (_runs) CompositionTarget.Rendering -= Frame;
        _runs = false;
        Forget();
        _panel.RemoveFromVisualTree();
    }

    // What a measurement does before a frame, and what it notes after one (MapMeasure.cs).
    partial void Step(double now);
    partial void Drawn(double began);
#if !(DEBUG || MEASURE)
    private const bool Steps = false;
#endif

    // MARK: The pointer

    private MapPoint At(PointerRoutedEventArgs e)
    {
        var p = e.GetCurrentPoint(this).Position;
        return new(p.X / Unit, p.Y / Unit);
    }

    protected override void OnPointerPressed(PointerRoutedEventArgs e)
    {
        Focus(FocusState.Pointer);
        _eye.Hold();
        if (e.Pointer.PointerDeviceType == PointerDeviceType.Touch || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _press = new(e.Pointer.PointerId, At(e));
        CapturePointer(e.Pointer);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerRoutedEventArgs e)
    {
        var at = At(e);
        if (_press is not { } press || press.Id != e.Pointer.PointerId) { Point(e.Pointer.PointerDeviceType == PointerDeviceType.Touch ? null : at); return; }
        if (!press.Moved && Distance(press.Start, at) > 4) press.Moved = true;
        if (!press.Moved) return;
        var now = Now;
        _eye.Pan(at.X - press.Last.X, at.Y - press.Last.Y, now);
        press.Last = at;
        press.Trail.Enqueue((now, at));
        while (press.Trail.Count > 2 && now - press.Trail.Peek().Time > 0.08) press.Trail.Dequeue();
        Wake();
    }

    protected override void OnPointerReleased(PointerRoutedEventArgs e)
    {
        if (_press is not { } press || press.Id != e.Pointer.PointerId) return;
        _press = null;
        ReleasePointerCapture(e.Pointer);
        var now = Now;
        var at = At(e);
        if (press.Moved)
        {
            // How fast it went when it was let go. A hand that rested first lets go of a map that stands.
            var (since, from) = press.Trail.Peek();
            if (now - press.Trail.Last().Time < 0.05 && now - since > 0.005) _eye.Fling((at.X - from.X) / (now - since), (at.Y - from.Y) / (now - since), now);
        }
        else if (_scene.Hit(_eye.Camera.World(at)) == null)
        {
            // Twice on the ground comes closer.
            if (_ground is { } was && now - was.Time < 0.5 && Distance(was.At, at) < 6) { _ground = null; _eye.ZoomTo(_eye.Camera.Scale * 1.6, at, 0.32, now); }
            else _ground = (at, now);
        }
        Wake();
    }

    protected override void OnPointerCaptureLost(PointerRoutedEventArgs e) => _press = null;

    protected override void OnPointerExited(PointerRoutedEventArgs e) => Point(null);

    /// <summary>A wheel or two fingers move the map; with Ctrl, or two fingers drawn apart, it comes closer.</summary>
    protected override void OnPointerWheelChanged(PointerRoutedEventArgs e)
    {
        var properties = e.GetCurrentPoint(this).Properties;
        double delta = properties.MouseWheelDelta, now = Now;
        // A wheel goes notch by notch, and each is a way of its own; what a touchpad sends is one already.
        var notch = delta % 120 == 0;
        if (e.KeyModifiers.HasFlag(VirtualKeyModifiers.Control))
        {
            var factor = Math.Exp(delta / 120 * 0.22);
            if (notch) _eye.SlideCloser(factor, At(e), 0.16, now); else _eye.Pinch(factor, At(e), now);
        }
        else
        {
            var way = delta * 0.8;
            var (dx, dy) = properties.IsHorizontalMouseWheel ? (-way, 0.0) : e.KeyModifiers.HasFlag(VirtualKeyModifiers.Shift) ? (way, 0.0) : (0.0, way);
            if (notch) _eye.Slide(dx, dy, 0.16, now); else _eye.Pan(dx, dy, now);
        }
        e.Handled = true;
        Wake();
    }

    /// <summary>Fingers: one moves the map and lets it run on, two come closer about the point between them.</summary>
    protected override void OnManipulationDelta(ManipulationDeltaRoutedEventArgs e)
    {
        if (e.PointerDeviceType != PointerDeviceType.Touch) return;
        var now = Now;
        if (e.Delta.Scale != 1) _eye.Pinch(e.Delta.Scale, new(e.Position.X / Unit, e.Position.Y / Unit), now);
        _eye.Pan(e.Delta.Translation.X / Unit, e.Delta.Translation.Y / Unit, now);
        Wake();
    }

    protected override void OnManipulationCompleted(ManipulationCompletedRoutedEventArgs e)
    {
        if (e.PointerDeviceType != PointerDeviceType.Touch) return;
        // It comes in units a thousandth of a second.
        _eye.Fling(e.Velocities.Linear.X * 1000 / Unit, e.Velocities.Linear.Y * 1000 / Unit, Now);
        Wake();
    }

    private void Point(MapPoint? at)
    {
        var near = at is { } p ? _scene.Hit(_eye.Camera.World(p))?.Face.Id : null;
        if (near == _near) return;
        _near = near;
        Wake();
    }

    private static double Distance(MapPoint a, MapPoint b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    // MARK: The keys

    private void AddKeys()
    {
        const VirtualKey plus = (VirtualKey)187, minus = (VirtualKey)189;
        foreach (var key in new[] { VirtualKey.Add, plus }) Key(key, now => _eye.ZoomBy(1.25, now));
        foreach (var key in new[] { VirtualKey.Subtract, minus }) Key(key, now => _eye.ZoomBy(1 / 1.25, now));
        foreach (var key in new[] { VirtualKey.Number0, VirtualKey.NumberPad0 }) Key(key, now => _eye.ZoomTo(1, new(_eye.Width / 2, _eye.Height / 2), 0.22, now));
        KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;

        void Key(VirtualKey key, Action<double> zoom)
        {
            var accelerator = new KeyboardAccelerator { Key = key, Modifiers = VirtualKeyModifiers.Control };
            accelerator.Invoked += (_, e) => { zoom(Now); Wake(); e.Handled = true; };
            KeyboardAccelerators.Add(accelerator);
        }
    }
}
