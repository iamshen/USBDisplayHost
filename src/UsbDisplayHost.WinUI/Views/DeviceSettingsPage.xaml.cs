using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using UsbDisplayHost.Core.Configuration;
using UsbDisplayHost.Core.Devices;
using UsbDisplayHost.Core.Sessions;
using UsbDisplayHost.WinUI.ViewModels;

namespace UsbDisplayHost.WinUI.Views;

public sealed partial class DeviceSettingsPage : Page
{
    private DeviceSettingsPageViewModel? viewModel;
    private bool subscribed;
    private bool synchronizingBrightness;

    public DeviceSettingsPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    internal void InitializeView(DeviceSettingsPageViewModel viewModel)
    {
        this.viewModel = viewModel;
        BrightnessSlider.AddHandler(PointerPressedEvent, new PointerEventHandler(OnBrightnessPressed), true);
        BrightnessSlider.AddHandler(PointerReleasedEvent, new PointerEventHandler(OnBrightnessReleased), true);
        BrightnessSlider.AddHandler(PointerCanceledEvent, new PointerEventHandler(OnBrightnessCanceled), true);
        BrightnessSlider.AddHandler(KeyDownEvent, new KeyEventHandler(OnBrightnessKeyDown), true);
        BrightnessSlider.AddHandler(KeyUpEvent, new KeyEventHandler(OnBrightnessKeyUp), true);
        FrameRateBox.ItemsSource = viewModel.FrameRates.Select(rate => $"每秒 {rate} 次").ToArray();
        JpegQualityInput.ItemsSource = Enumerable.Range(70, 16).ToArray();
        DataContext = BrightnessOptions.DataContext = AdvancedOptions.DataContext = viewModel;
        RefreshFrameRate(viewModel);
        RefreshJpegQuality(viewModel);
        RefreshBrightnessHint(viewModel);
        if (IsLoaded)
        {
            Subscribe(viewModel);
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        if (viewModel is { } model)
        {
            Subscribe(model);
            RefreshFrameRate(model);
            RefreshJpegQuality(model);
            RefreshBrightnessHint(model);
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        if (subscribed && viewModel is { } model)
        {
            model.PropertyChanged -= OnSettingsChanged;
            model.DeviceControls.PropertyChanged -= OnDeviceControlsChanged;
            subscribed = false;
        }
    }

    private void Subscribe(DeviceSettingsPageViewModel model)
    {
        if (!subscribed)
        {
            model.PropertyChanged += OnSettingsChanged;
            model.DeviceControls.PropertyChanged += OnDeviceControlsChanged;
            subscribed = true;
        }
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (sender is DeviceSettingsPageViewModel model)
        {
            if (args.PropertyName is null or "" or nameof(DeviceSettingsPageViewModel.JpegQuality))
            {
                RefreshJpegQuality(model);
            }
            if (args.PropertyName is null or "" or nameof(DeviceSettingsPageViewModel.IsConnected))
            {
                RefreshFrameRate(model);
                RefreshJpegQuality(model);
                RefreshBrightnessHint(model);
            }
            if (args.PropertyName == nameof(DeviceSettingsPageViewModel.IsApplying) && model.IsApplying)
            {
                AdvancedFlyout.Hide();
            }
            if (args.PropertyName == nameof(DeviceSettingsPageViewModel.FramesPerSecond)) { RefreshFrameRate(model); }
        }
    }

    private async void OnRotateClick(object sender, RoutedEventArgs args)
    {
        if (viewModel is { } model && sender is Button button)
        {
            await model.RotateAsync(button.Tag as string == "-90" ? -90 : 90);
        }
    }

    private void OnCancelAdvanced(object sender, RoutedEventArgs args) => AdvancedFlyout.Hide();

    private void OnAdvancedClosed(object? sender, object args)
    {
        viewModel?.DiscardAdvancedEdits();
    }

    private void OnBrightnessPressed(object sender, PointerRoutedEventArgs args) =>
        viewModel?.DeviceControls.BeginBrightnessEdit();

    private async void OnBrightnessReleased(object sender, PointerRoutedEventArgs args)
    {
        if (viewModel is { } model) { await model.DeviceControls.EndBrightnessEditAsync(true); }
    }

    private async void OnBrightnessCanceled(object sender, PointerRoutedEventArgs args)
    {
        if (viewModel is { } model) { await model.DeviceControls.EndBrightnessEditAsync(false); }
    }

    private void OnBrightnessKeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (args.Key is global::Windows.System.VirtualKey.Left or global::Windows.System.VirtualKey.Right
            or global::Windows.System.VirtualKey.Up or global::Windows.System.VirtualKey.Down
            or global::Windows.System.VirtualKey.Home or global::Windows.System.VirtualKey.End
            or global::Windows.System.VirtualKey.PageUp or global::Windows.System.VirtualKey.PageDown)
        { viewModel?.DeviceControls.BeginBrightnessEdit(); }
    }

    private async void OnBrightnessKeyUp(object sender, KeyRoutedEventArgs args)
    {
        if (viewModel is { } model) { await model.DeviceControls.EndBrightnessEditAsync(true); }
    }

    private void RefreshFrameRate(DeviceSettingsPageViewModel model) =>
        FrameRateBox.SelectedIndex = model.IsConnected ? model.FrameRates.ToList().IndexOf(model.FramesPerSecond) : -1;

    private void OnFrameRateChanged(object sender, SelectionChangedEventArgs args)
    {
        if (viewModel is { CanEdit: true } model && FrameRateBox.SelectedIndex >= 0)
        {
            model.FramesPerSecond = model.FrameRates[FrameRateBox.SelectedIndex];
        }
    }


    private void OnJpegQualityChanged(object sender, SelectionChangedEventArgs args)
    {
        if (viewModel is { CanEdit: true } model && JpegQualityInput.SelectedItem is int value)
        {
            model.JpegQuality = value;
        }
    }

    private void RefreshJpegQuality(DeviceSettingsPageViewModel model) =>
        JpegQualityInput.SelectedItem = model.IsConnected ? (int)model.JpegQuality : null;

    private void OnDeviceControlsChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (viewModel is { } model && args.PropertyName is null or ""
            or nameof(DevicesPageViewModel.CanAdjustBrightness) or nameof(DevicesPageViewModel.BrightnessValue))
        {
            RefreshBrightnessHint(model);
        }
        if (viewModel is { } current && args.PropertyName == nameof(DevicesPageViewModel.BrightnessTarget))
        {
            RefreshBrightnessTarget(current);
        }
    }

    private void RefreshBrightnessHint(DeviceSettingsPageViewModel model)
    {
        var controls = model.DeviceControls;
        string brightness = model.IsConnected ? controls.BrightnessValue : string.Empty;
        synchronizingBrightness = true;
        try
        {
            if (BrightnessInput.Text != brightness) { BrightnessInput.Text = brightness; }
        }
        finally { synchronizingBrightness = false; }
        BrightnessSlider.Visibility = model.IsConnected ? Visibility.Visible : Visibility.Collapsed;
        RefreshBrightnessTarget(model);
        BrightnessHint.Text = controls.CanAdjustBrightness
            ? int.TryParse(controls.BrightnessValue, out int value) && value is >= 0 and <= 100
                ? string.Empty
                : "精确亮度请输入 0 到 100 的整数。"
            : controls.Snapshot switch
            {
                { Connection: not ConnectionState.Ready } => "连接设备后可调整亮度。",
                { Mode: not DeviceMode.Theme } => "切换到主题模式后可调整亮度。",
                { ObservedBrightness: null } => "等待读取设备亮度。",
                _ when controls.RetryProtocolSaveCommand.CanExecute(null) => "请先完成上次设备设置的本地保存。",
                _ when controls.Snapshot.Capabilities is { } caps && !caps.Commands.Contains(DeviceCommand.SetBrightness) => "此设备不支持调节亮度。",
                _ => string.Empty
            };
        BrightnessHint.Visibility = model.IsConnected && BrightnessHint.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshBrightnessTarget(DeviceSettingsPageViewModel model)
    {
        var controls = model.DeviceControls;
        int? actual = controls.Snapshot.ObservedBrightness;
        bool differs = model.IsConnected && actual.HasValue
            && (Math.Round(controls.BrightnessTarget) != actual
                || int.TryParse(controls.BrightnessValue, out int target) && target is >= 0 and <= 100 && target != actual);
        BrightnessDifference.Text = differs ? $"设备当前亮度 {actual}%" : string.Empty;
        BrightnessDifference.Visibility = differs ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnBrightnessInputChanged(object sender, TextChangedEventArgs args)
    {
        if (!synchronizingBrightness && viewModel?.DeviceControls is { CanAdjustBrightness: true } controls)
        {
            controls.BrightnessValue = BrightnessInput.Text;
        }
    }

    private async void OnBrightnessInputKey(object sender, KeyRoutedEventArgs args)
    {
        if (args.Key != global::Windows.System.VirtualKey.Enter || viewModel is not { } model
            || !model.DeviceControls.ApplyBrightnessCommand.CanExecute(null)) { return; }
        args.Handled = true;
        await model.DeviceControls.ApplyBrightnessCommand.ExecuteAsync(null);
    }
}
