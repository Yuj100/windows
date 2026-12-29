#if DEBUG || MEASURE
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Graphics.Canvas;
using Servera.Core.Map;

namespace Servera.Map;

/// <summary>
/// How smoothly the map moves on this PC. It is moved as a hand moves it, a little before every frame, and two things are
/// noted: when each frame came, and how long the app worked on it. Windows' own count says how many of them were seen. Then the same ways are drawn as fast as the graphics chip
/// can, each frame waited for: that is what a frame costs, chip and all.
/// </summary>
internal sealed partial class MapView
{
    private const double Seconds = 4;

    private Action<double>? _step;
    private List<(double Began, double Worked)>? _frames;

    private bool Steps => _step != null;

    partial void Step(double now) => _step?.Invoke(now);

    partial void Drawn(double began) => _frames?.Add((began, Now - began));

    private sealed record Way(string Name, Action<MapEye, double> Begin, Action<MapEye, double, double> Move, bool Points = false);

    private IEnumerable<Way> Ways()
    {
        var middle = new MapPoint(_eye.Width / 2, _eye.Height / 2);
        // Round and round, 1,400 units a second: a quick hand.
        void Move(MapEye eye, double t, double now) => eye.Pan(Math.Cos(t * 2.8) * 1400 * Cut, Math.Sin(t * 5.6) * 900 * Cut, now);
        yield return new("Moving, 100% near", (eye, now) => { eye.ShowAll(0, now); eye.ZoomTo(1, middle, 0, now); }, Move);
        yield return new("Moving, all in sight", (eye, now) => eye.ShowAll(0, now), Move);
        yield return new("Zooming, all to nearest", (eye, now) => eye.ShowAll(0, now), (eye, t, now) =>
        {
            // From all of it to as near as it goes and back, three seconds each time.
            double low = Math.Log(0.2), high = Math.Log(MapCamera.Largest);
            var scale = Math.Exp(low + (high - low) * (1 - Math.Cos(t * 2 * Math.PI / 3)) / 2);
            eye.Pinch(scale / eye.Camera.Scale, middle, now);
        });
        yield return new("At rest, lines running", (eye, now) => eye.ShowAll(0, now), (_, _, _) => { }, Points: true);
    }

    /// <summary>What a move by hand is cut into. The hand's own speed does not matter to what is drawn.</summary>
    private const double Cut = 1 / 60.0;

    public async Task Measure(string file, Arguments arguments)
    {
        // The window opens first.
        await Task.Delay(1500);
        var said = new StringBuilder();
        var refresh = Refresh();
        var chain = _panel.SwapChain;
        said.AppendLine(CultureInfo.InvariantCulture, $"{Chip(chain.Device)}, {_scene.Cards.Count} services, {_scene.Links.Count} lines, map {chain.SizeInPixels.Width} x {chain.SizeInPixels.Height} pixels at {chain.Dpi / 96:P0}, screen {refresh} Hz, {(_dark ? "dark" : "light")}");
        said.AppendLine("| On the screen | Frames a second | Between frames, ms: median / 95% / 99% / longest | Seen, of the screen's | App's work, ms: median / 95% / longest |");
        said.AppendLine("|---|---|---|---|---|");
        foreach (var way in Ways())
        {
            var (frames, seen, refreshes) = await Watch(way);
            double[] between = [.. frames.Zip(frames.Skip(1), (a, b) => (b.Began - a.Began) * 1000).Order()];
            double[] worked = [.. frames.Select(one => one.Worked * 1000).Order()];
            said.AppendLine(CultureInfo.InvariantCulture, $"| {way.Name} | {between.Length / (between.Sum() / 1000):F1} | {At(between, 0.5):F2} / {At(between, 0.95):F2} / {At(between, 0.99):F2} / {between[^1]:F2} | {seen} of {refreshes} | {At(worked, 0.5):F2} / {At(worked, 0.95):F2} / {worked[^1]:F2} |");
        }
        said.AppendLine();
        said.AppendLine("| As fast as it goes, each frame waited for | ms: median / 95% / longest |");
        said.AppendLine("|---|---|");
        foreach (var way in Ways())
        {
            var costs = Race(way);
            said.AppendLine(CultureInfo.InvariantCulture, $"| {way.Name} | {At(costs, 0.5):F2} / {At(costs, 0.95):F2} / {costs[^1]:F2} |");
        }
        await File.WriteAllTextAsync(file, said.ToString());
    }

    private async Task<(List<(double Began, double Worked)> Frames, uint Seen, uint Refreshes)> Watch(Way way)
    {
        var done = new TaskCompletionSource();
        var start = Now;
        way.Begin(_eye, start);
        _near = way.Points ? _scene.Links[0].From : null;
        var frames = _frames = [];
        (uint Presents, uint Refreshes)? first = null, last = null;
        _step = now =>
        {
            if (frames.Count >= 10) first ??= Shown();
            if (now - start >= Seconds) { last = Shown(); (_step, _frames) = (null, null); done.SetResult(); return; }
            way.Move(_eye, now - start, now);
        };
        Wake();
        await done.Task;
        _near = null;
        // The first few still come from the change to this way.
        return (frames[10..], last!.Value.Presents - first!.Value.Presents, last.Value.Refreshes - first.Value.Refreshes);
    }

    private double[] Race(Way way)
    {
        var chain = _panel.SwapChain;
        using var picture = new CanvasRenderTarget(chain, chain.Size);
        using var painter = new MapPainter(chain.Device, _scene, _dark, chain.Dpi);
        var eye = new MapEye { Bounds = _scene.Bounds };
        eye.See(_eye.Width, _eye.Height, _eye.Room, 0);
        way.Begin(eye, 0);
        var costs = new List<double>();
        for (var i = 0; i < 300; i++)
        {
            var now = i * Cut;
            way.Move(eye, now, now);
            var moving = eye.Tick(now);
            var began = Now;
            using (var to = picture.CreateDrawingSession()) painter.Draw(to, eye, way.Points ? _scene.Links[0].From : null, now, moving);
            // Reading a pixel back waits for the chip.
            picture.GetPixelBytes(0, 0, 1, 1);
            if (i >= 10) costs.Add((Now - began) * 1000);
        }
        return [.. costs.Order()];
    }

    private static double At(double[] ordered, double share) => ordered[(int)Math.Min(ordered.Length - 1, Math.Round((ordered.Length - 1) * share))];

    // MARK: What it runs on

    /// <summary>
    /// What Windows counted: the newest frame that was seen, and the screen's own at that moment. Null until it has begun to
    /// count.
    /// </summary>
    private unsafe (uint Presents, uint Refreshes)? Shown()
    {
        var chain = WinRT.CastExtensions.As<ICanvasNative>(_panel.SwapChain);
        // IDXGISwapChainMedia: the plain counts are not kept for a picture inside a window.
        var id = new Guid("dd95b90b-f05f-4f6a-bd65-25bfb264bd84");
        Marshal.ThrowExceptionForHR(chain.GetNativeResource(0, 0, ref id, out var native));
        try
        {
            // DXGI_FRAME_STATISTICS_MEDIA: PresentCount, PresentRefreshCount, SyncRefreshCount, and more.
            var counts = stackalloc uint[16];
            if (((delegate* unmanaged[Stdcall]<nint, uint*, int>)(*(nint**)native)[3])(native, counts) < 0) return null;
            return (counts[0], counts[1]);
        }
        finally { Marshal.Release(native); }
    }

    private static double Refresh()
    {
        var mode = new DevMode { Size = (ushort)Marshal.SizeOf<DevMode>() };
        return EnumDisplaySettings(null, -1, ref mode) ? mode.Frequency : 60;
    }

    private static string Chip(CanvasDevice device)
    {
        var access = WinRT.CastExtensions.As<IDxgiAccess>(device);
        var id = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
        Marshal.ThrowExceptionForHR(access.GetInterface(ref id, out var dxgi));
        try
        {
            unsafe
            {
                nint adapter;
                Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, nint*, int>)(*(nint**)dxgi)[7])(dxgi, &adapter));
                var words = stackalloc char[256];
                var got = ((delegate* unmanaged[Stdcall]<nint, char*, int>)(*(nint**)adapter)[8])(adapter, words);
                Marshal.Release(adapter);
                return got >= 0 ? new string(words, 0, 128).Split('\0')[0] : "unknown chip";
            }
        }
        finally { Marshal.Release(dxgi); }
    }

    [ComImport, Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDxgiAccess
    {
        [PreserveSig] int GetInterface(ref Guid id, out nint found);
    }

    [ComImport, Guid("5F10688D-EA55-4D55-A3B0-4DDB55C0C20A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICanvasNative
    {
        [PreserveSig] int GetNativeResource(nint device, float dpi, ref Guid id, out nint found);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        public ushort SpecVersion, DriverVersion, Size, DriverExtra;
        public uint Fields;
        public int X, Y;
        public uint Orientation, FixedOutput;
        public short Colour, Duplex, YResolution, TrueType, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form;
        public ushort LogPixels;
        public uint BitsPerPixel, Width, Height, Flags, Frequency;
        public uint IcmMethod, IcmIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }

    [DllImport("user32.dll", EntryPoint = "EnumDisplaySettingsW", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string? device, int mode, ref DevMode found);
}
#endif
