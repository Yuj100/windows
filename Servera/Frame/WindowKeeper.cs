using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Servera.Core.Frame;

namespace Servera.Frame;

/// <summary>Opens a window where the last one was (<see cref="WindowSpot"/>), and remembers where this one is.</summary>
internal sealed partial class WindowKeeper
{
    private readonly AppWindow _window;
    private readonly OverlappedPresenter _presenter;
    private WindowSpot _spot;

    public WindowKeeper(Window window, OverlappedPresenter presenter)
    {
        (_window, _presenter) = (window.AppWindow, presenter);
        _spot = WindowSpot.Again(Kept.Now.Window, Screens());
        var at = _spot.At;
        // Twice: on the way to a screen with another scale Windows changes the size, and once it is there no more.
        for (var i = 0; i < 2; i++) _window.MoveAndResize(new(at.X, at.Y, at.Width, at.Height));
        if (_spot.Fills) presenter.Maximize();

        // Written down once it rests, and not only when it is closed: Windows shuts down without that.
        var rest = window.DispatcherQueue.CreateTimer();
        (rest.Interval, rest.IsRepeating) = (TimeSpan.FromSeconds(1), false);
        rest.Tick += (_, _) => Keep();
        _window.Changed += (_, e) => { if (e.DidPositionChange || e.DidSizeChange) { See(); rest.Start(); } };
        window.Closed += (_, _) => { rest.Stop(); Keep(); };
    }

    private void Keep() => Kept.Keep(kept => kept with { Window = _spot });

    private void See()
    {
        // A window that is put away comes back as it was before.
        if (_presenter.State == OverlappedPresenterState.Minimized) return;
        var on = Of(DisplayArea.GetFromWindowId(_window.Id, DisplayAreaFallback.Nearest));
        _spot = _presenter.State == OverlappedPresenterState.Maximized ? _spot.Filling(on) : new(new(_window.Position.X, _window.Position.Y, _window.Size.Width, _window.Size.Height), on);
    }

    /// <summary>The main one first.</summary>
    private static Screen[] Screens()
    {
        var all = DisplayArea.FindAll();
        var screens = new List<Screen> { Of(DisplayArea.Primary) };
        // What it gives cannot be gone through with foreach.
        for (var i = 0; i < all.Count; i++) { if (!all[i].IsPrimary) screens.Add(Of(all[i])); }
        return screens.ToArray();
    }

    private static Screen Of(DisplayArea area)
    {
        var room = area.WorkArea;
        _ = GetDpiForMonitor(Win32Interop.GetMonitorFromDisplayId(area.DisplayId), 0, out var dpi, out _);
        return new(new(room.X, room.Y, room.Width, room.Height), dpi / 96.0);
    }

    [LibraryImport("shcore.dll")]
    private static partial int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
}
