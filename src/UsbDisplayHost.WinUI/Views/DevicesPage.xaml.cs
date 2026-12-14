using System.Collections.Immutable;
using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using UsbDisplayHost.Core.Diagnostics;
using UsbDisplayHost.Core.Sessions;
using UsbDisplayHost.WinUI.ViewModels;

namespace UsbDisplayHost.WinUI.Views;

public sealed partial class DevicesPage : Page
{
    private readonly DispatcherTimer previewTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private DevicesPageViewModel? viewModel;
    private IErrorReporter? reporter;
    private ImmutableArray<DiscoveredDeviceItem> displayedCandidates = [];
    private bool uiOnly;
    private bool loaded;
    private bool pageVisible;
    private bool active;

    public DevicesPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        previewTimer.Tick += OnPreviewTick;
    }

    internal event EventHandler? DiagnosticsRequested;


    private async void OnCandidateClick(object sender, ItemClickEventArgs args)
    {
        if (viewModel is not { } model || args.ClickedItem is not DiscoveredDeviceItem { IsSelectable: true } item) { return; }
        model.SelectedCandidate = item;
        if (model.ConfirmSelectionCommand.CanExecute(null)) { await model.ConfirmSelectionCommand.ExecuteAsync(null); }
    }

    internal void InitializeSettings(DeviceSettingsPageViewModel settings)
    {
        SettingsFeedback.DataContext = settings;
        OutputControls.InitializeView(settings);
    }

    internal void InitializeView(DevicesPageViewModel viewModel, IErrorReporter reporter, bool uiOnly)
    {
        this.viewModel = viewModel;
        this.reporter = reporter;
        this.uiOnly = uiOnly;
        DataContext = viewModel;
        ModeOptions.DataContext = viewModel;
        RefreshState(viewModel);
        UpdateActivation();
    }

    internal void SetPageVisible(bool visible)
    {
        pageVisible = visible;
        UpdateActivation();
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        loaded = true;
        UpdateActivation();
    }

    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        loaded = false;
        UpdateActivation();
    }

    private void UpdateActivation()
    {
        if (viewModel is not { } model)
        {
            return;
        }

        bool shouldActivate = loaded && pageVisible;
        if (active == shouldActivate)
        {
            return;
        }

        active = shouldActivate;
        model.SetPreviewPageVisible(active);
        if (active)
        {
            model.PropertyChanged += OnViewModelPropertyChanged;
            RefreshState(model);
            if (!uiOnly)
            {
                previewTimer.Start();
                _ = RefreshPreviewAsync(model);
            }
        }
        else
        {
            previewTimer.Stop();
            model.PropertyChanged -= OnViewModelPropertyChanged;
        }
    }

    private async void OnPreviewTick(object? sender, object args)
    {
        if (active && viewModel is { } model)
        {
            if (previewTimer.Interval != model.PreviewInterval) { previewTimer.Interval = model.PreviewInterval; }
            await RefreshPreviewAsync(model);
        }
    }

    private async Task RefreshPreviewAsync(DevicesPageViewModel model)
    {
        try
        {
            await model.RefreshHostPreviewAsync();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            previewTimer.Stop();
            var report = reporter!.Report(exception, "DevicePreviewRefresh");
            model.HostPreviewErrorText = $"主机预览刷新未完成，请检查诊断。错误编号：{report.ErrorId}";
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (sender is DevicesPageViewModel model && args.PropertyName is null or ""
            or nameof(DevicesPageViewModel.HostPreview) or nameof(DevicesPageViewModel.IsSelecting) or nameof(DevicesPageViewModel.Snapshot) or nameof(DevicesPageViewModel.DiscoveredDevices)
            or nameof(DevicesPageViewModel.HasRetainedLocalResult) or nameof(DevicesPageViewModel.IsProtocolBusy)
            or nameof(DevicesPageViewModel.DiscoveryStatusText) or nameof(DevicesPageViewModel.DiscoveryErrorText)
            or nameof(DevicesPageViewModel.ProtocolText) or nameof(DevicesPageViewModel.ProtocolErrorText)
            or nameof(DevicesPageViewModel.LifecycleText) or nameof(DevicesPageViewModel.LifecycleErrorText)
            or nameof(DevicesPageViewModel.IsDisconnecting) or nameof(DevicesPageViewModel.DisconnectErrorText)
            or nameof(DevicesPageViewModel.IsRetryingPendingSave) or nameof(DevicesPageViewModel.LocalSaveErrorText)
            or nameof(DevicesPageViewModel.PendingSaveErrorText) or nameof(DevicesPageViewModel.PendingSaveText) or nameof(DevicesPageViewModel.SubscriptionErrorText))
        {
            RefreshState(model);
        }
    }

    private void RefreshState(DevicesPageViewModel model)
    {
        var snapshot = model.Snapshot;
        bool hasCandidates = !model.DiscoveredDevices.IsEmpty;
        bool handoff = model.HasRetainedLocalResult;
        var occupied = new[] { model.ProtocolError, model.DiscoveryError, snapshot.Error }
            .FirstOrDefault(error => error?.Code == "UsbInterfaceInUse");
        bool connected = !handoff && snapshot.Connection == ConnectionState.Ready;
        bool poweredOff = connected && snapshot.Power == PowerState.Off;
        bool showWorkspace = connected && !poweredOff;

        bool failed = hasCandidates && model.DiscoveredDevices.All(item => !item.IsSelectable)
            || occupied is not null || model.ProtocolErrorText.Length > 0 || model.DiscoveryErrorText.Length > 0
            || snapshot.Connection == ConnectionState.Faulted;
        bool connecting = !connected && !handoff && (model.IsProtocolBusy || model.IsSelecting);
        Connecting.IsActive = connecting;
        Connecting.Visibility = VisibleWhen(connecting);
        ConnectionHeading.Text = handoff ? "设备已断开"
            : occupied is not null ? "USB 接口被占用"
            : poweredOff ? "屏幕已关闭"
            : connecting ? "正在连接…"
            : failed ? "连接失败"
            : snapshot.Connection switch
        {
            ConnectionState.Discovered => "检测到设备",
            ConnectionState.Opening => "正在连接设备",
            ConnectionState.Recovering => "正在恢复连接",
            ConnectionState.Faulted => "设备连接异常",
            _ => hasCandidates ? "选择显示屏" : "未检测到显示屏"
        };
        HeroBadge.Text = model.RetainedLocalError is { } localError ? $"本地保存待处理 · {localError.ErrorId}"
            : occupied is not null ? $"连接失败 · {occupied.ErrorId}"
            : string.Empty;
        HeroBadge.Visibility = VisibleWhen(HeroBadge.Text.Length > 0);
        ConnectionHeading.Margin = new Thickness(0, HeroBadge.Text.Length > 0 ? 0 : 42, 0, 0);
        StateHero.Visibility = VisibleWhen(!showWorkspace);
        DeviceIllustration.Visibility = VisibleWhen(!poweredOff && !hasCandidates);
        OutputControls.Visibility = VisibleWhen(showWorkspace && snapshot.Mode == DeviceMode.Theme);
        ControlReason.Text = snapshot.Power == PowerState.Unknown ? "电源状态未确认，请先核实状态。"
            : snapshot.Mode == DeviceMode.SecondaryDisplay ? "在 Windows 显示设置中调整副屏。"
            : snapshot.Streaming == StreamingState.Faulted && snapshot.Error is null ? "画面更新失败，请查看诊断。"
            : snapshot.Streaming == StreamingState.Stopped && snapshot.Mode == DeviceMode.Theme ? "选择并应用主题后开始显示。" : "";
        ControlReason.Visibility = VisibleWhen(ControlReason.Text.Length > 0);
        ConnectedHeading.Visibility = CurrentWorkspace.Visibility = VisibleWhen(showWorkspace);
        DeviceNotices.Visibility = VisibleWhen(model.IsProtocolBusy || occupied is null
            && (model.ProtocolText.Length > 0 || model.ProtocolErrorText.Length > 0
                || model.DeviceErrorText.Length > 0 || model.SubscriptionErrorText.Length > 0));
        RecoveryNotices.Visibility = VisibleWhen(model.IsDisconnecting || model.IsRetryingPendingSave
            || model.LifecycleText.Length > 0 || model.LifecycleErrorText.Length > 0 || model.DisconnectErrorText.Length > 0
            || model.PendingSaveText.Length > 0 || model.PendingSaveErrorText.Length > 0 || model.LocalSaveErrorText.Length > 0
            || model.RetryProtocolSaveCommand.CanExecute(null));
        ConnectedStatus.Text = model.ResolutionText;
        DisconnectButton.Visibility = VisibleWhen(handoff || poweredOff
            || snapshot.Connection is ConnectionState.Recovering or ConnectionState.Faulted);
        LastFrameLabel.Visibility = LastFrame.Visibility = VisibleWhen(poweredOff && model.HostPreview is not null);
        HeroWakeButton.Visibility = VisibleWhen(poweredOff && snapshot.Mode == DeviceMode.Theme);
        RescanButton.Visibility = VisibleWhen(!handoff && !connected && failed && !connecting);
        RescanButton.Content = "重试";
        HeroDiagnostics.Visibility = VisibleWhen(occupied is not null || handoff || snapshot.Connection == ConnectionState.Faulted);
        HeroRetrySave.Visibility = VisibleWhen(handoff && model.PendingSaveText.Length > 0);
        RetryPendingSaveButton.Visibility = VisibleWhen(!handoff && model.PendingSaveText.Length > 0);
        NoDeviceHelp.Text = handoff ? model.PendingSaveText.Length > 0
                ? "请重试保存配置。" : "处理完未保存的配置后可重新连接。"
            : occupied is not null ? "在占用该设备的程序中断开连接，然后重新检测。"
            : string.Empty;
        NoDeviceHelp.Visibility = VisibleWhen(NoDeviceHelp.Text.Length != 0);

        if (displayedCandidates != model.DiscoveredDevices)
        {
            displayedCandidates = model.DiscoveredDevices;
            CandidateList.ItemsSource = displayedCandidates.ToArray();
        }
        bool showCandidates = hasCandidates && (!failed || model.DiscoveredDevices.Length > 1
            || model.DiscoveredDevices.Any(item => !item.IsSelectable));
        CandidatePanel.Visibility = VisibleWhen(showCandidates);
        CandidateList.IsEnabled = !connecting && snapshot.Connection == ConnectionState.Disconnected;
        DiscoveryPanel.Visibility = VisibleWhen(!handoff && !connected && !connecting && occupied is null
            && (showCandidates || !string.IsNullOrEmpty(model.DiscoveryErrorText)));

        ModeText.Text = "当前模式 · " + (snapshot.Mode switch
        {
            DeviceMode.Theme => "主题",
            DeviceMode.SecondaryDisplay => "副屏",
            _ => "未知"
        });
        ToolTipService.SetToolTip(ModeButton, ModeText.Text);
        PausedRow.Visibility = VisibleWhen(showWorkspace && snapshot.Mode == DeviceMode.Theme
            && snapshot.Streaming == StreamingState.Paused);
        SwitchThemeButton.Visibility = VisibleWhen(snapshot.Mode == DeviceMode.SecondaryDisplay);
        SwitchScreenButton.Visibility = VisibleWhen(snapshot.Mode == DeviceMode.Theme);
        SleepButton.Visibility = VisibleWhen(showWorkspace && snapshot.Mode == DeviceMode.Theme
            && snapshot.Power == PowerState.On && snapshot.Capabilities is { IsProtocolMatched: true } capabilities
            && capabilities.Commands.Contains(UsbDisplayHost.Core.Devices.DeviceCommand.SetPower));
    }

    private void OnViewportSizeChanged(object sender, SizeChangedEventArgs args)
    {
        PreviewArea.Height = Math.Max(180, args.NewSize.Height - 190);
    }

    private void OnModeChosen(object sender, RoutedEventArgs args) => ModeFlyout.Hide();

    private void OnDiagnosticsClick(object sender, RoutedEventArgs args) => DiagnosticsRequested?.Invoke(this, EventArgs.Empty);

    private static Visibility VisibleWhen(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;
}

public sealed class DeviceValueVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) =>
        value is true || value is string { Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}
