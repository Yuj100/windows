using System.Globalization;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Servera.Core;
using Servera.Core.Model;
using Servera.Look;

namespace Servera.Frame;

/// <summary>
/// How everything is, in a dot and a few words. It opens the one list of what needs a person, or what makes "All fine" true.
/// </summary>
internal sealed partial class StateControl : UserControl
{
    private const Ground On = Ground.Over;
    private readonly Installation _installation;
    private readonly Route _route;
    private readonly Button _button;
    private readonly Flyout _list;
    private readonly ContentControl _rows = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };

    public StateControl(Installation installation, Route route)
    {
        (_installation, _route) = (installation, route);
        Content = _button = Parts.Quiet(new Grid(), "Checking how things are");
        _list = Parts.Over(_rows, 460);
        _list.Opening += (_, _) => _rows.Content = List(_installation.Needs);
        _button.Flyout = _list;
        Refresh();
    }

    /// <summary>With little room the dot says that all is well, and a number how many things need someone.</summary>
    public bool Tight { get; set { if (field != value) { field = value; Refresh(); } } }

    public void Refresh()
    {
        var needs = _installation.Needs;
        var word = needs?.Word;
        var trouble = word?.Tone is Tone.Danger or Tone.Warning;
        // Until it is known, the room its word will take, so that nothing beside it moves.
        var says = Tight ? trouble ? needs!.Count.ToString(CultureInfo.InvariantCulture) : null : word?.Label ?? "All fine";
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Height = 36, Padding = new(Tight ? 14 : 12, 0, Tight ? 14 : 12, 0), Children = { Parts.Dot(word?.Tone ?? Tone.Neutral, busy: word == null) } };
        if (says != null)
        {
            var text = Text.Say(says, "body", trouble ? "fg" : "fg-muted", FontWeights.Medium).InBar();
            text.Opacity = word == null ? 0 : 1;
            row.Children.Add(text);
        }
        _button.Content = row;
        _button.Named(word == null ? "Checking how things are" : $"{word.Label}. Show the list");
    }

    // MARK: The list

    private StackPanel List(NeedsList? needs)
    {
        var rows = new StackPanel { Padding = new(6), XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Enabled };
        var now = DateTimeOffset.Now;
        if (needs == null) rows.Children.Add(Padded(Text.Say("Checking…", "body", "fg-muted", on: On)));
        else if (needs.State == "needs") foreach (var need in needs.Troubles(_route.Place.Project)) rows.Children.Add(Row(need, now));
        else
        {
            Fact[] proof = [.. needs.Proof];
            var facts = new StackPanel { Spacing = 12, Padding = new(14, 12, 14, 12) };
            foreach (var fact in proof) facts.Children.Add(Line(fact.Fresh ? Icons.Drawn(Icons.Check, 16, Inks.Of("success")) : Parts.Dot(Tone.Neutral), Wrapped(Text.Say(fact.Says(now), "body", fact.Fresh ? "fg" : "fg-muted", on: On))));
            if (proof.Length == 0) facts.Children.Add(Text.Say(needs.State == "fine" ? "Nothing runs here yet" : "Nothing was checked yet", "body", "fg-muted", on: On));
            rows.Children.Add(facts);
            if (needs.Idea is { } idea)
            {
                var line = Parts.Hairline(On);
                line.Margin = new(0, 0, 0, 6);
                rows.Children.Add(line);
                rows.Children.Add(Row(idea, now));
            }
        }
        return rows;
    }

    /// <summary>
    /// One sentence and why, all of it the way to where it is mended. What is only worth doing stays as calm as the facts
    /// above it: one line.
    /// </summary>
    private Button Row(Need need, DateTimeOffset now)
    {
        var idea = need.Rank == "idea";
        var quiet = need.Quiet(_route.Place.Project);
        var words = new Grid { ColumnSpacing = 16, ColumnDefinitions = { new() { Width = new(1, GridUnitType.Star) }, new() { Width = GridLength.Auto } } };
        var sentence = new StackPanel { Spacing = 2, Children = { Wrapped(Text.Say(need.Says(now), "body", weight: idea ? FontWeights.Normal : FontWeights.Medium, on: On)) } };
        if (!idea && quiet.Length > 0) sentence.Children.Add(Wrapped(Text.Say(quiet, "caption", "fg-muted", on: On)));
        words.Children.Add(sentence);
        if (!idea && need.Since is { } since)
        {
            var ago = Text.Say(Format.Ago(since, now), "caption", "fg-subtle", on: On);
            ago.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(ago, 1);
            words.Children.Add(ago);
        }
        var dot = Parts.Dot(need.Rank == "broken" ? Tone.Danger : Tone.Warning);
        dot.Opacity = idea ? 0 : 1;
        var row = Line(dot, words);
        row.Padding = new(14, 10, 14, 10);
        var button = Parts.Quiet(row, $"{need.Says(now)}. {quiet}");
        (button.HorizontalAlignment, button.CornerRadius, button.Background) = (HorizontalAlignment.Stretch, new(DesignTokens.Corner("menu")), Inks.Of("surface-2", On));
        if (idea && need.Detail != null) ToolTipService.SetToolTip(button, need.Detail);
        button.Click += (_, _) =>
        {
            _list.Hide();
            if (need.Action.Leads is { } place) _route.Go(place);
        };
        return button;
    }

    /// <summary>A sign, and beside it what it says.</summary>
    private static Grid Line(FrameworkElement sign, FrameworkElement words)
    {
        // On the line of the first words, however many follow.
        var first = new Grid { Height = 18, VerticalAlignment = VerticalAlignment.Top, Children = { sign } };
        Grid.SetColumn(words, 1);
        return new Grid { ColumnSpacing = 12, ColumnDefinitions = { new() { Width = new(16) }, new() { Width = new(1, GridUnitType.Star) } }, Children = { first, words } };
    }

    private static TextBlock Wrapped(TextBlock text)
    {
        text.TextWrapping = TextWrapping.Wrap;
        return text;
    }

    private static TextBlock Padded(TextBlock text)
    {
        text.Margin = new(14, 10, 14, 10);
        return text;
    }
}
