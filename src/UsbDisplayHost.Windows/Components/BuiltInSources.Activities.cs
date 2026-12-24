using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using UsbDisplayHost.Core.Themes;

namespace UsbDisplayHost.Windows.Components;

public sealed partial class BuiltInSources
{
    // 只读本机已有的索引。不复制数据库，不打开消息正文表，不把原始错误或标题写入日志。
    private static class ActivityIndex
    {
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out nint db, int flags, nint vfs);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_prepare_v2(nint db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int length, out nint statement, nint tail);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_step(nint statement);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern nint sqlite3_column_text(nint statement, int column);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_finalize(nint statement);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_close(nint db);

        public static IEnumerable<(string Id, string Title, string State, string Time)> Query(string path, string sql)
        {
            int result = sqlite3_open_v2(path, out var db, 1, 0);
            nint statement = 0;
            try
            {
                if (result != 0 || sqlite3_prepare_v2(db, sql, -1, out statement, 0) != 0)
                { throw new InvalidDataException(); }
                string Read(int index) => Marshal.PtrToStringUTF8(sqlite3_column_text(statement, index)) ?? "";
                while ((result = sqlite3_step(statement)) == 100)
                { yield return (Read(0), Read(1), Read(2), Read(3)); }
                if (result != 101) { throw new InvalidDataException(); }
            }
            finally
            {
                if (statement != 0) { sqlite3_finalize(statement); }
                if (db != 0) { sqlite3_close(db); }
            }
        }
    }

    // 仅在存在相关活动时取本机安装包中的图标，不将第三方桌面应用图标随产品分发。
    private static ImmutableArray<byte> InstalledIcon(string agent)
    {
        if (agent is not ("DoubaoWork" or "WorkBuddy")) { return []; }
        var processes = System.Diagnostics.Process.GetProcessesByName(agent == "WorkBuddy" ? "WorkBuddy-app" : "DoubaoWork");
        try
        {
            foreach (var process in processes)
            {
                string? exe = process.MainModule?.FileName;
                if (exe is null || Path.GetDirectoryName(exe) is not { } dir) { continue; }
                var path = Path.Combine(dir, agent == "WorkBuddy"
                    ? @"resources\app.asar.unpacked\resources\icon-office.ico" : @"..\icon.ico");
                if (new FileInfo(path) is { Exists: true, Length: > 0 and < 524288 })
                { return [.. File.ReadAllBytes(path)]; }
            }
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        { return []; }
        finally { foreach (var process in processes) { process.Dispose(); } }
        return [];
    }

    private static ComponentSnapshot ReadActivities(ComponentKey key, CancellationToken token)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string codex = Environment.GetEnvironmentVariable("CODEX_HOME") ?? Path.Combine(home, ".codex");
        var now = DateTimeOffset.Now;
        var rows = new List<AgentActivity>();
        var failed = new List<string>();
        int available = 0;
        void Collect(string agent, string path, Action<string> read)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) { return; }
            token.ThrowIfCancellationRequested();
            try { read(path); available++; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or FormatException or ArgumentException)
            { failed.Add(agent); }
        }
        void Add(string agent, string title, ActivityState state, DateTimeOffset at)
        {
            if (at > now || now - at > TimeSpan.FromMinutes(10)) { return; }
            title = string.Join(" ", title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (title.Length == 0) { title = agent + " 会话"; }
            rows.Add(new(agent, title[..Math.Min(120, title.Length)], state, at));
        }

        Collect("Codex", Path.Combine(codex, "state_5.sqlite"), db =>
        {
            var titles = new Dictionary<string, string>();
            string index = Path.Combine(codex, "session_index.jsonl");
            if (File.Exists(index))
            {
                foreach (var line in File.ReadLines(index))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(line);
                        string id = Field(doc.RootElement, "id");
                        if (id.Length > 0) { titles[id] = Field(doc.RootElement, "thread_name"); }
                    }
                    catch (JsonException) { /* 索引末行可能正在写入。 */ }
                }
            }
            foreach (var row in ActivityIndex.Query(db,
                "SELECT id,name,rollout_path,updated_at FROM threads WHERE archived=0 AND updated_at>=CAST(strftime('%s','now') AS INTEGER)-900 ORDER BY updated_at DESC LIMIT 24"))
            {
                token.ThrowIfCancellationRequested();
                if (!Guid.TryParse(row.Id, out _) || !File.Exists(row.State)
                    || !Path.GetFileName(row.State).EndsWith(row.Id + ".jsonl", StringComparison.OrdinalIgnoreCase)
                    || !Path.GetFullPath(row.State).Replace(@"\\?\", "", StringComparison.Ordinal)
                        .StartsWith(Path.GetFullPath(Path.Combine(codex, "sessions")) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) { continue; }
                var state = CodexState(row.State, out var at);
                if (state is { } current) { Add("Codex", titles.GetValueOrDefault(row.Id, row.Title), current, at); }
            }
        });
        foreach (string folder in new[] { "antigravity", "antigravity-cli" })
        {
            Collect("Antigravity", Path.Combine(home, ".gemini", folder, "conversation_summaries.db"), db =>
            {
                foreach (var row in ActivityIndex.Query(db,
                    "SELECT conversation_id,title,status,last_modified_time FROM conversation_summaries WHERE killed=0 AND status NOT IN ('','CASCADE_RUN_STATUS_IDLE') ORDER BY last_modified_time DESC LIMIT 16"))
                {
                    if (!DateTimeOffset.TryParse(row.Time, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)) { continue; }
                    ActivityState? state = row.State switch
                    {
                        "CASCADE_RUN_STATUS_RUNNING" => ActivityState.Running,
                        "CASCADE_RUN_STATUS_WAITING_FOR_USER" or "CASCADE_RUN_STATUS_WAITING_FOR_APPROVAL" => ActivityState.Waiting,
                        "CASCADE_RUN_STATUS_ERROR" => ActivityState.Error, _ => null
                    };
                    if (state.HasValue) { Add("Antigravity", row.Title, state.Value, at); }
                }
            });
        }
        Collect("WorkBuddy", Path.Combine(home, ".workbuddy", "workbuddy.db"), db =>
        {
            foreach (var row in ActivityIndex.Query(db,
                "SELECT id,coalesce(nullif(custom_title,''),title),status,last_activity_at FROM sessions WHERE deleted_at IS NULL AND status IN ('working','waiting_for_approval','waiting_for_user','error','active') ORDER BY last_activity_at DESC LIMIT 32"))
            {
                if (!long.TryParse(row.Time, out long ms)) { continue; }
                var at = DateTimeOffset.FromUnixTimeMilliseconds(ms);
                // WorkBuddy 5.13 在整轮执行中保持 working，工具事件不会同步更新 last_activity_at。
                if (row.State == "working")
                {
                    if (now - at <= TimeSpan.FromMinutes(10)) { Add("WorkBuddy", row.Title, ActivityState.Running, at); }
                    else if (Guid.TryParse(row.Id, out _) && WorkBuddyEvent(home, row.Id) is { } latest)
                    { Add("WorkBuddy", row.Title, ActivityState.Running, latest); }
                    continue;
                }
                if (now - at > TimeSpan.FromMinutes(10)) { continue; }
                if (row.State == "error") { Add("WorkBuddy", row.Title, ActivityState.Error, at); }
                else if (row.State is "waiting_for_approval" or "waiting_for_user") { Add("WorkBuddy", row.Title, ActivityState.Waiting, at); }
                else if (row.State == "active" && now - at < TimeSpan.FromSeconds(90) && Guid.TryParse(row.Id, out _))
                {
                    if (WorkBuddyEvent(home, row.Id) is { } recent && now - recent < TimeSpan.FromSeconds(90))
                    { Add("WorkBuddy", row.Title, ActivityState.Recent, recent); }
                }
            }
        });
        Collect("豆包工作", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"DoubaoWork\User Data\Default\.doubaowork\agent_mode\workspace\.sessions"), root =>
        {
            foreach (string session in Directory.EnumerateDirectories(root))
            {
                var id = Path.GetFileName(session);
                string agents = Path.Combine(session, "agents");
                if (id.Length < 6 || !id.All(char.IsAsciiDigit) || !Directory.Exists(agents)) { continue; }
                foreach (string dir in Directory.EnumerateDirectories(agents, "m_*"))
                {
                    var file = new FileInfo(Path.Combine(dir, "system", "trajectory.jsonl"));
                    if (!file.Exists || now - file.LastWriteTimeUtc > TimeSpan.FromSeconds(90)) { continue; }
                    var last = Tail(file.FullName, 131072).LastOrDefault();
                    if (Field(last, "role") == "tool" || Field(last, "role") == "assistant" &&
                        last.TryGetProperty("tool_calls", out var calls) && calls.ValueKind == JsonValueKind.Array && calls.GetArrayLength() > 0)
                    { Add("DoubaoWork", DoubaoTitle(id, token) ?? "豆包工作 · " + id[^6..], ActivityState.Recent, file.LastWriteTimeUtc); break; }
                }
            }
        });
        var selected = rows.OrderBy(r => r.State).ThenByDescending(r => r.At).Take(4)
            .Select(r => r with { LocalIcon = InstalledIcon(r.Agent) }).ToImmutableArray();
        string status = failed.Count > 0 ? string.Join("、", failed.Distinct()) + " 读取失败"
            : available == 0 ? "未找到本机会话" : "暂无活跃任务";
        return new(key, DateTimeOffset.Now, 20, selected.IsEmpty ? [status] : [.. selected.Select(r => $"{r.Agent} · {StateLabel(r.State)} · {r.Title}")], [])
        { Activities = selected };
    }

    private static string StateLabel(ActivityState state) => state switch
    {
        ActivityState.Waiting => "待确认",
        ActivityState.Error => "异常",
        ActivityState.Running => "执行中",
        _ => "近期活动"
    };

    private static DateTimeOffset? WorkBuddyEvent(string home, string id)
    {
        string projects = Path.Combine(home, ".workbuddy", "projects");
        if (!Directory.Exists(projects)) { return null; }
        var file = Directory.EnumerateDirectories(projects).Select(dir => Path.Combine(dir, id + ".jsonl")).FirstOrDefault(File.Exists);
        if (file is null) { return null; }
        foreach (var line in Tail(file, 131072).Reverse())
        {
            string type = Field(line, "type");
            if (type == "acp-terminal-state") { return null; }
            if (type is "function_call" or "function_call_result" or "reasoning" or "message"
                && line.TryGetProperty("timestamp", out var timestamp) && timestamp.ValueKind == JsonValueKind.Number
                && timestamp.TryGetInt64(out long milliseconds))
            { return DateTimeOffset.FromUnixTimeMilliseconds(milliseconds); }
        }
        return null;
    }

    private static string Field(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";

    private static IEnumerable<JsonElement> Tail(string path, int bytes, bool codexEvents = false)
    {
        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length > bytes) { stream.Seek(-bytes, SeekOrigin.End); }
        using var reader = new StreamReader(stream);
        if (stream.Position > 0) { reader.ReadLine(); }
        while (reader.ReadLine() is { } line)
        {
            if (codexEvents && !line.Contains("\"event_msg\"", StringComparison.Ordinal)) { continue; }
            JsonElement entry;
            try { entry = JsonSerializer.Deserialize<JsonElement>(line); }
            catch (JsonException) { continue; }
            yield return entry;
        }
    }

    private static ActivityState? CodexState(string path, out DateTimeOffset at)
    {
        at = default;
        ActivityState? state = null;
        bool ended = false;
        foreach (var entry in Tail(path, 1024 * 1024, codexEvents: true))
        {
            if (Field(entry, "type") != "event_msg" || !entry.TryGetProperty("payload", out var payload)
                || !DateTimeOffset.TryParse(Field(entry, "timestamp"), out var timestamp)) { continue; }
            at = timestamp;
            string kind = Field(payload, "type");
            if (kind is "task_started" or "turn_started") { ended = false; }
            if (kind is "task_complete" or "turn_complete" or "turn_aborted") { ended = true; }
            state = kind switch
            {
                "task_complete" or "turn_complete" or "turn_aborted" => null,
                "task_started" or "turn_started" => ActivityState.Running,
                "exec_approval_request" or "apply_patch_approval_request" or "request_user_input" => ActivityState.Waiting,
                "error" => ActivityState.Error,
                "agent_message" or "item_completed" when !ended => ActivityState.Running,
                _ => state
            };
        }
        return state;
    }
}
