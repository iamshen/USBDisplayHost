using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UsbDisplayHost.Core.Operations;
using UsbDisplayHost.Core.Sessions;
using UsbDisplayHost.Core.Transport;
using UsbDisplayHost.WinUI.Services;

namespace UsbDisplayHost.WinUI.ViewModels;

public sealed partial class DevicesPageViewModel
{
    [ObservableProperty] private string streamingResultText = string.Empty;
    [ObservableProperty] private string streamingErrorText = string.Empty;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(PauseStreamingCommand), nameof(ResumeStreamingCommand), nameof(StopStreamingCommand),
        nameof(DisconnectCommand), nameof(RetryPendingSaveCommand), nameof(ConfirmSelectionCommand), nameof(RescanCommand))]
    private bool isChangingStreaming;
    private bool CanPauseStreaming() => CanChangeStreaming(DeviceAction.Pause);
    private bool CanResumeStreaming() => CanChangeStreaming(DeviceAction.Resume);
    private bool CanStopStreaming() => CanChangeStreaming(DeviceAction.Stop);
    private bool CanChangeStreaming(DeviceAction action)
    {
        var state = coordinator.Current;
        var owner = sessions.Current;
        if (stopping || IsProtocolBusy || IsSelecting || IsDisconnecting || IsRetryingPendingSave || IsChangingStreaming || sessions.IsBusy
            || state.DeviceKey is null || owner.Stage != SessionLifecycleStage.Active
            || owner.DeviceKey != state.DeviceKey || owner.Generation != state.SessionGeneration
            || OperationAvailability.Evaluate(state, action) is not OperationResult<Unit>.Success)
        { return false; }
        var transfer = sessions.CaptureTransport();
        return transfer is not null && transfer.Transfer.State == FrameTransferState.Ready
            && !transfer.FrameRate.RequiresRecovery && (action != DeviceAction.Resume || transfer.Producer is { RequiresReceiptRecovery: false, FailedRevision: not -1 });
    }
    public void RefreshStreamingActions()
    { PauseStreamingCommand.NotifyCanExecuteChanged(); ResumeStreamingCommand.NotifyCanExecuteChanged(); StopStreamingCommand.NotifyCanExecuteChanged(); }
    partial void OnIsSelectingChanged(bool value) => RefreshStreamingActions();
    partial void OnIsDisconnectingChanged(bool value) => RefreshStreamingActions();
    partial void OnIsRetryingPendingSaveChanged(bool value) => RefreshStreamingActions();
    [RelayCommand(CanExecute = nameof(CanPauseStreaming))]
    private Task PauseStreamingAsync() => ChangeStreamingAsync(DeviceAction.Pause);
    [RelayCommand(CanExecute = nameof(CanResumeStreaming))]
    private Task ResumeStreamingAsync() => ChangeStreamingAsync(DeviceAction.Resume);
    [RelayCommand(CanExecute = nameof(CanStopStreaming))]
    private Task StopStreamingAsync() => ChangeStreamingAsync(DeviceAction.Stop);
    private async Task ChangeStreamingAsync(DeviceAction action)
    {
        string verb = action switch { DeviceAction.Resume => "恢复", DeviceAction.Stop => "停止", _ => "暂停" };
        if (!CanChangeStreaming(action)) { return; }
        var state = coordinator.Current;
        if (state.DeviceKey is not { } key) { return; }
        IsChangingStreaming = true; StreamingErrorText = string.Empty;
        StreamingResultText = $"正在{verb}画面更新";
        try
        {
            var result = await sessions.SetStreamingAsync(key, state.SessionGeneration, action, lifetime.Token);
            if (result is OperationResult<DeviceSnapshot>.Success)
            { StreamingResultText = $"已{verb}"; }
            else
            {
                StreamingResultText = "操作未完成";
                StreamingErrorText = result switch
                {
                    OperationResult<DeviceSnapshot>.Failure failure => Describe(failure.Error),
                    OperationResult<DeviceSnapshot>.Unknown unknown => Describe(unknown.Error),
                    _ => "操作已取消，请读取当前画面更新状态"
                };
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            var report = reporter.Report(exception, "DeviceStreamingCommand");
            StreamingResultText = "操作结果待确认";
            StreamingErrorText = Describe(new(report.ErrorId, "DeviceStreamingUnconfirmed",
                "画面更新状态未确认", "请检查诊断，勿重复操作"));
        }
        finally { IsChangingStreaming = false; RefreshStreamingActions(); }
    }
}
