namespace UsbDisplayHost.Core.Themes;

public static class OverviewLayout
{
    public static bool IsWide(int width, int height) => (long)width * 3 == (long)height * 8;

    public static readonly LayerBox Clock = new(66, 34, 325, 160, 1920, 1080);
    public static readonly LayerBox Date = new(405, 54, 320, 120, 1920, 1080);
    public static readonly LayerBox Weather = new(1190, 32, 662, 164, 1920, 1080);
    public static readonly LayerBox FirstQuota = new(110, 354, 950, 165, 1920, 1080);
    public static readonly LayerBox SecondQuota = new(110, 558, 950, 435, 1920, 1080);
    public static readonly LayerBox Tasks = new(1188, 250, 624, 395, 1920, 1080);
    public static readonly LayerBox Cpu = new(1188, 817, 624, 82, 1920, 1080);
    public static readonly LayerBox Memory = new(1188, 909, 624, 82, 1920, 1080);

    // 仅重排仍使用预设坐标的图层，兼容已保存副本，保留手动移动和缩放。
    private static readonly Dictionary<LayerBox, LayerBox> WideBoxes = new()
    {
        [Clock] = new(28, 3, 246, 102, 1600, 600),
        [Date] = new(299, 7, 300, 94, 1600, 600),
        [Weather] = new(1000, 2, 566, 104, 1600, 600),
        [FirstQuota] = new(42, 161, 888, 99, 1600, 600),
        [SecondQuota] = new(42, 272, 888, 304, 1600, 600),
        [Tasks] = new(998, 120, 560, 246, 1600, 600),
        [Cpu] = new(998, 446, 560, 62, 1600, 600),
        [Memory] = new(998, 514, 560, 62, 1600, 600),
    };

    internal static LayerBox Adapt(LayerBox box, SceneCanvas canvas) =>
        IsWide(canvas.Width, canvas.Height) && WideBoxes.TryGetValue(box, out var wide) ? wide : box;
}
