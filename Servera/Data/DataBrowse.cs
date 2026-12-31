using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Servera.Core.Data;
using Servera.Core.Model;
using Servera.Look;
using Servera.Pages;

namespace Servera.Data;

/// <summary>
/// What a database holds: its names, and beside them what the open one is. In a narrow window the names are one page, and what is
/// open the next.
/// </summary>
internal abstract partial class DataBrowse : UserControl
{
    /// <summary>What was open last in a database, as long as the app runs.</summary>
    private static readonly Dictionary<(Guid Service, Guid? Environment), string> Opened = [];
    private readonly Route _route;
    private readonly (Guid, Guid?) _key;
    private readonly double _names;
    private readonly Grid _all = new() { ColumnDefinitions = { new(), new() { Width = new(1, GridUnitType.Star) } } };
    private readonly TextBlock _words = Text.Say("", "caption", "fg-muted").Digits();
    private readonly RotateTransform _turn = new();
    private readonly DispatcherTimer _told = new() { Interval = TimeSpan.FromSeconds(4) };
    private string? _count;
    private bool _busy, _turns, _telling;

    /// <param name="names">So wide are the names beside what they open.</param>
    protected DataBrowse(OpenService service, Route route, double names)
    {
        (_route, _names, _key) = (route, names, (service.Item.Service.Id, service.Project.Environment));
        Source = service.Installation.Data(service.Item.Service.Id, service.Project.Environment);
        Content = _all;
        IsTabStop = false;
        _words.Margin = new(8, 0, 8, 0);
        AutomationProperties.SetLiveSetting(_words, AutomationLiveSetting.Polite);
        var arrow = Icons.Drawn(Icons.RotateCw, 18, Inks.Of("fg"));
        (arrow.RenderTransform, arrow.RenderTransformOrigin) = (_turn, new(0.5, 0.5));
        var again = Parts.Quiet(new Border { Width = 36, Height = 36, Child = arrow }, "Reload", "Reload (F5)");
        again.VerticalAlignment = VerticalAlignment.Center;
        again.Click += (_, _) => _ = Load();
        Side = new() { Orientation = Orientation.Horizontal, Children = { _words, again } };
        _told.Tick += (_, _) => { _told.Stop(); _telling = false; Words(); };
    }

    protected DataSource Source { get; }

    /// <summary>What stands in the line over it: in its middle, and at its end.</summary>
    public virtual FrameworkElement? Middle => null;
    public StackPanel Side { get; }

    /// <summary>What lies over all of the page, or nothing any more.</summary>
    public required Action<RowPage?> Over { get; init; }
    /// <summary>What is open is something else: the line over it says so.</summary>
    public required Action Turned { get; init; }

    /// <summary>There is room for the names beside what they open.</summary>
    public bool Wide { get; set { if (field != value) { field = value; Lay(); } } } = true;

    /// <summary>What somebody asked for, by a link or by its name.</summary>
    protected string? Asked { get; private set; }

    protected string? Last { get => Opened.GetValueOrDefault(_key); set { if (value == null) Opened.Remove(_key); else Opened[_key] = value; } }

    /// <summary>In a narrow window: what is open has the page for itself.</summary>
    public bool Alone => !Wide && Asked != null;

    /// <summary>What the page of its own is called.</summary>
    public string Called => Asked is { } asked ? Word(asked) : "";

    public void Show(string? open)
    {
        Asked = open;
        Lay();
    }

    /// <summary>A name was pressed.</summary>
    protected void Choose(string id)
    {
        var next = _route.Place.Open(new DataPlace(Open: id));
        // On the names it is one place, whatever is open beside them.
        if (Wide) { _route.Settle(next); Show(id); } else _route.Go(next);
    }

    /// <summary>In a narrow window: back to the names.</summary>
    public void Leave() => _route.Go(_route.Place.Open(new()));

    /// <summary>All of it is asked for once more, and what was read stays until then.</summary>
    public abstract Task Load();
    public abstract void Search();
    /// <returns>Whether something was marked or open, and is not any more.</returns>
    public abstract bool LetGo();
    public abstract void Dress();
    public abstract void Close();
    /// <summary>What a person calls it.</summary>
    protected abstract string Word(string id);

    /// <summary>The names, and what the open one is; null where there is nothing beside the names.</summary>
    protected abstract (FrameworkElement? Names, FrameworkElement? Open) Parted();

    /// <summary>It is in view, or will be with the page.</summary>
    protected bool Shows(FrameworkElement part) => _all.Children.Contains(part);

    protected void Lay()
    {
        var (names, open) = Parted();
        // Without names, what is there says why.
        if (!Wide && names != null) { if (Asked == null) open = null; else names = null; }
        _all.ColumnDefinitions[0].Width = names == null ? new(0) : open == null ? new(1, GridUnitType.Star) : new(_names);
        _all.ColumnDefinitions[1].Width = open == null ? new(0) : new(1, GridUnitType.Star);
        foreach (var gone in _all.Children.Where(one => one != names && one != open).ToArray()) _all.Children.Remove(gone);
        foreach (var (part, at) in new[] { (names, 0), (open, 1) })
        {
            if (part == null) continue;
            Grid.SetColumn(part, at);
            // Alone they stand as far from one edge as from the other.
            if (part == names && names is Grid list) list.Padding = new(0, 0, Wide ? 0 : 8, 0);
            // Its parent would not be told before the page is on the screen.
            if (!Shows(part)) _all.Children.Add(part);
        }
        if (!_telling) Words();
        Turned();
        Laid();
    }

    /// <summary>The line over it has taken what it shows, or given it back.</summary>
    protected virtual void Laid() { }

    /// <summary>How many there are, and whether something is on its way.</summary>
    protected void Say(string? count, bool busy)
    {
        (_count, _busy) = (count, busy);
        if (!_telling) Words();
        if (busy && !_turns && Motion.On) Turn();
    }

    /// <summary>For a moment, in the place of the count.</summary>
    /// <param name="stays">Until something else is told.</param>
    protected void Tell(string what, bool stays = false)
    {
        _told.Stop();
        _telling = true;
        if (!stays) _told.Start();
        (_words.Text, _words.Visibility) = (what, Visibility.Visible);
        FrameworkElementAutomationPeer.FromElement(_words)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void Words() => (_words.Text, _words.Visibility) = (_count ?? "", _count == null || !Wide ? Visibility.Collapsed : Visibility.Visible);

    /// <summary>Its arrow goes around for as long as it takes, and always all the way.</summary>
    private async void Turn()
    {
        _turns = true;
        do
        {
            var round = Motion.Story(_turn, "Angle", new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation { From = 0, To = 360, Duration = TimeSpan.FromMilliseconds(800) });
            var done = new TaskCompletionSource();
            round.Completed += (_, _) => done.TrySetResult();
            round.Begin();
            await done.Task;
        }
        while (_busy && IsLoaded);
        _turns = false;
    }

    /// <summary>The shape of names, where they will stand.</summary>
    protected static StackPanel Bones(params int[] widths)
    {
        var all = new StackPanel { Padding = new(34, 0, 12, 0) }.Named("Loading");
        foreach (var width in widths) all.Children.Add(new Border { Height = 36, Child = Parts.Bone(width) });
        return all;
    }
}
