namespace Servera.Core.Model;

/// <summary>Who is signed in, and their workspaces: <c>GET /me</c>.</summary>
public sealed record Me(Person User, IReadOnlyList<Workspace>? Workspaces);

public sealed record Workspace(Guid Id, string Name, string? Role);

/// <summary>Who is in a workspace: <c>GET /workspaces/{id}/members</c>.</summary>
public sealed record WorkspacePeople(IReadOnlyList<WorkspacePerson>? Members);

public sealed record WorkspacePerson(Guid UserId, string? Name, string? Email);

public sealed record Person(Guid Id, string? Name, string? Email)
{
    /// <summary>Their name, or where they have none their address.</summary>
    public string Called => new[] { Name, Email }.FirstOrDefault(one => !string.IsNullOrEmpty(one)) ?? "Account";

    /// <summary>For their picture: "AM".</summary>
    public string Letters => string.Concat(Called.Split(' ', '@', '.').Where(part => part.Length > 0).Take(2).Select(part => char.ToUpperInvariant(part[0])));
}
