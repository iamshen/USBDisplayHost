using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using UsbDisplayHost.Core.Diagnostics;
using UsbDisplayHost.Core.Operations;
using UsbDisplayHost.Core.Themes;
using UsbDisplayHost.WinUI.ViewModels;
using UsbDisplayHost.Windows.Storage;
using Windows.Foundation;
using Windows.System;

namespace UsbDisplayHost.WinUI.Views;

public sealed partial class ThemesPage : UserControl
{
    private sealed record GalleryItem(string Name, ThemeContent Content, Guid? SavedId);
    private sealed record EditorUndo(ThemeContent.Scene Scene, int Selection);
    private static readonly IReadOnlyList<GalleryItem> Presets = ThemePresets.All
        .Select(preset => new GalleryItem(preset.Name, preset.Content, null)).ToArray();

    internal event Action<string>? CopySaved;
    private ThemePageViewModel? viewModel;
    private FileProfileStore? library;
    private IErrorReporter? reporter;
    private IReadOnlyList<GalleryItem> galleryItems = [];
    private readonly List<(Button Button, Border Image)> cards = [];
    private readonly Stack<EditorUndo> undo = new();
    private readonly Stack<EditorUndo> redo = new();
    private ThemeContent.Scene? scene;
    private ThemeContent.Scene? editorBaseline;
    private ThemeContent.Scene? requestedScene;
    private GalleryItem? openedItem;
    private int galleryIndex;
    private int elementIndex = -1;
    private int filter = 1;
    private int columnCount;
    private bool showLibrary;
    private bool editing;
    private bool pageVisible;
    private bool refreshing;
    private bool opening;
    private bool saving;
    private uint? dragPointer;
    private Point dragOrigin;
    private EditorUndo? dragStart;
    private bool dragMoved;

    public ThemesPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    internal void InitializeView(ThemePageViewModel model, FileProfileStore profiles, IErrorReporter errors)
    {
        viewModel = model;
        library = profiles;
        reporter = errors;
        DataContext = model;
        UpdatePreviewSize(model);
        if (IsLoaded) { model.PropertyChanged += OnModelChanged; }
        ShowPresets();
    }

    internal void SetPageVisible(bool visible)
    {
        pageVisible = visible;
        UpdatePreviewActivity();
        if (visible && viewModel is not null)
        {
            _ = viewModel.InitializeAsync();
            if (!editing) { QueueThumbnails(); }
        }
        else { thumbnailBatch?.Cancel(); }
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        if (viewModel is { } model)
        {
            model.PropertyChanged += OnModelChanged;
            UpdatePreviewSize(model);
            SynchronizeEditor(model.EditorContent);
        }
        UpdatePreviewActivity();
    }

    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        if (viewModel is null) { return; }
        thumbnailBatch?.Cancel();
        viewModel.PropertyChanged -= OnModelChanged;
        viewModel.SetPageVisible(false);
    }

    private void UpdatePreviewActivity() => viewModel?.SetPageVisible(pageVisible && editing && IsLoaded);

    private void OnModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (viewModel is not { } model) { return; }
        if (args.PropertyName == nameof(ThemePageViewModel.PreviewAspectRatio))
        {
            PreviewImage.Source = null;
            UpdatePreviewSize(model);
            RenderCards();
            RefreshElement();
        }
        if (args.PropertyName is nameof(ThemePageViewModel.EditorContent) or nameof(ThemePageViewModel.EditorStatus)
            or nameof(ThemePageViewModel.PreviewAspectRatio) or nameof(ThemePageViewModel.CanEdit))
        { ApplySceneButton.IsEnabled = !model.IsApplied(model.EditorContent); }
        if (args.PropertyName == nameof(ThemePageViewModel.EditorContent)) { SynchronizeEditor(model.EditorContent); }
        if (args.PropertyName == nameof(ThemePageViewModel.SelectedTemplatePreview)
            && model.SelectedTemplatePreview is ImageSource image)
        {
            PreviewImage.Source = image;
        }
        if (args.PropertyName == nameof(ThemePageViewModel.PreviewErrorText) && model.PreviewErrorText.Length > 0)
        {
            PreviewImage.Source = null;
        }
        if (args.PropertyName is nameof(ThemePageViewModel.EditorStatus) or nameof(ThemePageViewModel.CanEdit))
        { foreach (var refresh in cardRefresh) { refresh(); } }
        if (args.PropertyName == nameof(ThemePageViewModel.CanEdit)) { RefreshEditorEnabled(); }
    }

    private void UpdatePreviewSize(ThemePageViewModel model)
    {
        SceneSurface.Width = FrameSurface.Width = model.PreviewWidth;
        SceneSurface.Height = FrameSurface.Height = model.PreviewHeight;
        if (CanvasColumn.ActualWidth > 0) { SetZoom(zoom); }
        PortraitTab.IsChecked = !model.Landscape;
        LandscapeTab.IsChecked = model.Landscape;
        DirectionButton.Content = model.Landscape ? "横屏" : "竖屏";
        PreviewResolution.Text = $"{model.PreviewWidth} × {model.PreviewHeight}";
    }

    private bool SetEditorScene(ThemePageViewModel model, ThemeContent.Scene content)
    {
        requestedScene = content;
        try { return model.SetEditorContent(content) && model.EditorContent == content; }
        finally { requestedScene = null; }
    }

    private void SynchronizeEditor(ThemeContent content)
    {
        if (scene is null || content == scene || content == requestedScene) { return; }

        PreviewImage.Source = null;
        undo.Clear(); redo.Clear();
        dragPointer = null;
        dragStart = null;
        dragMoved = false;
        PreviewInput.ReleasePointerCaptures();
        var restored = content as ThemeContent.Scene;
        scene = editorBaseline = restored;
        EditStatus.Text = string.Empty;
        if (restored is null)
        {
            openedItem = null;
            SetEditorVisible(false);
            return;
        }

        openedItem = new GalleryItem("当前设备主题", restored, null);
        EditorTitle.Text = openedItem.Name;
        SelectElement(restored.Elements.IsEmpty ? -1 : 0, rebuild: true);
        RefreshEditorEnabled();
    }

    private void OnPresetTabClick(object sender, RoutedEventArgs args) => ShowPresets();

    private async void OnMineTabClick(object sender, RoutedEventArgs args) => await ShowMineAsync();

    private void OnFilterClick(object sender, RoutedEventArgs args)
    {
        if (sender is ToggleButton { Tag: string value } && int.TryParse(value, out int selected))
        {
            filter = selected;
            ShowPresets();
        }
    }

    private void ShowPresets()
    {
        showLibrary = false;
        LibraryStatus.Text = string.Empty;
        UpdateGallery(filter == 0 ? Presets : Presets.Where((_, index) => ThemePresets.All[index].Category == filter).ToArray());
    }

    private async Task ShowMineAsync(Guid? selectedId = null)
    {
        if (library is null) { return; }
        showLibrary = true;
        LibraryStatus.Text = "正在读取主题…";
        UpdateGallery([]);
        var result = await library.LoadThemesAsync(CancellationToken.None);
        if (!showLibrary || editing) { return; }
        if (result is OperationResult<SavedThemesResult>.Success loaded)
        {
            LibraryStatus.Text = loaded.Value.ReadWarning is not null ? "部分主题无法读取" : string.Empty;
            var items = loaded.Value.Themes.Select(theme => new GalleryItem(theme.Name, theme.Content, theme.Id)).ToList();
            if (viewModel is { EditorContent: var current } && current is not ThemeContent.Scene && current != ThemeContent.Default)
            {
                items.Insert(0, new GalleryItem("当前设备主题", current, null));
            }
            UpdateGallery(items, selectedId);
        }
        else
        {
            LibraryStatus.Text = ResultText(result, "主题读取未完成");
        }
    }

    private void UpdateGallery(IReadOnlyList<GalleryItem> items, Guid? selectedId = null)
    {
        galleryItems = items;
        galleryIndex = selectedId is { } id ? Math.Max(0, items.ToList().FindIndex(item => item.SavedId == id)) : 0;
        PresetTab.IsChecked = !showLibrary && filter == 1;
        FeaturedTab.IsChecked = !showLibrary && filter == 2;
        MineTab.IsChecked = showLibrary;
        MotionTab.IsChecked = !showLibrary && filter == 3;
        ImportVideo.Visibility = VisibleWhen(MotionTab.IsChecked == true);
        ExampleLabel.Visibility = VisibleWhen(!showLibrary && filter != 3);
        EmptyThemes.Visibility = VisibleWhen(showLibrary && items.Count == 0
            && string.IsNullOrEmpty(LibraryStatus.Text));
        RenderCards();
    }

    private void OnGallerySizeChanged(object sender, SizeChangedEventArgs args)
    {
        int columns = viewModel?.Landscape == true ? 3 : 5;
        if (columns != columnCount) { RenderCards(); }
        SizeCards();
    }

    private CancellationTokenSource? thumbnailBatch;
    private readonly Dictionary<(ThemeContent Content, SceneCanvas Canvas, long Data, long Minute, bool Example), ImageSource> thumbnails = [];

    private void QueueThumbnails()
    {
        thumbnailBatch?.Cancel();
        thumbnailBatch?.Dispose();
        thumbnailBatch = null;
        if (!pageVisible || editing) { return; }
        thumbnailBatch = new();
        _ = RefreshThumbnailsAsync(thumbnailBatch.Token);
    }

    private async Task RefreshThumbnailsAsync(CancellationToken token)
    {
        if (viewModel is not { } model) { return; }
        try
        {
            var canvas = new SceneCanvas(model.PreviewWidth, model.PreviewHeight);
            var live = new Dictionary<int, (ThemeContent.Scene Scene, string State)>();
            var components = ((App)Application.Current).Components;
            string State(ThemeContent.Scene scene) => string.Join("\u001e", scene.Elements
                .Where(e => e.Binding is not null)
                .Select(e =>
                {
                    var reading = components.Read(e.Binding, e.Kind == ThemeElementKind.Usage, e.QuotaPeriod);
                    return $"{reading.Stale}|{reading.Progress}|{string.Join(",", reading.Trend)}|{string.Join("\u001f", reading.Lines)}";
                }));

            for (int i = 0; i < cards.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var item = galleryItems[i];
                bool example = !showLibrary;
                if (showLibrary && item.Content is ThemeContent.Scene personal && personal.Elements.Any(e => e.Binding is not null))
                { live[i] = (personal, State(personal)); }
                long data = example ? 0 : ((App)Application.Current).Components.Version;
                var key = (item.Content, canvas, data, item.Content.IsDynamic ? DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60 : 0L, example);
                bool cacheable = item.Content.GetImageAssetId() is null && (example || !item.Content.IsDynamic);
                if (cacheable && thumbnails.TryGetValue(key, out var cached))
                {
                    cards[i].Image.Child = new Image { Source = cached, Stretch = Stretch.Uniform };
                    continue;
                }
                var result = await model.RenderThumbnailAsync(item.Content, canvas, example, token);
                token.ThrowIfCancellationRequested();
                if (result.Image is ImageSource source)
                {
                    if (cacheable)
                    {
                        if (thumbnails.Count >= 36) { thumbnails.Clear(); }
                        thumbnails[key] = source;
                    }
                    cards[i].Image.Child = new Image { Source = source, Stretch = Stretch.Uniform };
                }
                else if (result.Error is not null)
                {
                    cards[i].Image.Child = new TextBlock { Text = "预览失败", TextWrapping = TextWrapping.Wrap };
                }
            }
            while (live.Count > 0)
            {
                await Task.Delay(1000, token);
                foreach (int index in live.Keys.ToArray())
                {
                    token.ThrowIfCancellationRequested();
                    var previous = live[index];
                    string current = State(previous.Scene);
                    if (current == previous.State) { continue; }
                    var refreshed = await model.RenderThumbnailAsync(previous.Scene, canvas, false, token);
                    token.ThrowIfCancellationRequested();
                    if (refreshed.Image is ImageSource image)
                    { cards[index].Image.Child = new Image { Source = image, Stretch = Stretch.Uniform }; }
                    else if (refreshed.Error is not null)
                    { cards[index].Image.Child = new TextBlock { Text = "预览失败", TextWrapping = TextWrapping.Wrap }; }
                    else { continue; }
                    live[index] = (previous.Scene, current);
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        { LibraryStatus.Text = Report(exception, "GalleryPreview", "主题预览未完成"); }
    }

    private void RenderCards()
    {
        columnCount = viewModel?.Landscape == true ? 3 : 5;
        cards.Clear();
        cardRefresh.Clear();
        GalleryGrid.Children.Clear();
        GalleryGrid.ColumnDefinitions.Clear();
        GalleryGrid.RowDefinitions.Clear();
        for (int column = 0; column < columnCount; column++)
        {
            GalleryGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }
        for (int index = 0; index < galleryItems.Count; index++)
        {
            if (index % columnCount == 0) { GalleryGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); }
            var item = galleryItems[index];
            var image = new Border
            {
                Height = 160,
                Background = WorkspacePalette.GetBrush("WorkspacePreviewBrush"),
                CornerRadius = new CornerRadius(12),
                Child = new ProgressRing { IsActive = true }
            };
            int position = index;
            var button = new Button
            {
                Content = image, HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(0), BorderThickness = new Thickness(0),
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent)
            };
            AutomationProperties.SetName(button, item.Name);
            ToolTipService.SetToolTip(button, item.Name);
            var tile = new Grid { Children = { button } };
            bool over = false;
            var actions = new StackPanel
            {
                Orientation = columnCount == 3 ? Orientation.Horizontal : Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(8), Spacing = 6, Visibility = Visibility.Collapsed
            };
            var edit = CardAction("\uE70F", $"编辑{item.Name}");
            var apply = CardAction("\uE73E", $"应用{item.Name}");
            var marker = new Border
            {
                Background = WorkspacePalette.GetBrush("WorkspaceActionBrush"), CornerRadius = new CornerRadius(14),
                Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(8),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock { Text = "已应用", Foreground = WorkspacePalette.GetBrush("WorkspaceOnActionBrush") }
            };
            actions.Children.Add(edit);
            actions.Children.Add(apply);
            tile.Children.Add(actions);
            tile.Children.Add(marker);
            void Refresh()
            {
                bool applied = viewModel?.IsApplied(item.Content) == true;
                marker.Visibility = VisibleWhen(applied);
                apply.Visibility = VisibleWhen(!applied);
                apply.IsEnabled = viewModel?.ApplyCommand.CanExecute(null) == true;
                actions.Visibility = VisibleWhen(over || button.FocusState != FocusState.Unfocused
                    || edit.FocusState != FocusState.Unfocused || apply.FocusState != FocusState.Unfocused);
            }
            button.Click += async (_, _) => await OpenAsync(position);
            edit.Click += async (_, _) => await OpenAsync(position);
            apply.Click += async (_, _) => await ApplyCardAsync(item, position);
            tile.PointerEntered += (_, _) => { over = true; Refresh(); };
            tile.PointerExited += (_, _) => { over = false; Refresh(); };
            tile.GotFocus += (_, _) => Refresh();
            tile.LostFocus += (_, _) => DispatcherQueue.TryEnqueue(() => Refresh());
            Refresh();
            Grid.SetColumn(tile, index % columnCount);
            Grid.SetRow(tile, index / columnCount);
            GalleryGrid.Children.Add(tile);
            cards.Add((button, image));
            cardRefresh.Add(Refresh);
        }
        SizeCards();
        QueueThumbnails();
    }

    private void SizeCards()
    {
        if (GalleryGrid.ActualWidth <= 0) { return; }
        double width = (GalleryGrid.ActualWidth - (columnCount - 1) * GalleryGrid.ColumnSpacing) / columnCount;
        foreach (var card in cards) { card.Image.Height = Math.Max(64, width / (viewModel?.PreviewAspectRatio ?? 1)); }
    }

    private readonly List<Action> cardRefresh = [];

    private static Button CardAction(string glyph, string name)
    {
        var button = new Button { Width = 36, Height = 36, MinWidth = 0, Padding = new Thickness(0),
            CornerRadius = new CornerRadius(18), Background = WorkspacePalette.GetBrush("WorkspaceInsetBrush"),
            Content = new FontIcon { Glyph = glyph, FontSize = 16 } };
        AutomationProperties.SetName(button, name);
        ToolTipService.SetToolTip(button, name);
        return button;
    }

    private async Task ApplyCardAsync(GalleryItem item, int position)
    {
        if (viewModel is not { } model || !model.ApplyCommand.CanExecute(null) || model.IsApplied(item.Content)) { return; }
        if (item.Content is ThemeContent.Scene { Elements: [{ Kind: ThemeElementKind.Weather } weather] }
            && (weather.Binding is null || weather.Binding is { Source: "builtin.weather" } key
                && !((App)Application.Current).Sources.Enabled(key.Channel).Contains(key)))
        {
            await OpenAsync(position);
            if (editing && openedItem == item && SelectedElement?.Kind == ThemeElementKind.Weather)
            { await ChooseSourceAsync(); }
            return;
        }
        if (!model.SetEditorContent(item.Content)) { LibraryStatus.Text = model.ErrorText; return; }
        model.MarkLocallySaved(item.Content);
        await model.ApplyCommand.ExecuteAsync(null);
        LibraryStatus.Text = model.HasApplicationSave ? model.ApplicationText : string.Empty;
        foreach (var refresh in cardRefresh) { refresh(); }
    }

    private async void OnNewClick(object sender, RoutedEventArgs args)
    {
        var blank = new GalleryItem("未命名", new ThemeContent.Scene(ThemeBackdrop.Solid, new(23, 25, 29), null, []), null);
        await OpenAsync(-1, blank);
    }

    private async Task OpenAsync(int index, GalleryItem? created = null)
    {
        if (opening || editing || created is null && (index < 0 || index >= galleryItems.Count) || viewModel is not { CanEdit: true } model) { return; }
        opening = true;
        try
        {
            galleryIndex = index;
            var item = created ?? galleryItems[index];
            if (created is null && openedItem == item && scene is not null)
            {
                SetEditorVisible(true);
                return;
            }
            if (scene is not null && scene != editorBaseline && model.HasUnsavedExitEdits)
            {
                var dialog = new ContentDialog { XamlRoot = XamlRoot, RequestedTheme = ElementTheme.Dark, Title = "当前主题尚未保存",
                    Content = "打开另一款主题会放弃当前编辑。", PrimaryButtonText = "放弃并打开", CloseButtonText = "取消",
                    DefaultButton = ContentDialogButton.Close };
                if (await dialog.ShowAsync() != ContentDialogResult.Primary) { return; }
            }
            var next = ThemePresets.ToScene(item.Content).Upgrade();
            PreviewImage.Source = null;
            if (!SetEditorScene(model, next)) { LibraryStatus.Text = model.ErrorText; return; }
            scene = next;
            bool importedVideo = created is not null && next.HasVideo;
            editorBaseline = importedVideo ? new ThemeContent.Scene(ThemeBackdrop.Solid, new(0, 0, 0), null, []) : next;
            openedItem = item;
            if (!importedVideo) { model.MarkLocallySaved(next); }
            undo.Clear(); redo.Clear();
            EditStatus.Text = "";
            EditorTitle.Text = item.Name;
            SelectElement(next.Elements.IsEmpty ? -1 : 0, rebuild: true);
            SetEditorVisible(true);
            if (next.Backdrop is ThemeBackdrop.Overview or ThemeBackdrop.Workbench && item.SavedId is null)
            {
                var sources = ((App)Application.Current).Sources;
                var bindings = next.Elements.Select(e => e.Binding).OfType<ComponentKey>().Distinct().ToArray();
                var keys = bindings
                    .Where(k => !sources.Enabled(k.Channel).Contains(k)).ToArray();
                if (keys.Length > 0)
                {
                    var preferences = ((App)Application.Current).OverviewPreferences;
                    var prompt = new ContentDialog
                    {
                        XamlRoot = XamlRoot, RequestedTheme = ElementTheme.Dark, Title = "启用工作概览数据？",
                        Content = (next.Backdrop == ThemeBackdrop.Workbench
                            ? "查询 Codex 和 Antigravity 额度、深圳天气和主机指标，读取今日待办和本机智能体活动。副屏会显示会话标题和待办内容。"
                            : "使用本机登录状态查询 Codex 和 Antigravity 额度，向 Open-Meteo 查询深圳天气，读取文档中的今日待办.md。")
                            + (preferences is null ? "仅本次运行有效。" : "记住后每次正常启动都会刷新，可在组件数据源中停用。"),
                        PrimaryButtonText = preferences is null ? "启用" : "启用并记住",
                        SecondaryButtonText = preferences is null ? "" : "仅本次", CloseButtonText = "分别设置", DefaultButton = ContentDialogButton.Close
                    };
                    var explanation = prompt.Content;
                    prompt.PrimaryButtonClick += (_, args) =>
                    {
                        try { preferences?.Remember(bindings); }
                        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
                        {
                            args.Cancel = true;
                            prompt.Content = $"{explanation}\n\n无法保存授权，请检查数据目录的写入权限后重试，或选择“仅本次”。";
                            prompt.PrimaryButtonText = "重试保存";
                        }
                    };
                    var choice = await prompt.ShowAsync();
                    if (choice is ContentDialogResult.Primary or ContentDialogResult.Secondary)
                    { foreach (var key in keys) { sources.Enable(key); } }
                }
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LibraryStatus.Text = Report(exception, "ThemeLibraryOpen", "主题打开未完成");
        }
        finally { opening = false; }
    }

    private void SetEditorVisible(bool visible)
    {
        editing = visible;
        if (visible && viewModel is { } model) { ApplySceneButton.IsEnabled = !model.IsApplied(model.EditorContent); }
        if (visible) { thumbnailBatch?.Cancel(); }
        else
        {
            PreviewButton.IsChecked = false;
            OnPreviewClick(PreviewButton, new RoutedEventArgs());
            if (!showLibrary) { QueueThumbnails(); }
        }
        Editor.Visibility = VisibleWhen(visible);
        Gallery.Visibility = VisibleWhen(!visible);
        UpdatePreviewActivity();
        RefreshEditorEnabled();
        if (visible) { PreviewInput.Focus(FocusState.Programmatic); }
    }

    private async void OnBackClick(object sender, RoutedEventArgs args)
    {
        if (saving || viewModel is not { CanEdit: true } model) { return; }
        if (scene != editorBaseline && model.HasUnsavedExitEdits)
        {
            await SaveCopyAsync(true);
            return;
        }
        await ReturnToLibraryAsync();
    }

    private async Task ReturnToLibraryAsync()
    {
        SetEditorVisible(false);
        if (showLibrary) { await ShowMineAsync(openedItem?.SavedId); }
        if (galleryIndex >= 0 && galleryIndex < cards.Count) { cards[galleryIndex].Button.Focus(FocusState.Programmatic); }
        else { MineTab.Focus(FocusState.Programmatic); }
    }

    private async void OnSaveClick(object sender, RoutedEventArgs args) => await SaveCopyAsync(false);

    private async Task SaveCopyAsync(bool leaving)
    {
        if (saving || scene is not { } content || openedItem is not { } item || library is null
            || viewModel is not { CanEdit: true } model) { return; }
        saving = true;
        model.IsBusy = true;
        try
        {
            var input = new TextBox { Header = "副本名称", MaxLength = FileProfileStore.MaximumThemeNameLength,
                Text = item.SavedId.HasValue ? item.Name : $"我的{item.Name}" };
            var warning = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = WorkspacePalette.GetBrush("WorkspaceErrorBrush") };
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot, RequestedTheme = ElementTheme.Dark,
                Title = leaving ? "保存更改后返回主题库？" : "保存副本",
                Content = new StackPanel { Spacing = 12, Children = { input, warning } },
                PrimaryButtonText = leaving ? "保存并返回" : "保存",
                SecondaryButtonText = leaving ? "放弃更改" : "",
                CloseButtonText = leaving ? "继续编辑" : "取消",
                DefaultButton = ContentDialogButton.Primary
            };
            Guid? replace = null;
            Guid copyId = Guid.NewGuid();
            input.TextChanged += (_, _) =>
            {
                dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(input.Text);
                replace = null;
                warning.Text = "";
                dialog.PrimaryButtonText = leaving ? "保存并返回" : "保存";
            };
            dialog.PrimaryButtonClick += async (_, args) =>
            {
                var deferral = args.GetDeferral();
                args.Cancel = true;
                input.IsEnabled = false;
                try
                {
                    string name = input.Text.Trim();
                    var loaded = await library.LoadThemesAsync(CancellationToken.None);
                    if (loaded is not OperationResult<SavedThemesResult>.Success existing)
                    { warning.Text = ResultText(loaded, "主题库读取失败"); return; }
                    var matches = existing.Value.Themes.Where(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (matches.Count > 1) { warning.Text = "有多个同名副本，请换一个名称。"; return; }
                    if (matches.Count == 1 && matches[0].Id != replace)
                    {
                        replace = matches[0].Id;
                        warning.Text = "已有同名副本，请改名或确认替换。";
                        dialog.PrimaryButtonText = leaving ? "替换并返回" : "替换";
                        return;
                    }
                    Guid id = matches.Count == 1 ? matches[0].Id : copyId;
                    var result = await library.SaveThemeAsync(new SavedTheme(id, name, content), CancellationToken.None);
                    if (result is not OperationResult<Unit>.Success)
                    { warning.Text = ResultText(result, "副本保存未完成"); return; }
                    model.MarkLocallySaved(content);
                    openedItem = new GalleryItem(name, content, id);
                    editorBaseline = content;
                    EditorTitle.Text = name;
                    EditStatus.Text = string.Empty;
                    CopySaved?.Invoke("已保存");
                    args.Cancel = false;
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                { warning.Text = Report(exception, "ThemeLibrarySave", "副本保存未完成"); }
                finally
                {
                    input.IsEnabled = true;
                    if (args.Cancel) { input.Focus(FocusState.Programmatic); }
                    deferral.Complete();
                }
            };
            var result = await dialog.ShowAsync();
            model.IsBusy = false;
            if (result == ContentDialogResult.Secondary && editorBaseline is { } original)
            {
                if (!SetEditorScene(model, original)) { return; }
                scene = original;
                model.MarkLocallySaved(original);
                undo.Clear();
                redo.Clear();
                SelectElement(original.Elements.IsEmpty ? -1 : 0, true);
            }
            if (leaving && result != ContentDialogResult.None) { await ReturnToLibraryAsync(); }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        { EditStatus.Text = Report(exception, "ThemeLibrarySave", "主题保存未完成"); }
        finally
        {
            saving = false;
            model.IsBusy = false;
            RefreshEditorEnabled();
        }
    }

    private static string ResultText<T>(OperationResult<T> result, string fallback) =>
        result is OperationResult<T>.Unknown ? "操作结果待确认" : fallback;

    private string Report(Exception exception, string operation, string reason)
    {
        reporter!.Report(exception, operation);
        return reason;
    }

    private void OnDirectionClick(object sender, RoutedEventArgs args)
    {
        if (viewModel is not { } model || dragPointer is not null) { return; }
        model.SelectDirection(ReferenceEquals(sender, DirectionButton) ? !model.Landscape : ReferenceEquals(sender, LandscapeTab));
        UpdatePreviewSize(model);
    }

    private void OnPreviewClick(object sender, RoutedEventArgs args)
    {
        bool previewing = PreviewButton.IsChecked == true;
        SelectionOverlay.Visibility = LayerPanel.Visibility = PropertyColumn.Visibility = VisibleWhen(!previewing);
        PreviewInput.IsHitTestVisible = !previewing;
        Grid.SetColumn(CanvasColumn, previewing ? 0 : 1);
        Grid.SetColumnSpan(CanvasColumn, previewing ? 3 : 1);
    }

    private static Visibility VisibleWhen(bool value) => value ? Visibility.Visible : Visibility.Collapsed;
}
