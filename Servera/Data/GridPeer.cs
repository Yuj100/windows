using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Windows.Foundation;

namespace Servera.Data;

/// <summary>A grid for a screen reader: its names, and the rows in the window. They are only drawn, so nothing else tells of them.</summary>
internal sealed partial class GridPeer(DataGrid grid) : FrameworkElementAutomationPeer(grid)
{
    private Dictionary<(bool Name, int At), PartPeer> _parts = [];

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.List;
    protected override string GetClassNameCore() => nameof(DataGrid);

    protected override IList<AutomationPeer> GetChildrenCore()
    {
        var before = _parts;
        _parts = Shown().ToDictionary(one => one.Key, one => before.GetValueOrDefault(one.Key) ?? new PartPeer(this, one.Key.Name, one.Key.At));
        return new List<AutomationPeer>([.. _parts.Values]);
    }

    private IEnumerable<((bool Name, int At) Key, Rect Box)> Shown() => grid.Heads().Select(one => ((true, one.Col), one.Box)).Concat(grid.InSight().Select(one => ((false, one.Row), one.Box)));

    private void Press(bool name, int at) { if (name) grid.Press(at); else grid.Opens?.Invoke(at); }
    private bool Presses(bool name) => name ? grid.Card != null : grid.Opens != null;

    private string Says(bool name, int at) => !name ? grid.Spoken(at)
        : at < grid.Columns.Count ? string.Join(", ", new[] { grid.Columns[at].Name, grid.Columns[at].Type, grid.Order(at) }.OfType<string>()) : "";

    /// <summary>Where a part is on the screen; nowhere when it is out of sight.</summary>
    private Rect Box(bool name, int at)
    {
        var whole = GetBoundingRectangle();
        var box = Shown().FirstOrDefault(one => one.Key == (name, at)).Box;
        double left = Math.Max(0, box.X), right = Math.Min(grid.ActualWidth, box.Right);
        if (box.Height == 0 || right <= left) return default;
        var scale = whole.Width / grid.ActualWidth;
        return new(whole.X + left * scale, whole.Y + box.Y * scale, (right - left) * scale, box.Height * scale);
    }

    /// <summary>A name opens what can be done with its column, a row opens itself.</summary>
    private sealed partial class PartPeer(GridPeer grid, bool name, int at) : AutomationPeer, IInvokeProvider
    {
        public void Invoke() => grid.Press(name, at);
        protected override object? GetPatternCore(PatternInterface pattern) => pattern == PatternInterface.Invoke && grid.Presses(name) ? this : null;
        protected override AutomationControlType GetAutomationControlTypeCore() => name ? AutomationControlType.HeaderItem : AutomationControlType.ListItem;
        protected override string GetNameCore() => grid.Says(name, at);
        protected override string GetClassNameCore() => name ? "GridName" : "GridRow";
        protected override string GetAutomationIdCore() => name ? $"name-{at}" : $"row-{at}";
        protected override Rect GetBoundingRectangleCore() => grid.Box(name, at);
        protected override bool IsOffscreenCore() => grid.Box(name, at).Height == 0;
        protected override bool IsControlElementCore() => true;
        protected override bool IsContentElementCore() => true;
        protected override bool IsEnabledCore() => true;
    }
}
