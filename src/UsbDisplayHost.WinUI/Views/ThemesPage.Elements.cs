using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using UsbDisplayHost.Core.Themes;
using UsbDisplayHost.WinUI.ViewModels;
using Windows.System;
using Windows.Foundation;

namespace UsbDisplayHost.WinUI.Views;

public sealed partial class ThemesPage
{
    private SceneCanvas CanvasSize => new(viewModel!.PreviewWidth, viewModel.PreviewHeight);
    private double zoom = 1;
    private (int X, int Y) handle;
    private double Grip => 10 / canvasScale;
    private double canvasScale = 1;

    private void OnZoomIn(object sender, RoutedEventArgs args) => SetZoom(zoom + .1);
    private void OnZoomOut(object sender, RoutedEventArgs args) => SetZoom(zoom - .1);

    private void OnCanvasColumnChanged(object sender, SizeChangedEventArgs args)
    {
        if (viewModel is not null && args.NewSize.Width > 0 && args.NewSize.Width != args.PreviousSize.Width) { SetZoom(zoom); }
    }

    private void SetZoom(double value)
    {
        zoom = Math.Clamp(value, .25, 2);
        double scale = Math.Min(CanvasColumn.ActualWidth / CanvasSize.Width, 480.0 / CanvasSize.Height) * zoom;
        canvasScale = Math.Max(.01, scale);
        FrameViewport.Width = Math.Max(1, CanvasSize.Width * scale);
        FrameViewport.Height = Math.Max(1, CanvasSize.Height * scale);
        ZoomText.Text = $"{scale:P0}";
        RefreshElement();
    }

    private ThemeElement? SelectedElement => scene is { } current && elementIndex >= 0 && elementIndex < current.Elements.Length
        ? current.Elements[elementIndex] : null;

    private void SelectElement(int index, bool rebuild = false)
    {
        if (scene is not { } current) { return; }
        elementIndex = Math.Clamp(index, -1, current.Elements.Length - 1);
        refreshing = true;
        try
        {
            if (rebuild) { ElementList.ItemsSource = current.Elements.Select((element, i) =>
                $"{ElementLabel(element)} {i + 1}").Reverse().ToArray(); }
            ElementList.SelectedIndex = elementIndex < 0 ? -1 : current.Elements.Length - 1 - elementIndex;
        }
        finally { refreshing = false; }
        RefreshElement();
    }

    private static string ElementLabel(ThemeElement element) => element.IsVideo ? "视频" : ElementLabel(element.Kind);

    private static string ElementLabel(ThemeElementKind kind) => kind switch
    {
        ThemeElementKind.Quota => "AI 额度",
        ThemeElementKind.Agent => "智能体状态",
        ThemeElementKind.Usage => "今日用量",
        ThemeElementKind.Tasks => "待办",
        ThemeElementKind.Weather => "天气",
        ThemeElementKind.Sensor => "温度",
        ThemeElementKind.Followers => "粉丝",
        ThemeElementKind.Video => "视频播放",
        ThemeElementKind.Build => "构建进度",
        ThemeElementKind.Custom => "自定义数据",
        ThemeElementKind.Clock => "时间",
        ThemeElementKind.Date => "日期",
        ThemeElementKind.Calendar => "月历",
        ThemeElementKind.FlipClock => "翻页时钟",
        ThemeElementKind.AnalogClock => "指针时钟",
        ThemeElementKind.CpuUsage => "CPU 使用率",
        ThemeElementKind.MemoryUsage => "内存占用",
        ThemeElementKind.HostTemperature => "主机温度",
        ThemeElementKind.DeviceTemperature => "设备温度",
        ThemeElementKind.Image => "图片",
        ThemeElementKind.Text => "文字",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private void OnElementSelected(object sender, SelectionChangedEventArgs args)
    {
        if (!refreshing && scene is { } current)
        { SelectElement(ElementList.SelectedIndex < 0 ? -1 : current.Elements.Length - 1 - ElementList.SelectedIndex); }
    }

    private void RefreshElement()
    {
        ImageMenuItem.Text = scene?.AssetId is null ? "图片…" : "替换共享图片…";
        var selected = SelectedElement;
        Properties.Visibility = VisibleWhen(selected is not null);
        SelectionOverlay.Children.Clear();
        PropertyTitle.Text = selected is null ? "" : ElementLabel(selected);
        if (selected is null) { return; }
        var box = selected.Bounds(CanvasSize);
        int width = box.Width, height = box.Height;
        bool image = selected.Kind == ThemeElementKind.Image;
        refreshing = true;
        try
        {
            ElementX.Value = box.X;
            ElementY.Value = box.Y;
            ElementWidth.Value = width;
            ElementHeight.Value = height;
            FillColor.Text = ThemeFields.ColorText(selected.Background);
            FillSwatch.Background = new SolidColorBrush(ToColor(selected.Background));
            TextSwatch.Background = new SolidColorBrush(ToColor(selected.Color));
            FillTransparency.Value = selected.BackgroundTransparency;
            DuplicateButton.IsEnabled = scene!.Elements.Length < ThemeElement.MaximumCount;
            int requiredHeight = selected.Kind switch
            {
                ThemeElementKind.Clock when scene.Backdrop == ThemeBackdrop.Pixels && height > width => (int)(selected.FontSize * 2.4),
                ThemeElementKind.Clock when selected.ShowDate => (int)(selected.FontSize * 1.65),
                _ when ComponentKey.ChannelFor(selected.Kind) is not null => selected.FontSize * 3,
                _ => selected.FontSize
            };
            OverflowHint.Visibility = VisibleWhen(!image && (height < requiredHeight
                || selected.Kind == ThemeElementKind.Clock && scene.Backdrop == ThemeBackdrop.Pixels
                    && selected.FontSize * (height > width ? 1.4 : 3.8) > width
                || selected.Kind == ThemeElementKind.Text && selected.Text.Length * selected.FontSize > width));
            ElementFont.Value = selected.FontSize;
            ElementColor.Text = ThemeFields.ColorText(selected.Color);
            ElementText.Text = selected.Text;
            Clock24Hours.IsChecked = selected.Use24HourClock;
            ElementFit.SelectedIndex = (int)selected.Fit;
            FontRow.Visibility = ColorRow.Visibility = VisibleWhen(!image);
            SourceButton.Visibility = VisibleWhen(ComponentKey.ChannelFor(selected.Kind) is not null);
            SourceButton.Content = selected.Binding is { } key ? $"数据源 · {key.Source}" : "数据源 · 未绑定";
            ElementText.Visibility = VisibleWhen(selected.Kind == ThemeElementKind.Text);
            Clock24Hours.Visibility = VisibleWhen(selected.Kind is ThemeElementKind.Clock or ThemeElementKind.FlipClock);
            ElementFit.Visibility = VisibleWhen(image);
        }
        finally { refreshing = false; }

        var stroke = WorkspacePalette.GetBrush("WorkspaceFocusBrush");
        double grip = Grip;
        if (dragMoved && Math.Abs(box.X * 2 + width - box.CanvasWidth) <= 1)
        { SelectionOverlay.Children.Add(new Line { X1 = box.CanvasWidth / 2, X2 = box.CanvasWidth / 2, Y2 = box.CanvasHeight, Stroke = stroke, StrokeThickness = grip / 10 }); }
        if (dragMoved && Math.Abs(box.Y * 2 + height - box.CanvasHeight) <= 1)
        { SelectionOverlay.Children.Add(new Line { Y1 = box.CanvasHeight / 2, Y2 = box.CanvasHeight / 2, X2 = box.CanvasWidth, Stroke = stroke, StrokeThickness = grip / 10 }); }
        var selection = new Rectangle { Width = width, Height = height, StrokeThickness = grip / 6, Stroke = stroke };
        Canvas.SetLeft(selection, box.X);
        Canvas.SetTop(selection, box.Y);
        SelectionOverlay.Children.Add(selection);
        for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 1; y++)
        {
            if (x == 0 && y == 0) { continue; }
            var dot = new Rectangle { Width = grip, Height = grip, Fill = stroke };
            Canvas.SetLeft(dot, box.X + (x + 1) * width / 2.0 - grip / 2);
            Canvas.SetTop(dot, box.Y + (y + 1) * height / 2.0 - grip / 2);
            SelectionOverlay.Children.Add(dot);
        }
    }

    private void OnViewportChanged(object sender, SizeChangedEventArgs args)
    {
        if (viewModel is not null && SelectedElement is not null) { RefreshElement(); }
    }

    private static global::Windows.UI.Color ToColor(RgbColor color) =>
        global::Windows.UI.Color.FromArgb(255, color.Red, color.Green, color.Blue);

    private async void OnPickColor(object sender, RoutedEventArgs args)
    {
        if (SelectedElement is not { } element) { return; }
        bool fill = ReferenceEquals(sender, FillSwatch);
        var picker = new ColorPicker { Color = ToColor(fill ? element.Background : element.Color), IsAlphaEnabled = false };
        var dialog = new ContentDialog { XamlRoot = XamlRoot, RequestedTheme = ElementTheme.Dark, Content = picker,
            Title = fill ? "背景颜色" : "文字颜色", PrimaryButtonText = "确定", CloseButtonText = "取消" };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || SelectedElement != element) { return; }
        var rgb = new RgbColor(picker.Color.R, picker.Color.G, picker.Color.B);
        UpdateElement(fill ? element with { Background = rgb } : element with { Color = rgb });
    }

    private async void OnSourceClick(object sender, RoutedEventArgs args)
    {
        if (SelectedElement is not { } element || ComponentKey.ChannelFor(element.Kind) is not { } channel) { return; }
        var bridge = ((App)Application.Current).Bridge;
        var source = new TextBox { Header = "来源代号", Text = element.Binding?.Source ?? "", MaxLength = 64 };
        var account = new TextBox { Header = "账户别名", Text = element.Binding?.Account ?? "", MaxLength = 64 };
        var model = new TextBox { Header = "模型", Text = element.Binding?.Model ?? "", MaxLength = 64,
            Visibility = VisibleWhen(channel == "quota.snapshot") };
        var subject = new TextBox { Header = channel == "video.views" ? "视频 ID" : "对象 ID", Text = element.Binding?.ObjectId ?? "", MaxLength = 64 };
        var known = new ComboBox { Header = "已授权来源" };
        var periods = new ComboBox { Header = "额度窗口", Visibility = VisibleWhen(element.Kind == ThemeElementKind.Quota) };
        void RefreshPeriods()
        {
            if (element.Kind != ThemeElementKind.Quota) { return; }
            var key = Key();
            var options = ((App)Application.Current).Components.Periods(key).ToList();
            string? previous = key == element.Binding ? element.QuotaPeriod : null;
            if (previous is not null && !options.Contains(previous)) { options.Add(previous); }
            options.Insert(0, "全部窗口");
            periods.Visibility = VisibleWhen(options.Count > 1);
            periods.ItemsSource = options;
            periods.SelectedIndex = previous is null ? 0 : options.IndexOf(previous);
        }
        var grant = new Button();
        var revoke = new Button { Content = "撤销授权" };
        var message = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var keyText = new TextBox { Header = "本次授权令牌，请妥善保管", IsReadOnly = true, Visibility = Visibility.Collapsed };
        bool needsAccount = channel is "quota.snapshot" or "social.followers" or "video.views";
        bool needsObject = channel == "video.views";
        bool needsPlatform = channel is "social.followers" or "video.views";
        var platform = new TextBox { Header = "平台", Text = element.Binding?.Platform ?? "", MaxLength = 64 };
        var optional = new StackPanel { Spacing = 8 };
        if (!needsAccount) { optional.Children.Add(account); }
        if (!needsObject) { optional.Children.Add(subject); }
        if (channel == "quota.snapshot") { optional.Children.Add(model); }
        var fields = new StackPanel { Spacing = 10, Children = { known, source } };
        if (needsPlatform) { fields.Children.Add(platform); }
        if (needsAccount) { fields.Children.Add(account); }
        if (needsObject) { fields.Children.Add(subject); }
        fields.Children.Add(periods);
        if (optional.Children.Count > 0)
        {
            fields.Children.Add(new Expander
            {
                Header = "更多筛选条件", Content = optional, HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                IsExpanded = optional.Children.OfType<TextBox>().Any(box => box.Text.Length > 0)
            });
        }
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, RequestedTheme = ElementTheme.Dark, Title = $"{ElementLabel(element)} · 数据源",
            PrimaryButtonText = "绑定", SecondaryButtonText = element.Binding is null ? "" : "解除绑定", CloseButtonText = "关闭",
            Content = new ScrollViewer { Content = new StackPanel { Spacing = 10, Children =
            {
                fields,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { grant, revoke } },
                new Expander
                {
                    Header = "接入信息", HorizontalAlignment = HorizontalAlignment.Stretch,
                    Content = new TextBlock
                    {
                        Text = $"{channel}\n{Windows.Components.LocalDisplayBridge.Endpoint}\nMCP · display.publish",
                        IsTextSelectionEnabled = true, TextWrapping = TextWrapping.Wrap
                    }
                },
                message, keyText
            } } }
        };
        ComponentKey Key() => new(source.Text.Trim(), channel, account.Text.Trim(), model.Text.Trim(), subject.Text.Trim(), platform.Text.Trim());
        void Refresh()
        {
            var sources = bridge.Sources(channel);
            known.Visibility = VisibleWhen(sources.Length > 0);
            if (known.ItemsSource is not string[] previous || !previous.SequenceEqual(sources)) { known.ItemsSource = sources; }
            known.SelectedIndex = Array.IndexOf(sources, Key().Source);
            RefreshPeriods();
            bool enabled = bridge.Authorized(Key().Source, channel);
            revoke.Visibility = VisibleWhen(enabled);
            grant.IsEnabled = ComponentKey.ValidAlias(Key().Source) && !enabled;
            grant.Visibility = VisibleWhen(!enabled);
            grant.Content = "授权本机写入";
            message.Text = string.Empty;
            keyText.Text = "";
            keyText.Visibility = Visibility.Collapsed;
        }
        Refresh();
        known.SelectionChanged += (_, _) =>
        {
            if (known.SelectedItem is string alias && source.Text != alias) { source.Text = alias; }
        };
        source.TextChanged += (_, _) => Refresh();
        account.TextChanged += (_, _) => RefreshPeriods();
        model.TextChanged += (_, _) => RefreshPeriods();
        subject.TextChanged += (_, _) => RefreshPeriods();
        grant.Click += (_, _) =>
        {
            try
            {
                string token = bridge.Authorize(Key().Source, channel);
                Refresh();
                keyText.Text = token;
                keyText.Visibility = Visibility.Visible;
                message.Text = "仅此来源和通道可写。撤销或退出应用后令牌失效。";
            }
            catch (Exception error) when (error is System.Net.HttpListenerException or InvalidOperationException or ArgumentException)
            { message.Text = "无法启动本机接入，请检查来源代号及端口占用。"; }
        };
        revoke.Click += (_, _) =>
        {
            bridge.Revoke(Key().Source, channel);
            Refresh();
            message.Text = "已撤销此来源的通道授权并清除数据。";
        };
        dialog.PrimaryButtonClick += (_, e) =>
        {
            if (!Key().IsValid() || needsPlatform && Key().Platform.Length == 0)
            {
                e.Cancel = true;
                message.Text = Key() switch
                {
                    { Source.Length: 0 } => "请填写来源代号。",
                    { Platform.Length: 0 } when needsPlatform => "请填写平台。",
                    { Account.Length: 0 } when needsAccount => "请填写账户别名。",
                    { ObjectId.Length: 0 } when needsObject => "请填写视频 ID。",
                    _ => "仅可使用字母、数字、点、短横线和下划线。"
                };
            }
        };
        var result = await dialog.ShowAsync();
        if (result != ContentDialogResult.None && SelectedElement == element)
        {
            UpdateElement(element with
            {
                Binding = result == ContentDialogResult.Primary ? Key() : null,
                QuotaPeriod = result == ContentDialogResult.Primary && periods.SelectedIndex > 0
                    ? periods.SelectedItem as string : null
            });
        }
    }

    private void OnFillLost(object sender, RoutedEventArgs args)
    {
        if (refreshing || SelectedElement is not { } element) { return; }
        if (ThemeFields.TryColor(FillColor.Text, out var color)) { UpdateElement(element with { Background = color }); }
        else { FillColor.Text = ThemeFields.ColorText(element.Background); EditStatus.Text = "背景颜色请输入 #RRGGBB。"; }
    }

    private void OnTransparencyChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (!refreshing && SelectedElement is { } element && args.NewValue is >= 0 and <= 100)
        { UpdateElement(element with { BackgroundTransparency = (int)args.NewValue }); }
    }

    private void OnLayerUp(object sender, RoutedEventArgs args) => MoveLayer(1);
    private void OnLayerDown(object sender, RoutedEventArgs args) => MoveLayer(-1);

    private void MoveLayer(int delta)
    {
        int index = elementIndex + delta;
        if (scene is not { } current || SelectedElement is not { } selected || index < 0 || index >= current.Elements.Length) { return; }
        var layers = current.Elements.RemoveAt(elementIndex).Insert(index, selected);
        ChangeScene(current with { Elements = layers }, index, rebuild: true);
    }

    private void OnDuplicateClick(object sender, RoutedEventArgs args)
    {
        if (scene is not { } current || SelectedElement is not { } element || current.Elements.Length >= ThemeElement.MaximumCount) { return; }
        var copy = element with { Id = Guid.NewGuid() };
        ChangeScene(current with { Elements = current.Elements.Insert(elementIndex + 1, copy) }, elementIndex + 1, rebuild: true);
    }

    private bool ChangeScene(ThemeContent.Scene updated, int selection, bool recordUndo = true, bool rebuild = false)
    {
        if (viewModel is not { CanEdit: true } model || scene is not { } previous || updated == previous) { return false; }
        if (!SetEditorScene(model, updated)) { return false; }
        if (recordUndo) { redo.Clear(); undo.Push(new EditorUndo(previous, elementIndex)); }
        scene = updated;
        EditStatus.Text = "";
        SelectElement(selection, rebuild);
        RefreshEditorEnabled();
        return true;
    }

    private void UpdateElement(ThemeElement element, bool recordUndo = true)
    {
        if (scene is not { } current || elementIndex < 0 || elementIndex >= current.Elements.Length) { return; }
        ChangeScene(current with { Elements = current.Elements.SetItem(elementIndex, element.MoveTo(element.X, element.Y)) },
            elementIndex, recordUndo);
    }

    private void RefreshEditorEnabled()
    {
        bool enabled = editing && !saving && viewModel is { CanEdit: true };
        SaveButton.IsEnabled = enabled;
        PropertyInputs.IsEnabled = enabled;
        ElementList.IsEnabled = enabled;
        AddElementButton.IsEnabled = enabled && scene?.Elements.Length < ThemeElement.MaximumCount;
        RedoButton.IsEnabled = enabled && redo.Count != 0;
        UndoButton.IsEnabled = enabled && undo.Count != 0;
    }

    private void OnPositionChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (refreshing || SelectedElement is not { } element) { return; }
        double[] values = [ElementX.Value, ElementY.Value, ElementWidth.Value, ElementHeight.Value];
        var box = new LayerBox((int)values[0], (int)values[1], (int)values[2], (int)values[3], CanvasSize.Width, CanvasSize.Height);
        if (values.Any(v => !double.IsFinite(v) || v != Math.Truncate(v)) || !box.Fits())
        {
            EditStatus.Text = "请输入画布范围内的整数，宽高必须大于零。";
            RefreshElement();
            return;
        }
        UpdateElement(element.WithBounds(box));
    }

    private void OnFontChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (!refreshing && SelectedElement is { } element && double.IsFinite(args.NewValue)
            && args.NewValue is >= ThemeElement.MinimumFontSize and <= ThemeElement.MaximumFontSize)
        {
            UpdateElement(element with { FontSize = (int)args.NewValue });
        }
    }

    private void CommitColor()
    {
        if (refreshing || SelectedElement is not { } element || ElementColor.Text == ThemeFields.ColorText(element.Color)) { return; }
        if (ThemeFields.TryColor(ElementColor.Text, out var color)) { UpdateElement(element with { Color = color }); }
        else
        {
            ElementColor.Text = ThemeFields.ColorText(element.Color);
            EditStatus.Text = "文字颜色请输入 #RRGGBB。";
        }
    }

    private void CommitText()
    {
        if (!refreshing && SelectedElement is { Kind: ThemeElementKind.Text } element)
        {
            UpdateElement(element with { Text = ElementText.Text });
        }
    }

    private void OnColorLost(object sender, RoutedEventArgs args) => CommitColor();
    private void OnTextLost(object sender, RoutedEventArgs args) => CommitText();

    private void OnColorKeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (args.Key == VirtualKey.Enter) { CommitColor(); args.Handled = true; }
    }

    private void OnTextKeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (args.Key == VirtualKey.Enter) { CommitText(); args.Handled = true; }
    }

    private void OnClockFormatChanged(object sender, RoutedEventArgs args)
    {
        if (!refreshing && SelectedElement is { } element)
        {
            UpdateElement(element with { Use24HourClock = Clock24Hours.IsChecked == true });
        }
    }

    private void OnFitChanged(object sender, SelectionChangedEventArgs args)
    {
        if (!refreshing && SelectedElement is { Kind: ThemeElementKind.Image } element && ElementFit.SelectedIndex >= 0)
        {
            UpdateElement(element with { Fit = (ImageFit)ElementFit.SelectedIndex });
        }
    }

    private async void OnAddElement(object sender, RoutedEventArgs args)
    {
        if (sender is not MenuFlyoutItem { Tag: string tag } || !Enum.TryParse<ThemeElementKind>(tag, out var kind)
            || scene is not { } current || current.Elements.Length >= ThemeElement.MaximumCount
            || viewModel is not { CanEdit: true } model) { return; }
        if (kind == ThemeElementKind.Image)
        {
            using var imported = await model.PickSceneImageAsync(CancellationToken.None);
            if (imported is null || scene != current) { return; }
            var existing = current.Elements.FirstOrDefault(element => element.Kind == ThemeElementKind.Image);
            int index = existing is null ? -1 : current.Elements.IndexOf(existing);
            var updated = current with
            {
                AssetId = imported.AssetId,
                Elements = [.. current.Elements.Select(e => e.IsVideo ? e with { IsVideo = false } : e)]
            };
            if (index < 0)
            {
                updated = updated with { Elements = updated.Elements.Insert(0, ThemePresets.Element(kind, 0, 0, 100) with { Id = Guid.NewGuid() }) };
                index = 0;
            }
            ChangeScene(updated, index, rebuild: true);
            return;
        }
        var added = ThemePresets.Element(kind, 0, 0, kind == ThemeElementKind.Clock ? 128 : 48) with { Id = Guid.NewGuid() };
        bool component = ComponentKey.ChannelFor(kind) is not null;
        if (component) { added = added with { Text = ElementLabel(kind) }; }
        foreach (var canvas in new[] { CanvasSize, CanvasSize.Transpose() })
        {
            var size = kind == ThemeElementKind.Calendar ? (Width: 530, Height: 460) : added.GetSize();
            int width = Math.Min(canvas.Width, size.Width), height = Math.Min(canvas.Height, component ? 350 : size.Height);
            added = added.WithBounds(new((canvas.Width - width) / 2, (canvas.Height - height) / 2, width, height, canvas.Width, canvas.Height));
        }
        ChangeScene(current with { Elements = current.Elements.Add(added) }, current.Elements.Length, rebuild: true);
    }

    private void OnRemoveClick(object sender, RoutedEventArgs args)
    {
        if (scene is not { } current || SelectedElement is not { } element) { return; }
        ChangeScene(current with
        {
            Elements = current.Elements.RemoveAt(elementIndex),
            AssetId = element.Kind == ThemeElementKind.Image && current.Elements.Count(e => e.Kind == ThemeElementKind.Image) == 1 ? null : current.AssetId
        }, Math.Min(elementIndex, current.Elements.Length - 2), rebuild: true);
    }

    private void OnUndoClick(object sender, RoutedEventArgs args)
    {
        if (scene is not { } current || !undo.TryPeek(out var previous)) { return; }
        var next = new EditorUndo(current, elementIndex);
        if (ChangeScene(previous.Scene, previous.Selection, recordUndo: false, rebuild: true)) { undo.Pop(); redo.Push(next); }
        RefreshEditorEnabled();
    }

    private void OnRedoClick(object sender, RoutedEventArgs args)
    {
        if (scene is not { } current || !redo.TryPeek(out var next)) { return; }
        var previous = new EditorUndo(current, elementIndex);
        if (ChangeScene(next.Scene, next.Selection, recordUndo: false, rebuild: true)) { redo.Pop(); undo.Push(previous); }
        RefreshEditorEnabled();
    }

    private (int X, int Y) HitHandle(Point point)
    {
        if (SelectedElement is not { } selected) { return default; }
        var box = selected.Bounds(CanvasSize);
        double threshold = Grip;
        for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 1; y++)
        {
            if ((x != 0 || y != 0) && Math.Abs(point.X - box.X - (x + 1) * box.Width / 2.0) < threshold
                && Math.Abs(point.Y - box.Y - (y + 1) * box.Height / 2.0) < threshold) { return (x, y); }
        }
        return default;
    }

    private void OnCanvasPressed(object sender, PointerRoutedEventArgs args)
    {
        if (scene is not { } current || viewModel is not { CanEdit: true } || saving
            || dragPointer is not null || !args.GetCurrentPoint(SceneSurface).Properties.IsLeftButtonPressed) { return; }
        var point = args.GetCurrentPoint(SceneSurface).Position;
        handle = HitHandle(point);
        int hit = handle == default ? -1 : elementIndex;
        for (int i = current.Elements.Length - 1; hit < 0 && i >= 0; i--)
        {
            var element = current.Elements[i];
            var box = element.Bounds(CanvasSize);
            if (new Rect(box.X, box.Y, box.Width, box.Height).Contains(point))
            {
                hit = i;
                break;
            }
        }
        SelectElement(hit);
        PreviewInput.Focus(FocusState.Programmatic);
        if (hit < 0 || !PreviewInput.CapturePointer(args.Pointer)) { return; }
        dragPointer = args.Pointer.PointerId;
        dragOrigin = point;
        dragStart = new EditorUndo(current, hit);
        dragMoved = false;
        args.Handled = true;
    }

    private Microsoft.UI.Input.InputSystemCursorShape? currentCursor;

    private void OnCanvasExited(object sender, PointerRoutedEventArgs args)
    {
        if (dragPointer is not null) { return; }
        currentCursor = null;
        ProtectedCursor = Microsoft.UI.Input.InputSystemCursor.Create(Microsoft.UI.Input.InputSystemCursorShape.Arrow);
    }

    private void OnCanvasMoved(object sender, PointerRoutedEventArgs args)
    {
        if (dragPointer is null)
        {
            var shape = HitHandle(args.GetCurrentPoint(SceneSurface).Position) switch
            {
                (0, 0) => Microsoft.UI.Input.InputSystemCursorShape.Arrow,
                (0, _) => Microsoft.UI.Input.InputSystemCursorShape.SizeNorthSouth,
                (_, 0) => Microsoft.UI.Input.InputSystemCursorShape.SizeWestEast,
                (1, 1) or (-1, -1) => Microsoft.UI.Input.InputSystemCursorShape.SizeNorthwestSoutheast,
                _ => Microsoft.UI.Input.InputSystemCursorShape.SizeNortheastSouthwest
            };
            if (currentCursor != shape)
            {
                currentCursor = shape;
                ProtectedCursor = Microsoft.UI.Input.InputSystemCursor.Create(shape);
            }
            return;
        }
        if (dragPointer != args.Pointer.PointerId || dragStart is not { } start || SelectedElement is not { } element) { return; }
        var point = args.GetCurrentPoint(SceneSurface).Position;
        var origin = start.Scene.Elements[start.Selection];
        double dx = point.X - dragOrigin.X;
        double dy = point.Y - dragOrigin.Y;
        if (!dragMoved && Math.Abs(dx) + Math.Abs(dy) < 5) { return; }
        dragMoved = true;
        var box = origin.Bounds(CanvasSize);
        int x = (int)Math.Round(dx), y = (int)Math.Round(dy);
        if (handle == default)
        {
            int left = Math.Clamp(box.X + x, 0, box.CanvasWidth - box.Width);
            int top = Math.Clamp(box.Y + y, 0, box.CanvasHeight - box.Height);
            int cx = (box.CanvasWidth - box.Width) / 2, cy = (box.CanvasHeight - box.Height) / 2;
            box = box with { X = Math.Abs(left - cx) < Grip / 2 ? cx : left, Y = Math.Abs(top - cy) < Grip / 2 ? cy : top };
        }
        else
        {
            int right = box.X + box.Width, bottom = box.Y + box.Height;
            int left = handle.X == -1 ? Math.Clamp(box.X + x, 0, right - 1) : box.X;
            int top = handle.Y == -1 ? Math.Clamp(box.Y + y, 0, bottom - 1) : box.Y;
            if (handle.X == 1) { right = Math.Clamp(right + x, left + 1, box.CanvasWidth); }
            if (handle.Y == 1) { bottom = Math.Clamp(bottom + y, top + 1, box.CanvasHeight); }
            box = box with { X = left, Y = top, Width = right - left, Height = bottom - top };
        }
        UpdateElement(element.WithBounds(box), recordUndo: false);
        args.Handled = true;
    }

    private void OnCanvasReleased(object sender, PointerRoutedEventArgs args)
    {
        if (dragPointer != args.Pointer.PointerId) { return; }
        FinishDrag();
        PreviewInput.ReleasePointerCapture(args.Pointer);
        args.Handled = true;
    }

    private void OnCanvasCaptureLost(object sender, PointerRoutedEventArgs args)
    {
        if (dragPointer == args.Pointer.PointerId) { FinishDrag(); }
    }

    private void FinishDrag()
    {
        if (dragStart is { } start && scene != start.Scene) { redo.Clear(); undo.Push(start); }
        dragMoved = false;
        RefreshElement();
        dragPointer = null;
        dragStart = null;
        RefreshEditorEnabled();
    }

    private void OnCanvasKeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (PreviewButton.IsChecked == true || SelectedElement is not { } element || saving || viewModel is not { CanEdit: true }) { return; }
        if (args.Key == VirtualKey.Escape && dragStart is { } start)
        {
            ChangeScene(start.Scene, start.Selection, recordUndo: false);
            FinishDrag();
            PreviewInput.ReleasePointerCaptures();
            args.Handled = true;
            return;
        }
        var (dx, dy) = args.Key switch
        {
            VirtualKey.Left => (-1, 0), VirtualKey.Right => (1, 0),
            VirtualKey.Up => (0, -1), VirtualKey.Down => (0, 1), _ => (0, 0)
        };
        if (dx == 0 && dy == 0) { return; }
        var box = element.Bounds(CanvasSize);
        int step = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift)
            .HasFlag(global::Windows.UI.Core.CoreVirtualKeyStates.Down) ? 10 : 1;
        UpdateElement(element.WithBounds(box with
        {
            X = Math.Clamp(box.X + dx * step, 0, box.CanvasWidth - box.Width),
            Y = Math.Clamp(box.Y + dy * step, 0, box.CanvasHeight - box.Height)
        }));
        args.Handled = true;
    }
}
