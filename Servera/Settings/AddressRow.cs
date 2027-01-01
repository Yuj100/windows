using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Servera.Core;
using Servera.Core.Settings;
using Servera.Look;
using Servera.Pages;
using Windows.System;

namespace Servera.Settings;

/// <summary>One address of an app: how it is, its name, what is unusual about it, and what can be done with it.</summary>
internal sealed partial class AddressRow : PlacedRow
{
    /// <summary>A longer name needs the room of what is said at its end.</summary>
    private const int Long = 40;

    /// <param name="details">Shows its DNS.</param>
    public AddressRow(AddressLine line, bool wide, Action details)
    {
        const Ground on = Ground.Pane;
        var all = new Grid { MinHeight = Row.Tall, Padding = new(20, 10, 12, 10), ColumnSpacing = 16 };
        if (line.Word is { } word)
        {
            var dot = Parts.Dot(word.Tone, word.Busy);
            dot.HorizontalAlignment = HorizontalAlignment.Center;
            var place = new Grid { Width = 20, Background = new SolidColorBrush(Colors.Transparent), Children = { dot } }.Named(line.Dot);
            ToolTipService.SetToolTip(place, line.Dot);
            Add(place, GridLength.Auto);
        }
        var name = ServiceReach.HostName(line.Name);
        if (line.Word != null) name.Named($"{line.Name}, {line.Dot}");
        var words = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { line.Url is { } url ? ServiceReach.Opens(name, name, $"Open {line.Name}", url) : name } };
        // It stands at the end of the row, unless that has a second line anyway.
        var under = line.Facts != "" && (line.Says != null || !wide || line.Name.Length > Long);
        if (line.Says is { } says)
        {
            var said = Text.Say("", "caption", "fg-muted", on: on);
            said.TextWrapping = TextWrapping.Wrap;
            said.Inlines.Add(new Run { Text = says.Label, Foreground = Inks.Of(Inks.Words(says.Tone), on) });
            if (under) said.Inlines.Add(new Run { Text = $" · {line.Facts}" });
            words.Children.Add(said);
        }
        else if (under) words.Children.Add(Text.Say(line.Alone, "caption", "fg-muted", on: on).Digits());
        Add(words, new(1, GridUnitType.Star));
        if (!under && line.Facts != "") Add(Text.Say(line.Alone, ink: "fg-muted", on: on).Digits(), GridLength.Auto);
        var side = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        if (line.Way is { } way)
        {
            var button = Parts.Pill(way, on: on).Named($"{way}, {line.Name}");
            button.Click += (_, _) => details();
            side.Children.Add(button);
        }
        side.Children.Add(More(line, details));
        Add(side, GridLength.Auto);
        Put(all);

        void Add(FrameworkElement part, GridLength width)
        {
            Grid.SetColumn(part, all.ColumnDefinitions.Count);
            all.ColumnDefinitions.Add(new() { Width = width });
            all.Children.Add(part);
        }
    }

    private static Button More(AddressLine line, Action details)
    {
        var sign = new Grid { Width = 32, Height = 32, Children = { Icons.Drawn(Icons.Ellipsis, 18, Inks.Of("fg-muted", Ground.Pane)) } };
        var more = Parts.Quiet(sign, $"{line.Name}: more", "More");
        (more.Background, more.MinHeight) = (Inks.Of("surface-2", Ground.Pane), 32);
        more.Click += (_, _) =>
        {
            var menu = Parts.Menu();
            if (line.Url is { } url) menu.Items.Add(Parts.Item("Open", async () => await Launcher.LaunchUriAsync(url)));
            menu.Items.Add(Parts.Item("Copy Address", () => Parts.Take(line.Name)));
            if (line.Domain != null && line.Way == null && line.Dot != "On this computer only") menu.Items.Add(Parts.Item("DNS and Certificate…", details));
            menu.ShowAt(more, new FlyoutShowOptions { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight });
        };
        return more;
    }
}
