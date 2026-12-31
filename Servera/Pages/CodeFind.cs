using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Servera.Core;
using Servera.Look;
using Windows.System;
using Windows.UI.Core;

namespace Servera.Pages;

/// <summary>The search in a file, over its corner: what to look for, which of how many, and on to the next.</summary>
internal sealed partial class CodeFind : UserControl
{
    private readonly CodeView _view;
    private readonly TextBox _word;
    private readonly TextBlock _count = Text.Say("", "caption", "fg-muted", on: Ground.Over).Digits();
    private readonly Button _before, _next;

    /// <param name="close">It is over.</param>
    public CodeFind(CodeView view, Action close)
    {
        _view = view;
        _word = new TextBox { Style = (Style)Application.Current.Resources["Line"], Width = 180, FontFamily = Text.Inter, FontSize = DesignTokens.Type("body"), Foreground = Inks.Of("fg", Ground.Over), IsSpellCheckEnabled = false }.Named("Search");
        var prompt = Text.Say("Search", "body", "fg-subtle", on: Ground.Over);
        prompt.IsHitTestVisible = false;
        AutomationProperties.SetAccessibilityView(prompt, AccessibilityView.Raw);
        _count.Margin = new(6, 0, 6, 0);
        AutomationProperties.SetLiveSetting(_count, AutomationLiveSetting.Polite);
        (_before, _next) = (Sign(Icons.ChevronUp, "Previous", () => _view.Next(-1)), Sign(Icons.ChevronDown, "Next", () => _view.Next(1)));
        var line = new StackPanel { Orientation = Orientation.Horizontal, Height = 42, Padding = new(14, 0, 4, 0) };
        foreach (var part in new FrameworkElement[] { new Border { Margin = new(0, 0, 8, 0), Child = Icons.Drawn(Icons.Search, 16, Inks.Of("fg-muted", Ground.Over)) }, new Grid { Children = { prompt, _word } }, _count, _before, _next, Sign(Icons.X, "Close", close) }) line.Children.Add(part);
        var ground = Parts.Raised(line, "menu");
        ground.CornerRadius = new(14);
        Content = ground;
        IsTabStop = false;
        _word.TextChanged += (_, _) =>
        {
            prompt.Visibility = _word.Text == "" ? Visibility.Visible : Visibility.Collapsed;
            _view.Find(_word.Text);
            Say();
        };
        _word.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (VirtualKey.Enter or VirtualKey.Escape)) return;
            e.Handled = true;
            if (e.Key == VirtualKey.Escape) close(); else Next();
        };
        Say();
    }

    /// <summary>The keys are here, on the word that is looked for.</summary>
    /// <param name="word">Another one.</param>
    public void Take(string? word)
    {
        // The last one is still meant. What is written in the field is told of a moment later.
        if (word == null || word == _word.Text) _view.Find(_word.Text); else _word.Text = word;
        Say();
        _word.Focus(FocusState.Programmatic);
        _word.SelectAll();
    }

    /// <summary>On to the next one, or with Shift back to the one before.</summary>
    public void Next()
    {
        _view.Next(InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down) ? -1 : 1);
        Say();
    }

    /// <summary>Another file, or what is new in it.</summary>
    public void Say()
    {
        var (count, at) = _view.Found;
        _count.Text = _word.Text == "" ? "" : count == 0 ? "None" : $"{at} of {count}";
        _count.Visibility = _word.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        _before.IsEnabled = _next.IsEnabled = count > 1;
        FrameworkElementAutomationPeer.FromElement(_count)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private Button Sign(string icon, string name, Action act)
    {
        var button = Parts.Quiet(new Grid { Width = 32, Height = 32, Children = { Icons.Drawn(icon, 16, Inks.Of("fg", Ground.Over)) } }, name, name);
        (button.Background, button.MinHeight, button.VerticalAlignment) = (Inks.Of("surface-3", Ground.Over), 32, VerticalAlignment.Center);
        button.Click += (_, _) => { act(); Say(); };
        return button;
    }
}
