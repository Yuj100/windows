using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Servera.Core;
using Windows.Foundation;

namespace Servera.Look;

/// <summary>How something is, large, and what else there is to know about it: in one line where it fits, else under the word.</summary>
internal sealed partial class StateHead : Panel
{
    private const double Tall = 36, Dot = 12, AfterDot = 14, Gap = 12, Under = 2;
    private readonly TextBlock _title, _aside;
    private readonly FrameworkElement _dot;
    private bool _beside;

    public StateHead(Word word)
    {
        _dot = Parts.Dot(word.Tone, word.Busy);
        (_dot.Width, _dot.Height) = (Dot, Dot);
        _title = Text.Say(word.Label, "heading", weight: FontWeights.SemiBold);
        _aside = Text.Say("", "lead", "fg-muted").Digits();
        AutomationProperties.SetHeadingLevel(_title, AutomationHeadingLevel.Level1);
        foreach (var part in new UIElement[] { _dot, _title, _aside }) Children.Add(part);
    }

    /// <param name="exactly">What stands behind the words, when the pointer rests on them.</param>
    public void Say(string? aside, string? exactly = null)
    {
        _aside.Text = aside ?? "";
        ToolTipService.SetToolTip(_aside, exactly);
    }

    protected override Size MeasureOverride(Size available)
    {
        var room = Math.Max(0, available.Width - Dot - AfterDot);
        _dot.Measure(new(Dot, Dot));
        _title.Measure(new(room, double.PositiveInfinity));
        _aside.Measure(new(room, double.PositiveInfinity));
        _beside = _aside.Text.Length == 0 || _title.DesiredSize.Width + Gap + _aside.DesiredSize.Width <= room;
        return new(available.Width, Math.Max(Tall, _title.DesiredSize.Height) + (_beside ? 0 : Under + _aside.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size size)
    {
        const double left = Dot + AfterDot;
        var tall = Math.Max(Tall, _title.DesiredSize.Height);
        var top = (tall - _title.DesiredSize.Height) / 2;
        _dot.Arrange(new(0, (tall - Dot) / 2, Dot, Dot));
        _title.Arrange(new(left, top, _title.DesiredSize.Width, _title.DesiredSize.Height));
        // On the line the word is written on.
        var (x, y) = _beside ? (left + _title.DesiredSize.Width + Gap, top + _title.BaselineOffset - _aside.BaselineOffset) : (left, tall + Under);
        _aside.Arrange(new(x, y, _aside.DesiredSize.Width, _aside.DesiredSize.Height));
        return size;
    }
}
