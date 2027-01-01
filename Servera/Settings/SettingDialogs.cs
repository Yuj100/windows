using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Servera.Core;
using Servera.Core.Model;
using Servera.Core.Settings;
using Servera.Look;
using Servera.Pages;

namespace Servera.Settings;

/// <summary>What stands behind a setting that is more than one value.</summary>
internal static class SettingDialogs
{
    /// <summary>Its width, and what a narrow window keeps free of it.</summary>
    private const double Room = 480, Around = 88;
    private const Ground On = Ground.Over;

    public static void WatchPaths(FrameworkElement over, SavedSettings saved)
    {
        var all = new Pane(Ground.OverPane, saved.List("source.watchPaths").Select(path =>
        {
            var says = Code(path, Ground.OverPane);
            return new Border { MinHeight = 44, Padding = new(20, 10, 20, 10), Child = says };
        }));
        Show(over, "Watch Paths", AppSettings.Watches(saved), new ScrollViewer { Content = all, MaxHeight = 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollMode = ScrollMode.Disabled });
    }

    public static void HealthCheck(FrameworkElement over, SavedSettings saved) => Show(over, "Health Check", "A new deployment gets the traffic once it passes.", Rows(AppSettings.HealthCheck(saved)));

    public static void Instances(FrameworkElement over, SavedSettings saved)
    {
        var note = Dialogs.Said("A paused instance keeps its memory and answers at once, a stopped one starts anew. “Never” keeps one from pausing.", "fg-muted");
        note.FontSize = DesignTokens.Type("caption");
        Show(over, "Instances", "Another one starts when each that runs has as many requests as it takes.", Rows(AppSettings.EachInstance(saved)), note);
    }

    /// <summary>What a takeover left behind. Only a hand on that server can delete it.</summary>
    public static void OldData(FrameworkElement over, LeftData data)
    {
        var command = $"docker volume rm {data.Docker}";
        var copy = Parts.Copy(command, "Copy", Ground.OverPane);
        Grid.SetColumn(copy, 1);
        var line = new Grid
        {
            Background = Inks.Of("pane", Ground.OverPane),
            CornerRadius = new(DesignTokens.Corner("control")),
            Padding = new(16, 8, 8, 8),
            ColumnSpacing = 12,
            ColumnDefinitions = { new() { Width = new(1, GridUnitType.Star) }, new() { Width = GridLength.Auto } },
            Children = { Code(command, Ground.OverPane), copy },
        };
        Show(over, $"Old Data on {data.On}", "A takeover left it there, in case something is missing. When nothing is, delete it on that server:", line);
    }

    /// <summary>What a domain needs, or how it is: the records to make, and what is there now.</summary>
    public static void Domain(FrameworkElement over, Domain domain, bool wide)
    {
        var (now, state) = (DateTimeOffset.Now, domain.Condition());
        var head = new FlowRow(10, 4) { Children = { new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { Parts.Dot(state.Tone, state.Busy), Text.Say(state.Label, weight: FontWeights.Medium, on: On) } } } };
        if (domain.Dns?.CheckedAt is { } at) head.Children.Add(Text.Say($"Checked {Format.Ago(at, now)}", "caption", "fg-subtle", on: On));
        List<FrameworkElement> parts = [head];
        if (domain.Story(now) is { Length: > 0 } story) parts.Add(Selectable(Dialogs.Said(story.Replace(domain.Hostname, domain.Hostname.Breaking(), StringComparison.Ordinal), "fg-muted")));
        if (domain.Asked() is { Count: > 0 } records) parts.Add(Records(records, wide));
        if (domain.Waits() && domain.Found() is { } found)
        {
            var says = Selectable(Dialogs.Said("", "fg"));
            says.FontSize = DesignTokens.Type("caption");
            says.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "Now: ", Foreground = Inks.Of("fg-muted", On) });
            says.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = found.Breaking() });
            parts.Add(says);
        }
        Show(over, domain.Hostname, null, [.. parts]);
    }

    /// <summary>The records to make, each field ready to be taken to the form it goes into.</summary>
    private static FrameworkElement Records(IReadOnlyList<DnsRecord> records, bool wide)
    {
        if (!wide)
        {
            var all = new StackPanel { Spacing = 8 };
            foreach (var one in records)
            {
                if (all.Children.Count > 0) all.Children.Add(Parts.Hairline(On));
                foreach (var (label, text) in new[] { ("Type", one.Type), ("Name", one.Name), ("Value", one.Value) })
                {
                    var field = Field(text, copies: label != "Type");
                    Grid.SetColumn(field, 1);
                    all.Children.Add(new Grid { ColumnSpacing = 12, ColumnDefinitions = { new() { Width = new(56) }, new() { Width = new(1, GridUnitType.Star) } }, Children = { Text.Say(label, "caption", "fg-subtle", on: On), field } });
                }
            }
            return all;
        }
        var table = new Grid { ColumnSpacing = 20, RowSpacing = 6, ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = GridLength.Auto }, new() { Width = new(1, GridUnitType.Star) } } };
        Line([.. new[] { "Type", "Name", "Value" }.Select(label => Text.Say(label, "caption", "fg-subtle", on: On))]);
        foreach (var one in records)
        {
            var hairline = Parts.Hairline(On);
            Grid.SetColumnSpan(hairline, 3);
            Line(hairline);
            Line(Text.Say(one.Type, ink: "fg-muted", on: On), Field(one.Name), Field(one.Value));
        }
        return table;

        void Line(params FrameworkElement[] fields)
        {
            for (var i = 0; i < fields.Length; i++)
            {
                Grid.SetColumn(fields[i], i);
                Grid.SetRow(fields[i], table.RowDefinitions.Count);
                table.Children.Add(fields[i]);
            }
            table.RowDefinitions.Add(new() { Height = GridLength.Auto });
        }
    }

    /// <summary>"this server's public IP" is not a value to take along.</summary>
    private static Grid Field(string text, bool copies = true)
    {
        var says = Selectable(Dialogs.Said(text.Breaking(), "fg")).Named(text);
        var field = new Grid { MinHeight = 32, ColumnSpacing = 2, ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = GridLength.Auto } }, Children = { says } };
        says.MaxWidth = 240;
        if (!copies || text.Contains(' ')) return field;
        var copy = Parts.Copy(text, $"Copy {text}", On);
        Grid.SetColumn(copy, 1);
        field.Children.Add(copy);
        return field;
    }

    /// <summary>Everything the image of a PostgreSQL has, and what of it was added.</summary>
    public static void Extensions(FrameworkElement over, IReadOnlyList<DatabaseExtension> all)
    {
        var list = new StackPanel { Padding = new(0, 0, 12, 24) };
        var field = Parts.Field("Search extensions", On);
        var way = new ScrollViewer { Content = list, Height = Math.Min(440, Math.Max(200, over.XamlRoot.Size.Height - 320)), Margin = new(0, 0, -12, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollMode = ScrollMode.Disabled };
        field.TextChanged += (_, _) => { Fill(); way.ChangeView(null, 0, null, disableAnimation: true); };
        Fill();
        Show(over, "Extensions", null, new StackPanel { Spacing = 8, Children = { field, way } });

        void Fill()
        {
            list.Children.Clear();
            var shelves = DatabaseExtension.Shelves(all, field.Text);
            foreach (var (title, items) in shelves)
            {
                var name = Text.Say(title, "caption", "fg-subtle", FontWeights.Medium, On);
                name.Margin = new(0, list.Children.Count == 0 ? 12 : 28, 0, 4);
                AutomationProperties.SetHeadingLevel(name, AutomationHeadingLevel.Level2);
                list.Children.Add(name);
                foreach (var one in items)
                {
                    if (one != items[0]) list.Children.Add(Parts.Hairline(On));
                    list.Children.Add(Extension(one));
                }
            }
            if (shelves.Count > 0) return;
            var none = Dialogs.Said($"No extension like “{field.Text.Trim()}”", "fg-muted");
            (none.HorizontalAlignment, none.Margin) = (HorizontalAlignment.Center, new(0, 64, 0, 64));
            list.Children.Add(none);
        }
    }

    private static StackPanel Extension(DatabaseExtension one)
    {
        var first = new FlowRow(8, 2) { Children = { Text.Say(one.Name, weight: FontWeights.Medium, on: On), Text.Say(one.Facts, "caption", "fg-subtle", on: On) } };
        var line = new StackPanel { MinHeight = Row.Tall, Padding = new(0, 10, 0, 10), Spacing = 2, Children = { first } };
        if ((one.Waits ? "Waiting for a deploy" : one.About) is not { } about) return line;
        var says = Dialogs.Said(about, one.Waits ? "change" : "fg-muted");
        says.FontSize = DesignTokens.Type("caption");
        line.Children.Add(says);
        return line;
    }

    private static Pane Rows(IReadOnlyList<SettingLine> lines) => new(Ground.OverPane, lines.Select(one => new SettingRow(one, wide: false, on: Ground.OverPane)));

    private static TextBlock Code(string text, Ground on)
    {
        var says = Selectable(Text.Say(text, "caption", on: on));
        (says.FontFamily, says.TextWrapping) = (Text.Code, TextWrapping.Wrap);
        return says;
    }

    private static TextBlock Selectable(TextBlock text)
    {
        text.IsTextSelectionEnabled = true;
        return text;
    }

    private static async void Show(FrameworkElement over, string title, string? text, params FrameworkElement[] parts)
    {
        var (all, root) = (new StackPanel { Spacing = 20 }, over.XamlRoot);
        if (text != null) all.Children.Add(Dialogs.Said(text, "fg-muted"));
        foreach (var part in parts) all.Children.Add(part);
        // As wide as it gets from the start: what is looked for in it must not change that.
        void Fit(object? sender, XamlRootChangedEventArgs? e) => all.Width = Math.Min(Room, root.Size.Width - Around);
        Fit(null, null);
        root.Changed += Fit;
        await Dialogs.New(over, title, all, close: "Done").ShowAsync();
        root.Changed -= Fit;
    }
}
