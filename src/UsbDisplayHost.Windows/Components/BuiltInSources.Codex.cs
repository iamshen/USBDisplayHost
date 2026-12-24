using System.Text.Json;
using UsbDisplayHost.Core.Themes;

namespace UsbDisplayHost.Windows.Components;

public sealed partial class BuiltInSources
{
    // 只取最近写入的会话。不同会话可能属于不同账号，不能拼接窗口或相加。
    private sealed class UsageCursor
    {
        public string? FileName;
        public long Offset;
        public DateTime Day;
        public long Baseline;
        public long? Total;
        public DateTimeOffset Observed;
    }

    private static ComponentSnapshot ReadCodex(ComponentKey key, UsageCursor cursor, CancellationToken token)
    {
        var home = Environment.GetEnvironmentVariable("CODEX_HOME");
        if (string.IsNullOrWhiteSpace(home))
        { home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex"); }
        var root = new DirectoryInfo(Path.Combine(home, "sessions"));
        var file = root.EnumerateFiles("rollout-*.jsonl", new EnumerationOptions
        {
            RecurseSubdirectories = true, MaxRecursionDepth = 3, AttributesToSkip = FileAttributes.ReparsePoint
        }).MaxBy(f => f.LastWriteTimeUtc);
        if (file is null) { throw new InvalidDataException(); }
        using var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        bool usage = key.ObjectId == "today";
        if (!usage && stream.Length > 4 * 1024 * 1024) { stream.Seek(-4 * 1024 * 1024, SeekOrigin.End); }
        var day = DateTime.Today;
        bool resume = usage && cursor.FileName == file.FullName && cursor.Day == day && stream.Length >= cursor.Offset;
        if (resume) { stream.Position = cursor.Offset; }
        using var reader = new StreamReader(stream);
        if (!usage && stream.Position > 0) { reader.ReadLine(); }
        DateTimeOffset observed = default;
        string? status = null;
        long? total = resume ? cursor.Total : null;
        long baseline = resume ? cursor.Baseline : 0;
        if (resume) { observed = cursor.Observed; }
        while (reader.ReadLine() is { } line)
        {
            token.ThrowIfCancellationRequested();
            if (!line.Contains("\"event_msg\"", StringComparison.Ordinal)
                || usage && !line.Contains("\"token_count\"", StringComparison.Ordinal)) { continue; }
            try
            {
                using var doc = JsonDocument.Parse(line);
                var entry = doc.RootElement;
                if (entry.GetProperty("type").GetString() != "event_msg") { continue; }
                var payload = entry.GetProperty("payload");
                string? type = payload.GetProperty("type").GetString();
                var at = entry.GetProperty("timestamp").GetDateTimeOffset().ToLocalTime();
                if (key.Channel == "agent.status")
                {
                    string? state = type switch
                    {
                        "task_started" or "turn_started" => "开始执行",
                        "task_complete" or "turn_complete" => "已完成",
                        "turn_aborted" => "已中止", "error" => "出错",
                        "token_count" => "用量更新", "agent_message" => "已回复", _ => null
                    };
                    if (state is not null) { observed = at; status = state; }
                }
                else if (type == "token_count" && usage)
                {
                    if (!payload.TryGetProperty("info", out var info) || info.ValueKind != JsonValueKind.Object
                        || !info.TryGetProperty("total_token_usage", out var counts) || counts.ValueKind != JsonValueKind.Object
                        || !counts.TryGetProperty("total_tokens", out var amount) || !amount.TryGetInt64(out var tokens)) { continue; }
                    if (at.Date < day) { baseline = tokens; }
                    else if (at.Date == day && tokens >= baseline) { total = tokens - baseline; observed = at; }
                }
            }
            catch (JsonException) { /* 跳过正在追加的不完整行。 */ }
        }
        // 只在完整行末保存游标，避免把写入中的事件截断。
        if (usage && stream.Position > 0)
        {
            long end = stream.Position;
            stream.Position = end - 1;
            if (stream.ReadByte() == '\n')
            {
                cursor.FileName = file.FullName;
                cursor.Day = day;
                cursor.Offset = end;
                cursor.Total = total;
                cursor.Baseline = baseline;
                cursor.Observed = observed;
            }
        }
        var now = DateTimeOffset.Now;
        if (observed == default || observed > now || now - observed > TimeSpan.FromDays(1))
        {
            string missing = usage ? "本会话暂无今日用量" : "暂无近期动态";
            return new(key, now, 90, [missing], [], Disconnected: true);
        }
        if (status is not null) { return new(key, now, 35, [status, $"{observed:MM-dd HH:mm:ss}"], []); }
        return new(key, now, 90, [], [], $"本会话今日 {total:N0} tokens");
    }
}
