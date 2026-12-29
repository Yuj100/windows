using System.Text.Json;
using System.Text.Json.Serialization;
using Servera.Core.Frame;

namespace Servera;

[JsonConverter(typeof(JsonStringEnumConverter<Appearance>))]
internal enum Appearance { Automatic, Light, Dark }

/// <summary>What the app remembers on this PC from one start to the next.</summary>
/// <param name="Window">Where the last window was.</param>
internal sealed record Kept(Appearance Appearance = Appearance.Automatic, WindowSpot? Window = null)
{
    private static readonly string File = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Servera", "app.json");

    /// <summary>The appearance is another one: every window follows it at once.</summary>
    public static event Action? Changed;

    public static Kept Now { get => field ??= Read() ?? new(); private set; }

    /// <summary>What could not be written holds until the app is closed.</summary>
    private static bool _unwritten;

    /// <param name="change">Only this: another copy of the app can have written the rest since.</param>
    public static void Keep(Func<Kept, Kept> change)
    {
        var (was, there) = (Now, _unwritten ? null : Read());
        Now = change(there ?? was);
        if (Now != there)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(File)!);
                System.IO.File.WriteAllText(File, JsonSerializer.Serialize(Now, KeptFile.Default.Kept));
                _unwritten = false;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _unwritten = true; }
        }
        if (Now.Appearance != was.Appearance) Changed?.Invoke();
    }

    private static Kept? Read()
    {
        try { return JsonSerializer.Deserialize(System.IO.File.ReadAllText(File), KeptFile.Default.Kept); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(Kept))]
internal sealed partial class KeptFile : JsonSerializerContext;
