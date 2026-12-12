namespace UsbDisplayHost.WinUI.Services;

public interface IExportDestinationPicker
{
    Task<string?> PickAsync(CancellationToken cancellationToken);
}
