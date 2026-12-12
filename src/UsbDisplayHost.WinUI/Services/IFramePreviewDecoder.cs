using UsbDisplayHost.Core.Themes;

namespace UsbDisplayHost.WinUI.Services;

public interface IFramePreviewDecoder
{
    Task<object> DecodeAsync(EncodedFrame frame, CancellationToken cancellationToken);
}
