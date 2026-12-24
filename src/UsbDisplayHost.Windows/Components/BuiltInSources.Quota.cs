using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.Json;
using UsbDisplayHost.Core.Themes;

namespace UsbDisplayHost.Windows.Components;

public sealed partial class BuiltInSources
{
    public static IReadOnlyDictionary<string, string> QuotaAgents { get; } = new Dictionary<string, string>
    {
        ["builtin.codex"] = "Codex", ["builtin.antigravity"] = "Antigravity",
        ["builtin.claude"] = "Claude Code", ["builtin.opencode"] = "OpenCode",
        ["builtin.hermes"] = "Hermes", ["builtin.zcode"] = "ZCode", ["builtin.pi"] = "Pi",
        ["builtin.grok"] = "Grok", ["builtin.kimi"] = "Kimi", ["builtin.dsh"] = "DSH",
        ["builtin.droid"] = "Droid"
    };

    private const int QuotaInterval = 300;

    private static async Task<ComponentSnapshot> ReadQuotaAsync(ComponentKey key, CancellationToken token)
    {
        ComponentSnapshot Missing(string message) =>
            new(key, DateTimeOffset.Now, QuotaInterval * 2, [message], [], Disconnected: true);

        if (!QuotaAgents.TryGetValue(key.Source, out var agent)) { return Missing("未知额度来源"); }
        using var process = new Process
        {
            StartInfo = new(Path.Combine(AppContext.BaseDirectory, "AgentQuota.exe"))
            {
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                ArgumentList = { key.Source["builtin.".Length..] }
            }
        };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(50));
        process.Start();
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            var json = await output;
            if (process.ExitCode == 2) { return Missing($"未找到 {agent} CLI"); }
            if (process.ExitCode != 0) { return Missing($"{agent} 额度不可用，请检查登录或网络"); }

            using var doc = JsonDocument.Parse(json);
            var windows = ImmutableArray.CreateBuilder<QuotaWindow>();
            var periods = new HashSet<string>();
            var items = doc.RootElement.GetProperty("Windows");
            if (items.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in items.EnumerateArray())
                {
                    var minutes = item.GetProperty("Minutes").GetInt32();
                    var name = item.GetProperty("Name").GetString() switch
                    {
                        "Gemini Models" => "Gemini",
                        "Claude and GPT models" => "Claude-GPT",
                        var other => new string((other ?? "").Where(char.IsLetterOrDigit).Take(40).ToArray())
                    };
                    var duration = minutes <= 0 ? "" : minutes % 1440 == 0 ? $"{minutes / 1440}d"
                        : minutes % 60 == 0 ? $"{minutes / 60}h" : $"{minutes}min";
                    string label = name.Length == 0 ? duration : duration.Length == 0 ? name : $"{name}-{duration}";
                    if (label.Length == 0) { continue; }
                    string period = label;
                    for (int i = 2; !periods.Add(period); i++) { period = $"{label}-{i}"; }
                    var reset = item.GetProperty("ResetsAt").GetDateTimeOffset();
                    windows.Add(new(period, 100 - item.GetProperty("UsedPercent").GetDecimal(), null, null,
                        reset == default ? null : reset));
                }
            }
            var details = doc.RootElement.GetProperty("Details");
            ImmutableArray<string> lines = details.ValueKind == JsonValueKind.Array
                ? [.. details.EnumerateArray().Select(d => (d.GetString() ?? "")
                    .Replace("Balance: ", "余额 ", StringComparison.Ordinal)
                    .Replace("Balance unavailable", "余额不可用", StringComparison.Ordinal)
                    .Replace("Extra usage ", "额外用量 ", StringComparison.Ordinal))] : [];
            if (windows.Count == 0 && lines.IsEmpty) { return Missing($"{agent} 暂无额度"); }
            if (windows.Count > 12) { return Missing("额度窗口超过 12 个"); }
            return new(key, DateTimeOffset.Now, QuotaInterval * 2, lines, windows.ToImmutable());
        }
        finally
        {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); }
        }
    }
}
