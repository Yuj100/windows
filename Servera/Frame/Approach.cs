using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Servera.Core.Frame;
using Servera.Core.Map;
using Servera.Look;
using Windows.Foundation;

namespace Servera.Frame;

/// <summary>A card as the page that grows out of it needs to know it: where it is, and what it looks like.</summary>
/// <param name="Ink">Its ground.</param>
/// <param name="Face">What it says, to lie on the ground while that is still the card, or is it again.</param>
internal sealed record CardPlace(MapBox Box, double Corner, string Ink, Func<UIElement> Face);

/// <summary>A page with cards that others grow out of.</summary>
internal interface ICards
{
    /// <param name="on">What the place is counted in.</param>
    CardPlace? Find(Guid id, UIElement on);

    /// <summary>These cards are out, and the others are in their places.</summary>
    void Away(IReadOnlyList<Guid> cards);

    /// <summary>The keys go on from this card. Windows shows that to someone who uses them.</summary>
    /// <param name="seen">It comes into view. A card that a page goes back into has to stay where it is.</param>
    void Take(Guid id, bool seen);
}

/// <summary>
/// Coming closer (docs/design.md of the Mac app): one page over the stage, which grows out of its card there and goes back into it.
/// <see cref="Crossings"/> says what is on its way. Without the card in sight, or with animations turned off, the page only
/// changes over.
/// </summary>
internal sealed partial class Approach : Grid
{
    /// <summary>What leaves goes faster than it came.</summary>
    private const double Coming = 0.44, Leaving = 0.32;
    private readonly Crossings _crossings = new();
    private readonly Dictionary<Crossing, CrossingView> _views = [];
    private readonly Grid _near = new();
    private readonly CompositionEasingFunction _soft, _even;

    public Approach()
    {
        Children.Add(Stage);
        Children.Add(_near);
        ElementCompositionPreview.SetIsTranslationEnabled(Stage, true);
        var maker = ElementCompositionPreview.GetElementVisual(this).Compositor;
        // Coming goes by the tokens' "out-soft".
        _soft = maker.CreateCubicBezierEasingFunction(new(0.22f, 1), new(0.36f, 1));
        _even = maker.CreateCubicBezierEasingFunction(new(0.4f, 0), new(0.2f, 1));
        // The ways lead to the size the window had: with another one, all is where it was going.
        SizeChanged += (_, _) =>
        {
            foreach (var view in _views.Values.ToList()) view.Hurry();
            Bring(Push.None, 0, _even);
        };
    }

    /// <summary>What there is behind the page. It rests while a page covers it.</summary>
    public Turns Stage { get; } = new();

    /// <summary>What is open, or null for the stage alone.</summary>
    public CrossingView? Open => _crossings.Open is { } open ? _views[open] : null;

    /// <summary>All there is, also what is still on its way back.</summary>
    public IEnumerable<FrameworkElement> Pages => _views.Values.Select(one => one.Pages.Page).Append(Stage.Page).OfType<FrameworkElement>();

    /// <summary>Another page behind.</summary>
    public void Turn(FrameworkElement stage, bool fades)
    {
        Stage.Turn(stage, fades);
        Tell();
    }

    /// <param name="atOnce">A window that opens on a page opens there, without the way to it.</param>
    public CrossingView Come(Guid id, bool atOnce)
    {
        CardPlace? place = null;
        var crossing = atOnce ? _crossings.Start(id) : _crossings.Come(id, one => (place = Find(one))?.Box);
        if (!_views.TryGetValue(crossing, out var view))
        {
            _views[crossing] = view = new(crossing, place, ActualSize.ToSize(), Ended);
            _near.Children.Add(view);
        }
        Stage.IsHitTestVisible = false;
        if (view.Waits)
        {
            Tell();
            if (crossing.Card is { } card) Bring(Push.About(card), Coming, _soft);
            view.Come(Coming, _soft);
        }
        Rest();
        return view;
    }

    public void Leave()
    {
        if (_crossings.Open is not { } open) return;
        // It has to be there to be measured.
        Stage.Visibility = Visibility.Visible;
        Stage.UpdateLayout();
        CardPlace? place = null;
        _crossings.Leave(one => (place = Find(one))?.Box);
        Stage.IsHitTestVisible = true;
        Tell();
        (Stage.Page as ICards)?.Take(open.From, seen: place == null);
        var view = _views[open];
        Bring(Push.None, place == null ? 0 : Leaving, _even);
        view.Leave(place, ActualSize.ToSize(), Leaving, _even);
    }

    private void Ended(Crossing crossing, int way)
    {
        if (!_crossings.End(crossing, way)) return;
        foreach (var (gone, view) in _views.Where(one => !_crossings.All.Contains(one.Key)).ToList())
        {
            _views.Remove(gone);
            _near.Children.Remove(view);
        }
        if (crossing.Landed) _views[crossing].Settle();
        Tell();
        Rest();
    }

    private void Rest() => Stage.Visibility = _crossings.Covered ? Visibility.Collapsed : Visibility.Visible;

    private void Tell() => (Stage.Page as ICards)?.Away(_crossings.Away);

    private CardPlace? Find(Guid id) =>
        Motion.On && (Stage.Page as ICards)?.Find(id, Stage) is { } place && Crossings.InSight(place.Box, ActualWidth, ActualHeight) ? place : null;

    /// <summary>The stage comes nearer, or goes back to its place.</summary>
    private void Bring(Push push, double seconds, CompositionEasingFunction curve)
    {
        var stage = ElementCompositionPreview.GetElementVisual(Stage);
        Vector3 scale = new((float)push.Scale, (float)push.Scale, 1), offset = new((float)push.X, (float)push.Y, 0);
        foreach (var (property, to) in new[] { ("Scale", scale), ("Translation", offset) })
        {
            var way = stage.Compositor.CreateVector3KeyFrameAnimation();
            way.InsertKeyFrame(1, to, curve);
            way.Duration = TimeSpan.FromSeconds(Math.Max(0.001, seconds));
            stage.StartAnimation(property, way);
        }
    }
}
