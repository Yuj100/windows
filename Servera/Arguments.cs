using System.Globalization;

namespace Servera;

/// <summary>What the app was started with. These make a picture or a measurement quick, as in the other apps.</summary>
/// <param name="At">The place to open: <c>/projects/storefront/logs</c>, <c>/settings</c>.</param>
/// <param name="Dark">Dark or light, whatever Windows is set to.</param>
/// <param name="Services">So many services instead of the project's own.</param>
/// <param name="Scaling">The map drawn as at this scaling (1.5 is 150%), whatever the screen's is.</param>
/// <param name="Measure">The file the measured frame times go to; then the app closes.</param>
internal sealed record Arguments(string? At, bool? Dark, int? Services, double? Scaling, string? Measure)
{
    public static Arguments Read(string[] args)
    {
#if DEBUG || MEASURE
        return new(
            After("-at"),
            args.Contains("-dark") ? true : args.Contains("-light") ? false : null,
            int.TryParse(After("-services"), CultureInfo.InvariantCulture, out var services) ? services : null,
            double.TryParse(After("-scaling"), CultureInfo.InvariantCulture, out var scaling) ? scaling : null,
            After("-measure"));

        string? After(string name) => Array.IndexOf(args, name) is var at and >= 0 && at + 1 < args.Length ? args[at + 1] : null;
#else
        return new(null, null, null, null, null);
#endif
    }
}
