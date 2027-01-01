using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Servera.Core.Settings;

/// <summary>What people are told about a service: <c>GET /services/{id}/monitors</c>.</summary>
/// <param name="Heard">Anyone is told. A server that does not know yet says nothing.</param>
public sealed record AlertList(IReadOnlyList<Alert>? Monitors = null, bool? Heard = null)
{
    /// <summary>What someone wants to be told: a number, and when it is too much.</summary>
    public static SettingGroup Of(KnownSettings known)
    {
        if (known.Alerts == null) return new(known.AlertsUnread is { } why ? SettingLine.Failed("Alerts", why) : SettingLine.Later("Alerts"));
        var all = known.Alerts.Monitors ?? [];
        if (all.Count == 0) return new(new SettingLine("No alerts") { Id = "alerts", Quiet = true });
        // One that reaches no one looks like one that has nothing to say.
        IEnumerable<SettingLine> first = known.Alerts.Heard == false ? [new("These reach no one yet")] : [];
        return new([.. first.Concat(all.Select(one => Line(one, known))).Select((one, i) => i == 0 ? one with { Id = "alerts" } : one)]);
    }

    private static SettingLine Line(Alert alert, KnownSettings known)
    {
        var (span, note) = (alert.Enabled ? alert.Span : "Paused", alert.Note(known.Now));
        // Where there is little room the name needs the whole width.
        return new(alert.GivenName ?? alert.Watches, known.Wide ? span : null) { Note = known.Wide ? note : string.Join(" · ", new[] { span, note }.OfType<string>()), Ink = alert.IsOn ? "danger" : "fg-muted" };
    }
}

/// <param name="Comparison">"above" or "below".</param>
/// <param name="State">"alerting" while it is too much.</param>
public sealed partial record Alert(
    string Metric, string Comparison, double Threshold, int DurationMinutes, bool Enabled = true, string? State = null, double? LastValue = null, DateTimeOffset? StateChangedAt = null, string? Name = null)
{
    [JsonIgnore]
    public bool IsOn => Enabled && State == "alerting";

    /// <summary>What it watches for: "CPU above 80%" (<c>web/src/features/service/settings/alertWords.ts</c>).</summary>
    [JsonIgnore]
    public string Watches
    {
        get
        {
            var n = SavedSettings.Plain(Threshold);
            var (more, many) = ($"{(Comparison == "below" ? "Fewer" : "More")} than {n}", Threshold == 1 ? "" : "s");
            return Metric switch
            {
                "cpu_percent" => $"CPU {Comparison} {n}%",
                "memory_mb" => $"Memory {Comparison} {n} MB",
                "memory_percent" => $"Memory {Comparison} {n}%",
                "restarts" => $"{more} restart{many}",
                "http_error_rate" => $"Failed requests {Comparison} {n}%",
                "http_p95_ms" => $"Response time {Comparison} {n} ms",
                "http_requests" => $"{more} request{many} a minute",
                _ => $"{Metric} {Comparison} {n}",
            };
        }
    }

    /// <summary>The name someone gave it; not one that only repeats what it watches for ("cpu_percent above 80").</summary>
    [JsonIgnore]
    public string? GivenName => Name is { Length: > 0 } name && name != Watches && !Repeats().IsMatch(name) ? name : null;

    /// <summary>"for 5 min", or "in 30 min" for what is counted over that time.</summary>
    [JsonIgnore]
    public string Span => $"{(Metric == "restarts" || Metric.StartsWith("http_", StringComparison.Ordinal) ? "in" : "for")} {Format.Duration(TimeSpan.FromMinutes(DurationMinutes))}";

    /// <summary>What is wrong now, with what it watches where a name stands over it.</summary>
    public string? Note(DateTimeOffset now)
    {
        var parts = string.Join(" · ", new[]
        {
            GivenName == null ? null : Watches,
            IsOn && LastValue is { } value ? $"{Measured(Metric, value)} now" : null,
            IsOn && StateChangedAt is { } at ? $"began {Format.Ago(at, now)}" : null,
        }.OfType<string>());
        return parts == "" ? null : parts;
    }

    /// <summary>What was measured, in its unit: "93%", "1.3 s".</summary>
    public static string Measured(string metric, double value) => metric switch
    {
        "cpu_percent" or "memory_percent" or "http_error_rate" => Format.Percent(value),
        "memory_mb" => Format.Bytes(value * 1024 * 1024),
        "restarts" => Format.Plural((long)Math.Round(value), "restart"),
        "http_p95_ms" => Format.Latency(value),
        "http_requests" => $"{Format.Count((long)Math.Round(value))} a minute",
        _ => value.ToString(CultureInfo.InvariantCulture),
    };

    [GeneratedRegex(@"\A[a-z0-9_]+ (above|below) [0-9.e+-]+\z")]
    private static partial Regex Repeats();
}
