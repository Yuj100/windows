using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Servera.Core;
using Servera.Core.Backups;
using Servera.Look;

namespace Servera.Pages;

/// <summary>What the last test restores found.</summary>
internal sealed class RestoreTests
{
    private readonly ContentDialog _dialog;
    private readonly IReadOnlyList<RestoreTest> _all;
    private readonly string? _engine;
    private readonly bool _wide;
    private readonly Border _list = new();
    private int _shown = BackupsKept.First;

    /// <param name="engine">What the database speaks, which says what was counted.</param>
    public RestoreTests(FrameworkElement over, IReadOnlyList<RestoreTest> all, string? engine, bool wide)
    {
        (_all, _engine, _wide) = (all, engine, wide);
        var text = Dialogs.Said("Restores the newest backup into a separate database, counts what is in it and throws it away.", "fg-muted");
        _dialog = Dialogs.New(over, "Test Restores", new StackPanel { MaxWidth = 480, Spacing = 20, Children = { text, _list } }, close: "Close");
        Lay();
    }

    public async Task ShowAsync() => await _dialog.ShowAsync();

    private void Lay()
    {
        var (now, on) = (DateTimeOffset.Now, Ground.OverPane);
        var pane = new Pane(on);
        foreach (var one in _all.Take(_shown))
        {
            var (value, tone) = one.Running ? ("Testing…", Tone.Warning) : one.Failed ? ("Failed", Tone.Danger) : (Found(one), Tone.Neutral);
            pane.Add(new BackupRow(one.StartedAt, now, value, tone, note: one.Failed ? BackupReason.Of(one.Detail) : null, noteTone: Tone.Danger, on: on));
        }
        if (_all.Count > _shown) pane.Add(Row.More($"Show {Math.Min(_all.Count - _shown, BackupsKept.More)} More", () => { _shown += BackupsKept.More; Lay(); }, on: on));
        _list.Child = pane;
    }

    private string Found(RestoreTest one) => (one.Counted(_engine) ?? "Passed") + (_wide && one.DurationMs is { } took ? $", {Format.Duration(TimeSpan.FromMilliseconds(took))}" : "");
}
