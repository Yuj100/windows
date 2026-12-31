using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Servera.Core;
using Servera.Core.Data;
using Servera.Core.Frame;
using Servera.Core.Log;
using Servera.Core.Model;
using Servera.Data;
using Servera.Look;

namespace Servera.Pages;

/// <summary>The data of a database, as large as the page. Until someone can sign in, it is read here and written nowhere.</summary>
internal sealed partial class DataPage : UserControl
{
    private readonly OpenService _service;
    private readonly Route _route;
    private readonly Border _lead = new(), _middle = new(), _side = new(), _place = new();
    private readonly Grid _line;
    private readonly Grid _all;
    private DataPlace _at;
    private string? _engine;
    private DataBrowse? _browse;
    private RowPage? _row;
    /// <summary>The view the segments say is open, while they are there.</summary>
    private DataView? _said;
    /// <summary>There was room for things side by side when it was laid out.</summary>
    private bool _wide = true;

    public DataPage(OpenService service, Route route, DataPlace at)
    {
        (_service, _route, _at) = (service, route, at);
        _line = new() { Height = 60, ColumnSpacing = 16, ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = new(1, GridUnitType.Star) }, new() { Width = GridLength.Auto } }, Children = { _lead, _middle, _side } };
        Grid.SetColumn(_middle, 1);
        Grid.SetColumn(_side, 2);
        foreach (var part in new[] { _lead, _middle, _side }) part.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetRow(_place, 1);
        Content = _all = new() { RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = new(1, GridUnitType.Star) } }, Children = { _line, _place } };
        SizeChanged += (_, e) => Fit(e.NewSize.Width);
        Unloaded += (_, _) => Leave();
        Fit(double.PositiveInfinity);
    }

    /// <summary>Nobody looks at it any more.</summary>
    public void Leave() => _browse?.Close();

    public async Task Load()
    {
        if (_browse != null) { if (_at.View == DataView.Browse) await _browse.Load(); return; }
        var item = _service.Item;
        if (item.Deployment?.Status != "active") { Alone(new EmptyPage($"{item.Service.Name} is {item.Condition.Word.Label.ToLowerInvariant()}")); return; }
        _engine ??= DataEngine.Of(item.Service.Template);
        if (_engine == null)
        {
            try { _engine = await _service.Installation.Data(item.Service.Id, _service.Project.Environment).Engine(); }
            catch (LogUnread e) { Alone(new EmptyPage("This database could not be read", e.Message, ("Try Again", () => _ = Load()))); return; }
        }
        // Somebody may have asked twice.
        if (_browse != null) return;
        _browse = _engine switch
        {
            "postgres" or "mysql" => new TableBrowse(_service, _route) { Over = Over, Turned = Turned },
            "redis" => new KeyBrowse(_service, _route) { Over = Over, Turned = Turned },
            _ => null,
        };
        if (_browse == null && _engine != "mongo") { Alone(new EmptyPage("This database cannot be browsed", "servera connect opens it in its own client.")); return; }
        _line.Visibility = Visibility.Visible;
        if (_browse != null) (_browse.Wide, _side.Child) = (_wide, _browse.Side);
        Show(_at);
        if (_browse != null) await _browse.Load();
    }

    /// <summary>There is only this to say.</summary>
    private void Alone(EmptyPage page) => (_line.Visibility, _place.Child) = (Visibility.Collapsed, page);

    /// <summary>What someone asked for, by a link or on the way back.</summary>
    public void Show(DataPlace at)
    {
        _at = at;
        if (_engine == null || _line.Visibility == Visibility.Collapsed) return;
        if (at.View == DataView.Browse) _browse?.Show(at.Open); else Over(null);
        _place.Child = at.View != DataView.Browse ? EmptyPage.Coming(at.View.ToString()) : (UIElement?)_browse ?? EmptyPage.Coming("Documents");
        Turned();
    }

    // MARK: The line over it

    private void Fit(double width)
    {
        var wide = width >= PageRoom.Wide;
        _all.Margin = new(0, double.IsInfinity(width) ? BarRoom.Height : BarRoom.Depth(width), 0, 0);
        _line.Padding = new(wide ? 20 : 16, 0, wide ? 20 : 16, 0);
        if (_wide == wide) return;
        _wide = wide;
        _row?.Wide = wide;
        if (_browse != null) _browse.Wide = wide;
    }

    private void Turned()
    {
        var browses = _at.View == DataView.Browse && _browse != null;
        // A table in a narrow window has the page for itself: its name leads back.
        if (browses && _browse!.Alone) (_lead.Child, _said) = (Titled(_browse.Called), null);
        else if (_said != _at.View)
        {
            _said = _at.View;
            _lead.Child = new Segments("View", Ground.Page, Enum.GetNames<DataView>(), (int)_at.View, one => Turn((DataView)one), tight: true);
        }
        var middle = browses ? _browse!.Middle : null;
        if (_middle.Child != middle) _middle.Child = middle;
        _side.Visibility = browses ? Visibility.Visible : Visibility.Collapsed;
        // A long name has the room of the middle too.
        Grid.SetColumnSpan(_lead, browses && _browse!.Alone ? 2 : 1);
    }

    private void Turn(DataView view)
    {
        var next = _route.Place.Open(new DataPlace(view));
        _said = view;
        _route.Settle(next);
        Show(next.Data);
    }

    private Grid Titled(string name)
    {
        var back = Parts.Round(Icons.ChevronLeft, "Back");
        (back.Margin, back.VerticalAlignment) = (new(-8, 0, 0, 0), VerticalAlignment.Center);
        back.Click += (_, _) => _browse!.Leave();
        var says = Text.Say(name, "subtitle", weight: FontWeights.SemiBold);
        AutomationProperties.SetHeadingLevel(says, AutomationHeadingLevel.Level1);
        ToolTipService.SetToolTip(says, name);
        Grid.SetColumn(says, 1);
        return new() { ColumnSpacing = 4, ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = new(1, GridUnitType.Star) } }, Children = { back, says } };
    }

    /// <summary>A row lies over all of the page, or does not any more.</summary>
    private async void Over(RowPage? row)
    {
        var was = _row;
        _row = row;
        if (row != null)
        {
            row.Wide = _wide;
            Grid.SetRowSpan(row, 2);
            _all.Children.Add(row);
            row.Focus(FocusState.Programmatic);
            await Motion.To(row, "Opacity", 1, "surface", from: 0);
        }
        if (was == null) return;
        was.IsHitTestVisible = false;
        if (row == null) await Motion.To(was, "Opacity", 0, "surface");
        _all.Children.Remove(was);
    }

    // MARK: The keys

    public void Search() { if (_at.View == DataView.Browse) _browse?.Search(); }

    /// <summary>What is open or marked is let go, before the page is left.</summary>
    /// <returns>Whether there was any of it.</returns>
    public bool LetGo()
    {
        if (_browse == null || _at.View != DataView.Browse) return false;
        if (_browse.LetGo()) return true;
        if (!_browse.Alone) return false;
        _browse.Leave();
        return true;
    }

    public void Dress() => _browse?.Dress();
}
