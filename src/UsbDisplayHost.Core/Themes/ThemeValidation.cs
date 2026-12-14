using UsbDisplayHost.Core.Operations;

namespace UsbDisplayHost.Core.Themes;

public static class ThemeValidation
{
    public static OperationResult<Unit> Validate(ThemeContent content) => content switch
    {
        ThemeContent.Image image when !Enum.IsDefined(image.Fit) => Invalid("图片适配方式无效"),
        ThemeContent.Image image when !ValidAsset(image.AssetId) => Invalid("图片素材标识无效"),
        ThemeContent.Image => new OperationResult<Unit>.Success(default),
        ThemeContent.Clock => new OperationResult<Unit>.Success(default),
        ThemeContent.Dashboard dashboard when !dashboard.ShowCpuUsage && !dashboard.ShowMemoryUsage
            && !dashboard.ShowHostTemperature && !dashboard.ShowDeviceTemperature => Invalid("请至少选择一项仪表盘指标"),
        ThemeContent.Dashboard => new OperationResult<Unit>.Success(default),
        ThemeContent.Scene scene => ValidateScene(scene),
        _ => Invalid("主题内容无效")
    };

    private static OperationResult<Unit> ValidateScene(ThemeContent.Scene scene)
    {
        if (!Enum.IsDefined(scene.Backdrop) || !ValidAsset(scene.AssetId) || scene.Elements.IsDefault
            || scene.Elements.Length > ThemeElement.MaximumCount
            || scene.Elements.Any(element => element is null || !Enum.IsDefined(element.Kind)
                || element.IsVideo && element.Kind != ThemeElementKind.Image
                || !Enum.IsDefined(element.Fit) || element.FontSize is < ThemeElement.MinimumFontSize or > ThemeElement.MaximumFontSize
                || element.Text is null || element.Text.Length > ThemeElement.MaximumTextLength
                || element.QuotaPeriod is { } period && (element.Kind != ThemeElementKind.Quota || !ComponentKey.ValidAlias(period))
                || element.Binding is { } binding && (!binding.IsValid() || binding.Channel != ComponentKey.ChannelFor(element.Kind))
                || element.BackgroundTransparency is < 0 or > 100
                || element.Landscape is { } wide && (!wide.Fits() || wide.CanvasWidth <= wide.CanvasHeight)
                || element.Portrait is { } tall && (!tall.Fits() || tall.CanvasWidth >= tall.CanvasHeight)
                || element != element.MoveTo(element.X, element.Y))
            || scene.Elements.Where(element => element.Id != Guid.Empty).GroupBy(element => element.Id).Any(group => group.Count() > 1))
        {
            return Invalid("元素位置、字号或内容无效");
        }
        if (scene.Elements.Any(element => element.Kind == ThemeElementKind.Image) != (scene.AssetId is not null)
            || scene.HasVideo && scene.Elements.Any(e => e.Kind == ThemeElementKind.Image && !e.IsVideo))
        {
            return Invalid("图片元素与素材不匹配");
        }
        return new OperationResult<Unit>.Success(default);
    }

    private static bool ValidAsset(string? id) => id is null || id.Length == 32 && id.All(char.IsAsciiHexDigit);

    private static OperationResult<Unit> Invalid(string reason) =>
        new OperationResult<Unit>.Failure(AppError.Create("InvalidTheme", reason, "请检查主题字段后重试"));
}
