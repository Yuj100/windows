using System.Text.RegularExpressions;

namespace Servera.Core.Model;

/// <summary>What an app connects to a database with, from the database's own variables.</summary>
/// <param name="Address">With its password, to be copied; a sealed one Servera does not give out.</param>
/// <param name="Public">From the internet too, not only from inside Servera.</param>
public sealed partial record DatabaseWay(string Address, bool Public)
{
    /// <summary>The way from farthest away that is open, or null for a database this app does not know.</summary>
    public static DatabaseWay? Of(CanvasService item, IReadOnlyDictionary<string, string> variables)
    {
        if (item.Service.Kind != "database" || Kind(item.Service.Template) is not { } kind) return null;
        if (Value("SERVERA_TCP_PROXY_DOMAIN") is { } host && Value("SERVERA_TCP_PROXY_PORT") is { } port) return new(Value($"{kind.Prefix}_PUBLIC_URL") ?? $"{host}:{port}", Public: true);
        var at = $"{item.PrivateHost}:{kind.Port}";
        if (Value($"{kind.Prefix}_URL") is { } url) return new(url, Public: false);
        // A standby has the database's credentials and no address of its own among its variables.
        if (Value(kind.Password) is not { } password) return new(at, Public: false);
        var name = Value(kind.Database) is { } database ? $"/{database}" : "";
        return new($"{kind.Scheme}://{Uri.EscapeDataString(Value(kind.UserKey) ?? kind.User)}:{Uri.EscapeDataString(password)}@{at}{name}", Public: false);

        string? Value(string? key) => key != null && variables.TryGetValue(key, out var value) && value.Length > 0 ? value : null;
    }

    /// <summary>Its password may hold an @ of its own; the last one ends it.</summary>
    public string Masked => Password().Replace(Address, "$1•••$2");

    [GeneratedRegex(@"^(\w+://[^:@/]*:).+(@[^@]*)$")]
    private static partial Regex Password();

    private sealed record Known(string Scheme, int Port, string User, string? UserKey, string Password, string? Database, string Prefix);

    private static Known? Kind(string? template) => template switch
    {
        "postgres" => new("postgresql", 5432, "postgres", "POSTGRES_USER", "POSTGRES_PASSWORD", "POSTGRES_DB", "DATABASE"),
        "mysql" or "mariadb" => new("mysql", 3306, "root", null, "MYSQL_ROOT_PASSWORD", "MYSQL_DATABASE", "MYSQL"),
        "redis" or "valkey" => new("redis", 6379, "default", null, "REDIS_PASSWORD", null, "REDIS"),
        "mongo" => new("mongodb", 27017, "mongo", "MONGO_INITDB_ROOT_USERNAME", "MONGO_INITDB_ROOT_PASSWORD", null, "MONGO"),
        _ => null,
    };
}
