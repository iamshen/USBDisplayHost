using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using UsbDisplayHost.Core.Diagnostics;
using UsbDisplayHost.WinUI.ViewModels;

namespace UsbDisplayHost.WinUI.Views;

public sealed partial class DiagnosticsPage : Page
{
    private readonly DispatcherQueueTimer refreshTimer;
    private DiagnosticsPageViewModel? viewModel;
    private IErrorReporter? errorReporter;
    private bool loaded;
    private bool pageVisible;

    public DiagnosticsPage()
    {
        InitializeComponent();
        refreshTimer = DispatcherQueue.CreateTimer();
        refreshTimer.Interval = TimeSpan.FromSeconds(1);
        refreshTimer.Tick += OnRefreshTick;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    internal void InitializeView(DiagnosticsPageViewModel viewModel, DevicesPageViewModel devices, IErrorReporter reporter)
    {
        this.viewModel = viewModel;
        errorReporter = reporter;
        DataContext = viewModel;
        DeviceDetails.DataContext = devices;
        UpdateRefresh();
    }

    internal void SetPageVisible(bool visible)
    {
        if (visible != pageVisible)
        {
            pageVisible = visible;
            UpdateRefresh();
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        loaded = true;
        UpdateRefresh();
    }

    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        loaded = false;
        UpdateRefresh();
    }

    private void UpdateRefresh()
    {
        if (!loaded || !pageVisible)
        {
            refreshTimer.Stop();
        }
        else if (!refreshTimer.IsRunning && viewModel is { } model && Refresh(model))
        {
            refreshTimer.Start();
        }
    }

    private void OnRefreshTick(DispatcherQueueTimer sender, object args)
    {
        if (loaded && pageVisible && viewModel is { } model && !Refresh(model))
        {
            sender.Stop();
        }
    }

    private bool Refresh(DiagnosticsPageViewModel model)
    {
        try
        {
            model.Refresh();
            TransferSummary.Foreground = WorkspacePalette.GetBrush(model.ConnectionSummary switch
            {
                "就绪" => "WorkspaceSuccessBrush",
                "需要恢复" or "I/O 未确认" or "关闭未确认" => "WorkspaceWarningBrush",
                _ => "WorkspaceTextSecondaryBrush"
            });
            LogState.Foreground = WorkspacePalette.GetBrush(model.LogStateText == "正常"
                ? "WorkspaceSuccessBrush" : "WorkspaceWarningBrush");
            FilterEvents(model);
            RefreshErrorText.Visibility = Visibility.Collapsed;
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            var report = errorReporter!.Report(exception, "DiagnosticsRefresh");
            RefreshErrorText.Text = $"诊断状态刷新未完成。错误编号：{report.ErrorId}";
            RefreshErrorText.Visibility = Visibility.Visible;
            return false;
        }
    }

    internal event EventHandler? RecoveryRequested;
    private bool updatingFilters;
    private void OnRecoverClick(object sender, RoutedEventArgs args) => RecoveryRequested?.Invoke(this, EventArgs.Empty);

    private void OnFilterChanged(object sender, SelectionChangedEventArgs args)
    {
        if (!updatingFilters && viewModel is { } model) { FilterEvents(model); }
    }

    private void OnClearFilter(object sender, RoutedEventArgs args)
    {
        LevelFilter.SelectedIndex = DeviceFilter.SelectedIndex = 0;
    }

    private void FilterEvents(DiagnosticsPageViewModel model)
    {
        updatingFilters = true;
        try
        {
            string selected = DeviceFilter.SelectedItem as string ?? "全部设备";
            string[] devices = ["全部设备", .. model.Events.Select(row => row.Device).Where(id => id != "—").Distinct().Order()];
            if (DeviceFilter.ItemsSource is not string[] current || !current.SequenceEqual(devices))
            {
                DeviceFilter.ItemsSource = devices;
                DeviceFilter.SelectedIndex = Math.Max(0, Array.IndexOf(devices, selected));
            }
            DeviceFilter.Visibility = devices.Length > 2 ? Visibility.Visible : Visibility.Collapsed;
            if (devices.Length <= 2) { DeviceFilter.SelectedIndex = 0; }
            var rows = model.Events.Reverse().Where(row =>
                (LevelFilter.SelectedIndex > 0 || IsKeyEvent(row))
                && (LevelFilter.SelectedIndex <= 1 || Equals(row.Severity, LevelFilter.SelectedItem))
                && (DeviceFilter.SelectedIndex <= 0 || Equals(row.Device, DeviceFilter.SelectedItem))).ToArray();
            if (EventList.ItemsSource is not DiagnosticRow[] previous || !previous.SequenceEqual(rows))
            { EventList.ItemsSource = rows; }
            EventCount.Text = rows.Length > 0 ? $"{rows.Length} 条事件" : string.Empty;
            bool filtered = LevelFilter.SelectedIndex > 0 || DeviceFilter.SelectedIndex > 0;
            ClearFilter.Visibility = filtered ? Visibility.Visible : Visibility.Collapsed;
            EventHeader.Visibility = EventList.Visibility = rows.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyEvents.Visibility = rows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyEvents.Text = filtered ? "没有匹配的事件" : model.Events.Count > 0 ? "暂无其他事件" : "暂无诊断事件";
        }
        finally { updatingFilters = false; }
    }

    // 仅精简默认列表，警告、错误和带错误编号的记录始终保留。
    private static bool IsKeyEvent(DiagnosticRow row)
    {
        if (row.Severity != "信息" || row.ErrorId != "—") { return true; }
        return (row.Stage, row.Code) switch
        {
            ("FrameTransfer", "UsbFrameCompleted") or ("DeviceState", "StateChanged") => false,
            ("DeviceOperation", _) when row.Code.EndsWith("Started", StringComparison.Ordinal) => false,
            ("DeviceProtocol.Connect", "Completed") => false,
            _ => true
        };
    }

    private async void OnEventClick(object sender, ItemClickEventArgs args)
    {
        if (args.ClickedItem is not DiagnosticRow row) { return; }
        var dialog = new ContentDialog { XamlRoot = XamlRoot, RequestedTheme = ElementTheme.Dark,
            Title = EventText(row.Stage, row.Code), Content = new TextBlock { Text = row.Summary + Environment.NewLine + row.Action,
                TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true }, PrimaryButtonText = "复制", CloseButtonText = "关闭" };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary) { Copy(row); }
    }

    private void OnCopyClick(object sender, RoutedEventArgs args)
    {
        if (sender is Button { DataContext: DiagnosticRow row }) { Copy(row); }
    }

    private void Copy(DiagnosticRow row)
    {
        try
        {
            var package = new global::Windows.ApplicationModel.DataTransfer.DataPackage();
            package.SetText(row.Summary);
            global::Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            var report = errorReporter!.Report(error, "DiagnosticCopy");
            RefreshErrorText.Text = $"复制未完成，错误编号 {report.ErrorId}";
            RefreshErrorText.Visibility = Visibility.Visible;
        }
    }

    private static string DisclosureGlyph(bool? isExpanded) => isExpanded == true ? "\uE70D" : "\uE76C";

    public static Brush SeverityBrush(string severity) => WorkspacePalette.GetBrush(severity switch
    {
        "错误" => "WorkspaceErrorBrush",
        "警告" => "WorkspaceWarningBrush",
        _ => "WorkspaceTextSecondaryBrush"
    });

    public static string EventText(string stage, string code) => (stage, code) switch
    {
        ("Application", "StartingUiOnly") => "应用 · 无设备模式已启动",
        ("Application", "Starting") => "应用已启动",
        ("DeviceState", "StateChanged") => "设备状态变更",
        ("DeviceProtocol.Connect", "Completed") => "连接检查完成",
        ("DeviceOperation", "ConnectStarted") => "正在连接设备",
        ("DeviceOperation", "ConnectCompleted") => "设备已连接",
        ("DeviceOperation", "SetBrightnessCompleted") => "亮度已调整",
        ("DeviceOperation", "SetPowerCompleted") => "屏幕电源状态已更新",
        ("DeviceOperation", "SwitchModeCompleted") => "显示模式已切换",
        ("DeviceOperation", "ApplySettingsCompleted") => "显示设置已应用",
        ("DeviceOperation", "RecoverCompleted") => "连接已恢复",
        ("DeviceProtocol", "UsbInterfaceInUse") => "连接 · USB 接口被占用",
        ("FrameTransfer", "UsbFrameCompleted") => "发送 · 完成一帧",
        ("DeviceOperation", "ApplyContentStarted") => "主题 · 开始应用",
        ("DeviceOperation", "ApplyContentCompleted") => "主题 · 应用完成",
        _ => $"{stage} · {code}"
    };
}
