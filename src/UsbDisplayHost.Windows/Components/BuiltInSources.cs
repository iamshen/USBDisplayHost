using System.Net.Http.Json;
using System.Text.Json;
using UsbDisplayHost.Core.Themes;

namespace UsbDisplayHost.Windows.Components;

public sealed partial class BuiltInSources(ComponentData data) : IDisposable
{
    private readonly Dictionary<ComponentKey, CancellationTokenSource> active = [];
    private readonly HttpClient client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 1024 * 1024,
        DefaultRequestHeaders = { { "User-Agent", "USBDisplayHost/1.0" } }
    };
    public static string TaskFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "今日待办.md");

    public ComponentKey[] Enabled(string channel)
    {
        lock (active) { return active.Keys.Where(key => key.Channel == channel).ToArray(); }
    }

    public void Enable(ComponentKey key)
    {
        if (!key.IsValid() || !key.Source.StartsWith("builtin.", StringComparison.Ordinal))
        { throw new ArgumentException("请检查数据源。"); }
        lock (active)
        {
            if (active.ContainsKey(key))
            {
                if (key.Channel != "weather.now") { return; }
                // 用户主动重新启用天气时立刻刷新，取消旧请求以免迟到结果覆盖新值。
                Disable(key);
            }
            var source = new CancellationTokenSource();
            active.Add(key, source);
            var token = source.Token;
            data.Publish(new(key, DateTimeOffset.Now, 60, ["正在读取…"], [], Disconnected: true));
            _ = Task.Run(() => PollAsync(key, token));
        }
    }

    public void Disable(ComponentKey key)
    {
        lock (active)
        {
            if (!active.Remove(key, out var source)) { return; }
            source.Cancel();
            source.Dispose();
            data.Clear(key);
        }
    }

    public void Dispose()
    {
        lock (active)
        {
            foreach (var key in active.Keys.ToArray()) { Disable(key); }
            client.Dispose();
        }
    }

    private async Task PollAsync(ComponentKey key, CancellationToken token)
    {
        bool quota = key.Channel == "quota.snapshot" && key.ObjectId != "today";
        int seconds = quota ? QuotaInterval : key.Channel switch
        {
            "weather.now" => 900, "social.followers" or "video.views" => 300,
            "build.progress" => 120, "quota.snapshot" => 30, _ => 10
        };
        seconds = key.Source switch
        {
            "builtin.network" => 2, "builtin.gpu" or "builtin.activity" => 5, "builtin.disk" => 60, _ => seconds
        };
        var network = new NetworkSample();
        var usage = new UsageCursor();
        WeatherLocation? location = null;
        int weatherFailures = 0;
        while (!token.IsCancellationRequested)
        {
            int delay = seconds;
            ComponentSnapshot snapshot;
            try
            {
                if (key.Channel == "weather.now" && location is null)
                { location = await FindCityAsync(key.ObjectId, token); }
                snapshot = key.Channel switch
                {
                    "custom.text" when key.Source == "builtin.network" => network.Read(key),
                    "custom.text" when key.Source == "builtin.gpu" => ReadGpu(key),
                    "custom.text" when key.Source == "builtin.disk" => ReadDisk(key),
                    "agent.status" when key.Source == "builtin.activity" => ReadActivities(key, token),
                    "tasks.today" => await TasksAsync(key, token),
                    "sensor.temp" => Temperature(key),
                    "quota.snapshot" when quota => await ReadQuotaAsync(key, token),
                    "agent.status" or "quota.snapshot" => ReadCodex(key, usage, token),
                    "weather.now" => location is null
                        ? new(key, DateTimeOffset.Now, 1800, ["未找到城市，请修改城市名"], [], Disconnected: true)
                        : await WeatherAsync(key, location, token),
                    _ => await PublicStatsAsync(key, token)
                };
                weatherFailures = 0;
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                if (token.IsCancellationRequested) { return; }
                string reason = error switch
                {
                    FileNotFoundException when key.Channel == "tasks.today" => "文档中缺少今日待办.md",
                    UnauthorizedAccessException => "没有读取权限",
                    HttpRequestException { StatusCode: System.Net.HttpStatusCode.NotFound } => "未找到公开数据",
                    HttpRequestException or OperationCanceledException => "网络或服务不可用",
                    _ when key.Channel == "sensor.temp" => "未读到系统温区",
                    _ when quota => "额度查询失败",
                    _ when key.Source == "builtin.codex" => "未读到 Codex 记录",
                    _ => "数据不可用，请检查来源"
                };
                if (key.Channel == "weather.now" && error is OperationCanceledException
                    or HttpRequestException { StatusCode: null or System.Net.HttpStatusCode.RequestTimeout }
                    or HttpRequestException { StatusCode: >= System.Net.HttpStatusCode.InternalServerError })
                {
                    delay = ++weatherFailures switch { 1 => 60, 2 => 300, _ => seconds };
                    reason = $"{(location is null ? "城市查询" : "天气更新")}失败，{delay / 60} 分钟后重试";
                }
                snapshot = new(key, DateTimeOffset.Now, seconds * 2, [reason], [], Disconnected: true);
            }
            lock (active)
            {
                if (token.IsCancellationRequested) { return; }
                if (!data.Publish(snapshot))
                {
                    data.Publish(new(key, DateTimeOffset.Now, 60, ["读数无效"], [], Disconnected: true));
                }
            }
            await Task.Delay(TimeSpan.FromSeconds(delay), token);
        }
    }

    public static void CreateTaskFile()
    {
        using var stream = new FileStream(TaskFile, FileMode.CreateNew, FileAccess.Write);
        using var writer = new StreamWriter(stream);
        writer.WriteLine("- [ ] ");
    }

    private static async Task<ComponentSnapshot> TasksAsync(ComponentKey key, CancellationToken token)
    {
        var file = new FileInfo(TaskFile);
        if (file.Length > 1024 * 1024) { throw new InvalidDataException(); }
        if (file.LastWriteTime.Date != DateTime.Today)
        { return new(key, DateTimeOffset.Now, 35, [$"待办未更新 · {file.LastWriteTime:MM-dd HH:mm}"], [], Disconnected: true); }
        var lines = await File.ReadAllLinesAsync(TaskFile, token);
        return ParseTasks(key, lines);
    }

    private static ComponentSnapshot ParseTasks(ComponentKey key, string[] lines)
    {
        var tasks = lines.Select(x => x.Trim()).Where(x => x.Length > 6 &&
            (x.StartsWith("- [ ] ", StringComparison.Ordinal) || x.StartsWith("- [x] ", StringComparison.OrdinalIgnoreCase))).ToArray();
        if (tasks.Length == 0 && lines.Any(x => x.Trim() is not ("" or "- [ ]" or "- [x]" or "- [X]")))
        { return new(key, DateTimeOffset.Now, 35, ["未找到 Markdown 待办"], [], Disconnected: true); }
        var pending = tasks.Where(x => x[3] == ' ').ToArray();
        return new(key, DateTimeOffset.Now, 35, [$"已完成 {tasks.Length - pending.Length} / {tasks.Length}",
            .. pending.Take(8).Select(x => $"○ {x[6..Math.Min(x.Length, 86)]}")], []);
    }

    private static ComponentSnapshot Temperature(ComponentKey key)
    {
        dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", true)!)!;
        dynamic service = locator.ConnectServer(".", @"root\cimv2");
        foreach (dynamic zone in service.ExecQuery("SELECT HighPrecisionTemperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation"))
        {
            // 不同 WMI 实例的动态属性分派可能失效，按名称从当前实例读取。
            object value = zone.Properties_.Item("HighPrecisionTemperature").Value;
            decimal celsius = Convert.ToDecimal(value) / 10m - 273.15m;
            if (celsius is >= -50 and <= 150)
            { return new(key, DateTimeOffset.Now, 35, [$"{celsius:0.0} °C", "主机 · ACPI 温区"], []); }
        }
        throw new InvalidDataException();
    }

    private async Task<JsonElement> FetchAsync(string url, CancellationToken token)
    {
        using var response = await client.GetAsync(url, token);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>(token);
    }

    private sealed record WeatherLocation(string Name, double Latitude, double Longitude);

    private async Task<WeatherLocation?> FindCityAsync(string city, CancellationToken token)
    {
        // 中文城市通常按简称收录。保留原绑定，避免已保存的“深圳市”和“深圳”串用授权。
        string query = city.Length > 2 && city.EndsWith('市') ? city[..^1] : city;
        var search = await FetchAsync($"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(query)}&count=1&language=zh", token);
        if (!search.TryGetProperty("results", out var places) || places.GetArrayLength() == 0) { return null; }
        var place = places[0];
        return new(place.GetProperty("name").GetString() ?? query, place.GetProperty("latitude").GetDouble(),
            place.GetProperty("longitude").GetDouble());
    }

    private async Task<ComponentSnapshot> WeatherAsync(ComponentKey key, WeatherLocation place, CancellationToken token)
    {
        var url = FormattableString.Invariant($"https://api.open-meteo.com/v1/forecast?latitude={place.Latitude}&longitude={place.Longitude}&current=temperature_2m,weather_code");
        var current = (await FetchAsync(url, token)).GetProperty("current");
        string condition = current.GetProperty("weather_code").GetInt32() switch
        {
            0 => "晴", 1 => "晴间多云", 2 => "多云", 3 => "阴", 45 or 48 => "雾",
            56 or 57 or 66 or 67 => "冻雨", >= 51 and <= 65 => "雨", >= 71 and <= 77 or 85 or 86 => "雪",
            >= 80 and <= 82 => "阵雨", 95 or 96 or 99 => "雷暴", _ => "天气未知"
        };
        return new(key, DateTimeOffset.Now, 2400, [$"{current.GetProperty("temperature_2m").GetDecimal()} °C",
            $"{place.Name} · {condition} · Open-Meteo"], []);
    }

    private async Task<ComponentSnapshot> PublicStatsAsync(ComponentKey key, CancellationToken token)
    {
        if (key.Source == "builtin.github")
        {
            if (key.Channel == "social.followers")
            {
                var user = await FetchAsync($"https://api.github.com/users/{key.Account}", token);
                return Count(key, user.GetProperty("followers").GetInt64());
            }
            var runs = (await FetchAsync($"https://api.github.com/repos/{key.Account}/{key.ObjectId}/actions/runs?per_page=1", token)).GetProperty("workflow_runs");
            if (runs.GetArrayLength() == 0) { return new(key, DateTimeOffset.Now, 300, ["暂无工作流记录"], [], Disconnected: true); }
            var run = runs[0];
            string? state = run.GetProperty("conclusion").GetString() ?? run.GetProperty("status").GetString();
            return new(key, DateTimeOffset.Now, 300, [state switch
            {
                "success" => "成功", "failure" => "失败", "queued" => "排队中", "in_progress" => "运行中",
                "cancelled" => "已取消", _ => state ?? "未知"
            }, key.ObjectId, $"{run.GetProperty("name").GetString()} · #{run.GetProperty("run_number").GetInt64()}"], []);
        }
        bool video = key.Channel == "video.views";
        string path = video ? $"web-interface/view?bvid={key.ObjectId}" : $"relation/stat?vmid={key.Account}";
        var result = await FetchAsync($"https://api.bilibili.com/x/{path}", token);
        if (result.GetProperty("code").GetInt32() != 0) { throw new InvalidDataException(); }
        var item = result.GetProperty("data");
        return Count(key, video ? item.GetProperty("stat").GetProperty("view").GetInt64() : item.GetProperty("follower").GetInt64());
    }

    private static ComponentSnapshot Count(ComponentKey key, long count)
    {
        if (count < 0) { throw new InvalidDataException(); }
        var now = DateTimeOffset.Now;
        return new(key, now, 900, [$"{count:N0}", $"{key.Platform} · {now:HH:mm}"], [],
            Views: key.Channel == "video.views" ? count : null);
    }
}
