using System.Globalization;
using System.Windows;
using System.Windows.Media;
using UsbDisplayHost.Core.Telemetry;
using UsbDisplayHost.Core.Themes;
using UsbDisplayHost.Core.Transport;

namespace UsbDisplayHost.Rendering.Scenes;

internal sealed partial class ScenePainter
{
    private static readonly Brush OverviewWhite = OverviewBrush(241, 246, 252);
    private static readonly Brush OverviewSecondary = OverviewBrush(161, 179, 201);
    private static readonly Brush OverviewAmber = OverviewBrush(255, 197, 116);
    private static readonly Brush OverviewTrack = OverviewBrush(40, 57, 77);

    private static Brush OverviewBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static void OverviewText(DrawingContext dc, string value, double x, double y, double size,
        double limit, Brush color, bool right = false, bool bold = false)
    {
        if (value.Length == 0) { return; }
        var text = FittedText(value, color, size, limit, bold ? FontWeights.SemiBold : FontWeights.Normal);
        dc.DrawText(text, new Point(right ? x - text.Width : x, y - text.Height / 2));
    }

    private static void OverviewBar(DrawingContext dc, double x, double y, double width, double height, double pct, Brush color)
    {
        double r = height / 2;
        dc.DrawRoundedRectangle(OverviewTrack, null, new Rect(x, y - r, width, height), r, r);
        if (pct > 0)
        { dc.DrawRoundedRectangle(color, null, new Rect(x, y - r, width * Math.Min(1, pct / 100), height), r, r); }
    }

    private static void DrawOverviewPanels(DrawingContext dc, Rect bounds)
    {
        bool tall = bounds.Height > bounds.Width;
        var canvas = new SceneCanvas((int)bounds.Width, (int)bounds.Height);
        if (OverviewLayout.IsWide(canvas.Width, canvas.Height))
        {
            double scale = bounds.Width / 1600;
            dc.PushTransform(new ScaleTransform(scale, scale));
            var fill = OverviewBrush(19, 31, 48);
            dc.DrawRoundedRectangle(fill, null, new Rect(16, 108, 940, 478), 22, 22);
            dc.DrawRoundedRectangle(fill, null, new Rect(972, 108, 612, 268), 22, 22);
            dc.DrawRoundedRectangle(fill, null, new Rect(972, 390, 612, 196), 22, 22);
            OverviewText(dc, "AI 剩余额度", 42, 136, 31, 580, OverviewWhite, bold: true);
            OverviewText(dc, "重置时间", 930, 136, 25, 230, OverviewSecondary, true);
            dc.DrawRectangle(OverviewTrack, null, new Rect(42, 264, 888, 2));
            OverviewText(dc, "主机负载", 998, 420, 31, 520, OverviewWhite, bold: true);
            dc.Pop();
            return;
        }
        var panel = OverviewBrush(19, 31, 48);
        void Panel(int x, int y, int w, int h, string title, bool quota = false)
        {
            var box = new LayerBox(x, y, w, h, tall ? 1080 : 1920, tall ? 1920 : 1080).On(canvas);
            double scale = (double)box.Width / w;
            double pad = 48 * scale;
            // 竖屏图层按画幅比例定位中心，面板上下边界也要跟随画幅。
            double vertical = tall ? bounds.Height / 1920 : scale;
            double panelTop = tall ? y * vertical : box.Y;
            dc.DrawRoundedRectangle(panel, null, new Rect(box.X, panelTop, box.Width, tall ? h * vertical : box.Height), 36 * scale, 36 * scale);
            if (title.Length == 0) { return; }
            double top = panelTop + (tall ? 56 : 68) * vertical;
            OverviewText(dc, title, box.X + pad, top, 40 * scale, box.Width * .6, OverviewWhite, bold: true);
            if (!quota) { return; }
            OverviewText(dc, "重置时间", box.X + box.Width - pad, top, 27 * scale, box.Width * .3, OverviewSecondary, true);
            dc.DrawRectangle(OverviewTrack, null, new Rect(box.X + pad, panelTop + (tall ? 293 : 306) * vertical,
                box.Width - pad * 2, 2 * scale));
        }
        if (tall)
        {
            Panel(42, 372, 996, 770, "AI 剩余额度", true);
            Panel(42, 1176, 996, 404, "");
            Panel(42, 1610, 996, 278, "主机负载");
        }
        else
        {
            Panel(60, 224, 1050, 796, "AI 剩余额度", true);
            Panel(1140, 224, 720, 446, "");
            Panel(1140, 700, 720, 320, "主机负载");
        }
    }

    private static string QuotaLabel(string id)
    {
        string model = id.StartsWith("Gemini-", StringComparison.Ordinal) ? "Gemini"
            : id.StartsWith("Claude-GPT-", StringComparison.Ordinal) ? "Claude / GPT" : "";
        string period = model.Length == 0 ? id : id[(id.LastIndexOf('-') + 1)..];
        string label = period switch { "7d" => "每周", "5h" => "5 小时", "1d" => "每日", _ => period };
        return model.Length == 0 ? label : $"{model}  ·  {label}";
    }

    private bool DrawOverviewLayer(DrawingContext dc, RenderRequest request, ThemeElement element, double w, double h)
    {
        bool example = request.IsLibraryExample && request.Purpose == FramePurpose.Draft;
        var now = request.LocalTime;
        var color = Brush(element.Color);
        var canvas = SceneCanvas.FromPanel(request.Width, request.Height, request.Settings.Rotation);
        bool three = request.Content is ThemeContent.Scene { Backdrop: ThemeBackdrop.Workbench };
        bool wide = three || OverviewLayout.IsWide(canvas.Width, canvas.Height);
        double font = element.FontSize;
        void Text(string value, double x, double y, double size, double max, Brush brush, bool right = false, bool bold = false)
            => OverviewText(dc, value, x * w, y * h, size, max * w, brush, right, bold);
        switch (element.Kind)
        {
            case ThemeElementKind.Clock:
                Text(now.ToString(element.Use24HourClock ? "HH:mm" : "h:mm tt", CultureInfo.InvariantCulture),
                    0, .5, Math.Min(font, h * (wide ? .84 : .72)), 1, color, bold: true);
                return true;
            case ThemeElementKind.Date:
                font = Math.Min(font, h * .32);
                Text($"{now:M 月 d 日}", 0, .28, font, 1, color, bold: true);
                Text(now.ToString("dddd", CultureInfo.GetCultureInfo("zh-CN")), 0, .77, font * .84, 1, OverviewSecondary);
                return true;
            case ThemeElementKind.CpuUsage:
            case ThemeElementKind.MemoryUsage:
                bool cpu = element.Kind == ThemeElementKind.CpuUsage;
                string label = cpu ? "CPU" : "内存";
                var metric = example ? new DashboardMetric(label, "", cpu ? "32" : "64", "%", false, false)
                    : ReadMetric(request, MetricSource.Host, cpu ? MetricKind.CpuUsage : MetricKind.MemoryUsage, label);
                font = Math.Min(font, h * (wide ? .64 : .56));
                Text(label, 0, .5, font * .82, three ? .23 : .18, OverviewWhite, bold: true);
                if (metric.Unavailable || metric.Stale || !double.TryParse(metric.Value, out double pct))
                { Text(metric.Stale ? "已过期" : "不可用", 1, .5, font * .8, .7, OverviewSecondary, true); }
                else
                {
                    OverviewBar(dc, w * (three ? .25 : .205), h / 2, w * (three ? .45 : .535), .23 * h, pct, color);
                    Text($"{pct:0}%", 1, .5, font, three ? .27 : .235, color, true, true);
                }
                return true;
            case ThemeElementKind.Weather:
            case ThemeElementKind.Quota:
            case ThemeElementKind.Tasks:
                break;
            default: return false;
        }

        var key = element.Binding;
        var data = components?.Read(key, false, element.QuotaPeriod) ?? new ComponentReading(["不可用"], [], false);
        if (element.Kind == ThemeElementKind.Weather)
        {
            var lines = example ? new[] { "22 °C", "深圳 · 多云 · Open-Meteo" } : data.Lines.ToArray();
            if (data.Stale || lines.Length < 2 || !lines[1].EndsWith(" · Open-Meteo", StringComparison.Ordinal))
            {
                Text(string.Join("  ", lines), 1, .5, Math.Min(font * .5, h * .4), 1, color, true);
                return true;
            }
            var parts = lines[1].Split(" · ");
            DrawOverviewWeather(dc, parts[1], new Point(w * .20, h / 2), Math.Min(h * .32, w * .09));
            Text(lines[0].Replace(" °C", "°", StringComparison.Ordinal), .655, .5, Math.Min(font, h * .56), .33, color, true, true);
            Text($"{parts[0]}  {parts[1]}", 1, .5, Math.Min(font * .45, h * (wide ? .33 : .27)), .31, color, true);
            Text("Open-Meteo", 1, .83, Math.Min(font * .24, h * .15), .31, OverviewSecondary, true);
            return true;
        }

        if (element.Kind == ThemeElementKind.Tasks)
        {
            var lines = example ? new[] { "已完成 2 / 5", "○ 确认主题布局", "○ 整理发布清单", "○ 检查开发环境" } : data.Lines.ToArray();
            font = Math.Min(font, h * (three ? .185 : wide ? .132 : .11));
            bool expired = !example && data.Stale && lines.Length > 0;
            Text(expired ? $"今日待办 · {lines[0]}" : "今日待办", 0, .106, font, expired ? .66 : .47, OverviewWhite, bold: true);
            if (expired) { lines = lines[1..]; }
            int skip = 0;
            if (lines.Length > 0 && lines[0].StartsWith("已完成 ", StringComparison.Ordinal))
            {
                var counts = lines[0][4..].Split('/');
                if (counts.Length == 2 && int.TryParse(counts[0], out int done) && int.TryParse(counts[1], out int total))
                {
                    Text(lines[0], 1, .106, font * .75, expired ? .32 : .49, color, true);
                    OverviewBar(dc, 0, h * .267, w, h * .025, total > 0 ? 100d * done / total : 0, color);
                    skip = 1;
                    if (done == total) { Text(total == 0 ? "暂无待办" : "全部完成", 0, .51, font * .84, 1, OverviewSecondary); return true; }
                    lines = [.. lines.Where(line => !line.StartsWith("✓ ", StringComparison.Ordinal))];
                }
            }
            for (int i = 0; i < 3 && i + skip < lines.Length; i++)
            {
                var task = lines[i + skip];
                bool pending = task.StartsWith("○ ", StringComparison.Ordinal);
                double y = three ? .44 + i * .226 : .45 + i * .21;
                if (pending)
                {
                    double side = font * .68;
                    dc.DrawRoundedRectangle(null, new Pen(OverviewSecondary, font * .075),
                        new Rect(2, h * y - side / 2, side, side), side * .24, side * .24);
                }
                Text(pending ? task[2..] : task, pending ? .09 : 0, y, font * (wide ? .91 : .84), .91, OverviewWhite);
            }
            return true;
        }

        var windows = data.QuotaWindows;
        if (example)
        {
            windows = key?.Source == "builtin.codex" ? [new("7d", 20, null, null, now.AddDays(4))]
                : [new("Gemini-7d", 68, null, null, now.AddDays(4)), new("Gemini-5h", 89, null, null, now.AddHours(3)),
                   new("Claude-GPT-7d", 100, null, null, null), new("Claude-GPT-5h", 100, null, null, null)];
        }
        double header = three ? Math.Min(h * .49, w * .087) : wide ? Math.Min(h * .46, w * .052) : Math.Min(h * .46, w * .088);
        font = Math.Min(font, header * (wide ? .70 : .58));
        Text(key?.Account ?? "AI 额度", 0, header / h / 2, font, 1, color, bold: true);
        if (windows.IsEmpty || windows.Any(win => win.RemainingPct is null))
        {
            Text(string.Join("  ", data.Lines), 0, header / h + .22, font * .77, 1, OverviewWhite);
            return true;
        }
        double step = Math.Min(w * .095, (h - header) / windows.Length);
        double size = Math.Min(wide ? element.FontSize : font, step * (wide ? .71 : .53));
        for (int i = 0; i < windows.Length; i++)
        {
            var window = windows[i];
            double y = (header + step * (i + .5)) / h;
            double remaining = (double)window.RemainingPct!.Value;
            var ink = remaining <= 20 ? OverviewAmber : color;
            Text(QuotaLabel(window.Period), 0, y, size * .76, three ? .44 : .36, OverviewWhite);
            OverviewBar(dc, w * (three ? .46 : .373), y * h, w * (three ? .145 : .236), size * .38, remaining, ink);
            Text($"{remaining:0.#}%", three ? .78 : .77, y, size * .88, three ? .163 : .15, ink, true, true);
            string reset = window.ResetAt is not { } at ? "—" : at <= now ? "等待更新"
                : at.LocalDateTime.Date == now.LocalDateTime.Date ? $"{at.LocalDateTime:HH:mm}" : $"{at.LocalDateTime:MM-dd HH:mm}";
            Text(reset, 1, y, size * (three ? .61 : wide ? .71 : .67), .21, OverviewSecondary, true);
        }
        return true;
    }

    private static void DrawOverviewWeather(DrawingContext dc, string condition, Point center, double r)
    {
        if (condition == "天气未知") { return; }
        if (condition is "晴" or "晴间多云" or "多云")
        {
            var sun = condition == "晴" ? center : center - new Vector(.42 * r, .28 * r);
            dc.DrawEllipse(OverviewAmber, null, sun, r * .55, r * .55);
            var pen = new Pen(OverviewAmber, .095 * r);
            for (int i = 0; i < 8; i++)
            {
                var ray = new Vector(Math.Cos(i * Math.PI / 4), Math.Sin(i * Math.PI / 4));
                dc.DrawLine(pen, sun + ray * (.74 * r), sun + ray * (.97 * r));
            }
            if (condition == "晴") { return; }
        }
        var cloud = center + new Vector(0, condition is "多云" or "晴间多云" ? r * .35 : 0);
        dc.DrawRoundedRectangle(OverviewWhite, null, new Rect(cloud.X - r, cloud.Y - .42 * r, r * 2, r * .9), r * .45, r * .45);
        dc.DrawEllipse(OverviewWhite, null, cloud - new Vector(0, .27 * r), .61 * r, .61 * r);
        if (condition is "雨" or "阵雨" or "冻雨" or "雷暴" or "雪")
        {
            for (int i = -1; i <= 1; i++)
            {
                var start = cloud + new Vector(i * r * .52, r * .66);
                dc.DrawLine(new Pen(OverviewSecondary, .10 * r), start, start + new Vector(-.13 * r, .28 * r));
            }
        }
    }
}
