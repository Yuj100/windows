using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Servera.Core;
using Servera.Core.Map;
using Servera.Look;

namespace Servera.Map;

/// <summary>
/// The cards for the keys and for a screen reader: the map only draws them. Over each lies a button that nobody sees and that
/// lets the pointer through to the map.
/// </summary>
internal sealed partial class MapKeys : Canvas
{
    private readonly MapScene _scene;
    private readonly Action<MapScene.Card> _reveal;
    private readonly Dictionary<Guid, Button> _buttons = [];
    private MapScene.Card? _taken;

    /// <param name="reveal">The keys are on a card: it comes into sight.</param>
    public MapKeys(MapScene scene, Action<Guid> open, Action<MapScene.Card> reveal)
    {
        (_scene, _reveal) = (scene, reveal);
        // Tab goes from one to the next as they are read.
        foreach (var card in scene.Cards.OrderBy(one => one.Box.Y).ThenBy(one => one.Box.X))
        {
            var button = new Button { IsHitTestVisible = false, FocusVisualMargin = new(-4) }.Bare().Named(card.Face.Spoken);
            button.Click += (_, _) => open(card.Face.Id);
            button.GotFocus += (_, _) => { _taken = card; if (button.FocusState == FocusState.Keyboard) reveal(card); };
            button.LostFocus += (_, _) => { if (_taken == card) _taken = null; };
            _buttons[card.Face.Id] = button;
            Children.Add(button);
        }
    }

    /// <summary>To the next card that way, or to the first one.</summary>
    public void Go(int x, int y)
    {
        if (_taken == null) (Children.FirstOrDefault() as Button)?.Focus(FocusState.Keyboard);
        else if (_scene.Beside(_taken, x, y) is { } next) _buttons[next.Face.Id].Focus(FocusState.Keyboard);
    }

    public void Take(Guid id, bool seen)
    {
        if (!_buttons.TryGetValue(id, out var button)) return;
        button.Focus(FocusState.Programmatic);
        if (seen && _scene.Of(id) is { } card) _reveal(card);
    }

    /// <summary>Over the cards, wherever those are now. On the way only the one that is seen goes along.</summary>
    public void Lay(Func<MapScene.Card, MapBox> place, bool moving)
    {
        foreach (var card in _scene.Cards)
        {
            if (moving && card != _taken) continue;
            var (button, box) = (_buttons[card.Face.Id], place(card));
            SetLeft(button, box.X);
            SetTop(button, box.Y);
            (button.Width, button.Height, button.CornerRadius) = (box.Width, box.Height, new(DesignTokens.Corner("card") * box.Width / MapLayout.CardWidth));
        }
    }
}
