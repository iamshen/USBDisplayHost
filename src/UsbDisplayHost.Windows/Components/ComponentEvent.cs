using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using UsbDisplayHost.Core.Themes;

namespace UsbDisplayHost.Windows.Components;

internal static class ComponentEvent
{
    private sealed record Today(DateOnly Date, long? Tokens = null, long? Requests = null, decimal? Cost = null);
    private sealed record Todo(string Id, string Title, bool Done, DateTimeOffset? DueAt = null);
    private sealed record Window(string Period, decimal? RemainingPct = null, long? Remaining = null,
        long? Limit = null, DateTimeOffset? ResetAt = null);
    private sealed record Payload(string Channel, DateTimeOffset ObservedAt, int TtlSeconds,
        string Account = "", string Model = "", string ObjectId = "", bool Disconnected = false,
        Window[]? Windows = null, Today? Today = null, decimal? Balance = null, string? Currency = null,
        string? Tool = null, string? Summary = null, string? Status = null, Todo[]? Items = null,
        string? City = null, string? Condition = null, decimal? Temperature = null, string? Unit = null,
        string? Sensor = null, string? Platform = null, long? Followers = null, long? Views = null,
        string? Project = null, string? Stage = null, decimal? Progress = null, string? Text = null);

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        MaxDepth = 8
    };

    private static bool HasZone(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var field)) { return true; }
        if (field.ValueKind != JsonValueKind.String || field.GetString() is not { } text) { return false; }
        return text.Contains('T') && (text.EndsWith('Z') || text.Length > 6 && text[^6] is '+' or '-' && text[^3] == ':');
    }

    private static bool ValidText(params string?[] values) =>
        values.All(v => !string.IsNullOrWhiteSpace(v) && v.Length <= 120 && !v.Any(char.IsControl));

    public static ComponentSnapshot? Parse(string source, string channel, ReadOnlyMemory<byte> bytes)
    {
        using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8, AllowDuplicateProperties = false });
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !HasZone(root, "observedAt")) { return null; }
        var p = root.Deserialize<Payload>(Options);
        if (p is null || p.Channel != channel) { return null; }
        bool social = channel is "social.followers" or "video.views";
        if (social && !ComponentKey.ValidAlias(p.Platform ?? "")) { return null; }
        var key = new ComponentKey(source, channel, p.Account, p.Model, p.ObjectId, social ? p.Platform! : "");
        if (!key.IsValid()) { return null; }
        if (p.Disconnected) { return new(key, p.ObservedAt, p.TtlSeconds, [], [], Disconnected: true); }
        ImmutableArray<string> lines;
        switch (channel)
        {
            case "quota.snapshot":
                if (p.Windows is { Length: > 12 } || p.Windows?.Any(w => w is null) == true
                    || p.Windows is not null && root.GetProperty("windows").EnumerateArray().Any(w => !HasZone(w, "resetAt"))
                    || (p.Balance.HasValue || p.Today?.Cost is not null)
                        && (p.Currency is not { Length: 3 } || !p.Currency.All(char.IsAsciiLetterUpper))) { return null; }
                var windows = (p.Windows ?? []).Select(w => new QuotaWindow(w.Period, w.RemainingPct,
                    w.Remaining, w.Limit, w.ResetAt)).ToImmutableArray();
                string? today = null;
                if (p.Today is { } t)
                {
                    if (t.Tokens < 0 || t.Requests < 0 || t.Cost < 0 || t.Date != DateOnly.FromDateTime(p.ObservedAt.Date)) { return null; }
                    List<string> usage = [];
                    if (t.Tokens.HasValue) { usage.Add($"{t.Tokens} tokens"); }
                    if (t.Requests.HasValue) { usage.Add($"{t.Requests} 次"); }
                    if (t.Cost.HasValue) { usage.Add($"{t.Cost} {p.Currency}"); }
                    if (usage.Count == 0) { return null; }
                    today = $"今日 {string.Join(" · ", usage)}";
                }
                if (today is null && windows.IsEmpty && p.Balance is null) { return null; }
                return new(key, p.ObservedAt, p.TtlSeconds, [], windows, today, p.Balance, p.Currency);
            case "agent.status" when ValidText(p.Tool, p.Summary, p.Status):
                lines = [$"{p.Tool} · {p.Status}", p.Summary!, $"{p.ObservedAt.LocalDateTime:HH:mm}"];
                break;
            case "tasks.today" when p.Items is { Length: <= 64 } items:
                if (items.Any(t => t is null || !ValidText(t.Id, t.Title)) || items.Select(t => t.Id).Distinct().Count() != items.Length
                    || root.GetProperty("items").EnumerateArray().Any(t => !HasZone(t, "dueAt"))) { return null; }
                lines = [$"已完成 {items.Count(t => t.Done)} / {items.Length}", .. items.Select(t =>
                    $"{(t.Done ? "✓" : "○")} {t.DueAt?.LocalDateTime:HH:mm} {t.Title}")];
                break;
            case "weather.now" when ValidText(p.City, p.Condition, p.Unit) && p.Temperature.HasValue:
                lines = [$"{p.Temperature}{p.Unit}", $"{p.City} · {p.Condition}"];
                break;
            case "sensor.temp" when ValidText(p.Sensor, p.Unit) && p.Temperature.HasValue:
                lines = [p.Sensor!, $"{p.Temperature}{p.Unit}"];
                break;
            case "social.followers" when ValidText(p.Platform) && p.Followers is >= 0:
                lines = [$"{p.Followers:N0}", p.Platform!];
                break;
            case "video.views" when ValidText(p.Platform) && p.Views is >= 0:
                lines = [$"{p.Views:N0}", $"{p.Platform} · {p.ObservedAt.LocalDateTime:HH:mm}"];
                break;
            case "build.progress" when ValidText(p.Project, p.Stage, p.Status) && p.Progress is null or >= 0 and <= 100:
                lines = [.. p.Progress.HasValue ? new[] { $"{p.Progress}%" } : Array.Empty<string>(), p.Project!, $"{p.Stage} · {p.Status}"];
                break;
            case "custom.text" when ValidText(p.Text):
                lines = [p.Text!];
                break;
            default: return null;
        }
        return new(key, p.ObservedAt, p.TtlSeconds, lines, [], Views: channel == "video.views" ? p.Views : null,
            Progress: channel == "build.progress" ? p.Progress : null);
    }
}
