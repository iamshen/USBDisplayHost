namespace UsbDisplayHost.WinUI.Services;

public interface IImagePicker
{
    Task<string?> PickVideoAsync(CancellationToken cancellationToken);
    Task<string?> PickImageAsync(CancellationToken cancellationToken);
}
