using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Servera.Core.Host;

/// <summary>
/// How the app and the terminal reach the helper: a named pipe that only this Windows user can open. One line of JSON asks,
/// one answers (<see cref="HostRequest"/>, <see cref="HostReply"/>).
/// </summary>
/// <remarks>
/// Not with <see cref="PipeOptions.CurrentUserOnly"/>: that goes by the owner of what a program makes, which is the group of the
/// administrators in a terminal opened as one, and the two kinds of terminal would not hear each other.
/// </remarks>
[SupportedOSPlatform("windows")]
public static class HostPipe
{
    private const int Longest = 1 << 20;

    /// <summary>This Windows user, as administrator or not. By the SID: <c>PC\anna</c> and <c>DOMAIN\anna</c> share a name.</summary>
    public static SecurityIdentifier User
    {
        get
        {
            using var now = WindowsIdentity.GetCurrent();
            return now.User!;
        }
    }

    /// <summary>Every user of the PC may have a helper.</summary>
    public static string Name(string distribution = "Servera") => $"build.servera.host.{distribution}.{User}";

    /// <summary>Null when no helper runs, or it did not answer in time.</summary>
    public static async Task<HostReply?> Ask(string name, HostRequest request, TimeSpan limit, CancellationToken cancel = default)
    {
        using var late = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        late.CancelAfter(limit);
        try
        {
            // Anonymous: who answers cannot act in the name of who asks, who may be an administrator.
            await using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Anonymous);
            await pipe.ConnectAsync(TimeSpan.FromSeconds(2), late.Token);
            // Another user of the PC may have taken the name.
            if (!User.Equals(pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier)))) return null;
            await Write(pipe, request, HostJson.Default.HostRequest, late.Token);
            return await Read(pipe, HostJson.Default.HostReply, late.Token);
        }
        catch (Exception e) when (e is TimeoutException or IOException or JsonException or UnauthorizedAccessException || e is OperationCanceledException && !cancel.IsCancellationRequested) { return null; }
    }

    /// <summary>Answers until <paramref name="stop"/>. Throws <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> when another helper has the name.</summary>
    public static async Task Serve(string name, Func<HostRequest, Task<HostReply>> answer, CancellationToken stop)
    {
        var mine = new PipeSecurity();
        mine.SetOwner(User);
        mine.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        mine.AddAccessRule(new(User, PipeAccessRights.FullControl, AccessControlType.Allow));
        var first = PipeOptions.FirstPipeInstance;
        while (!stop.IsCancellationRequested)
        {
            var pipe = NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | first, 0, 0, mine);
            first = PipeOptions.None;
            try { await pipe.WaitForConnectionAsync(stop); }
            catch (Exception e) when (e is IOException or OperationCanceledException) { await pipe.DisposeAsync(); continue; }
            _ = Talk(pipe, answer);
        }
    }

    private static async Task Talk(NamedPipeServerStream pipe, Func<HostRequest, Task<HostReply>> answer)
    {
        await using var _ = pipe;
        try
        {
            HostReply reply;
            try
            {
                using var late = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                reply = await Read(pipe, HostJson.Default.HostRequest, late.Token) is { } request ? await answer(request) : new() { Error = "Nothing was asked" };
            }
            catch (JsonException) { reply = new() { Error = "The request could not be read" }; }
            using var slow = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await Write(pipe, reply, HostJson.Default.HostReply, slow.Token);
            // What was written is lost when the pipe is closed before it was read.
            await pipe.ReadAtLeastAsync(new byte[1], 1, throwOnEndOfStream: false, slow.Token);
        }
        catch (Exception e) when (e is IOException or OperationCanceledException) { } // who asked is gone
    }

    private static async Task Write<T>(Stream pipe, T value, JsonTypeInfo<T> type, CancellationToken cancel) =>
        await pipe.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, type) + "\n"), cancel);

    private static async Task<T?> Read<T>(Stream pipe, JsonTypeInfo<T> type, CancellationToken cancel) where T : class
    {
        using var line = new MemoryStream();
        var part = new byte[4096];
        while (await pipe.ReadAsync(part, cancel) is > 0 and var count)
        {
            line.Write(part, 0, count);
            if (part[count - 1] == '\n') return JsonSerializer.Deserialize(line.GetBuffer().AsSpan(0, (int)line.Length), type);
            if (line.Length > Longest) throw new JsonException("too long");
        }
        return null;
    }
}
