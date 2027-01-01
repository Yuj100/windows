using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Servera.Core;
using Servera.Core.Model;
using Servera.Look;
using Windows.System;

namespace Servera.Pages;

/// <summary>Its addresses, each to open and to copy. The private one is there only where nothing is public.</summary>
/// <param name="settings">Leads to the settings of a domain.</param>
internal sealed partial class ServiceReach(OpenService open, Action<string> settings) : ServicePart
{
    private const int First = 3;
    private readonly CanvasService _item = open.Item;
    private IReadOnlyList<TcpProxy> _ports = Array.Empty<TcpProxy>();
    private bool _all;

    public override async Task Load()
    {
        if (Content == null) Lay();
        if (await open.Ask("tcp-proxies", Answers.Default.IReadOnlyListTcpProxy) is not { } ports || ports.SequenceEqual(_ports)) return;
        _ports = ports;
        Lay();
    }

    protected override void Lay()
    {
        var domains = _item.Addresses;
        var pane = new Pane();
        foreach (var domain in _all ? domains : domains.Take(First)) pane.Add(Address(domain));
        if (!_all && domains.Count > First) pane.Add(Row.More($"Show {domains.Count - First} More", () => { _all = true; Lay(); }));
        foreach (var port in _ports) pane.Add(Port(port));
        // A scheduled job answers nobody, and what never ran has no address yet.
        if (domains.Count + _ports.Count == 0 && _item.Schedule == null && _item.Condition.Is != "none")
        {
            var host = _item.PrivateHost + (_item.Config?.Networking?.Port is { } at ? $":{at}" : "");
            pane.Add(Line(HostName(host), Text.Say("Private", Wide ? "body" : "caption", "fg-muted", on: Ground.Pane), Parts.Copy(host, $"Copy {host}", Ground.Pane), Wide));
        }
        Show(pane);
        Visibility = pane.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private Grid Address(Domain domain)
    {
        FrameworkElement name = HostName(domain.Hostname);
        if (domain.Opens)
        {
            var arrow = Icons.Drawn(Icons.ArrowUpRight, 16, Inks.Of("fg-subtle", Ground.Pane));
            arrow.Margin = new(5, 0, 0, 0);
            Grid.SetColumn(arrow, 1);
            // The arrow follows the name, and stays in sight where that is long.
            var both = new Grid { MinHeight = 32, ColumnDefinitions = { new() { Width = new(1, GridUnitType.Star) }, new() { Width = GridLength.Auto } }, Children = { name, arrow } };
            name = Opens((TextBlock)name, both, $"Open {domain.Hostname}", domain.Url);
        }
        Button? way = null;
        if (domain.Word is { } word)
        {
            var says = Text.Say(word.Label, Wide ? "body" : "caption", Inks.Words(word.Tone), on: Ground.Pane);
            way = new Button { Content = says, HorizontalAlignment = HorizontalAlignment.Left }.Bare().Named($"{word.Label}, Settings");
            way.Click += (_, _) => settings(domain.Hostname);
        }
        return Line(name, way, Parts.Copy(domain.Hostname, $"Copy {domain.Hostname}", Ground.Pane), Wide);
    }

    private Grid Port(TcpProxy proxy)
    {
        var (address, arrow) = ($"{proxy.Domain}:{proxy.PublicPort}", Icons.Drawn(Icons.ArrowRight, 14, Inks.Of("fg-subtle", Ground.Pane)));
        var to = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { arrow, Text.Say($"{proxy.ApplicationPort}", ink: "fg-muted", on: Ground.Pane).Digits() } }.Named($"to port {proxy.ApplicationPort}");
        return Line(HostName(address), to, Parts.Copy(address, $"Copy {address}", Ground.Pane), Wide);
    }

    /// <summary>A name that opens in the browser, underlined while it is pointed at.</summary>
    public static Button Opens(TextBlock name, FrameworkElement shown, string said, Uri url)
    {
        var button = new Button { Content = shown, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new(8), FocusVisualMargin = new(-8, 0, -8, 0) }.Bare().Named(said);
        button.PointerEntered += (_, _) => name.TextDecorations = Windows.UI.Text.TextDecorations.Underline;
        button.PointerExited += (_, _) => name.TextDecorations = Windows.UI.Text.TextDecorations.None;
        button.Click += async (_, _) => await Launcher.LaunchUriAsync(url);
        return button;
    }

    public static TextBlock HostName(string host)
    {
        var name = Text.Say(host.Breaking(), weight: FontWeights.Medium, on: Ground.Pane).Named(host);
        name.TextWrapping = TextWrapping.Wrap;
        return name;
    }

    /// <summary>A name, what there is to say of it, and the way to take it along. Where there is little room that stands under the name.</summary>
    public static Grid Line(FrameworkElement name, FrameworkElement? aside, Button copy, bool wide)
    {
        var line = new Grid
        {
            MinHeight = Row.Tall,
            Padding = new(20, 10, 10, 10),
            ColumnSpacing = 16,
            ColumnDefinitions = { new() { Width = new(1, GridUnitType.Star) }, new() { Width = GridLength.Auto }, new() { Width = GridLength.Auto } },
        };
        FrameworkElement first = name;
        if (aside != null && !wide) first = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { name, aside } };
        else if (aside != null) { Grid.SetColumn(aside, 1); line.Children.Add(aside); }
        Grid.SetColumn(copy, 2);
        line.Children.Insert(0, first);
        line.Children.Add(copy);
        return line;
    }
}

/// <summary>What an app connects to a database with. Without one that is known, the ways to it stand there as for any service.</summary>
internal sealed partial class ConnectionString(OpenService open, ServiceReach otherwise) : ServicePart
{
    private DatabaseWay? _way;

    public override async Task Load()
    {
        if (open.Item.Condition.Is != "none" && await open.Ask("variables", Answers.Default.ServiceVariables) is { Resolved: { } variables }) _way = DatabaseWay.Of(open.Item, variables);
        if (_way == null)
        {
            Content = otherwise;
            otherwise.Wide = Wide;
            await otherwise.Load();
            // Without anything in it there is no gap either.
            Visibility = otherwise.Visibility;
        }
        else Lay();
    }

    protected override void Lay()
    {
        otherwise.Wide = Wide;
        if (_way is not { } way) return;
        var text = Text.Say(Wide ? way.Masked : way.Masked.Replace("@", "@\u200B", StringComparison.Ordinal), weight: FontWeights.Medium, on: Ground.Pane).Named(way.Masked);
        // Where there is no room beside it, all of it is shown.
        if (!Wide) text.TextWrapping = TextWrapping.Wrap;
        var where = way.Public ? null : Text.Say("Private", Wide ? "body" : "caption", "fg-muted", on: Ground.Pane);
        Show(new Pane(ServiceReach.Line(text, where, Parts.Copy(way.Address, "Copy Connection String", Ground.Pane, secret: true), Wide)));
    }
}
