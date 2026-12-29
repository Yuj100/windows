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

    public static Kept Now
    {
        get => field ??= Read();
        set
        {
            var was = Now;
            if (value == was) return;
            field = value;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(File)!);
                System.IO.File.WriteAllText(File, JsonSerializer.Serialize(value, KeptFile.Default.Kept));
            }
            // It holds until the app is closed.
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            if (value.Appearance != was.Appearance) Changed?.Invoke();
        }
    }

    private static Kept Read()
    {
        try { return JsonSerializer.Deserialize(System.IO.File.ReadAllText(File), KeptFile.Default.Kept) ?? new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(Kept))]
internal sealed partial class KeptFile : JsonSerializerContext;
