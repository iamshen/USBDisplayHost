namespace UsbDisplayHost.WinUI.Services;

public interface IImagePicker
{
    Task<string?> PickImageAsync(CancellationToken cancellationToken);
}
