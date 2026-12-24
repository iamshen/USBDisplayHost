using UsbDisplayHost.Core.Themes;

namespace UsbDisplayHost.WinUI.Views;

internal sealed record ThemePreset(string Name, int Category, ThemeContent.Scene Content);

internal static class ThemePresets
{
    private static readonly RgbColor White = new(244, 246, 248);
    private static readonly RgbColor Mint = new(73, 221, 164);
    private static readonly RgbColor Ink = new(39, 34, 59);
    private static readonly RgbColor Blue = new(49, 64, 224);
    private static readonly RgbColor Green = new(18, 72, 54);

    private static LayerBox H(int x, int y, int width, int height) => new(x, y, width, height, 1600, 600);
    private static LayerBox V(int x, int y, int width, int height) => new(x, y, width, height, 600, 1600);

    private static ThemeElement Layer(ThemeElementKind kind, int size, RgbColor color, LayerBox wide, LayerBox tall, string label = "") =>
        new(kind, 0, 0, size, color, label) { Landscape = wide, Portrait = tall };

    private static ThemePreset Info(string name, ThemeElementKind kind, RgbColor background, RgbColor color,
        ThemeBackdrop backdrop = ThemeBackdrop.Solid) =>
        new(name, 1, new ThemeContent.Scene(backdrop, background, null,
            [Layer(kind, 112, color, H(34, 16, 1532, 568), V(15, 85, 570, 1430), name)]).Upgrade());

    private static ThemePreset Overview()
    {
        static LayerBox Tall(int x, int y, int w, int h) => new(x, y, w, h, 1080, 1920);
        var accent = new RgbColor(103, 228, 201);
        return new("工作概览", 1, new ThemeContent.Scene(ThemeBackdrop.Overview, new(10, 17, 28), null,
        [
            Layer(ThemeElementKind.Clock, 112, White, OverviewLayout.Clock, Tall(60, 32, 370, 155)),
            Layer(ThemeElementKind.Date, 36, White, OverviewLayout.Date, Tall(660, 52, 355, 120)),
            Layer(ThemeElementKind.Weather, 84, White, OverviewLayout.Weather, Tall(60, 188, 960, 155))
                with { Binding = new("builtin.weather", "weather.now", ObjectId: "深圳") },
            Layer(ThemeElementKind.Quota, 42, accent, OverviewLayout.FirstQuota, Tall(90, 492, 900, 166))
                with { Binding = new("builtin.codex", "quota.snapshot", "Codex") },
            Layer(ThemeElementKind.Quota, 42, accent, OverviewLayout.SecondQuota, Tall(90, 685, 900, 435))
                with { Binding = new("builtin.antigravity", "quota.snapshot", "Antigravity") },
            Layer(ThemeElementKind.Tasks, 40, accent, OverviewLayout.Tasks, Tall(90, 1205, 900, 355))
                with { Binding = new("builtin.tasks", "tasks.today") },
            Layer(ThemeElementKind.CpuUsage, 42, new(131, 183, 255), OverviewLayout.Cpu, Tall(90, 1700, 900, 78)),
            Layer(ThemeElementKind.MemoryUsage, 42, accent, OverviewLayout.Memory, Tall(90, 1788, 900, 78))
        ]).Upgrade());
    }

    private static ThemePreset Workbench()
    {
        static ThemeElement Bound(ThemeElementKind kind, int size, RgbColor ink, LayerBox wide, LayerBox tall,
            string source, string account = "", string city = "") =>
            Layer(kind, size, ink, wide, tall) with { Binding = new(source, ComponentKey.ChannelFor(kind)!, account, ObjectId: city) };
        var mint = new RgbColor(103, 228, 201);
        var blue = new RgbColor(131, 183, 255);
        return new("工作概览 · 三列", 1, new ThemeContent.Scene(ThemeBackdrop.Workbench, new(10, 17, 28), null,
        [
            Layer(ThemeElementKind.Clock, 80, White, H(30, 3, 220, 100), V(24, 2, 244, 102)),
            Layer(ThemeElementKind.Date, 30, White, H(265, 12, 210, 82), V(356, 8, 222, 90)),
            Bound(ThemeElementKind.Custom, 43, mint, H(567, 6, 514, 92), V(30, 190, 540, 76), "builtin.network"),
            Bound(ThemeElementKind.Weather, 55, White, H(1088, 3, 482, 100), V(20, 97, 550, 90), "builtin.weather", city: "深圳"),
            Bound(ThemeElementKind.Quota, 38, mint, H(40, 174, 636, 100), V(32, 323, 536, 92), "builtin.codex", "Codex"),
            Bound(ThemeElementKind.Quota, 38, mint, H(40, 290, 636, 288), V(32, 430, 536, 260), "builtin.antigravity", "Antigravity"),
            Bound(ThemeElementKind.Tasks, 31, mint, H(740, 125, 416, 170), V(32, 734, 536, 184), "builtin.tasks"),
            Bound(ThemeElementKind.Agent, 28, mint, H(740, 332, 416, 242), V(32, 962, 536, 224), "builtin.activity"),
            Layer(ThemeElementKind.CpuUsage, 33, blue, H(1218, 183, 342, 60), V(32, 1268, 536, 52)),
            Layer(ThemeElementKind.MemoryUsage, 33, mint, H(1218, 244, 342, 60), V(32, 1320, 536, 52)),
            Bound(ThemeElementKind.Custom, 33, mint, H(1218, 305, 342, 122), V(32, 1372, 536, 104), "builtin.gpu"),
            Bound(ThemeElementKind.Sensor, 30, White, H(1218, 450, 342, 62), V(32, 1480, 536, 50), "builtin.acpi"),
            Bound(ThemeElementKind.Custom, 30, White, H(1218, 515, 342, 62), V(32, 1530, 536, 50), "builtin.disk")
        ]).Upgrade());
    }

    public static IReadOnlyList<ThemePreset> All { get; } =
    [
        Workbench(),
        Overview(),
        Info("AI 剩余额度", ThemeElementKind.Quota, new(12, 23, 35), new(107, 235, 207)),
        Info("智能体动态", ThemeElementKind.Agent, new(15, 23, 22), new(197, 247, 103)),
        Info("今日 Token 用量", ThemeElementKind.Usage, new(26, 19, 47), White),
        Info("今日待办", ThemeElementKind.Tasks, new(241, 238, 229), Blue),
        Info("城市天气", ThemeElementKind.Weather, new(71, 135, 248), White, ThemeBackdrop.Weather),
        Preset("主机与副屏温度", 1, ThemeBackdrop.Solid,
            Layer(ThemeElementKind.HostTemperature, 100, new(124, 235, 246), H(48, 164, 715, 290), V(30, 265, 540, 285)),
            Layer(ThemeElementKind.DeviceTemperature, 100, new(255, 172, 103), H(850, 164, 705, 290), V(30, 1020, 540, 285))),
        Info("跨平台粉丝", ThemeElementKind.Followers, new(19, 26, 48), new(141, 208, 255)),
        Info("视频播放趋势", ThemeElementKind.Video, new(19, 25, 32), new(92, 232, 205)),
        Info("构建进度", ThemeElementKind.Build, new(17, 21, 30), new(198, 248, 132)),
        Preset("弦光", 2, ThemeBackdrop.Ribbons,
            Layer(ThemeElementKind.Clock, 230, White, H(30, 112, 780, 305), V(48, 1110, 504, 235)),
            Layer(ThemeElementKind.Date, 45, White, H(65, 424, 710, 79), V(50, 1370, 500, 85))),
        Preset("朱砂活字", 2, ThemeBackdrop.Vermilion,
            Layer(ThemeElementKind.Clock, 356, new(42, 24, 11), H(110, 40, 1380, 510), V(30, 140, 540, 1280))),
        Preset("矩阵负载", 2, ThemeBackdrop.Terminal,
            Layer(ThemeElementKind.CpuUsage, 108, Mint, H(105, 60, 1390, 212), V(42, 250, 516, 295)),
            Layer(ThemeElementKind.MemoryUsage, 108, Mint, H(105, 310, 1390, 212), V(42, 945, 516, 295))),
        Preset("暮山", 2, ThemeBackdrop.Dusk,
            Layer(ThemeElementKind.Clock, 138, Ink, H(170, 54, 490, 195), V(72, 145, 456, 185)),
            Layer(ThemeElementKind.Date, 32, Ink, H(170, 238, 490, 65), V(72, 330, 456, 65))),
        Preset("纸白日历", 2, ThemeBackdrop.Paper,
            Layer(ThemeElementKind.Calendar, 36, Blue, H(906, 79, 610, 442), V(48, 840, 504, 510)),
            Layer(ThemeElementKind.Date, 120, Blue, H(84, 65, 745, 224), V(39, 127, 522, 275)),
            Layer(ThemeElementKind.Clock, 144, Ink, H(145, 295, 616, 238), V(39, 415, 522, 228))),
        Preset("像素巡游", 2, ThemeBackdrop.Pixels,
            Layer(ThemeElementKind.Clock, 194, new(198, 163, 255), H(42, 138, 788, 296), V(40, 125, 520, 540))),
        Preset("双环仪表", 2, ThemeBackdrop.Rings,
            Layer(ThemeElementKind.CpuUsage, 122, new(84, 220, 224), H(142, 48, 504, 504), V(52, 130, 496, 496)),
            Layer(ThemeElementKind.MemoryUsage, 122, new(231, 120, 166), H(932, 48, 504, 504), V(52, 964, 496, 496))),
        Preset("向阳", 2, ThemeBackdrop.Sunflower,
            Layer(ThemeElementKind.Clock, 200, Green, H(45, 122, 710, 281), V(30, 128, 540, 247)),
            Layer(ThemeElementKind.Date, 56, Green, H(85, 415, 630, 93), V(40, 389, 520, 118))),
        Preset("雨夜唱片店", 3, ThemeBackdrop.RainLoft),
        Preset("末班列车", 3, ThemeBackdrop.NightTrain),
        Preset("雪落灯街", 3, ThemeBackdrop.SnowLane),
        Preset("极光倒影", 3, ThemeBackdrop.AuroraLake),
        Preset("萤火之森", 3, ThemeBackdrop.FireflyBridge),
        Preset("赤月边境", 3, ThemeBackdrop.RedMoon),
        Preset("烟雨归舟", 3, ThemeBackdrop.InkRiver),
        Preset("橘子海", 3, ThemeBackdrop.SunsetSea),
        Preset("星鲸", 3, ThemeBackdrop.StarWhale)
    ];

    public static ThemeContent.Scene ToScene(ThemeContent content) => content switch
    {
        ThemeContent.Scene scene => scene,
        ThemeContent.Image { AssetId: { } id } image => new(ThemeBackdrop.Solid, image.Background, id,
            [Element(ThemeElementKind.Image, 0, 0, 100) with { Fit = image.Fit }]),
        ThemeContent.Image image => new(ThemeBackdrop.ClassicLandscape, image.Background, null, []),
        ThemeContent.Clock clock => new(ThemeBackdrop.Solid, clock.Background, null,
            [Element(ThemeElementKind.Clock, 340, 293, 360, clock.Foreground) with
                { ShowDate = clock.ShowDate, Use24HourClock = clock.Use24HourClock }]),
        ThemeContent.Dashboard dashboard => ToDashboard(dashboard),
        _ => throw new InvalidOperationException("主题类型未定义")
    };

    public static ThemeElement Element(ThemeElementKind kind, int x, int y, int fontSize, RgbColor? color = null) =>
        new ThemeElement(kind, x, y, fontSize, color ?? White, kind == ThemeElementKind.Text ? "文字" : "").MoveTo(x, y);

    private static ThemePreset Preset(string name, int category, ThemeBackdrop backdrop, params ThemeElement[] elements) =>
        new(name, category, new ThemeContent.Scene(backdrop, new(18, 20, 25), null, [.. elements]).Upgrade());

    private static ThemeContent.Scene ToDashboard(ThemeContent.Dashboard dashboard)
    {
        var elements = new List<ThemeElement>();
        foreach (var (enabled, kind) in new[]
        {
            (dashboard.ShowCpuUsage, ThemeElementKind.CpuUsage),
            (dashboard.ShowMemoryUsage, ThemeElementKind.MemoryUsage),
            (dashboard.ShowHostTemperature, ThemeElementKind.HostTemperature),
            (dashboard.ShowDeviceTemperature, ThemeElementKind.DeviceTemperature)
        })
        {
            if (enabled) { elements.Add(Element(kind, 280, 150 + elements.Count * 214, 84, dashboard.Foreground)); }
        }
        return new(ThemeBackdrop.Solid, dashboard.Background, null, [.. elements]);
    }
}
