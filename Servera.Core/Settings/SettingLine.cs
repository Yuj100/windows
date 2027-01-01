using Servera.Core.Model;

namespace Servera.Core.Settings;

/// <summary>What a press on a line leads to.</summary>
public enum SettingWay { None, WatchPaths, HealthCheck, Instances, Schedule, Extensions, Original, OldData }

/// <summary>The sign before a value.</summary>
public enum SettingSign { None, Repository, Image, Service }

/// <summary>A setting to read: its name, and what it is set to.</summary>
/// <param name="Value">Null where the name says all there is.</param>
public sealed record SettingLine(string Title, string? Value = null)
{
    /// <summary>Its path, or what an address calls it.</summary>
    public string? Id { get; init; }

    /// <summary>It is no setting, and only says that there is nothing.</summary>
    public bool Quiet { get; init; }

    /// <summary>What the name means, for whoever points at it.</summary>
    public string? Hint { get; init; }

    /// <summary>It is saved and not deployed yet, and what runs instead.</summary>
    public string? Waits { get; init; }

    public string? Note { get; init; }

    /// <summary>The ink of the note: "danger", "warning", "change".</summary>
    public string Ink { get; init; } = "fg-muted";

    /// <summary>The note is something a machine reads.</summary>
    public bool NoteIsCode { get; init; }

    /// <summary>The value is something a machine reads.</summary>
    public bool IsCode { get; init; }

    /// <summary>What is said after it in words.</summary>
    public string? Aside { get; init; }

    /// <summary>What is written in it, where it has colours.</summary>
    public CodeLanguage Language { get; init; }

    /// <summary>Somebody typed it: a long one is there whole.</summary>
    public bool Typed { get; init; }

    /// <summary>It has lines of its own.</summary>
    public bool HasLines { get; init; }

    public SettingSign Sign { get; init; }
    public SettingWay Way { get; init; }

    /// <summary>What can be taken along, and what the button for it is called.</summary>
    public (string Text, string Name)? Copies { get; init; }

    /// <summary>It is not known yet.</summary>
    public bool Coming { get; init; }

    /// <summary>It is under way.</summary>
    public bool Busy { get; init; }

    /// <summary>How far that is, from 0 to 1.</summary>
    public double? Share { get; init; }

    /// <summary>It could not be read, and the note says why.</summary>
    public bool Unread { get; init; }

    /// <summary>Which of several that lead to the same.</summary>
    public int Which { get; init; }

    /// <summary>One that could not be read.</summary>
    public static SettingLine Failed(string title, string why) => new(title) { Note = Sentences.Of(why), Ink = "danger", Unread = true };

    public static SettingLine Later(string title) => new(title) { Coming = true };
}

/// <summary>Settings on one ground.</summary>
/// <param name="Folded">What hardly anyone touches, behind "Advanced".</param>
public sealed record SettingGroup(IReadOnlyList<SettingLine> Lines, IReadOnlyList<SettingLine> Folded)
{
    public SettingGroup(params IReadOnlyList<SettingLine> lines) : this(lines, []) { }

    /// <summary>The first ones, then those of the rest that are set; the others are folded in.</summary>
    public static SettingGroup Of(IEnumerable<SettingLine> first, params IReadOnlyList<(bool Set, IReadOnlyList<SettingLine> Lines)> rest) =>
        new([.. first, .. rest.Where(one => one.Set).SelectMany(one => one.Lines)], [.. rest.Where(one => !one.Set).SelectMany(one => one.Lines)]);
}

/// <summary>Settings as lines, by their paths.</summary>
internal static class SettingLines
{
    /// <summary>One that is typed.</summary>
    /// <param name="empty">What Servera does where nothing is set.</param>
    public static SettingLine Typed(this SavedSettings saved, string path, string empty, string? hint = null, CodeLanguage language = CodeLanguage.None) =>
        Written(ChangeWords.Label(path), saved.Text(path), empty, hint, saved.Waiting(path), language) with { Id = path };

    public static SettingLine Written(string title, string value, string empty, string? hint, string? waits, CodeLanguage language = CodeLanguage.None) =>
        new(title, value == "" ? empty : value) { Hint = hint, Waits = waits, Typed = true, IsCode = value != "", Language = value == "" ? CodeLanguage.None : language };

    /// <summary>A number, with its unit also where nobody set it.</summary>
    public static SettingLine Counted(this SavedSettings saved, string path, string empty, string unit = "", string? hint = null, Func<double, string>? says = null) =>
        new(ChangeWords.Label(path), (saved.Number(path) is { } n ? (says ?? SavedSettings.Plain)(n) : empty) + unit) { Id = path, Hint = hint, Waits = saved.Waiting(path) };

    public static SettingLine Switched(this SavedSettings saved, string path, string? hint = null) => Switched(ChangeWords.Label(path), saved.On(path), hint, saved.Waiting(path)) with { Id = path };

    public static SettingLine Switched(string title, bool on, string? hint = null, string? waits = null) => new(title, on ? "On" : "Off") { Hint = hint, Waits = waits };

    /// <summary>One of a few.</summary>
    public static SettingLine Chosen(this SavedSettings saved, string path) => new(ChangeWords.Label(path), ChangeWords.Value(path, saved[path]) ?? ChangeWords.Unset(path)) { Id = path, Waits = saved.Waiting(path) };
}
