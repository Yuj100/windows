using System.Text.Json;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Servera.Core;
using Servera.Core.Data;
using Servera.Look;

namespace Servera.Data;

/// <summary>JSON as a tree: what holds something opens and closes. The first steps are open; deeper or long ones say what they hold.</summary>
internal static class JsonTree
{
    /// <summary>So many of a long list are shown first, and so many more each time. A longer text starts with its beginning.</summary>
    private const int First = 200, More = 1000, Long = 280;
    /// <summary>All of it is open when its text is shorter than this. The chevron of an entry has so much room.</summary>
    private const int Small = 1500, Step = 18;

    public static FrameworkElement Of(JsonElement value, int letters, Ground on)
    {
        if (JsonText.Parts(value) is not { Count: > 0 } parts) return Leaf(value, on);
        var rows = Entries(parts, value.ValueKind == JsonValueKind.Array, 0, letters < Small, on);
        // Its names stand where any other value begins, and the chevrons before them.
        rows.Margin = new(-Step, 0, 0, 0);
        return new Grid { Children = { rows } };
    }

    private static StackPanel Entries(IReadOnlyList<(string Name, JsonElement Value)> parts, bool list, int depth, bool all, Ground on)
    {
        var rows = new StackPanel();
        Go(0);
        return rows;

        void Go(int from)
        {
            var until = Math.Min(parts.Count, from + (from == 0 ? First : More));
            for (var i = from; i < until; i++) rows.Children.Add(Entry(parts[i].Name, parts[i].Value, list, depth, all, on));
            if (until < parts.Count) rows.Children.Add(Word($"Show {Format.Count(Math.Min(More, parts.Count - until))} More", on, button => { rows.Children.Remove(button); Go(until); }, Step));
        }
    }

    private static FrameworkElement Entry(string name, JsonElement value, bool list, int depth, bool all, Ground on)
    {
        var called = list ? name : JsonText.Bare(name);
        if (JsonText.Parts(value) is not { Count: > 0 } parts || JsonText.IsShort(value))
        {
            var key = Text.Say("", "caption", on: on);
            (key.FontFamily, key.VerticalAlignment) = (Text.Code, VerticalAlignment.Top);
            key.Inlines.Add(Ink(called, list ? "fg-subtle" : "fg", on));
            key.Inlines.Add(Ink(":", "fg-subtle", on));
            var says = Leaf(value, on);
            Grid.SetColumn(says, 1);
            return new Grid { Margin = new(Step, 2, 0, 2), ColumnSpacing = 7, ColumnDefinitions = { new() { Width = GridLength.Auto, MaxWidth = 320 }, new() { Width = new(1, GridUnitType.Star) } }, Children = { key, says } };
        }

        var (inner, open) = (value.ValueKind == JsonValueKind.Array, all || depth < 2 && parts.Count <= 25);
        var holds = Format.Plural(parts.Count, inner ? "item" : "field");
        var turn = new RotateTransform();
        var chevron = Icons.Drawn(Icons.ChevronRight, 14, Inks.Of("fg-subtle", on));
        (chevron.RenderTransform, chevron.RenderTransformOrigin) = (turn, new(0.5, 0.5));
        var head = Text.Say("", "caption", on: on);
        head.FontFamily = Text.Code;
        var count = Text.Say(holds, "micro", "fg-subtle", on: on);
        var button = new Button { Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Padding = new(0, 2, 8, 2), Children = { chevron, head, count } }, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new(4) }.Bare();
        var inside = new StackPanel();
        button.Click += (_, _) => { open = !open; Lay(true); };
        Lay(false);
        return new StackPanel { Children = { button, inside } };

        void Lay(bool moves)
        {
            head.Inlines.Clear();
            head.Inlines.Add(Ink(called, list ? "fg-subtle" : "fg", on));
            head.Inlines.Add(Ink($": {(inner ? "[" : "{")}{(open ? "" : inner ? " … ]" : " … }")}", "fg-subtle", on));
            count.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
            button.Named($"{name}, {holds}, {(open ? "open" : "closed")}");
            _ = Motion.To(turn, "Angle", open ? 90 : 0, moves ? "surface" : null);
            inside.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            // What is closed is not made: it may be large.
            if (!open || inside.Children.Count > 0) return;
            inside.Children.Add(new Border { Margin = new(6.5, 0, 0, 0), Padding = new(Step - 7.5, 0, 0, 0), BorderThickness = new(1, 0, 0, 0), BorderBrush = Inks.Of("border", on), Child = Entries(parts, inner, depth + 1, all, on) });
            var end = Text.Say(inner ? "]" : "}", "caption", "fg-subtle", on: on);
            (end.FontFamily, end.Margin) = (Text.Code, new(Step, 2, 0, 2));
            AutomationProperties.SetAccessibilityView(end, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
            inside.Children.Add(end);
        }
    }

    /// <summary>A value that does not open.</summary>
    private static FrameworkElement Leaf(JsonElement value, Ground on)
    {
        var says = ValueView.Written("", on);
        if (value.ValueKind == JsonValueKind.String && JsonText.Text(value) is { Length: > Long } text)
        {
            var all = false;
            Button? more = null;
            more = Word("", on, _ => { all = !all; Lay(); });
            Lay();
            return new StackPanel { Children = { says, more } };

            void Lay()
            {
                var cut = text[..Math.Min(text.Length, all ? ValueView.Most : char.IsHighSurrogate(text[Long - 1]) ? Long - 1 : Long)];
                says.Inlines.Clear();
                says.Inlines.Add(Ink(cut.Length < text.Length ? JsonText.Quote(cut)[..^1] + "…" : JsonText.Quote(cut), "syntax-string", on));
                ((TextBlock)more!.Content).Text = all ? "Show Less" : $"Show All {Format.Count(text.Length)} Characters";
                more.Named(((TextBlock)more.Content).Text);
            }
        }
        Write(says.Inlines, value, on);
        return says;
    }

    private static void Write(InlineCollection to, JsonElement value, Ground on)
    {
        if (JsonText.Parts(value) is not { } parts)
        {
            to.Add(Ink(JsonText.Plain(value), value.ValueKind switch { JsonValueKind.String => "syntax-string", JsonValueKind.Number => "syntax-number", _ => "syntax-literal" }, on));
            return;
        }
        var list = value.ValueKind == JsonValueKind.Array;
        if (parts.Count == 0) { to.Add(Ink(list ? "[]" : "{}", "fg-subtle", on)); return; }
        for (var i = 0; i < parts.Count; i++)
        {
            to.Add(Ink(i == 0 ? "[ " : ", ", "fg-subtle", on));
            Write(to, parts[i].Value, on);
        }
        to.Add(Ink(" ]", "fg-subtle", on));
    }

    private static Run Ink(string text, string ink, Ground on) => new() { Text = text, Foreground = Inks.Of(ink, on) };

    private static Button Word(string name, Ground on, Action<Button> act, double inset = 0)
    {
        var says = Text.Say(name, "micro", "fg-muted", FontWeights.Medium, on);
        var button = new Button { Content = says, Margin = new(inset, 2, 0, 4), HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new(4) }.Bare().Named(name);
        button.Click += (_, _) => act(button);
        return button;
    }
}
