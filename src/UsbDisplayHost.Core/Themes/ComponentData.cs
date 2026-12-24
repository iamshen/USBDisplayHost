using System.Collections.Immutable;

namespace UsbDisplayHost.Core.Themes;

public sealed record ComponentKey(string Source, string Channel, string Account = "", string Model = "", string ObjectId = "", string Platform = "")
{
    public static string? ChannelFor(ThemeElementKind kind) => kind switch
    {
        ThemeElementKind.Quota or ThemeElementKind.Usage => "quota.snapshot",
        ThemeElementKind.Agent => "agent.status",
        ThemeElementKind.Tasks => "tasks.today",
        ThemeElementKind.Weather => "weather.now",
        ThemeElementKind.HostTemperature or ThemeElementKind.DeviceTemperature or ThemeElementKind.Sensor => "sensor.temp",
        ThemeElementKind.Followers => "social.followers",
        ThemeElementKind.Video => "video.views",
        ThemeElementKind.Build => "build.progress",
        ThemeElementKind.Custom => "custom.text",
        _ => null
    };

    public bool IsValid() => ValidAlias(Source) && Channel is not null && Enum.GetValues<ThemeElementKind>().Any(k => ChannelFor(k) == Channel)
        && (Account == "" ? Channel is not ("quota.snapshot" or "social.followers" or "video.views") : ValidAlias(Account))
        && (Platform == "" || Channel is "social.followers" or "video.views" && ValidAlias(Platform))
        && (Model == "" || ValidAlias(Model)) && (ObjectId == "" ? Channel != "video.views" : ValidAlias(ObjectId));

    public static bool ValidAlias(string value) => value is { Length: > 0 and <= 64 }
        && value.All(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_');
}

public sealed record QuotaWindow(string Period, decimal? RemainingPct, long? Remaining, long? Limit, DateTimeOffset? ResetAt)
{
    public bool IsValid => ComponentKey.ValidAlias(Period) && (RemainingPct is >= 0 and <= 100 && Remaining is null && Limit is null
        || RemainingPct is null && Remaining is >= 0 && (Limit is null || Limit > 0 && Limit >= Remaining));

    public string Describe(DateTimeOffset now)
    {
        string amount = RemainingPct is { } pct ? $"{pct:0.##}%" : Limit is { } limit ? $"{Remaining} / {limit} 次" : $"{Remaining} 次";
        string reset = ResetAt is not { } at ? "" : at <= now ? " · 等待更新"
            : at.LocalDateTime.Date == now.LocalDateTime.Date ? $" · {at.LocalDateTime:HH:mm} 重置" : $" · {at.LocalDateTime:MM-dd HH:mm} 重置";
        return $"{Period} 剩余 {amount}{reset}";
    }
}

public enum ActivityState { Waiting, Error, Running, Recent }
public sealed record AgentActivity(string Agent, string Title, ActivityState State, DateTimeOffset At)
{
    public ImmutableArray<byte> LocalIcon { get; init; } = [];
}
public sealed record HostLoad(double? Gpu, double? VideoMemory, long? DedicatedBytes);

public sealed record ComponentSnapshot(ComponentKey Key, DateTimeOffset ObservedAt, int TtlSeconds,
    ImmutableArray<string> Lines, ImmutableArray<QuotaWindow> Windows, string? Today = null,
    decimal? Balance = null, string? Currency = null, long? Views = null, bool Disconnected = false, decimal? Progress = null)
{
    public ImmutableArray<AgentActivity> Activities { get; init; } = [];
    public HostLoad? Load { get; init; }
}

public sealed record ComponentReading(ImmutableArray<string> Lines, ImmutableArray<long> Trend, bool Stale, decimal? Progress = null)
{
    public ImmutableArray<AgentActivity> Activities { get; init; } = [];
    public HostLoad? Load { get; init; }
    public ImmutableArray<QuotaWindow> QuotaWindows { get; init; } = [];
}

public sealed class ComponentData(TimeProvider clock)
{
    private readonly object sync = new();
    private readonly Dictionary<ComponentKey, (ComponentSnapshot Value, ImmutableArray<long> Trend)> latest = [];
    // 迟到事件最多仍有 24 小时有效期，回收读数后保留这段时间内的排序依据。
    private readonly Dictionary<ComponentKey, DateTimeOffset> retired = [];
    private long version;
    public long Version => Interlocked.Read(ref version);

    public bool Publish(ComponentSnapshot value)
    {
        var now = clock.GetUtcNow();
        if (!value.Key.IsValid() || value.TtlSeconds is < 1 or > 86400 || value.ObservedAt > now
            || now - value.ObservedAt >= TimeSpan.FromSeconds(value.TtlSeconds)
            || value.Windows.IsDefault || value.Windows.Length > 12 || value.Windows.Any(w => !w.IsValid)
            || value.Windows.Select(w => w.Period).Distinct().Count() != value.Windows.Length
            || value.Lines.IsDefault || value.Balance is < 0 || value.Views is < 0 || value.Progress is < 0 or > 100) { return false; }
        lock (sync)
        {
            ImmutableArray<long> trend = [];
            if (latest.TryGetValue(value.Key, out var last))
            {
                if (last.Value.ObservedAt >= value.ObservedAt) { return false; }
                if (!last.Value.Disconnected && value.ObservedAt - last.Value.ObservedAt < TimeSpan.FromSeconds(last.Value.TtlSeconds))
                { trend = last.Trend; }
            }
            else
            {
                if (retired.TryGetValue(value.Key, out var highWater) && value.ObservedAt <= highWater)
                { return false; }
                var owned = latest.Values.Where(x => x.Value.Key.Source == value.Key.Source
                    && x.Value.Key.Channel == value.Key.Channel).ToArray();
                // 优先保留过期读数供界面标识，只有需要腾出空间时才移除。
                bool fullGrant = owned.Length >= 64;
                if (fullGrant || latest.Count >= 512)
                {
                    var retention = TimeSpan.FromDays(1);
                    foreach (var key in retired.Where(x => now - x.Value >= retention).Select(x => x.Key).ToArray())
                    { retired.Remove(key); }
                    var counts = retired.Keys.Where(k => k != value.Key)
                        .GroupBy(k => (k.Source, k.Channel)).ToDictionary(g => g.Key, g => g.Count());
                    bool hasRoom = retired.Count < 1024 || retired.ContainsKey(value.Key);
                    var victim = (fullGrant ? owned.AsEnumerable() : latest.Values.AsEnumerable())
                        .Select(x => x.Value)
                        .Where(x => x.Disconnected || now - x.ObservedAt >= TimeSpan.FromSeconds(x.TtlSeconds))
                        .Where(x => now - x.ObservedAt >= retention
                            || hasRoom && counts.GetValueOrDefault((x.Key.Source, x.Key.Channel)) < 128)
                        .MinBy(x => x.ObservedAt);
                    if (victim is null) { return false; }
                    if (now - victim.ObservedAt < retention)
                    {
                        retired.Remove(value.Key);
                        retired[victim.Key] = victim.ObservedAt;
                    }
                    latest.Remove(victim.Key);
                }
            }
            if (value.Views is { } views) { trend = (trend.Length >= 32 ? trend.RemoveAt(0) : trend).Add(views); }
            retired.Remove(value.Key);
            latest[value.Key] = (value, trend);
            Interlocked.Increment(ref version);
            return true;
        }
    }

    public void Clear(ComponentKey key)
    {
        lock (sync)
        {
            latest.Remove(key);
            retired.Remove(key);
            Interlocked.Increment(ref version);
        }
    }

    public void Revoke(string source, string channel)
    {
        lock (sync)
        {
            foreach (var key in retired.Keys.Where(k => k.Source == source && k.Channel == channel).ToArray()) { retired.Remove(key); }
            foreach (var key in latest.Keys.Where(k => k.Source == source && k.Channel == channel).ToArray()) { latest.Remove(key); }
            Interlocked.Increment(ref version);
        }
    }

    public string[] Periods(ComponentKey key)
    {
        lock (sync)
        {
            return latest.TryGetValue(key, out var entry) && !entry.Value.Disconnected
                ? entry.Value.Windows.Select(w => w.Period).ToArray() : [];
        }
    }

    public ComponentReading Read(ComponentKey? key, bool usageOnly = false, string? period = null)
    {
        lock (sync)
        {
            if (key is { Channel: "social.followers" or "video.views", Platform: "" })
            { return new(["请在数据源中选择平台"], [], false); }
            if (key is null) { return new(["请选择数据源"], [], false); }
            if (!latest.TryGetValue(key, out var entry) && key.Source.StartsWith("builtin.", StringComparison.Ordinal))
            { return new(["请在数据源中启用"], [], false); }
            if (entry.Value is { Disconnected: true, Lines.Length: > 0 } status)
            { return new(status.Lines, [], false); }
            if (entry.Value is null || entry.Value.Disconnected)
            { return new(["不可用"], [], false); }
            var data = entry.Value;
            var now = clock.GetUtcNow();
            bool previousDay = now.ToOffset(data.ObservedAt.Offset).Date != data.ObservedAt.Date;
            bool stale = now - data.ObservedAt >= TimeSpan.FromSeconds(data.TtlSeconds)
                || previousDay && key.Channel == "tasks.today";
            var lines = ImmutableArray.CreateBuilder<string>();
            if (stale) { lines.Add($"过期 · {data.ObservedAt.LocalDateTime:MM-dd HH:mm}"); }
            if (!usageOnly)
            {
                foreach (var window in data.Windows)
                {
                    if (period is null || period == window.Period) { lines.Add(window.Describe(now)); }
                }
                if (period is not null && !data.Windows.Any(w => w.Period == period)) { lines.Add($"{period} 不可用"); }
                if (data.Balance is { } balance) { lines.Add($"余额 {balance} {data.Currency}"); }
                lines.AddRange(data.Lines);
            }
            if (!previousDay && data.Today is { } today) { lines.Add(today); }
            else if (usageOnly) { lines.Add("今日用量不可用"); }
            if (lines.Count == 0 || stale && lines.Count == 1) { lines.Add("不可用"); }
            decimal? progress = data.Progress;
            if (!usageOnly && key.Channel == "quota.snapshot")
            {
                var window = data.Windows.FirstOrDefault(w => period is null || period == w.Period);
                if (window is not null)
                {
                    progress = window.RemainingPct ?? (window.Limit is { } limit ? 100m * window.Remaining / limit : null);
                }
            }
            return new(lines.ToImmutable(), entry.Trend, stale, stale ? null : progress)
            {
                Activities = stale ? [] : data.Activities,
                Load = stale ? null : data.Load,
                QuotaWindows = !usageOnly && !stale && key.Channel == "quota.snapshot"
                    ? [.. data.Windows.Where(w => period is null || period == w.Period)] : []
            };
        }
    }
}
