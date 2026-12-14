using System.Collections.Immutable;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using UsbDisplayHost.Core.Configuration;
using UsbDisplayHost.Core.Diagnostics;
using UsbDisplayHost.Core.Operations;
using UsbDisplayHost.Core.Themes;
using UsbDisplayHost.Core.Transport;
using UsbDisplayHost.Rendering.Encoding;
using UsbDisplayHost.Rendering.Images;
using UsbDisplayHost.Rendering.Scenes;
using UsbDisplayHost.Rendering.Scheduling;

namespace UsbDisplayHost.Rendering;

public sealed class WpfFrameRenderer : IFrameRenderer
{
    private readonly IAssetStore assets;
    private readonly Dictionary<FramePurpose, (string Id, long Start)> playback = [];

    private TimeSpan PlaybackTime(FramePurpose purpose, string id)
    {
        if (!playback.TryGetValue(purpose, out var current) || current.Id != id)
        {
            playback[purpose] = (id, timeProvider.GetTimestamp());
            return TimeSpan.Zero;
        }
        return timeProvider.GetElapsedTime(current.Start);
    }
    private readonly TimeProvider timeProvider;
    private readonly ScenePainter painter;
    private readonly LatestRenderScheduler scheduler;

    public WpfFrameRenderer(IAssetStore assets, TimeProvider timeProvider, IErrorReporter errorReporter, ComponentData? components = null)
    {
        this.assets = assets;
        this.timeProvider = timeProvider;
        painter = new ScenePainter(timeProvider, components);
        scheduler = new LatestRenderScheduler(Render, errorReporter);
    }

    public Task<OperationResult<EncodedFrame>> RenderAsync(RenderRequest request, CancellationToken cancellationToken) =>
        scheduler.Enqueue(request, cancellationToken);

    private OperationResult<EncodedFrame> Render(RenderRequest request, CancellationToken cancellationToken)
    {
        if (request.Width <= 0 || request.Height <= 0 || (long)request.Width * request.Height > ImageInputInspector.MaximumPixels
            || request.MaximumFrameBytes is < 1 or > 1_048_576 || request.FrameNumber < 0
            || request.Context.ContentRevision < 0 || request.Context.OperationId == Guid.Empty
            || (request.Purpose == FramePurpose.Active && (request.Context.DeviceKey is null
                || request.Context.SessionGeneration <= 0 || !Ad102V2SourceProtocol.SupportsThemeSize(request.Width, request.Height))))
        {
            return Invalid("渲染尺寸、限额或会话信息无效");
        }
        if (ThemeValidation.Validate(request.Content) is OperationResult<Unit>.Failure invalid)
        {
            return new OperationResult<EncodedFrame>.Failure(invalid.Error);
        }

        BitmapSource? image = null;
        if (request.Content.GetImageAssetId() is { } assetId)
        {
            // 等待只发生在专用 STA 工作线程，不占用管理窗口 Dispatcher。
            var sourceResult = assets.OpenReadAsync(assetId, cancellationToken).GetAwaiter().GetResult();
            if (sourceResult is OperationResult<Stream>.Failure missing)
            {
                return new OperationResult<EncodedFrame>.Failure(missing.Error);
            }
            if (sourceResult is OperationResult<Stream>.Unknown unknown)
            {
                return new OperationResult<EncodedFrame>.Failure(unknown.Error);
            }
            if (sourceResult is not OperationResult<Stream>.Success source) { return new OperationResult<EncodedFrame>.Cancelled(); }
            using (source.Value)
            {
                using var frame = request.Content.HasVideo
                    ? VideoLoop.ReadFrame(source.Value, PlaybackTime(request.Purpose, assetId)) : null;
                var decoded = WpfImageLoader.Load(frame ?? source.Value, cancellationToken);
                if (decoded is OperationResult<DecodedImage>.Failure failure)
                {
                    return new OperationResult<EncodedFrame>.Failure(failure.Error);
                }
                image = ((OperationResult<DecodedImage>.Success)decoded).Value.Pixels;
            }
        }

        var canvas = SceneCanvas.FromPanel(request.Width, request.Height, request.Settings.Rotation);
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            Matrix rotation = request.Settings.Rotation switch
            {
                DisplayRotation.Degrees0 => Matrix.Identity,
                DisplayRotation.Degrees90 => new Matrix(0, 1, -1, 0, request.Width, 0),
                DisplayRotation.Degrees180 => new Matrix(-1, 0, 0, -1, request.Width, request.Height),
                DisplayRotation.Degrees270 => new Matrix(0, -1, 1, 0, 0, request.Height),
                _ => throw new InvalidDataException("Invalid display rotation.")
            };
            drawing.PushTransform(new MatrixTransform(rotation));
            painter.Paint(drawing, request, canvas.Width, canvas.Height, image);
            drawing.Pop();
        }
        cancellationToken.ThrowIfCancellationRequested();
        var bitmap = new RenderTargetBitmap(request.Width, request.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        foreach (int quality in request.Settings.GetEncodingQualities())
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var output = new LimitedEncodingStream(request.MaximumFrameBytes, cancellationToken);
            var encoder = new JpegBitmapEncoder { QualityLevel = quality };
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            try { encoder.Save(output); }
            catch (Exception exception) when (exception is not OutOfMemoryException && cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellationToken);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException && output.HasExceededLimit) { continue; }

            cancellationToken.ThrowIfCancellationRequested();
            // WIC 可能在流拒绝超限写入后正常返回，仍应继续尝试较低画质。
            if (output.HasExceededLimit) { continue; }
            return new OperationResult<EncodedFrame>.Success(new EncodedFrame(
                ImmutableArray.CreateRange(output.ToArray()), request.Width, request.Height,
                timeProvider.GetTimestamp(), request.Context, request.FrameNumber, request.Purpose) { Rotation = request.Settings.Rotation });
        }
        return Invalid("所有画质尝试均超过设备帧长限制，请调整图片或主题内容");
    }

    private static OperationResult<EncodedFrame> Invalid(string reason) =>
        new OperationResult<EncodedFrame>.Failure(AppError.Create("InvalidRenderInput", reason, "请检查内容和设备配置后重试"));

    public ValueTask DisposeAsync() => scheduler.DisposeAsync();
}
