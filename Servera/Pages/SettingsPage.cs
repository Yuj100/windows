using System.Text.Json;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Servera.Core;
using Servera.Core.Frame;
using Servera.Core.Log;
using Servera.Core.Map;
using Servera.Core.Model;
using Servera.Core.Settings;
using Servera.Look;
using Servera.Settings;

namespace Servera.Pages;

/// <summary>
/// How a service is set up, one setting under the other. Until someone can sign in, it is what anyone may see who may only look: the
/// settings are read and not changed.
/// </summary>
internal sealed partial class SettingsPage : UserControl
{
    private readonly SettingsKept _kept;
    private readonly PageColumn _column;
    private readonly DispatcherTimer _time = new() { Interval = TimeSpan.FromSeconds(30) };

    public SettingsPage(OpenService open, Route route)
    {
        _kept = new(open, route);
        _column = new(new StackPanel { Children = { _kept } });
        Content = _column;
        SizeChanged += (_, e) => _kept.Wide = e.NewSize.Width >= PageRoom.Wide;
        _time.Tick += (_, _) => _kept.Tick(DateTimeOffset.Now);
        Loaded += (_, _) => { _kept.Tick(DateTimeOffset.Now); _time.Start(); };
        Unloaded += (_, _) => _time.Stop();
    }

    public async Task Load()
    {
        await _kept.Load();
        if (_kept.Unread is { } why) Content = new EmptyPage("The settings could not be read", why, ("Try Again", () => _ = Load()));
        // Put there again it would lose the keys.
        else if (Content != _column) Content = _column;
    }

    /// <summary>Brings a setting into view.</summary>
    public void Lead(SettingPlace to) => _kept.Lead(to);
}

/// <summary>The settings, part by part.</summary>
internal sealed partial class SettingsKept : ServicePart
{
    /// <summary>Settings under a heading, or without one.</summary>
    private sealed record Part(string? Title, SettingGroup[] Groups);

    private readonly OpenService _open;
    private readonly Route _route;
    private readonly SettingSource _source;
    private KnownSettings _known;
    private bool _read, _whole, _due, _allDomains;
    private string? _unread;
    /// <summary>The parts whose last settings are folded out.</summary>
    private readonly HashSet<string> _unfolded = [];
    /// <summary>What a link can lead to, by its name.</summary>
    private readonly Dictionary<string, FrameworkElement> _places = [];
    private SettingPlace? _led;
    /// <summary>What was said last: only something else is laid out again.</summary>
    private List<object?>? _said;

    public SettingsKept(OpenService open, Route route)
    {
        (_open, _route, _source) = (open, route, open.Installation.Settings(open.Project.Project.Id, open.Item.Service.Id, open.Project.Environment));
        var here = open.Project.Project.Environments?.FirstOrDefault(one => one.Id == open.Project.Environment);
        _known = new(open.Item, new(JsonSerializer.SerializeToElement(new Dictionary<string, string>())))
        {
            Environment = here?.Name,
            Preview = here?.Preview == true,
            Original = open.Item.Service.StandbyOf is { } original ? open.Project.Service(original)?.Service.Name : null,
        };
        Loaded += (_, _) => Arrive();
        Lay();
    }

    /// <summary>Why there is nothing to show; what was read once stays.</summary>
    public string? Unread => !_read && _unread != null ? Sentences.Of(_unread) : null;

    public void Lead(SettingPlace to)
    {
        if (to == new SettingPlace()) return;
        _led = to;
        Arrive();
    }

    public override async Task Load()
    {
        var (item, own) = (_open.Item, _open.Item.Service.StandbyOf == null);
        var type = item.Config?.Source?.Type;
        List<Task> asked =
        [
            Ask(_source.Config(KnownSettings.Deployed(item)), (known, said, why) => { (_read, _unread) = (_read || said != null, why); return said == null ? known : known with { Saved = said }; }),
            Ask(_source.Ports(), (known, said, why) => known with { Ports = said ?? known.Ports, PortsUnread = why }),
            Ask(_source.Alerts(), (known, said, why) => known with { Alerts = said ?? known.Alerts, AlertsUnread = why }),
            Ask(_source.Servers(), (known, said, why) => known with { Servers = said ?? known.Servers, ServersUnread = why }),
        ];
        if (_known.IsDatabase)
        {
            if (own) asked.Add(Ask(_source.Newer(), (known, said, _) => known with { Newer = said }));
            if (own) asked.Add(Ask(_source.Reset(), (known, said, _) => known with { Reset = said }));
            if (own && _known.Running) asked.Add(Ask(_source.Version(), (known, said, why) => known with { Version = said ?? known.Version, VersionUnread = why }));
            if (own && DatabaseSettings.IsPostgres(_known))
            {
                if (_known.Running) asked.Add(Ask(_source.Extensions(), (known, said, why) => known with { Extensions = said ?? known.Extensions, ExtensionsUnread = why }));
                asked.Add(Ask(_source.Standby(), (known, said, why) => known with { Standby = said ?? known.Standby, StandbyUnread = why }));
            }
        }
        else
        {
            asked.Add(Ask(_source.Domains(), (known, said, why) => known with { Domains = said ?? known.Domains, DomainsUnread = why }));
            asked.Add(Ask(_source.Variables(), (known, said, _) => known with { Variables = said ?? known.Variables }));
            if (item.Service.Icon is { Length: > 0 }) asked.Add(Ask(_source.Logos(), (known, said, _) => known with { Logos = said ?? known.Logos }));
            if (type == "code") asked.Add(Ask(_source.Runtimes(), (known, said, _) => known with { Runtimes = said ?? known.Runtimes }));
            if (type == "image") asked.Add(Ask(_source.Newer(), (known, said, _) => known with { Newer = said }));
            if (type == "image" && _open.Project.Project.WorkspaceId is { } workspace) asked.Add(Ask(_source.Registries(workspace), (known, said, _) => known with { Registries = said ?? known.Registries }));
        }
        await Task.WhenAll(asked);
        _whole = true;
        Lay();
        Arrive();

        async Task Ask<T>(Task<T> ask, Func<KnownSettings, T?, string?, KnownSettings> take) where T : class?
        {
            var (said, why) = (default(T), default(string));
            try { said = await ask; }
            catch (LogUnread e) { why = e.Message; }
            // Others came in the meantime: only now is it what is known.
            _known = take(_known, said, why);
            Later();
        }
    }

    /// <summary>What comes at about the same time is laid out once.</summary>
    private void Later() => _due = _due || DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => { _due = false; Lay(); });

    public override void Tick(DateTimeOffset now) => Lay();

    protected override void Lay()
    {
        if (!_read)
        {
            if (Content == null) Show(new Pane(new[] { 96, 128, 96, 160 }.Select(width => new Border { Height = Row.Tall, Padding = new(20, 0, 20, 0), Child = Parts.Bone(width, Ground.Pane) })));
            return;
        }
        _known = _known with { Now = DateTimeOffset.Now, Wide = Wide };
        var (lines, more) = DomainWords.Of(_known, _allDomains);
        Part[] parts = _known.IsDatabase ? [.. DatabaseSettings.Of(_known).Select(one => new Part(null, [one]))] :
        [
            new(null, [AppSettings.Head(_known)]),
            new("Source", [AppSettings.Source(_known)]),
            .. AppSettings.Listens(_known) ? new Part[] { new("Networking", [Reached(lines), AppSettings.Inside(_known)]) } : [],
            new("Running", [AppSettings.Running(_known)]),
            new("Scale", [AppSettings.Scale(_known)]),
            new("Alerts", [AlertList.Of(_known)]),
        ];
        List<object?> said = [Wide, more, .. lines, .. parts.SelectMany(one => one.Groups).SelectMany(one => one.Lines.Append(null).Concat(one.Folded).Append(null))];
        if (_said?.SequenceEqual(said) == true) return;
        _said = said;
        _places.Clear();
        var all = new StackPanel { Spacing = 40 };
        foreach (var part in parts)
        {
            var panes = new StackPanel { Spacing = 12 };
            foreach (var group in part.Groups) panes.Children.Add(Pane(part.Title ?? "", group, part.Title == "Networking" && group == part.Groups[0] ? lines : [], more));
            if (part.Title is not { } title) { all.Children.Add(panes); continue; }
            var heading = Text.Say(title, "subtitle", weight: FontWeights.SemiBold);
            (heading.Margin, heading.MinHeight) = (new(4, 5, 4, 5), 22);
            AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
            _places[title] = heading;
            all.Children.Add(new StackPanel { Spacing = 10, Children = { heading, panes } });
        }
        Show(all);
    }

    /// <summary>What is said beside the public addresses: that there are none, or that they could not be read.</summary>
    private SettingGroup Reached(IReadOnlyList<AddressLine> lines)
    {
        List<SettingLine> all = [];
        if (_known.Domains == null && _known.DomainsUnread is { } names) all.Add(SettingLine.Failed("Domains", names));
        if (_known.Ports == null && _known.PortsUnread is { } ports) all.Add(SettingLine.Failed("TCP proxies", ports));
        if (all.Count == 0 && lines.Count == 0) all.Add(_known.Domains == null || _known.Ports == null ? SettingLine.Later("Addresses") : new("Not reachable from the internet") { Quiet = true });
        return new([.. all]);
    }

    private Pane Pane(string part, SettingGroup group, IReadOnlyList<AddressLine> lines, int more)
    {
        var pane = new Pane();
        // Between the domains and the ports stands what opens the rest of the domains.
        foreach (var line in lines.Where(one => one.Domain != null)) pane.Add(Address(line));
        if (lines.Count > 0 && more > 0) pane.Add(Row.More($"Show {more} More", () => { _allDomains = true; Lay(); }));
        foreach (var line in lines.Where(one => one.Domain == null)) pane.Add(Address(line));
        foreach (var line in group.Lines) pane.Add(Setting(line));
        if (group.Folded.Count == 0) return pane;
        var fold = new Row("Advanced", quiet: true, folded: _unfolded.Contains(part), turned: open => { if (open) _unfolded.Add(part); else _unfolded.Remove(part); }, folds: () =>
        {
            var rest = new StackPanel();
            foreach (var line in group.Folded)
            {
                rest.Children.Add(Parts.Hairline(Ground.Pane));
                rest.Children.Add(Setting(line));
            }
            return rest;
        });
        foreach (var line in group.Folded) if (line.Id is { } id && !_places.ContainsKey(id)) _places[id] = fold;
        pane.Add(fold);
        return pane;
    }

    private AddressRow Address(AddressLine line)
    {
        var row = new AddressRow(line, Wide, () => SettingDialogs.Domain(this, line.Domain!, Wide));
        _places[line.Name] = row;
        return row;
    }

    private SettingRow Setting(SettingLine line)
    {
        var service = _open.Item.Service;
        CardMark? mark = line.Sign switch
        {
            SettingSign.Repository => CardMark.Repository,
            SettingSign.Image => CardFace.MarkOf("app", null, null, "image", line.Value),
            SettingSign.Service => CardFace.MarkOf(service.Kind, service.Template, service.Icon, _open.Item.Config?.Source?.Type, _open.Item.Config?.Source?.Image),
            _ => null,
        };
        var row = new SettingRow(line, Wide, Way(line), () => _ = Load(), mark);
        if (line.Id is { } id) _places[id] = row;
        return row;
    }

    private Action? Way(SettingLine line) => line.Way switch
    {
        SettingWay.WatchPaths => () => SettingDialogs.WatchPaths(this, _known.Saved),
        SettingWay.HealthCheck => () => SettingDialogs.HealthCheck(this, _known.Saved),
        SettingWay.Instances => () => SettingDialogs.Instances(this, _known.Saved),
        SettingWay.Schedule => () => Lead(new(Target: AppSettings.Schedules)),
        SettingWay.Extensions => () => SettingDialogs.Extensions(this, _known.Extensions!),
        SettingWay.Original => () => _route.OpenService(_open.Item.Service.StandbyOf!.Value),
        SettingWay.OldData => () => SettingDialogs.OldData(this, _known.Standby!.Previous![line.Which]),
        _ => null,
    };

    /// <summary>Goes where a link led, once it is all there and in its place.</summary>
    private void Arrive()
    {
        if (_led is not { } to || !_whole || !_read || !IsLoaded) return;
        _led = null;
        // Shown once: coming back here does not light it again.
        if (_route.Place.Setting == to) _route.Settle(_route.Place.Lead(new()));
        var (part, row) = to.In(_open.Item.Service.Kind);
        if (row != null && _places.GetValueOrDefault(row) is Row)
        {
            // It is folded in.
            _unfolded.Add(part ?? Parted(row));
            _said = null;
            Lay();
        }
        UpdateLayout();
        if (row != null && _places.TryGetValue(row, out var place))
        {
            place.StartBringIntoView(new() { VerticalAlignmentRatio = 0.5, AnimationDesired = Motion.On });
            (place as PlacedRow)?.Light();
        }
        else if (part != null && _places.TryGetValue(part, out var heading)) heading.StartBringIntoView(new()
        {
            VerticalAlignmentRatio = 0,
            AnimationDesired = Motion.On,
            // It stands a little under the bar, not at it.
            TargetRect = new(0, -24, heading.ActualWidth, heading.ActualHeight + 24),
        });
    }

    /// <summary>The part of the page a setting is folded into.</summary>
    private static string Parted(string row) => row.Split('.')[0] switch { "source" or "build" => "Source", "deploy" => "Running", _ => "" };
}
