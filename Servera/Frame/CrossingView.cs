using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Servera.Core.Frame;
using Servera.Core.Model;
using Servera.Look;
using Windows.Foundation;

namespace Servera.Frame;

/// <summary>
/// A page and the ground it comes on, which opens from the card to the whole window. One number, how far it has grown, moves all
/// of it, so it goes on from where it is when it is turned around. Windows moves it, whatever the app is busy with meanwhile.
/// </summary>
internal sealed partial class CrossingView : Grid
{
    private const string Grown = "Grown";
    private readonly Crossing _crossing;
    private readonly Action<Crossing, int> _ended;
    private readonly Compositor _maker;
    private readonly CompositionPropertySet _far;
    private readonly CompositionEasingFunction _out;
    private readonly Border _shade = new(), _edge = new() { Background = Inks.Of("border") }, _ink = new();
    private readonly Border _face = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly Grid _ground = new() { Background = Inks.Of("bg") };
    private CardPlace? _card;
    private int _way;
    private DateTime _began;

    /// <param name="card">Where it grows out of, or null when it fades.</param>
    /// <param name="ended">One of its ways came to its end.</param>
    public CrossingView(Crossing crossing, CardPlace? card, Size whole, Action<Crossing, int> ended)
    {
        (_crossing, _ended) = (crossing, ended);
        _maker = Of(this).Compositor;
        _far = _maker.CreatePropertySet();
        _far.InsertScalar(Grown, 0);
        // The browsers' and the Mac's "ease out".
        _out = _maker.CreateCubicBezierEasingFunction(new(0, 0), new(0.58f, 1));
        ElementCompositionPreview.SetIsTranslationEnabled(_face, true);
        foreach (var part in new UIElement[] { _ink, _face, Pages }) _ground.Children.Add(part);
        foreach (var part in new UIElement[] { _shade, _edge, _ground }) Children.Add(part);
        if (crossing.Landed) { Settle(); return; }
        Of(card == null ? this : Pages).Opacity = 0;
        if (card != null) Wear(card, whole);
    }

    public Turns Pages { get; } = new();

    /// <summary>What it shows.</summary>
    public Place? Place { get; private set; }

    /// <summary>It has a way to go that it has not begun.</summary>
    public bool Waits => _crossing.Way != _way;

    public void Turn(FrameworkElement page, Place place)
    {
        Place = place;
        var first = Pages.Page == null;
        Pages.Turn(page, fades: !first);
        if (first && _crossing.Opens) Appear();
    }

    public async void Come(double seconds, CompositionEasingFunction curve)
    {
        var way = _way = _crossing.Way;
        _began = DateTime.UtcNow;
        IsHitTestVisible = false;
        if (_card != null)
        {
            // It may have been fading, without a card to go back into, when it was turned around.
            Move(Of(this), "Opacity", 1, 0.06, _out);
            Move(Of(_face), "Opacity", 0, 0.12, _out);
            Move(_far, Grown, 1, seconds, curve, last: true);
        }
        if (Pages.Page != null) Appear();
        // The second half of the double click that opened it is not for the page.
        await Task.Delay(Crossings.DoubleClick);
        if (_way == way) IsHitTestVisible = true;
    }

    /// <param name="card">Where it goes, or null when it fades.</param>
    public void Leave(CardPlace? card, Size whole, double seconds, CompositionEasingFunction curve)
    {
        _way = _crossing.Way;
        IsHitTestVisible = false;
        if (card == null) { Move(Of(this), "Opacity", 0, 0.14, _out, last: true); return; }
        // Back the way it came, unless its card is somewhere else by now.
        if (_card?.Box != card.Box) { Wear(card, whole); Of(_face).Opacity = 0; }
        Move(Of(this), "Opacity", 1, 0.06, _out);
        Move(Of(Pages), "Opacity", 0, 0.14, _out);
        Move(Of(_face), "Opacity", 1, 0.14, _maker.CreateCubicBezierEasingFunction(new(0.42f, 0), new(0.58f, 1)), after: 0.1);
        Move(_far, Grown, 0, seconds, curve, last: true);
    }

    /// <summary>It is there: nothing but the page is needed any more.</summary>
    public void Settle()
    {
        _card = null;
        _far.StopAnimation(Grown);
        _far.InsertScalar(Grown, 1);
        (Of(_ground).Clip, Of(_edge).Clip, _face.Child) = (null, null, null);
        ElementCompositionPreview.SetElementChildVisual(_shade, null);
        Seen(false);
    }

    /// <summary>Its way is at its end now.</summary>
    public void Hurry()
    {
        if (_crossing.Landed) return;
        foreach (var part in new UIElement[] { this, Pages })
        {
            Of(part).StopAnimation("Opacity");
            Of(part).Opacity = 1;
        }
        _ended(_crossing, _way);
    }

    /// <summary>The page comes in, as soon as it is there and the ground has begun to open.</summary>
    private void Appear()
    {
        if (_card == null && !_crossing.Landed) Move(Of(this), "Opacity", 1, 0.22, _out, last: true);
        else Move(Of(Pages), "Opacity", 1, 0.24, _out, after: Math.Max(0, 0.06 - (DateTime.UtcNow - _began).TotalSeconds));
    }

    // MARK: The ground

    /// <summary>All of it has its place between that of the card and the whole window.</summary>
    private void Wear(CardPlace card, Size whole)
    {
        _card = card;
        Seen(true);
        var box = card.Box;
        _ink.Background = Inks.Of(card.Ink);
        Follow(Of(_ink), "Opacity", 1, 0);
        Of(_ground).Clip = Shape(0);
        Of(_edge).Clip = Shape(1);
        // As large as the card is: laid out again on the way, its words would wander.
        (_face.Child, _face.Width, _face.Height, _face.Margin) = (card.Face(), box.Width, box.Height, new(box.X, box.Y, 0, 0));
        Follow(Of(_face), "Translation", "Vector3({0}, {1}, 0)", (0, whole.Width / 2 - box.MidX), (0, whole.Height / 2 - box.MidY));
        Shade();

        CompositionClip Shape(double wider)
        {
            var shape = _maker.CreateRoundedRectangleGeometry();
            Follow(shape, "Offset", "Vector2({0}, {1})", (box.X - wider, -wider), (box.Y - wider, -wider));
            Follow(shape, "Size", "Vector2({0}, {1})", (box.Width + 2 * wider, whole.Width + 2 * wider), (box.Height + 2 * wider, whole.Height + 2 * wider));
            Follow(shape, "CornerRadius", "Vector2({0}, {0})", (card.Corner + wider, 0));
            return _maker.CreateGeometricClip(shape);
        }

        // From a card's shadow to that of something held over the page.
        void Shade()
        {
            // The shadow has no round corners, so it starts where the card's cover it.
            var under = Math.Min(12, box.Height / 4);
            var (sprite, shadow) = (_maker.CreateSpriteVisual(), _maker.CreateDropShadow());
            (sprite.Shadow, shadow.Color, shadow.Opacity) = (shadow, Colors.Black, Inks.Dark ? 0.8f : 0.2f);
            Follow(sprite, "Offset", "Vector3({0}, {1}, 0)", (box.X + under, 0), (box.Y + under, 0));
            Follow(sprite, "Size", "Vector2({0}, {1})", (box.Width - 2 * under, whole.Width), (box.Height - 2 * under, whole.Height));
            Follow(shadow, "BlurRadius", 24, 80);
            Follow(shadow, "Offset", "Vector3(0, {0}, 0)", (8, 24));
            ElementCompositionPreview.SetElementChildVisual(_shade, sprite);
        }
    }

    private void Seen(bool on)
    {
        foreach (var part in new[] { _shade, _edge, _ink, _face }) part.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }

    // MARK: Moving

    private static Visual Of(UIElement element) => ElementCompositionPreview.GetElementVisual(element);

    private void Follow(CompositionObject what, string property, double card, double whole) => Follow(what, property, "{0}", (card, whole));

    /// <param name="made">What the values are put together to.</param>
    /// <param name="values">Each in the card, and when the ground is the whole window.</param>
    private void Follow(CompositionObject what, string property, string made, params (double Card, double Whole)[] values)
    {
        var names = values.Select((_, i) => (object)$"Lerp(card{i}, whole{i}, far.{Grown})").ToArray();
        var way = _maker.CreateExpressionAnimation(string.Format(null, made, names));
        way.SetReferenceParameter("far", _far);
        for (var i = 0; i < values.Length; i++)
        {
            way.SetScalarParameter($"card{i}", (float)values[i].Card);
            way.SetScalarParameter($"whole{i}", (float)values[i].Whole);
        }
        what.StartAnimation(property, way);
    }

    /// <summary>From wherever it is.</summary>
    /// <param name="last">Its end is the end of the way.</param>
    private void Move(CompositionObject what, string property, double to, double seconds, CompositionEasingFunction curve, double after = 0, bool last = false)
    {
        var on = Motion.On;
        var move = _maker.CreateScalarKeyFrameAnimation();
        move.InsertKeyFrame(1, (float)to, curve);
        move.Duration = TimeSpan.FromSeconds(on ? seconds : 0.001);
        if (on && after > 0) move.DelayTime = TimeSpan.FromSeconds(after);
        var (batch, way) = (last ? _maker.CreateScopedBatch(CompositionBatchTypes.Animation) : null, _way);
        what.StartAnimation(property, move);
        if (batch == null) return;
        batch.Completed += (_, _) => _ended(_crossing, way);
        batch.End();
    }
}
