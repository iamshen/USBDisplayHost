using Microsoft.UI.Xaml.Media.Imaging;
using UsbDisplayHost.Core.Themes;
using UsbDisplayHost.Core.Configuration;
using Windows.Graphics.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;

namespace UsbDisplayHost.WinUI.Services;

internal sealed class WinUiFramePreviewDecoder(IUiDispatcher dispatcher) : IFramePreviewDecoder
{
    public async Task<object> DecodeAsync(EncodedFrame frame, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (dispatcher.HasThreadAccess) { return await ReadAsync(frame, cancellationToken); }
        var completion = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        if (!dispatcher.TryEnqueue(() => _ = ReadOnUiAsync(), background: true))
        {
            throw new InvalidOperationException("界面线程已停止接收画面预览");
        }
        return await completion.Task.ConfigureAwait(false);

        async Task ReadOnUiAsync()
        {
            try { completion.TrySetResult(await ReadAsync(frame, cancellationToken)); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            { completion.TrySetCanceled(cancellationToken); }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            { completion.TrySetException(exception); }
        }
    }

    private static async Task<object> ReadAsync(EncodedFrame frame, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var bytes = new MemoryStream(frame.Jpeg.ToArray(), writable: false);
        using var source = bytes.AsRandomAccessStream();
        if (frame.Purpose == FramePurpose.Active)
        {
            var decoder = await BitmapDecoder.CreateAsync(source).AsTask(cancellationToken);
            var canvas = SceneCanvas.FromPanel(frame.Width, frame.Height, frame.Rotation);
            var scale = Math.Min(1, (canvas.Width > canvas.Height ? 1600.0 : 960.0) / Math.Max(canvas.Width, canvas.Height));
            uint width = (uint)Math.Max(1, Math.Round(frame.Width * scale));
            uint height = (uint)Math.Max(1, Math.Round(frame.Height * scale));
            // 设备帧已转为面板物理方向。仅在主机解码时执行逆变换。
            var transform = new BitmapTransform
            {
                ScaledWidth = width,
                ScaledHeight = height,
                Rotation = frame.Rotation switch
                {
                    DisplayRotation.Degrees90 => BitmapRotation.Clockwise270Degrees,
                    DisplayRotation.Degrees180 => BitmapRotation.Clockwise180Degrees,
                    DisplayRotation.Degrees270 => BitmapRotation.Clockwise90Degrees,
                    _ => BitmapRotation.None
                }
            };
            var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore,
                transform, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage)
                .AsTask(cancellationToken);
            var size = SceneCanvas.FromPanel((int)width, (int)height, frame.Rotation);
            var bitmap = new WriteableBitmap(size.Width, size.Height);
            using var buffer = bitmap.PixelBuffer.AsStream();
            buffer.Write(pixels.DetachPixelData());
            bitmap.Invalidate();
            return bitmap;
        }
        var image = new BitmapImage { DecodePixelWidth = Math.Min(frame.Width, 576) };
        await image.SetSourceAsync(source).AsTask(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return image;
    }
}
