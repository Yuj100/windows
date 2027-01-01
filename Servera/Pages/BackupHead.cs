using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Servera.Core;
using Servera.Core.Backups;
using Servera.Look;
using Windows.Foundation;

namespace Servera.Pages;

/// <summary>From when the data can be brought back, or what stands in the way of it; then what else is known.</summary>
internal sealed partial class BackupHead : UserControl
{
    /// <summary>Everything under the title begins where its words do.</summary>
    private const double Left = 26;

    /// <param name="tests">Opens what the test restores found.</param>
    public BackupHead(BackupHeadline says, bool wide, Action? tests)
    {
        var head = new StateHead(new Word(says.Title, says.Tone, says.Busy));
        head.Say(says.Aside);
        var all = new StackPanel { Spacing = 6, Children = { head } };
        var under = new StackPanel { Spacing = 8, Margin = new(Left, 0, 0, 0) };
        if (says.Trouble?.Reason is { Length: > 0 } reason)
        {
            var why = Text.Say(reason, ink: "danger");
            (why.TextWrapping, why.IsTextSelectionEnabled) = (TextWrapping.Wrap, true);
            under.Children.Add(why);
        }
        if (says.Facts.Count > 0) under.Children.Add(new FactLine(says.Facts.Select(one => Said(one, tests)), wide));
        if (under.Children.Count > 0) all.Children.Add(under);
        Content = all;
    }

    /// <summary>While nothing is known: as many lines as it most likely says.</summary>
    public static StackPanel Bones(bool wide)
    {
        var (title, facts) = (Parts.Bone(wide ? 320 : 240, height: 20), Parts.Bone(176));
        (title.Margin, facts.Margin) = (new(0, 8, 0, 8), new(Left, 4, 0, 4));
        return new() { Spacing = 6, Children = { title, facts } };
    }

    private static FrameworkElement Said(BackupFact fact, Action? tests)
    {
        var says = Text.Say(fact.Text, ink: "fg-muted");
        says.TextWrapping = TextWrapping.Wrap;
        if (fact.Kind != FactKind.Test || tests == null) return says;
        // Words that open something, as quiet as those beside them.
        var button = new Button { Content = says, CornerRadius = new(4) }.Bare().Named(fact.Text);
        button.PointerEntered += (_, _) => says.Foreground = Inks.Of("fg");
        button.PointerExited += (_, _) => says.Foreground = Inks.Of("fg-muted");
        button.Click += (_, _) => tests();
        return button;
    }

    /// <summary>What is known, in one line where that fits, else a line each.</summary>
    private sealed partial class FactLine : Panel
    {
        private const double Apart = 3, Lines = 4;
        private readonly bool _wide;
        private bool _line;

        public FactLine(IEnumerable<FrameworkElement> facts, bool wide)
        {
            _wide = wide;
            foreach (var fact in facts)
            {
                // Every second one is the dot between two.
                if (Children.Count > 0) Children.Add(Text.Say("·", ink: "fg-subtle"));
                Children.Add(fact);
            }
        }

        protected override Size MeasureOverride(Size available)
        {
            foreach (var one in Children) one.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
            var width = Children.Sum(one => one.DesiredSize.Width) + (Children.Count - 1) * 2 * Apart;
            _line = Children.Count == 1 || _wide && width <= available.Width;
            if (_line && width <= available.Width) return new(width, Children.Max(one => one.DesiredSize.Height));
            _line = false;
            var facts = Children.Where((_, i) => i % 2 == 0).ToArray();
            foreach (var one in facts) one.Measure(new(available.Width, double.PositiveInfinity));
            return new(facts.Max(one => one.DesiredSize.Width), facts.Sum(one => one.DesiredSize.Height) + (facts.Length - 1) * Lines);
        }

        protected override Size ArrangeOverride(Size size)
        {
            double x = 0, y = 0;
            for (var i = 0; i < Children.Count; i++)
            {
                var (one, dot) = (Children[i], i % 2 == 1);
                var (wide, tall) = (one.DesiredSize.Width, one.DesiredSize.Height);
                if (_line) { one.Arrange(new(x, (size.Height - tall) / 2, wide, tall)); x += wide + 2 * Apart; }
                else if (!dot) { one.Arrange(new(0, y, wide, tall)); y += tall + Lines; }
                if (dot) one.Opacity = _line ? 1 : 0;
            }
            return size;
        }
    }
}
