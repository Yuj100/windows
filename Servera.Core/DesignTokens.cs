using System.Globalization;
using System.Text.Json;

namespace Servera.Core;

/// <summary>What a colour lies on.</summary>
public enum Ground { Page, Pane, Over, OverPane }

/// <summary>The dashboard's colours, sizes and times: <c>shared/design-tokens.json</c>.</summary>
public static class DesignTokens
{
    private static readonly Dictionary<(string, Ground, bool), uint> Colors;
    private static readonly Dictionary<string, double> Types, Corners, Durations;

    static DesignTokens()
    {
        using var file = JsonDocument.Parse(Resource.Open("design-tokens.json"));
        Colors = Read(file.RootElement.GetProperty("colors"));
        (Types, Corners, Durations) = (Numbers("type"), Numbers("corners"), Numbers("durations"));

        Dictionary<string, double> Numbers(string name) => file.RootElement.GetProperty(name).EnumerateObject().ToDictionary(one => one.Name, one => one.Value.GetDouble());
    }

    /// <summary>A step of the type scale: "body", "lead".</summary>
    public static double Type(string name) => Types[name];

    /// <summary>How round something is: "card", "panel".</summary>
    public static double Corner(string name) => Corners[name];

    /// <summary>How long something takes to change: "press", "surface".</summary>
    public static TimeSpan Duration(string name) => TimeSpan.FromMilliseconds(Durations[name]);

    /// <summary>A colour as <c>0xAARRGGBB</c>. One that is the same everywhere is given for every ground.</summary>
    public static uint Color(string name, bool dark, Ground on = Ground.Page) =>
        Colors.TryGetValue((name, on, dark), out var color) ? color : Colors[(name, Ground.Page, dark)];

    private static Dictionary<(string, Ground, bool), uint> Read(JsonElement all)
    {
        var colors = new Dictionary<(string, Ground, bool), uint>();
        foreach (var color in all.EnumerateObject())
        {
            Add(color.Name, Ground.Page, color.Value);
            foreach (var (name, ground) in new[] { ("onPane", Ground.Pane), ("onOver", Ground.Over), ("onOverPane", Ground.OverPane) })
            {
                if (color.Value.TryGetProperty(name, out var other)) Add(color.Name, ground, other);
            }
        }
        return colors;

        void Add(string name, Ground on, JsonElement pair)
        {
            colors[(name, on, false)] = Parse(pair.GetProperty("light").GetString()!);
            colors[(name, on, true)] = Parse(pair.GetProperty("dark").GetString()!);
        }
    }

    private static uint Parse(string color) => uint.Parse(color.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
}
