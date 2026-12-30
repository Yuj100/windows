using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Servera.Core;
using Windows.Foundation;

namespace Servera.Look;

/// <summary>
/// How something is, large, with its sign before it and what else there is to know about it: in one line where it fits, else under
/// the word.
/// </summary>
internal sealed partial class StateHead : Panel
{
    private const double Tall = 36, Gap = 12, Under = 2;
    private readonly TextBlock _title, _aside;
    private readonly FrameworkElement _sign;
    /// <summary>How wide the sign is, and where the words begin after it.</summary>
    private readonly double _wide, _left;
    private bool _beside;

    public StateHead(Word word) : this(Parts.Dot(word.Tone, word.Busy), 12, 14) => _title.Text = word.Label;

    /// <param name="after">Between the sign and the words.</param>
    public StateHead(FrameworkElement sign, double wide, double after)
    {
        (_sign, _wide, _left) = (sign, wide, wide + after);
        (sign.Width, sign.Height) = (wide, wide);
        _title = Text.Say("", "heading", weight: FontWeights.SemiBold);
        _title.TextWrapping = TextWrapping.Wrap;
        _aside = Text.Say("", "lead", "fg-muted").Digits();
        AutomationProperties.SetHeadingLevel(_title, AutomationHeadingLevel.Level1);
        foreach (var part in new UIElement[] { sign, _title, _aside }) Children.Add(part);
    }

    public string Title { set => _title.Text = value; }

    /// <param name="exactly">What stands behind the words, when the pointer rests on them.</param>
    public void Say(string? aside, string? exactly = null)
    {
        _aside.Text = aside ?? "";
        ToolTipService.SetToolTip(_aside, exactly);
    }

    protected override Size MeasureOverride(Size available)
    {
        var room = Math.Max(0, available.Width - _left);
        _sign.Measure(new(_wide, _wide));
        _title.Measure(new(room, double.PositiveInfinity));
        _aside.Measure(new(room, double.PositiveInfinity));
        _beside = _aside.Text.Length == 0 || _title.DesiredSize.Width + Gap + _aside.DesiredSize.Width <= room;
        return new(available.Width, Math.Max(Tall, _title.DesiredSize.Height) + (_beside ? 0 : Under + _aside.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size size)
    {
        var tall = Math.Max(Tall, _title.DesiredSize.Height);
        var top = (tall - _title.DesiredSize.Height) / 2;
        // Beside the first line of the word.
        _sign.Arrange(new(0, (Tall - _wide) / 2, _wide, _wide));
        _title.Arrange(new(_left, top, _title.DesiredSize.Width, _title.DesiredSize.Height));
        // On the line the word is written on.
        var (x, y) = _beside ? (_left + _title.DesiredSize.Width + Gap, top + _title.BaselineOffset - _aside.BaselineOffset) : (_left, tall + Under);
        _aside.Arrange(new(x, y, _aside.DesiredSize.Width, _aside.DesiredSize.Height));
        return size;
    }
}
