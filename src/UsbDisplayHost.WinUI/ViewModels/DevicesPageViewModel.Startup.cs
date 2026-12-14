using UsbDisplayHost.Core.Devices;
using UsbDisplayHost.Core.Operations;
using UsbDisplayHost.Core.Sessions;

namespace UsbDisplayHost.WinUI.ViewModels;

public sealed partial class DevicesPageViewModel
{
    private Task? startupProtocol;

    public Task InitializeProtocolAsync(ApplicationSettingsPageViewModel settings, bool updateRestart = false) =>
        startupProtocol ??= InitializeProtocolCoreAsync(settings, updateRestart);

    private async Task InitializeProtocolCoreAsync(ApplicationSettingsPageViewModel settings, bool updateRestart)
    {
        try
        {
            await settings.InitializeAsync();
            if (stopping || beginDiscovery is null || protocol is null || IsProtocolBusy) { return; }
            bool switchAtStartup = !updateRestart && settings.IsReady && settings.ErrorText.Length == 0 && !settings.HasUnconfirmedSave
                && settings.SavedSettings.SwitchToThemeOnStartup;
            await RunProtocolAsync(async () =>
            {
                var started = await beginDiscovery(ProtocolToken);
                if (started is not OperationResult<Unit>.Success) { return started; }
                var catalog = discovery;
                if (catalog is null) { return new OperationResult<Unit>.Cancelled(); }
                long began = TimeProvider.System.GetTimestamp();
                while (catalog.Current.Version == 0 || catalog.Current.IsScanning)
                {
                    if (TimeProvider.System.GetElapsedTime(began) >= TimeSpan.FromSeconds(8))
                    { return StartupFailure("StartupDiscoveryTimeout", "启动检测未完成，请稍后手动检测"); }
                    await Task.Delay(100, ProtocolToken);
                }
                var inventory = catalog.Current;
                if (!inventory.CanSelect || inventory.Interfaces.IsEmpty)
                { return started; }
                ApplyDiscovery(inventory);
                var unique = DiscoveredDevices.Where(item => item.IsSelectable).Take(2).ToArray();
                if (unique.Length != 1) { return started; }
                connectionTarget = unique[0].Key;
                automaticAttempted = true;
                var selected = catalog.Select(inventory.Version, unique[0].Key);
                if (selected is not OperationResult<DeviceSelectionAdmission>.Success admission)
                { return StartupFailure("StartupSelectionAmbiguous", "设备接口存在歧义，请手动检测并选择"); }
                var accepted = await coordinator.SelectAsync(admission.Value, ProtocolToken);
                if (accepted is not OperationResult<DeviceSnapshot>.Success) { return StartupConvert(accepted); }
                var connected = await protocol.ConnectAsync(admission.Value, ProtocolToken);
                if (connected is not OperationResult<Unit>.Success) { return connected; }
                var before = coordinator.Current;
                if (!switchAtStartup || before.Mode == DeviceMode.Theme) { return connected; }
                // 启动策略只执行一次；拔插与唤醒恢复不走此入口，也不自动点亮 Off 设备。
                if (before.Power != PowerState.On || before.Capabilities is not { IsProtocolMatched: true } caps
                    || !caps.Commands.Contains(DeviceCommand.SwitchMode))
                { return StartupFailure("StartupModeUnavailable", "当前电源或能力不允许启动切主题，已保留设备模式"); }
                var confirmed = confirmModeSwitch is null ? new OperationResult<Unit>.Cancelled()
                    : await confirmModeSwitch(ProtocolToken);
                if (confirmed is not OperationResult<Unit>.Success) { return confirmed; }
                if (before.DeviceKey != coordinator.Current.DeviceKey || before.SessionGeneration != coordinator.Current.SessionGeneration)
                { return StartupFailure("StartupSessionExpired", "提示期间设备会话已变化，未执行自动切换"); }
                return await protocol.SwitchModeAsync(DeviceMode.Theme, ProtocolToken);
            }, string.Empty);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            var report = reporter.Report(exception, "StartupDevicePolicy");
            ProtocolErrorText = $"启动设备处理未完成，请手动检测。错误编号：{report.ErrorId}";
        }
        finally { if (!stopping) { statusSampling ??= SampleDeviceStateAsync(); } }
    }

    private static OperationResult<Unit> StartupFailure(string code, string reason) =>
        new OperationResult<Unit>.Failure(AppError.Create(code, reason, "请在设备页核实状态后操作"));

    private static OperationResult<Unit> StartupConvert<T>(OperationResult<T> result) => result switch
    {
        OperationResult<T>.Failure failure => new OperationResult<Unit>.Failure(failure.Error),
        OperationResult<T>.Unknown unknown => new OperationResult<Unit>.Unknown(unknown.Error),
        _ => new OperationResult<Unit>.Cancelled()
    };
}
