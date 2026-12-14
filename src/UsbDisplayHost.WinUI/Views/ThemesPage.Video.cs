using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UsbDisplayHost.Core.Operations;
using UsbDisplayHost.Core.Themes;

namespace UsbDisplayHost.WinUI.Views;

public sealed partial class ThemesPage
{
    private async void OnImportVideoClick(object sender, RoutedEventArgs args)
    {
        if (viewModel is not { CanEdit: true } model || editing || opening) { return; }
        ImportVideo.IsEnabled = false;
        LibraryStatus.Text = string.Empty;
        try
        {
            var video = await model.PickVideoAsync();
            if (video is null || editing || !IsLoaded) { return; }
            double seconds = video.Duration.TotalSeconds;
            double minimum = Math.Min(.2, seconds);
            var start = new NumberBox { Header = "起点（秒）", Minimum = 0, Maximum = seconds - minimum,
                Value = 0, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline };
            var length = new NumberBox { Header = $"时长（最多 {VideoLoop.MaximumSeconds} 秒）", Minimum = minimum,
                Maximum = Math.Min(VideoLoop.MaximumSeconds, seconds), SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline };
            length.Value = length.Maximum;
            var panel = new StackPanel { Spacing = 12, Children = { start, length } };
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot, RequestedTheme = ElementTheme.Dark, Title = "循环片段",
                PrimaryButtonText = "导入", CloseButtonText = "取消", Content = panel
            };
            start.ValueChanged += (_, _) =>
            {
                if (double.IsFinite(start.Value))
                {
                    length.Maximum = Math.Max(minimum, Math.Min(VideoLoop.MaximumSeconds, seconds - start.Value));
                    length.Value = Math.Min(length.Value, length.Maximum);
                }
                dialog.IsPrimaryButtonEnabled = double.IsFinite(start.Value) && double.IsFinite(length.Value);
            };
            length.ValueChanged += (_, _) =>
                dialog.IsPrimaryButtonEnabled = double.IsFinite(start.Value) && double.IsFinite(length.Value);
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) { return; }

            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(model.LifetimeToken);
            var bar = new ProgressBar { Minimum = 0, Maximum = 100 };
            var progress = new Progress<int>(value => bar.Value = value);
            var busy = new ContentDialog { XamlRoot = XamlRoot, RequestedTheme = ElementTheme.Dark,
                Title = "正在导入", Content = bar, CloseButtonText = "取消" };
            bool finished = false;
            busy.Closing += (_, _) => { if (!finished) { cancel.Cancel(); } };
            OperationResult<ImportedAsset> result;
            var from = TimeSpan.FromSeconds(start.Value);
            var duration = TimeSpan.FromSeconds(length.Value);
            if (from + duration > video.Duration) { duration = video.Duration - from; }
            var visible = busy.ShowAsync();
            try
            {
                result = await Task.Run(() => video.ImportAsync(from, duration, progress, cancel.Token), cancel.Token);
            }
            finally
            {
                finished = true;
                busy.Hide();
                await visible;
            }
            using var imported = (result as OperationResult<ImportedAsset>.Success)?.Value;
            if (cancel.IsCancellationRequested || !IsLoaded) { return; }
            if (imported is null) { LibraryStatus.Text = ResultText(result, "视频导入失败"); return; }
            var layer = ThemePresets.Element(ThemeElementKind.Image, 0, 0, 100) with { IsVideo = true };
            await OpenAsync(-1, new GalleryItem("循环视频",
                new ThemeContent.Scene(ThemeBackdrop.Solid, new(0, 0, 0), imported.AssetId, [layer]), null));
        }
        catch (OperationCanceledException) { }
        catch (Exception exception) when (exception is NotSupportedException or System.Text.Json.JsonException)
        {
            LibraryStatus.Text = "仅支持同目录含视频的 project.json，也可直接选择视频。";
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LibraryStatus.Text = Report(exception, "VideoImport", "无法导入，请换用较短的 MP4 片段");
        }
        finally { ImportVideo.IsEnabled = true; }
    }
}
