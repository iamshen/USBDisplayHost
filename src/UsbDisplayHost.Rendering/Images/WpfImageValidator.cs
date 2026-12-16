using System.IO;
using UsbDisplayHost.Core.Diagnostics;
using UsbDisplayHost.Core.Operations;
using UsbDisplayHost.Core.Themes;

namespace UsbDisplayHost.Rendering.Images;

public sealed class WpfImageValidator(IErrorReporter errorReporter) : IImageValidator
{
    private static readonly StaDecodeWorker Worker = new("UsbDisplayHost.ImageImport");
    private readonly SemaphoreSlim importGate = new(1, 1);

    public async Task<OperationResult<ImageInfo>> ValidateAsync(Stream source, CancellationToken cancellationToken)
    {
        bool entered = false;
        try
        {
            await importGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            entered = true;
            return await Worker.RunAsync<OperationResult<ImageInfo>>(() =>
            {
                return WpfImageLoader.Load(source, cancellationToken) switch
                {
                    OperationResult<DecodedImage>.Success image => new OperationResult<ImageInfo>.Success(image.Value.Info),
                    OperationResult<DecodedImage>.Failure failure => new OperationResult<ImageInfo>.Failure(failure.Error),
                    _ => new OperationResult<ImageInfo>.Cancelled()
                };
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new OperationResult<ImageInfo>.Cancelled();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return Failure(exception);
        }
        finally
        {
            if (entered) { importGate.Release(); }
        }
    }

    private OperationResult<ImageInfo> Failure(Exception exception)
    {
        var report = errorReporter.Report(exception, "ImageDecode");
        return new OperationResult<ImageInfo>.Failure(new AppError(report.ErrorId, "ImageDecodeFailed",
            "图片无法完整解码，未导入该素材", "请选择有效的 PNG/JPEG 图片后重试"));
    }
}
