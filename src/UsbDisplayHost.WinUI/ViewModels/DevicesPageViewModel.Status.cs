using UsbDisplayHost.Core.Operations;
using UsbDisplayHost.Core.Sessions;

namespace UsbDisplayHost.WinUI.ViewModels;

public sealed partial class DevicesPageViewModel
{
    private Task? statusSampling;
    private bool queryingStatus;
    internal bool IsSamplingStatus => queryingStatus;
    internal event Action? StatusSampled;

    private async Task SampleDeviceStateAsync()
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
            while (await timer.WaitForNextTickAsync(lifetime.Token))
            {
                await ConnectAvailableAsync();
                if (stopping || protocol is null || !CanControlProtocol() || editingBrightness || protocol.HasPendingResources) { continue; }
                queryingStatus = true;
                var before = coordinator.Current;
                try
                {
                    var result = await protocol.QueryStateAsync(lifetime.Token);
                    if (before.DeviceKey != coordinator.Current.DeviceKey || before.SessionGeneration != coordinator.Current.SessionGeneration)
                    { continue; }
                    if (result is OperationResult<Unit>.Failure failure) { ProtocolErrorText = Describe(failure.Error); }
                    else if (result is OperationResult<Unit>.Unknown unknown) { ProtocolErrorText = Describe(unknown.Error); }
                }
                finally
                {
                    queryingStatus = false;
                    StatusSampled?.Invoke();
                }
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            var report = reporter.Report(exception, "DeviceStatusSampling");
            ProtocolErrorText = $"设备状态刷新已停止，请重新连接设备。错误编号：{report.ErrorId}";
        }
    }
}
