namespace Servera.Core;

/// <summary>The files of <c>shared/</c> that are built into this library.</summary>
internal static class Resource
{
    public static Stream Open(string name) =>
        typeof(Resource).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"{name} is not in the app");
}
