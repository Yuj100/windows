using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Servera.Core;
using Servera.Core.Frame;
using Servera.Core.Model;
using Servera.Look;

namespace Servera.Pages;

/// <summary>Requests, processor and memory over the last day: a word, its figure and its line.</summary>
internal sealed partial class ServiceUsage : ServicePart
{
    private const double Megabyte = 1048576;
    private readonly OpenService _open;
    private readonly Grid _tiles = new() { ColumnSpacing = 12, RowSpacing = 12 };
    private readonly Trend? _requests;
    private readonly Trend _cpu = new("CPU", Format.Percent), _memory = new("Memory", Format.Bytes);

    public ServiceUsage(OpenService open)
    {
        _open = open;
        // Nobody asks a database over HTTP, nor what has no address.
        if (open.Item.Service.Kind != "database" && open.Item.Addresses.Count > 0) _tiles.Children.Add(_requests = new("Requests", Format.PerMinute));
        _tiles.Children.Add(_cpu);
        _tiles.Children.Add(_memory);
        Content = _tiles.Named("Usage over the last day");
        Lay();
    }

    public override Task Load() => Task.WhenAll(Used(), Asked());

    private async Task Used()
    {
        var points = (await _open.Ask("metrics?since=24h", Answers.Default.ResourceMetrics))?.Points ?? [];
        var (item, most) = (_open.Item, _open.Item.Config?.Deploy?.Resources);
        Show(_cpu, item.CpuPercent is { } cpu ? Format.Percent(cpu) : null, points.Select(one => new Reading(one.Ts, one.CpuPercent)), most?.Cpus * 100);
        Show(_memory, item.MemoryMB is { } used ? Format.Bytes(used * Megabyte) : null, points.Select(one => new Reading(one.Ts, one.MemoryBytes)), most?.MemoryMB * Megabyte);
    }

    private async Task Asked()
    {
        if (_requests == null) return;
        var rate = (await _open.Ask("http-metrics?since=24h", Answers.Default.HttpMetrics))?.Rate ?? [];
        Show(_requests, rate.Count > 0 ? Format.PerMinute(rate[^1].Value) : null, rate);
    }

    private static void Show(Trend tile, string? figure, IEnumerable<Reading> readings, double? limit = null)
    {
        var now = DateTimeOffset.Now;
        if (limit is not > 0) limit = null;
        tile.Show(figure, new TrendLine(readings.ToArray(), now.AddDays(-1), now, limit), limit);
    }

    /// <summary>Beside each other, or the requests over the two others.</summary>
    protected override void Lay()
    {
        var all = _tiles.Children.Cast<FrameworkElement>().ToArray();
        var columns = Wide ? all.Length : 2;
        _tiles.ColumnDefinitions.Clear();
        _tiles.RowDefinitions.Clear();
        for (var i = 0; i < columns; i++) _tiles.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        for (var i = 0; i < (all.Length + columns - 1) / columns; i++) _tiles.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var over = all.Length % columns;
        for (var i = 0; i < all.Length; i++)
        {
            var at = over == 0 || i == 0 ? i : i + 1;
            Grid.SetRow(all[i], at / columns);
            Grid.SetColumn(all[i], at % columns);
            Grid.SetColumnSpan(all[i], over != 0 && i == 0 ? columns : 1);
        }
    }
}
