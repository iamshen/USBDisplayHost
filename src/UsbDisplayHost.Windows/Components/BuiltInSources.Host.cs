using System.Diagnostics;
using System.Net.NetworkInformation;
using UsbDisplayHost.Core.Themes;

namespace UsbDisplayHost.Windows.Components;

public sealed partial class BuiltInSources
{
    private sealed class NetworkSample
    {
        private readonly Dictionary<string, (long Received, long Sent)> previous = [];
        private long timestamp;

        public ComponentSnapshot Read(ComponentKey key)
        {
            long now = Stopwatch.GetTimestamp();
            double seconds = Stopwatch.GetElapsedTime(timestamp, now).TotalSeconds;
            timestamp = now;
            long down = 0, up = 0;
            var activeIds = new HashSet<string>();
            bool measured = false;
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up ||
                    adapter.NetworkInterfaceType is not (NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)
                    || adapter.GetIPProperties().GatewayAddresses.Count == 0) { continue; }
                var stats = adapter.GetIPStatistics();
                activeIds.Add(adapter.Id);
                if (previous.TryGetValue(adapter.Id, out var prior) && stats.BytesReceived >= prior.Received && stats.BytesSent >= prior.Sent)
                {
                    down += stats.BytesReceived - prior.Received;
                    up += stats.BytesSent - prior.Sent;
                    measured = true;
                }
                previous[adapter.Id] = (stats.BytesReceived, stats.BytesSent);
            }
            foreach (var id in previous.Keys.Where(id => !activeIds.Contains(id)).ToArray()) { previous.Remove(id); }
            if (!measured || seconds > 10)
            { return new(key, DateTimeOffset.Now, 8, [activeIds.Count == 0 ? "未连接网络" : "网速采样中"], []); }
            static string Format(double rate) => rate >= 1_000_000 ? $"{rate / 1_000_000:0.#} MB/s" : $"{rate / 1000:0.#} KB/s";
            return new(key, DateTimeOffset.Now, 8, [$"↓ {Format(down / seconds)}", $"↑ {Format(up / seconds)}"], []);
        }
    }

    private static ComponentSnapshot ReadDisk(ComponentKey key)
    {
        var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
        return new(key, DateTimeOffset.Now, 150, [$"{drive.AvailableFreeSpace / 1073741824d:0.#} GB"], []);
    }

    private static ComponentSnapshot ReadGpu(ComponentKey key)
    {
        dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", true)!)!;
        dynamic service = locator.ConnectServer(".", @"root\cimv2");
        var engines = new Dictionary<string, double>();
        // 同一硬件引擎上各进程的负载相加，取最忙的引擎，避免把不同引擎相加。
        foreach (dynamic item in service.ExecQuery("SELECT Name,UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine WHERE UtilizationPercentage > 0"))
        {
            string name = item.Properties_.Item("Name").Value;
            int start = name.IndexOf("luid_", StringComparison.Ordinal);
            if (start < 0) { continue; }
            string engine = name[start..];
            engines[engine] = engines.GetValueOrDefault(engine) + Convert.ToDouble(item.Properties_.Item("UtilizationPercentage").Value);
        }
        var adapters = new List<long>();
        foreach (dynamic item in service.ExecQuery("SELECT DedicatedUsage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUAdapterMemory"))
        { adapters.Add(Convert.ToInt64(item.Properties_.Item("DedicatedUsage").Value)); }
        if (adapters.Count == 0) { throw new InvalidDataException(); }
        var sizes = new List<long>();
        foreach (dynamic item in service.ExecQuery("SELECT AdapterRAM FROM Win32_VideoController"))
        {
            object? capacity = item.Properties_.Item("AdapterRAM").Value;
            if (capacity is null or DBNull) { continue; }
            long ram = Convert.ToInt64(capacity);
            if (ram > 0) { sizes.Add(ram); }
        }
        long bytes = adapters.Sum();
        double gpu = Math.Min(100, engines.Values.DefaultIfEmpty().Max());
        // 多卡或 32 位容量字段溢出时保留实际用量，避免编造百分比。
        double? memory = sizes.Count == 1 && sizes[0] < uint.MaxValue && sizes[0] >= bytes && adapters.Count(v => v > 0) <= 1
            ? 100d * bytes / sizes[0] : null;
        string amount = memory is { } percent ? $"{percent:0}%" : $"{bytes / 1048576d:0} MB";
        return new(key, DateTimeOffset.Now, 20, [$"GPU {gpu:0}%", $"显存 {amount}"], [])
        { Load = new(gpu, memory, bytes) };
    }
}
