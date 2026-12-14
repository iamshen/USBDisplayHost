using UsbDisplayHost.Core.Transport;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using UsbDisplayHost.Core.Telemetry;
using UsbDisplayHost.Core.Themes;

namespace UsbDisplayHost.Rendering.Scenes;

internal sealed partial class ScenePainter
{
    private static readonly IReadOnlyDictionary<ThemeBackdrop, Lazy<BitmapSource>> ScenicBackdrops =
        new[] { ThemeBackdrop.AlpineLake, ThemeBackdrop.Leaves, ThemeBackdrop.Jellyfish, ThemeBackdrop.StarTrails }
            .ToDictionary(backdrop => backdrop, backdrop => new Lazy<BitmapSource>(() => LoadBackdrop(backdrop)));

    private void DrawScene(DrawingContext drawing, RenderRequest request, ThemeContent.Scene scene,
        double width, double height, BitmapSource? image)
    {
        var canvas = new SceneCanvas((int)width, (int)height);
        var bounds = new Rect(0, 0, width, height);
        drawing.PushClip(new RectangleGeometry(bounds));
        if (scene.Backdrop is ThemeBackdrop.Kitten or ThemeBackdrop.Breeze or ThemeBackdrop.Orbit)
        {
            DrawMotion(drawing, scene.Backdrop, bounds, request.LocalTime.TimeOfDay.TotalSeconds);
        }
        else if (scene.Backdrop is >= ThemeBackdrop.RainLoft and <= ThemeBackdrop.StarWhale)
        {
            DrawLiveScene(drawing, scene.Backdrop, bounds, request.LocalTime.TimeOfDay.TotalSeconds);
        }
        else { DrawBackdrop(drawing, scene, bounds); }
        foreach (var element in scene.Elements)
        {
            var box = element.Bounds(canvas);
            drawing.PushTransform(new TranslateTransform(box.X, box.Y));
            var area = new Rect(0, 0, box.Width, box.Height);
            drawing.PushClip(new RectangleGeometry(area));
            if (element.BackgroundTransparency < 100)
            {
                drawing.PushOpacity(1 - element.BackgroundTransparency / 100.0);
                drawing.DrawRectangle(Brush(element.Background), null, area);
                drawing.Pop();
            }
            DrawElement(drawing, request, scene.Backdrop, element, image, box.Width, box.Height);
            drawing.Pop();
            drawing.Pop();
        }
        drawing.Pop();
    }

    private static void DrawBackdrop(DrawingContext drawing, ThemeContent.Scene scene, Rect bounds)
    {
        Brush backdrop = scene.Backdrop switch
        {
            ThemeBackdrop.Obsidian => Gradient("#323940", "#0E1013"),
            ThemeBackdrop.Amber => Gradient("#573622", "#1E110B"),
            ThemeBackdrop.Terminal => Gradient("#16352E", "#0D211D"),
            ThemeBackdrop.Ivory => Gradient("#F2EBDF", "#BAAB97"),
            _ => Brush(scene.Background)
        };
        drawing.DrawRectangle(backdrop, null, bounds);
        if (DrawStudioBackdrop(drawing, scene.Backdrop, bounds)) { return; }
        if (scene.Backdrop == ThemeBackdrop.Dusk)
        {
            DrawDusk(drawing, bounds);
        }
        else if (ScenicBackdrops.TryGetValue(scene.Backdrop, out var scenic))
        {
            DrawImage(drawing, scenic.Value, ImageFit.Cover, bounds.Width, bounds.Height);
        }
        else if (scene.Backdrop == ThemeBackdrop.ClassicLandscape)
        {
            DrawImage(drawing, BuiltInBackground.Value, ImageFit.Contain, bounds.Width, bounds.Height);
        }
        else if (scene.Backdrop == ThemeBackdrop.Obsidian)
        {
            var glow = new RadialGradientBrush(Color.FromArgb(150, 19, 22, 25), Color.FromArgb(0, 19, 22, 25))
                { RadiusX = 0.5, RadiusY = 0.5 };
            drawing.DrawEllipse(glow, null, new Point(bounds.Width / 2, bounds.Height * .22), bounds.Width * .3, bounds.Height * .15);
        }
    }

    private static void DrawDusk(DrawingContext drawing, Rect area)
    {
        bool tall = area.Height > area.Width;
        drawing.DrawRectangle(Gradient("#928BA8", "#FFA17A"), null, area);
        double radius = Math.Min(area.Width, area.Height) * .21;
        drawing.DrawEllipse(new SolidColorBrush(Color.FromRgb(255, 240, 184)), null,
            new Point(area.Width * (tall ? .64 : .7), area.Height * (tall ? .43 : .48)), radius, radius);
        string[] shades = ["#DB806D", "#AC515B", "#744053", "#402E48", "#262239"];
        for (int layer = 0; layer < shades.Length; layer++)
        {
            var ridge = new StreamGeometry();
            using (var path = ridge.Open())
            {
                path.BeginFigure(new Point(0, area.Height), true, true);
                for (int i = 0; i <= 64; i++)
                {
                    double t = i / 64.0;
                    double y = .47 + layer * .11 + .075 * Math.Sin(6 * t + layer * 1.9)
                        + .026 * Math.Sin(17 * t + layer) + .008 * Math.Cos(64 * t);
                    path.LineTo(new Point(t * area.Width, y * area.Height), true, false);
                }
                path.LineTo(new Point(area.Width, area.Height), true, false);
            }
            drawing.DrawGeometry(new SolidColorBrush((Color)ColorConverter.ConvertFromString(shades[layer])), null, ridge);
        }
    }

    private static BitmapSource LoadBackdrop(ThemeBackdrop backdrop) => LoadBackdrop(backdrop.ToString());

    private static BitmapSource LoadBackdrop(string backdrop)
    {
        using var stream = typeof(ScenePainter).Assembly.GetManifestResourceStream(
            $"UsbDisplayHost.Rendering.Backdrops.{backdrop}.jpg")
            ?? throw new InvalidDataException("Theme backdrop is missing.");
        var image = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        image.Freeze();
        return image;
    }

    private void DrawElement(DrawingContext drawing, RenderRequest request, ThemeBackdrop backdrop,
        ThemeElement element, BitmapSource? image, int width, int height)
    {
        var color = Brush(element.Color);
        switch (element.Kind)
        {
            case ThemeElementKind.Quota or ThemeElementKind.Usage or ThemeElementKind.Agent or ThemeElementKind.Tasks
                or ThemeElementKind.Weather or ThemeElementKind.Sensor or ThemeElementKind.Followers or ThemeElementKind.Video
                or ThemeElementKind.Build or ThemeElementKind.Custom:
                DrawComponent(drawing, element, color, width, height, request.IsLibraryExample && request.Purpose == FramePurpose.Draft);
                break;
            case ThemeElementKind.Image when image is not null:
                // 旧版图片允许负坐标取景，保留在图层内部，外层仍按方向独立定位。
                drawing.PushTransform(new TranslateTransform(width * element.X / ThemeElement.CanvasWidth,
                    height * element.Y / ThemeElement.CanvasHeight));
                DrawImage(drawing, image, element.Fit, width, height);
                drawing.Pop();
                break;
            case ThemeElementKind.Calendar:
                DrawCalendar(drawing, new Rect(0, 0, width, height), request.LocalTime, color, element.FontSize);
                break;
            case ThemeElementKind.Date:
                var day = FittedText(request.LocalTime.ToString("MMMM d", CultureInfo.CurrentCulture), color, element.FontSize, width);
                drawing.DrawText(day, new Point((width - day.Width) / 2, 0));
                break;
            case ThemeElementKind.Clock:
                if (backdrop == ThemeBackdrop.Pixels && !element.ShowDate)
                {
                    DrawPixelTime(drawing, new Rect(0, 0, width, height), request.LocalTime, color, element);
                    break;
                }
                if (backdrop == ThemeBackdrop.Vermilion && height > width && !element.ShowDate)
                {
                    string hours = request.LocalTime.ToString(element.Use24HourClock ? "HH" : "hh", CultureInfo.CurrentCulture);
                    var top = FittedText(hours, color, element.FontSize, width, FontWeights.Black);
                    var bottom = FittedText(request.LocalTime.ToString("mm"), color, element.FontSize, width, FontWeights.Black);
                    drawing.DrawText(top, new Point((width - top.Width) / 2, height * .25 - top.Height / 2));
                    drawing.DrawText(bottom, new Point((width - bottom.Width) / 2, height * .75 - bottom.Height / 2));
                    break;
                }
                string format = element.Use24HourClock ? "HH:mm" : "hh:mm tt";
                var text = FittedText(request.LocalTime.ToString(format, CultureInfo.CurrentCulture), color, element.FontSize, width,
                    backdrop is ThemeBackdrop.Vermilion or ThemeBackdrop.Pixels ? FontWeights.Black : FontWeights.Normal);
                drawing.DrawText(text, new Point((width - text.Width) / 2, element.ShowDate ? 0 : (height - text.Height) / 2));
                if (element.ShowDate)
                {
                    var date = FittedText(request.LocalTime.ToString("D", CultureInfo.CurrentCulture),
                        color, element.FontSize * .28, width);
                    drawing.DrawText(date, new Point((width - date.Width) / 2, element.FontSize * 1.19));
                }
                break;
            case ThemeElementKind.FlipClock:
                DrawFlipClock(drawing, request.LocalTime, element, color, width, height);
                break;
            case ThemeElementKind.AnalogClock:
                DrawAnalogClock(drawing, request.LocalTime, color, Math.Min(width, height));
                break;
            case ThemeElementKind.Text:
                drawing.DrawText(CreateText(element.Text, color, element.FontSize), new Point());
                break;
            case ThemeElementKind.CpuUsage:
            case ThemeElementKind.MemoryUsage:
            case ThemeElementKind.HostTemperature:
            case ThemeElementKind.DeviceTemperature:
                DrawSceneMetric(drawing, request, backdrop, element, color, width);
                break;
        }
    }

    private static ComponentReading Example(ThemeElementKind kind) => kind switch
    {
        ThemeElementKind.Quota => new(["5 小时剩余 18% · 17:10 重置", "7 天剩余 62% · 周一 09:00 重置", "今日 640k tokens"], [], false, 18),
        ThemeElementKind.Agent => new(["待确认", "合并主题分支", "步骤 17 / 24"], [], false),
        ThemeElementKind.Usage => new(["1.28M tokens", "工作 640k · 个人 328k"], [], false),
        ThemeElementKind.Tasks => new(["03 / 06", "16:00 审核合并请求", "17:30 录制演示"], [], false),
        ThemeElementKind.Weather => new(["24°C", "深圳 · 晴间多云"], [], false),
        ThemeElementKind.Followers => new(["86,435", "视频频道"], [], false),
        ThemeElementKind.Video => new(["128,640"], [4, 9, 12, 13, 18, 26, 29, 40, 42, 56], false),
        ThemeElementKind.Build => new(["76%", "打包 · 运行中"], [], false, 76),
        _ => new(["不可用"], [], false)
    };

    private void DrawComponent(DrawingContext drawing, ThemeElement element, Brush color, double width, double height, bool example)
    {
        var reading = example ? Example(element.Kind) : components?.Read(element.Binding, element.Kind == ThemeElementKind.Usage, element.QuotaPeriod)
            ?? new ComponentReading(["不可用"], [], false);
        double inset = Math.Min(width, height) * .065;
        double available = width - inset * 2;
        bool tall = height > width;
        if (element.Kind == ThemeElementKind.Weather && !tall) { available *= .61; }
        double y = inset + (tall ? height * .055 : 0);
        string caption = element.Binding is { Account.Length: > 0 } key ? key.Account : element.Text;
        if (caption.Length > 0)
        {
            var title = FittedText(caption, color, element.FontSize * .56, available, FontWeights.SemiBold);
            drawing.DrawText(title, new Point(inset, y));
            y += title.Height * 1.3;
        }
        for (int i = 0; i < reading.Lines.Length && y < height; i++)
        {
            bool primary = i == 0 && !reading.Stale;
            double emphasis = element.Kind switch
            {
                ThemeElementKind.Weather or ThemeElementKind.Followers or ThemeElementKind.Video => 1.85,
                ThemeElementKind.Agent or ThemeElementKind.Tasks => 1.35,
                _ => 1
            };
            var line = FittedText(reading.Lines[i], color, element.FontSize * (primary ? emphasis : .65), available,
                primary ? FontWeights.Bold : FontWeights.Normal);
            drawing.DrawText(line, new Point(inset, y));
            y += line.Height * 1.15;
            if (primary && reading.Progress is { } progress)
            {
                double thickness = Math.Min(width, height) * .033;
                double step = available / 40;
                for (int n = 0; n < 40; n++)
                {
                    var bar = new Rect(inset + n * step, y, step * .84, thickness);
                    drawing.PushOpacity(.18);
                    drawing.DrawRectangle(color, null, bar);
                    drawing.Pop();
                    double fraction = Math.Clamp((double)progress * .4 - n, 0, 1);
                    if (fraction > 0) { drawing.DrawRectangle(color, null, new Rect(bar.X, y, bar.Width * fraction, thickness)); }
                }
                y += thickness * 2.15;
            }
        }
        if (reading.Trend.Length < 2 || y >= height - inset) { return; }
        long min = reading.Trend.Min(), max = reading.Trend.Max();
        var pen = new Pen(color, Math.Max(1, width / 160));
        Point Sample(int i) => new(inset + i * available / (reading.Trend.Length - 1),
            y + (height - y - inset) * (max == min ? .5 : (max - reading.Trend[i]) / (double)(max - min)));
        for (int i = 1; i < reading.Trend.Length; i++) { drawing.DrawLine(pen, Sample(i - 1), Sample(i)); }
    }

    private void DrawSceneMetric(DrawingContext drawing, RenderRequest request, ThemeBackdrop backdrop,
        ThemeElement element, Brush color, double width)
    {
        var (source, kind, label) = element.Kind switch
        {
            ThemeElementKind.CpuUsage => (MetricSource.Host, MetricKind.CpuUsage, "CPU"),
            ThemeElementKind.MemoryUsage => (MetricSource.Host, MetricKind.MemoryUsage, "RAM"),
            ThemeElementKind.HostTemperature => (MetricSource.Host, MetricKind.Temperature, "主机温度"),
            _ => (MetricSource.Device, MetricKind.Temperature, "设备温度")
        };
        var metric = request.IsLibraryExample && request.Purpose == FramePurpose.Draft
            ? new DashboardMetric(label, "", element.Kind switch
            {
                ThemeElementKind.HostTemperature => "58", ThemeElementKind.DeviceTemperature => "36",
                ThemeElementKind.CpuUsage => "24", _ => "58"
            }, kind == MetricKind.Temperature ? "°C" : "%", false, false)
            : ReadMetric(request, source, kind, label);
        string value = metric.Unavailable ? "不可用" : metric.Value + metric.Unit;
        if (metric.Stale) { value += "（过期）"; }
        if (backdrop == ThemeBackdrop.Rings)
        {
            double radius = width * .43;
            var center = new Point(width * .5, width * .5);
            var inactiveRing = new Pen(new SolidColorBrush(Color.FromRgb(28, 41, 66)), width * .073);
            var activeRing = new Pen(color, width * .073);
            double fraction = !metric.Unavailable && double.TryParse(metric.Value, out double percent) ? percent / 100 : 0;
            for (int i = 0; i < 100; i++)
            {
                drawing.DrawLine(i < fraction * 100 ? activeRing : inactiveRing,
                    OnDial(center, i / 100.0, radius), OnDial(center, (i + .92) / 100.0, radius));
            }
            var title = FittedText(label, color, element.FontSize * .4, width * .66);
            var reading = FittedText(value, Brushes.White, element.FontSize, width * .72);
            drawing.DrawText(title, new Point((width - title.Width) / 2, width * .25));
            drawing.DrawText(reading, new Point((width - reading.Width) / 2, width * .4));
            return;
        }
        var text = FittedText($"{label}  {value}", color, element.FontSize, width);
        drawing.DrawText(text, new Point(backdrop == ThemeBackdrop.Obsidian ? width - text.Width : 0, 0));
        if (backdrop != ThemeBackdrop.Terminal || kind == MetricKind.Temperature) { return; }
        const int segments = 14;
        double segment = width / segments;
        double progress = !metric.Unavailable && double.TryParse(metric.Value, CultureInfo.CurrentCulture, out double number)
            ? Math.Clamp(number / 100, 0, 1) : 0;
        var inactive = new SolidColorBrush(Color.FromArgb(35, element.Color.Red, element.Color.Green, element.Color.Blue));
        for (int index = 0; index < segments; index++)
        {
            drawing.DrawRectangle(index < Math.Round(progress * segments) ? color : inactive, null,
                new Rect(index * segment, element.FontSize * 1.38, Math.Max(.1, segment - 5), element.FontSize * .3));
        }
    }

    private static void DrawFlipClock(DrawingContext drawing, DateTimeOffset time, ThemeElement element, Brush color,
        double width, double height)
    {
        var frame = new Rect(0, 0, width, height);
        drawing.DrawRoundedRectangle(Gradient("#201813", "#3A2518"), new Pen(new SolidColorBrush(Color.FromRgb(128, 85, 50)), 6),
            frame, height * .15, height * .15);
        double panelWidth = width * .425;
        double panelHeight = height * .76;
        double panelTop = height * .12;
        var edge = new Pen(new SolidColorBrush(Color.FromRgb(118, 84, 58)), 3);
        string[] digits =
        [
            time.ToString(element.Use24HourClock ? "HH" : "hh", CultureInfo.CurrentCulture),
            time.ToString("mm", CultureInfo.CurrentCulture)
        ];
        for (int index = 0; index < digits.Length; index++)
        {
            double left = width * .058 + index * width * .458;
            drawing.DrawRoundedRectangle(Gradient("#36291F", "#201811"), edge,
                new Rect(left, panelTop, panelWidth, panelHeight), height * .08, height * .08);
            var text = FittedText(digits[index], color, element.FontSize, panelWidth * .85, FontWeights.Bold);
            drawing.DrawText(text, new Point(left + (panelWidth - text.Width) / 2, (height - text.Height) / 2));
            drawing.DrawLine(new Pen(Brushes.Black, 4), new Point(left, height / 2), new Point(left + panelWidth, height / 2));
        }
    }

    private static void DrawAnalogClock(DrawingContext drawing, DateTimeOffset time, Brush color, double width)
    {
        double radius = width / 2;
        var center = new Point(radius, radius);
        drawing.DrawEllipse(Gradient("#FCF9F3", "#DED6C9"), new Pen(new SolidColorBrush(Color.FromRgb(179, 159, 134)), width * .015),
            center, radius * .975, radius * .975);
        for (int hour = 0; hour < 12; hour++)
        {
            drawing.DrawLine(new Pen(color, width * .005), OnDial(center, hour / 12.0, radius * .78),
                OnDial(center, hour / 12.0, radius * .92));
        }
        double minute = (time.Minute + time.Second / 60.0) / 60.0;
        double hourHand = (time.Hour + minute) / 12.0;
        drawing.DrawLine(new Pen(color, width * .017), center, OnDial(center, hourHand, radius * .51));
        drawing.DrawLine(new Pen(color, width * .009), center, OnDial(center, minute, radius * .77));
        drawing.DrawEllipse(color, null, center, width * .024, width * .024);
    }

    private static Point OnDial(Point center, double fraction, double length)
    {
        double angle = fraction * (2 * Math.PI);
        return new Point(center.X + Math.Sin(angle) * length, center.Y - Math.Cos(angle) * length);
    }

    private static LinearGradientBrush Gradient(string top, string bottom) =>
        new((Color)ColorConverter.ConvertFromString(top), (Color)ColorConverter.ConvertFromString(bottom),
            new Point(0.5, 0), new Point(0.5, 1));
}
