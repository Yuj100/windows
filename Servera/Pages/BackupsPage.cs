using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Servera.Core;
using Servera.Core.Backups;
using Servera.Core.Frame;
using Servera.Core.Log;
using Servera.Core.Model;
using Servera.Look;

namespace Servera.Pages;

/// <summary>
/// The backups of a database: whether its data can be brought back and from when, the backups, and how they are made. Until someone
/// can sign in, it is read here and nothing is brought back.
/// </summary>
internal sealed partial class BackupsPage : UserControl
{
    private readonly BackupsKept _kept;
    private readonly PageColumn _column;
    private readonly DispatcherTimer _time = new() { Interval = TimeSpan.FromSeconds(30) };

    public BackupsPage(OpenService open)
    {
        _kept = new(open);
        _column = new(new StackPanel { Children = { _kept } });
        Content = _column;
        SizeChanged += (_, e) => _kept.Wide = e.NewSize.Width >= PageRoom.Wide;
        _time.Tick += (_, _) => _kept.Tick(DateTimeOffset.Now);
        Loaded += (_, _) => { _kept.Tick(DateTimeOffset.Now); _time.Start(); };
        Unloaded += (_, _) => _time.Stop();
    }

    public async Task Load()
    {
        await _kept.Load();
        if (_kept.Unread is { } why) Content = new EmptyPage("The backups could not be read", why, ("Try Again", () => _ = Load()));
        // Put there again it would lose the keys.
        else if (Content != _column) Content = _column;
    }
}

/// <summary>Trouble says itself first.</summary>
internal sealed partial class BackupsKept : ServicePart
{
    /// <summary>How many it begins with, and how many more come with each press.</summary>
    public const int First = 5, More = 20;
    private readonly OpenService _open;
    private readonly BackupSource _source;
    private IReadOnlyList<KeptBackup>? _list;
    private IReadOnlyList<RestoreTest>? _tests;
    private RecoveryState? _recovery;
    private BackupServer? _server;
    /// <summary>Why the newest question about it was not answered.</summary>
    private string? _unread, _unknown;
    private int _shown = First;
    /// <summary>What was said last: with the time it changes, and only then it is laid out again.</summary>
    private object? _said;

    public BackupsKept(OpenService open)
    {
        _open = open;
        _source = open.Installation.Backups(open.Item.Service.Id, open.Project.Environment);
        Lay();
    }

    /// <summary>Why there is nothing to show; what was read once stays.</summary>
    public string? Unread => _list == null && _unread != null ? Sentences.Of(_unread) : null;

    public override async Task Load()
    {
        var (list, recovery, tests, server) = (Ask(() => _source.Backups()), Ask(() => _source.Recovery()), Ask(() => _source.Tests()), Server());
        await Task.WhenAll(list, recovery, tests, server);
        ((_list, _unread), (_recovery, _unknown)) = ((list.Result.Said ?? _list, list.Result.Why), (recovery.Result.Said ?? _recovery, recovery.Result.Why));
        (_tests, _server) = (tests.Result.Said ?? _tests, server.Result.Said);
        Lay();

        static async Task<(T? Said, string? Why)> Ask<T>(Func<Task<T>> ask) where T : class?
        {
            try { return (await ask(), null); }
            catch (LogUnread e) { return (null, e.Message); }
        }

        // Only of one that does not answer its name is needed.
        Task<(BackupServer? Said, string? Why)> Server() => Away && _open.Item.Deployment?.NodeId is { } id ? Ask(() => _source.Server(id)) : Task.FromResult<(BackupServer?, string?)>(default);
    }

    private bool Away => _open.Item.Condition.Is == "unknown";

    private Protection? Known => _list == null ? null : new(_list, _recovery, _tests, _open.Item.Config?.Backup ?? new(),
        _open.Item.Condition is { Serves: true, Is: not "asleep" }, !Away ? null : _server == null ? new() : new(_server.Name, _server.LastSeenAt));

    public override void Tick(DateTimeOffset now) { if (_said != null && !_said.Equals(Says(now))) Lay(); }

    private object? Says(DateTimeOffset now) => Known?.Headline(now) is { } says ? (says, string.Join('\n', says.More.Select(one => one.Time(now))), now.LocalDateTime.Date) : null;

    protected override void Lay()
    {
        var now = DateTimeOffset.Now;
        var all = new StackPanel { Spacing = 40 };
        _said = Says(now);
        if (Known is { } known) Fill(all, known, known.Headline(now), now);
        else
        {
            all.Children.Add(BackupHead.Bones(Wide));
            all.Children.Add(Bones());
        }
        Show(all);
    }

    private void Fill(StackPanel all, Protection known, BackupHeadline says, DateTimeOffset now)
    {
        Action? tests = _tests is { Count: > 0 } ? Tests : null;
        all.Children.Add(new BackupHead(says, Wide, tests));
        if (says.More.Count > 0)
        {
            var leads = tests != null && says.More.Any(one => one.Kind == TroubleKind.Test);
            all.Children.Add(new Pane(says.More.Select(one => new Row(one.Words, Parts.Dot(Tone.Danger), one.Reason == "" ? null : one.Reason, bad: true,
                value: Wide ? one.Time(now) : null, open: one.Kind == TroubleKind.Test ? tests : null, aligned: leads))));
        }
        var lines = known.Lines(leads: says.Trouble?.Kind == TroubleKind.Backup);
        if (lines.Count > 0)
        {
            var pane = new Pane(lines.Take(_shown).Select(one => new BackupRow(one.Backup.CreatedAt, now, one.Value, one.Tone, one.Backup.Why, one.Note, one.NoteTone)));
            if (lines.Count > _shown) pane.Add(Row.More($"Show {Math.Min(lines.Count - _shown, More)} More", () => { _shown += More; Lay(); }));
            all.Children.Add(pane);
        }
        all.Children.Add(new Pane(KeptSetting.Of(_open.Item, _recovery, _unknown is { } why && _recovery == null ? Sentences.Of(why) : null, now, Wide)
            .Select(one => new Row(one.Title, note: one.Note, bad: one.Bad, value: one.Value, ink: one.Waits ? "change" : null))));
    }

    private void Tests() => _ = new RestoreTests(this, _tests!, _open.Item.Service.Database?.Engine, Wide).ShowAsync();

    private static Pane Bones() => new(new[] { 160, 224, 128, 192, 160 }.Select(width => new Border { Height = Row.Tall, Padding = new(20, 0, 20, 0), Child = Parts.Bone(width, Ground.Pane) }));
}

/// <summary>A backup, or a test restore, in one line: when, why it was made if not by itself, and what came of it.</summary>
internal sealed partial class BackupRow : UserControl
{
    public BackupRow(DateTimeOffset at, DateTimeOffset now, string value, Tone tone, string? why = null, string? note = null, Tone noteTone = Tone.Neutral, Ground on = Ground.Pane)
    {
        var when = Text.Say(BackupWords.Moment(at, now), weight: FontWeights.Medium, on: on).Digits();
        ToolTipService.SetToolTip(when, Format.DateTime(at));
        // Where both have no room beside each other, the reason goes under the time.
        var first = new FlowRow(10, 2) { Children = { when } };
        if (why != null) first.Children.Add(Text.Say(why, ink: "fg-muted", on: on));
        var words = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { first } };
        if (note != null)
        {
            var says = Text.Say(note, "caption", Inks.Words(noteTone), on: on);
            (says.TextWrapping, says.IsTextSelectionEnabled) = (TextWrapping.Wrap, true);
            words.Children.Add(says);
        }
        var end = Text.Say(value, ink: Inks.Words(tone), on: on).Digits();
        Grid.SetColumn(end, 1);
        Content = new Grid
        {
            MinHeight = Row.Tall,
            Padding = new(20, 10, 20, 10),
            ColumnSpacing = 16,
            ColumnDefinitions = { new() { Width = new(1, GridUnitType.Star) }, new() { Width = GridLength.Auto } },
            Children = { words, end },
        };
    }
}
