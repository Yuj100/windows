using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Servera.Core;
using Servera.Core.Frame;
using Servera.Core.Log;
using Servera.Core.Variables;
using Servera.Data;
using Servera.Look;

namespace Servera.Pages;

/// <summary>
/// The variables of a service: a list of names and values and nothing more. Until someone can sign in, they are read and copied here
/// and nothing is changed.
/// </summary>
internal sealed partial class VariablesPage : UserControl
{
    /// <summary>With more than this the list has a field to find one in.</summary>
    private const int Many = 12;
    private readonly VariablesKept _kept;
    private readonly FindField _find;
    private readonly PageColumn _column;
    private XamlRoot? _root;

    public VariablesPage(OpenService open)
    {
        _kept = new(open);
        _find = new("Search variables", "Search", typed => _kept.Looked = typed, () => { }) { Margin = new(0, 0, 0, 16), Visibility = Visibility.Collapsed };
        _column = new(new StackPanel { Children = { _find, _kept } });
        Content = _column;
        SizeChanged += (_, e) => _kept.Wide = e.NewSize.Width >= PageRoom.Wide;
        // Nothing stays in the open while nobody looks.
        Loaded += (_, _) => { Leave(); (_root = XamlRoot).Changed += Look; };
        Unloaded += (_, _) => { Leave(); _kept.Hide(); };

        void Leave() { if (_root != null) _root.Changed -= Look; _root = null; }
        void Look(XamlRoot root, XamlRootChangedEventArgs e) { if (!root.IsHostVisible) _kept.Hide(); }
    }

    public async Task Load()
    {
        await _kept.Load();
        _find.Visibility = _find.Value != "" || _kept.Rows > Many ? Visibility.Visible : Visibility.Collapsed;
        if (_kept.Unread is { } why) Content = new EmptyPage("The variables could not be read", why, ("Try Again", () => _ = Load()));
        // Put there again it would lose the keys.
        else if (Content != _column) Content = _column;
    }

    public void Search() { if (_find.Visibility == Visibility.Visible) _find.Take(); }
}

/// <summary>Its own variables, the ones it gets besides them, and what can be done with all of them.</summary>
internal sealed partial class VariablesKept : ServicePart
{
    private readonly Guid _own;
    private readonly VariableSource _source;
    private VariableList? _list;
    private References? _refs;
    private VariableProblems? _wrong;
    private LogUnread? _unread;
    /// <summary>The ones that were opened or closed by themselves, by name; the rest are as <see cref="_all"/> says.</summary>
    private readonly Dictionary<string, bool> _turned = [];
    private bool _all;
    /// <summary>What comes from elsewhere is folded out.</summary>
    private bool _unfolded;

    public VariablesKept(OpenService open)
    {
        _own = open.Item.Service.Id;
        _source = open.Installation.Variables(open.Project.Project.Id, _own, open.Project.Environment);
        Lay();
    }

    /// <summary>Why there is nothing to show; what was read once stays.</summary>
    public string? Unread => _list == null && _unread is { Forbidden: false } ? Sentences.Of(_unread.Message) : null;

    public int Rows => _list?.Rows.Count ?? 0;

    /// <summary>What is looked for.</summary>
    public string Looked { get; set { field = value.Trim(); Lay(); } } = "";

    public void Hide()
    {
        if (!_all && _turned.Count == 0) return;
        _all = false;
        _turned.Clear();
        Lay();
    }

    public override async Task Load()
    {
        var (held, waiting, refs, deleted) = (Ask(_source.Variables()), Ask(_source.Waiting()), Ask(_source.References()), Ask(_source.Deleted()));
        await Task.WhenAll(held, waiting, refs, deleted);
        _unread = held.Result.Why;
        if (held.Result.Said is { } said)
        {
            (_list, _refs) = (new(said, waiting.Result.Said), refs.Result.Said ?? _refs);
            _wrong = _refs == null ? null : VariableProblems.Of(_list, _refs, _own, deleted.Result.Said ?? Array.Empty<string>());
        }
        Lay();

        static async Task<(T? Said, LogUnread? Why)> Ask<T>(Task<T> ask) where T : class
        {
            try { return (await ask, null); }
            catch (LogUnread e) { return (null, e); }
        }
    }

    protected override void Lay()
    {
        if (_list is { } list) Show(Listed(list));
        else if (_unread?.Forbidden == true) Show(new Pane(Said("Viewers cannot see variables")));
        else Show(new Pane(new[] { 160, 224, 128, 192, 160 }.Select(width => new Border { Height = Row.Tall, Padding = new(20, 0, 20, 0), Child = Parts.Bone(width, Ground.Pane) })));
    }

    private StackPanel Listed(VariableList list)
    {
        var (rows, shared, provided) = (list.Rows.Where(one => one.Found(Looked)).ToArray(), Those(list.Shared), Those(list.Provided));
        var pane = new Pane();
        foreach (var row in rows)
        {
            if (row.Variable is { } own) pane.Add(new VariableLine(row.Key, open => list.Shown(own, _refs, _own, open), Wide, mark: to => Mark(to), gap: to => _refs?.Gap(to, _own),
                copies: list.Copied(own), open: list.Opens(own, _refs, _own) ? Open(row.Key) : null, whole: _turned.GetValueOrDefault(row.Key), turned: open => _turned[row.Key] = open,
                change: list.Change(row.Key), wrong: _wrong?.Rows.GetValueOrDefault(row.Key)));
            else pane.Add(new VariableLine(row.Key, null, Wide, change: row.Gone, gone: true));
        }
        foreach (var line in _wrong?.Rest ?? Array.Empty<string>()) pane.Add(Said(line, "warning"));
        var others = shared.Length + provided.Length;
        var extensions = list.Extensions.Where(one => VariableList.Named(one.Key, Looked)).GroupBy(one => one.ExtensionId).ToArray();
        if (rows.Length + others + extensions.Length == 0 && Looked != "") pane.Add(Said($"Nothing is called “{Looked}”"));
        else if (list.Rows.Count == 0) pane.Add(Said("No variables of its own yet"));
        if (list.Variables.Any(one => list.Opens(one, _refs, _own))) pane.Add(All(list));
        if (others > 0)
        {
            var words = string.Join(", ", new[] { shared.Length > 0 ? $"{shared.Length} shared" : null, provided.Length > 0 ? $"{provided.Length} from Servera" : null }.OfType<string>());
            // What is looked for shows without a press.
            var unfolded = _unfolded || Looked != "";
            pane.Add(new ActionRow(words, unfolded ? Icons.ChevronDown : Icons.ChevronRight, () => { _unfolded = !_unfolded; Lay(); }) { Said = $"{(unfolded ? "Hide" : "Show")} the {words}" });
            if (unfolded) foreach (var name in shared.Concat(provided)) pane.Add(Given(list, name, ours: shared.Contains(name)));
        }
        var all = new StackPanel { Spacing = 40, Children = { pane } };
        foreach (var some in extensions)
        {
            var title = Text.Say(some.First().Extension, "lead", weight: Microsoft.UI.Text.FontWeights.Medium);
            title.Margin = new(20, 0, 20, 0);
            all.Children.Add(new StackPanel { Spacing = 12, Children = { title, new Pane(some.Select(one => new VariableLine(one.Key, one.Live ? _ => new(ValueLook.Sealed) : null, Wide, quiet: true, word: one.Live ? null : "At the next deployment"))) } });
        }
        return all;

        string[] Those(IEnumerable<string> names) => names.Where(name => VariableList.Named(name, Looked)).ToArray();
    }

    private VariableLine Given(VariableList list, string name, bool ours)
    {
        var (shut, secret) = (list.Given(name, open: false), list.Secret(name));
        return new(name, open => list.Given(name, open), Wide, copies: list.Copied(name), open: shut.Look == ValueLook.Hidden ? Open(name) : null, whole: _turned.GetValueOrDefault(name),
            turned: open => _turned[name] = open, quiet: true, shared: ours, secret: secret);
    }

    /// <summary>What can be done with all of them at once.</summary>
    private Grid All(VariableList list)
    {
        var (text, count, left) = list.All();
        var row = new Grid { Children = { new ActionRow(_all ? "Hide Values" : "Show Values", _all ? Icons.EyeOff : Icons.Eye, () => { _all = !_all; _turned.Clear(); Lay(); }) } };
        if (count == 0) return row;
        var copy = Parts.Copy(text, left == 0 ? "Copy All" : $"Copy All but {left} Sealed", Ground.Pane, secret: true);
        (copy.HorizontalAlignment, copy.Margin) = (HorizontalAlignment.Right, new(0, 0, Wide ? 20 : 12, 0));
        row.Children.Add(copy);
        return row;
    }

    private bool Open(string name) => _turned.GetValueOrDefault(name, _all);

    /// <summary>Whose variable it is, as a sign: a service's own, or the one of what the project shares. None where nobody is there.</summary>
    private FrameworkElement? Mark(Reference to)
    {
        if (to.Shared && _refs != null) return Icons.Drawn(Icons.Globe, 16, Inks.Of("fg-muted", Ground.Pane));
        return _refs?.Of(to, _own) is { } one ? Map.Marks.Shown(Core.Map.CardFace.MarkOf(one.Kind, one.Template, one.Icon, one.SourceType, one.Image), 16, Ground.Pane) : null;
    }

    private static Border Said(string words, string ink = "fg-muted")
    {
        var says = Text.Say(words, ink: ink, on: Ground.Pane);
        says.TextWrapping = TextWrapping.Wrap;
        return new() { MinHeight = Row.Tall, Padding = new(20, 10, 20, 10), Child = says };
    }
}
