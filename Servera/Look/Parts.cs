using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Servera.Core;
using Windows.ApplicationModel.DataTransfer;
using Windows.UI.ViewManagement;

namespace Servera.Look;

/// <summary>The small parts everything is made of.</summary>
internal static class Parts
{
    /// <summary>A button without a look of its own: what is in it is all there is.</summary>
    public static T Bare<T>(this T button) where T : Button
    {
        button.Style = (Style)Application.Current.Resources["Bare"];
        return button;
    }

    /// <summary>A button in the bar: nothing until the pointer is on it, then a quiet capsule.</summary>
    public static Button Quiet(UIElement content, string name, string? hint = null)
    {
        var button = new Button { Style = (Style)Application.Current.Resources["Quiet"], Content = content, Background = Inks.Of("surface-2") }.Named(name);
        if (hint != null) ToolTipService.SetToolTip(button, hint);
        return button;
    }

    /// <summary>A button with a word in it, on a ground of its own.</summary>
    public static Button Pill(string word)
    {
        var text = Text.Say(word, "body", weight: Microsoft.UI.Text.FontWeights.Medium);
        text.Margin = new(16, 0, 16, 0);
        var ground = new Border { Background = Inks.Of("surface-2"), CornerRadius = new(18), Height = 36, Child = text };
        var button = Quiet(ground, word);
        (button.Background, button.Padding) = (Inks.Of("surface-3"), new(0));
        button.PointerEntered += (_, _) => ground.Background = Inks.Of("surface-3");
        button.PointerExited += (_, _) => ground.Background = Inks.Of("surface-2");
        return button;
    }

    /// <summary>Takes a value away: into the clipboard, and says for a moment that it is there.</summary>
    /// <param name="secret">There is a password in it: Windows keeps it out of the list of what was copied (Win+V) and off the person's other devices.</param>
    public static Button Copy(string value, string name, Ground on, bool secret = false)
    {
        var (copy, done) = (Icons.Drawn(Icons.Copy, 16, Inks.Of("fg-muted", on)), Icons.Drawn(Icons.Check, 16, Inks.Of("fg-muted", on)));
        done.Opacity = 0;
        var button = Quiet(new Grid { Width = 32, Height = 32, Children = { copy, done } }, name, name);
        (button.Background, button.MinHeight, button.VerticalAlignment) = (Inks.Of("surface-2", on), 32, VerticalAlignment.Center);
        var times = 0;
        button.Click += async (_, _) =>
        {
            if (!Taken(value, secret)) return;
            var time = ++times;
            Says(true);
            await Task.Delay(1600);
            if (time == times) Says(false);
        };
        return button;

        void Says(bool copied) { (copy.Opacity, done.Opacity) = copied ? (0, 1) : (1, 0); button.Named(copied ? "Copied" : name); }
    }

    /// <returns>Whether it is in the clipboard.</returns>
    private static bool Taken(string value, bool secret)
    {
        var taken = new DataPackage();
        taken.SetText(value);
        var there = false;
        try
        {
            there = Clipboard.SetContentWithOptions(taken, new() { IsAllowedInHistory = !secret, IsRoamable = !secret });
            // Else it would go with the app.
            if (there) Clipboard.Flush();
        }
        // Another program may be holding it.
        catch (COMException) { }
        return there;
    }

    /// <summary>What a screen reader calls it.</summary>
    public static T Named<T>(this T element, string name) where T : DependencyObject
    {
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(element, name);
        return element;
    }

    /// <summary>For what is drawn in the screen's points: when it is there, and again when its window is on a screen with another scale.</summary>
    public static void OnScale(this FrameworkElement element, Action<double> draw)
    {
        XamlRoot? root = null;
        double scale = 0;
        // The root outlives its elements: one that listened on would stay with it.
        element.Loaded += (_, _) => { Leave(); root = element.XamlRoot; root.Changed += Look; Look(root, null); };
        element.Unloaded += (_, _) => Leave();

        void Leave() { if (root != null) root.Changed -= Look; (root, scale) = (null, 0); }
        void Look(XamlRoot sender, XamlRootChangedEventArgs? e) { if (sender.RasterizationScale != scale) draw(scale = sender.RasterizationScale); }
    }

    /// <summary>A state, at a glance.</summary>
    /// <param name="busy">Something is under way: it breathes.</param>
    public static Ellipse Dot(Tone tone, bool busy = false)
    {
        var dot = new Ellipse { Width = 8, Height = 8, Fill = Inks.Of(Inks.Dot(tone)), VerticalAlignment = VerticalAlignment.Center };
        if (busy && Motion.On)
        {
            var breath = Motion.Story(dot, "Opacity", new DoubleAnimation { From = 1, To = 0.35, Duration = TimeSpan.FromSeconds(0.7), AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
            // What never ends goes on without its dot too, and costs as much.
            dot.Loaded += (_, _) => { if (dot.IsLoaded) breath.Begin(); };
            dot.Unloaded += (_, _) => breath.Stop();
        }
        return dot;
    }

    public static Rectangle Hairline(Ground on) => new() { Height = 1, Fill = Inks.Of("border", on) };

    /// <summary>What hangs from the bar over the page, and in a small window over its edge.</summary>
    public static Flyout Over(UIElement content, double width) => new()
    {
        Content = content,
        Placement = FlyoutPlacementMode.BottomEdgeAlignedRight,
        ShouldConstrainToRootBounds = false,
        FlyoutPresenterStyle = Floating(typeof(FlyoutPresenter), "panel", (Control.PaddingProperty, new Thickness(0)),
            (ScrollViewer.HorizontalScrollModeProperty, ScrollMode.Disabled), (ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled),
            (FrameworkElement.WidthProperty, width), (FrameworkElement.MaxWidthProperty, width), (FrameworkElement.MaxHeightProperty, 560.0)),
    };

    /// <summary>The system's own menu, on our ground.</summary>
    public static MenuFlyout Menu() => new() { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft, ShouldConstrainToRootBounds = false, MenuFlyoutPresenterStyle = Floating(typeof(MenuFlyoutPresenter), "menu") };

    /// <summary>What floats is opaque, a step lighter in the dark.</summary>
    private static Style Floating(System.Type what, string corner, params (DependencyProperty Property, object Value)[] more)
    {
        var look = new Style(what);
        look.Setters.Add(new Setter(Control.BackgroundProperty, Inks.Of("surface", Ground.Over)));
        look.Setters.Add(new Setter(Control.BorderBrushProperty, Inks.Of("border-strong")));
        look.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
        look.Setters.Add(new Setter(Control.CornerRadiusProperty, new CornerRadius(DesignTokens.Corner(corner))));
        foreach (var (property, value) in more) look.Setters.Add(new Setter(property, value));
        return look;
    }
}

/// <summary>How things change over: with the dashboard's times and curve, or at once where Windows has animations turned off.</summary>
internal static class Motion
{
    public static bool On => new UISettings().AnimationsEnabled;

    /// <param name="time">"press", "surface", "panel": the design tokens' times. Without one it is there at once.</param>
    /// <param name="from">Where it starts, if not where it is. What was moved here before holds its last value, whatever is set on it.</param>
    public static Task To(DependencyObject what, string property, double to, string? time = null, double? from = null)
    {
        var way = new DoubleAnimationUsingKeyFrames { EnableDependentAnimation = true };
        if (from is { } start) way.KeyFrames.Add(new DiscreteDoubleKeyFrame { Value = start, KeyTime = TimeSpan.Zero });
        // The curve is the tokens' "out-soft".
        way.KeyFrames.Add(new SplineDoubleKeyFrame { Value = to, KeyTime = On && time != null ? DesignTokens.Duration(time) : TimeSpan.Zero, KeySpline = new() { ControlPoint1 = new(0.22, 1), ControlPoint2 = new(0.36, 1) } });
        var done = new TaskCompletionSource();
        var story = Story(what, property, way);
        story.Completed += (_, _) => done.TrySetResult();
        story.Begin();
        return done.Task;
    }

    /// <summary>What was just put in its place is on the screen.</summary>
    public static Task Seen()
    {
        var (seen, frames) = (new TaskCompletionSource(), 0);
        CompositionTarget.Rendering += Next;
        return seen.Task;

        void Next(object? sender, object e)
        {
            if (++frames < 3) return;
            CompositionTarget.Rendering -= Next;
            seen.SetResult();
        }
    }

    public static Storyboard Story(DependencyObject what, string property, Timeline way)
    {
        Storyboard.SetTarget(way, what);
        Storyboard.SetTargetProperty(way, property);
        return new() { Children = { way } };
    }
}
