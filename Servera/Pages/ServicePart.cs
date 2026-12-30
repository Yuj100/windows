using System.Text.Json.Serialization.Metadata;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Servera.Core.Model;

namespace Servera.Pages;

/// <summary>A service whose page is open, and where its answers come from.</summary>
internal sealed record OpenService(Installation Installation, OpenProject Project, CanvasService Item)
{
    /// <param name="what">"metrics?since=24h".</param>
    public Task<T?> Ask<T>(string what, JsonTypeInfo<T> type) where T : class => Installation.Ask(Item.Service.Id, what, Project.Environment, type);

    /// <summary>It is a person, and another one than who looks at it.</summary>
    public bool IsElse(Guid? person) => person != null && person != Installation.Me?.User.Id;
}

/// <summary>A part of a service's page.</summary>
internal abstract partial class ServicePart : UserControl
{
    /// <summary>There is room for things side by side.</summary>
    public bool Wide { get; set { if (field != value) { field = value; Lay(); } } } = true;

    /// <summary>Something in it is under way, and its time is counted by the second.</summary>
    public virtual bool Going => false;

    public virtual Task Load() => Task.CompletedTask;

    /// <summary>Another time to count from.</summary>
    public virtual void Tick(DateTimeOffset now) { }

    /// <summary>Its parts stand differently where there is less room.</summary>
    protected virtual void Lay() { }

    /// <summary>What it says now, with the keys on the same row as before.</summary>
    protected void Show(FrameworkElement said)
    {
        var taken = Content == null ? -1 : Buttons(Content).ToList().FindIndex(one => one.FocusState != FocusState.Unfocused);
        Content = said;
        if (taken < 0) return;
        // Its rows have buttons once they are laid out.
        UpdateLayout();
        var buttons = Buttons(said).ToArray();
        if (buttons.Length > 0) buttons[Math.Min(taken, buttons.Length - 1)].Focus(FocusState.Programmatic);
    }

    private static IEnumerable<Button> Buttons(DependencyObject under) => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(under))
        .Select(i => VisualTreeHelper.GetChild(under, i)).SelectMany(one => one is Button button ? new[] { button } : Buttons(one));
}
