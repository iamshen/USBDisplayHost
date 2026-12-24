using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using UsbDisplayHost.Core.Themes;
using UsbDisplayHost.Core.Transport;

namespace UsbDisplayHost.Rendering.Scenes;

internal sealed partial class ScenePainter
{
    private static readonly Brush WorkbenchMint = OverviewBrush(103, 228, 201);
    private static readonly Brush WorkbenchBlue = OverviewBrush(131, 183, 255);
    private static readonly Brush WorkbenchRed = OverviewBrush(255, 146, 156);
    private static readonly Brush WorkbenchPanel = OverviewBrush(19, 31, 48);

    private static void DrawWorkbenchPanels(DrawingContext dc, Rect bounds)
    {
        bool tall = bounds.Height > bounds.Width;
        var canvas = new SceneCanvas((int)bounds.Width, (int)bounds.Height);
        void Card(int x, int y, int w, int h, string title = "", int rule = 0)
        {
            var b = new LayerBox(x, y, w, h, tall ? 600 : 1600, tall ? 1600 : 600).OnWorkbench(canvas);
            double scale = Math.Min((double)b.Width / w, (double)b.Height / h);
            dc.DrawRoundedRectangle(WorkbenchPanel, null, new Rect(b.X, b.Y, b.Width, b.Height), 22 * scale, 22 * scale);
            if (title.Length == 0) { return; }
            double pad = (tall ? 16 : 24) * scale;
            double top = b.Y + (tall ? 26 : 37) * (double)b.Height / h;
            OverviewText(dc, title, b.X + pad, top, 31 * scale, b.Width * .65, OverviewWhite, bold: true);
            if (title == "AI 剩余额度")
            { OverviewText(dc, "重置时间", b.X + b.Width - pad, top, 24 * scale, b.Width * .3, OverviewSecondary, true); }
            dc.DrawRectangle(OverviewTrack, null, new Rect(b.X + pad, b.Y + rule * (double)b.Height / h, b.Width - 2 * pad, 2 * scale));
        }
        if (tall)
        {
            Card(16, 268, 568, 432, "AI 剩余额度", 152);
            Card(16, 716, 568, 212);
            Card(16, 944, 568, 252);
            Card(16, 1212, 568, 376, "主机监控", 265);
        }
        else
        {
            Card(16, 108, 684, 476, "AI 剩余额度", 174);
            Card(716, 108, 464, 196);
            Card(716, 320, 464, 264);
            Card(1196, 108, 388, 476, "主机监控", 328);
        }
    }

    private bool DrawWorkbenchLayer(DrawingContext dc, RenderRequest request, ThemeElement element, double w, double h)
    {
        string? source = element.Binding?.Source;
        if (source is not ("builtin.network" or "builtin.activity" or "builtin.acpi" or "builtin.disk" or "builtin.gpu")) { return false; }
        bool example = request.IsLibraryExample && request.Purpose == FramePurpose.Draft;
        var data = components?.Read(element.Binding) ?? new ComponentReading(["不可用"], [], false);
        var ink = Brush(element.Color);
        double size = element.FontSize;
        string status = data.Stale ? "已过期" : data.Lines.FirstOrDefault() ?? "不可用";
        if (source == "builtin.activity")
        {
            OverviewText(dc, "Agent 动态", 0, h * .09, Math.Min(size * 1.08, h * .14), w, OverviewWhite, bold: true);
            var rows = data.Activities;
            if (example)
            {
                rows = [new("Codex", "确认应用发布配置", ActivityState.Waiting, default),
                    new("Antigravity", "管理端移动适配", ActivityState.Error, default),
                    new("Codex", "优化副屏工作概览布局", ActivityState.Running, default),
                    new("Antigravity", "检查应用更新流程", ActivityState.Running, default)];
            }
            if (rows.IsEmpty)
            { OverviewText(dc, status, 0, h * .42, Math.Min(size, h * .13), w, OverviewSecondary); }
            for (int i = 0; i < Math.Min(rows.Length, 4); i++)
            {
                var row = rows[i];
                double y = h * (.30 + i * .197);
                double icon = Math.Min(w * .082, h * .145);
                if (AgentIcons.TryGetValue(row.Agent, out var bitmap))
                { dc.DrawImage(bitmap.Value, new Rect(0, y - icon / 2, icon, icon)); }
                else if (ReadLocalIcon(row) is { } local)
                { dc.DrawImage(local, new Rect(0, y - icon / 2, icon, icon)); }
                else
                {
                    dc.DrawRoundedRectangle(OverviewTrack, null, new Rect(0, y - icon / 2, icon, icon), icon / 4, icon / 4);
                    OverviewText(dc, row.Agent == "WorkBuddy" ? "W" : "豆", icon * .14, y, icon * .68, icon * .75, ink, bold: true);
                }
                var label = CreateText(row.Title, OverviewWhite, Math.Min(size, h * .124), FontWeights.Normal);
                label.MaxTextWidth = w - icon * 2.8;
                label.MaxLineCount = 1;
                label.Trimming = TextTrimming.CharacterEllipsis;
                dc.DrawText(label, new Point(icon * 1.4, y - label.Height / 2));
                DrawActivityState(dc, row.State, w - icon / 2, y, icon / 2);
            }
            return true;
        }
        if (source == "builtin.network")
        {
            string[] lines = example ? ["↓ 12.8 MB/s", "↑ 3.2 MB/s"] : data.Lines.ToArray();
            if (lines.Length != 2 || data.Stale) { OverviewText(dc, status, 0, h / 2, size * .7, w, OverviewSecondary); return true; }
            for (int i = 0; i < 2; i++)
            {
                string value = lines[i][2..];
                int split = value.LastIndexOf(' ');
                if (split < 0) { continue; }
                double x = w * (i == 0 ? 0 : .52);
                var arrow = i == 0 ? ink : WorkbenchBlue;
                OverviewText(dc, i == 0 ? "↓" : "↑", x, h / 2, size, w * .075, arrow, bold: true);
                OverviewText(dc, value[..split], x + w * .09, h / 2, size, w * .2, OverviewWhite, bold: true);
                OverviewText(dc, value[(split + 1)..], x + w * .31, h * .55, size * .61, w * .16, OverviewSecondary);
            }
            return true;
        }
        if (source == "builtin.gpu")
        {
            var load = example ? new HostLoad(45, 62, null) : data.Load;
            for (int i = 0; i < 2; i++)
            {
                double y = h * (i == 0 ? .25 : .75);
                var percent = i == 0 ? load?.Gpu : load?.VideoMemory;
                var brush = i == 0 ? WorkbenchBlue : ink;
                OverviewText(dc, i == 0 ? "GPU" : "显存", 0, y, size * .84, w * .23, OverviewWhite, bold: true);
                if (percent is { } number)
                {
                    OverviewBar(dc, w * .25, y, w * .45, h * .12, number, brush);
                    OverviewText(dc, $"{number:0}%", w, y, size, w * .27, brush, true, true);
                }
                else
                {
                    string value = i == 1 && load?.DedicatedBytes is { } bytes ? $"{bytes / 1048576d:0} MB" : status;
                    OverviewText(dc, value, w, y, size * .8, w * .7, OverviewSecondary, true);
                }
            }
            return true;
        }
        bool disk = source == "builtin.disk";
        OverviewText(dc, disk ? "系统盘可用" : "系统温区", 0, h / 2, size * .93, w * .46, ink);
        OverviewText(dc, example ? disk ? "128 GB" : "48 °C" : status, w, h / 2, size, w * .51, ink, true, true);
        return true;
    }

    private readonly Dictionary<string, BitmapSource> localIcons = [];

    private BitmapSource? ReadLocalIcon(AgentActivity row)
    {
        if (localIcons.TryGetValue(row.Agent, out var cached)) { return cached; }
        if (row.LocalIcon.IsDefaultOrEmpty) { return null; }
        try
        {
            using var stream = new MemoryStream(row.LocalIcon.ToArray(), writable: false);
            var frames = new IconBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames;
            var frame = frames.OrderBy(f => Math.Abs(f.PixelWidth - 48)).First();
            frame.Freeze();
            return localIcons[row.Agent] = frame;
        }
        catch (Exception ex) when (ex is IOException or FileFormatException or NotSupportedException or ArgumentException)
        { return null; }
    }

    private static readonly Dictionary<string, Lazy<BitmapSource>> AgentIcons =
        new[] { "Codex", "Antigravity" }.ToDictionary(name => name, name => new Lazy<BitmapSource>(() =>
        {
            using var stream = typeof(ScenePainter).Assembly.GetManifestResourceStream($"UsbDisplayHost.Rendering.AgentIcons.{name}.png")
                ?? throw new InvalidDataException("缺少智能体图标");
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            frame.Freeze();
            return frame;
        }));

    private static void DrawActivityState(DrawingContext dc, ActivityState state, double x, double y, double radius)
    {
        dc.PushTransform(new TranslateTransform(x, y));
        dc.PushTransform(new ScaleTransform(radius / 16, radius / 16));
        if (state == ActivityState.Waiting)
        {
            var pen = new Pen(OverviewAmber, 2.6);
            dc.DrawLine(pen, new(-10, -12), new(10, -12));
            dc.DrawLine(pen, new(-10, 12), new(10, 12));
            dc.DrawLine(pen, new(-10, -12), new(10, 12));
            dc.DrawLine(pen, new(-10, 12), new(10, -12));
        }
        else if (state == ActivityState.Recent)
        {
            var pen = new Pen(OverviewSecondary, 2.4);
            dc.DrawEllipse(null, pen, new(0, 0), 12, 12);
            dc.DrawLine(pen, new(0, -8), new(0, 0));
            dc.DrawLine(pen, new(0, 0), new(6, 3));
        }
        else
        {
            bool error = state == ActivityState.Error;
            var triangle = new StreamGeometry();
            using (var path = triangle.Open())
            {
                path.BeginFigure(error ? new(0, -15) : new(-8, -12), true, true);
                path.LineTo(error ? new(15, 12) : new(13, 0), true, false);
                path.LineTo(error ? new(-15, 12) : new(-8, 12), true, false);
            }
            dc.DrawGeometry(error ? WorkbenchRed : WorkbenchMint, null, triangle);
            if (error)
            {
                dc.DrawLine(new Pen(WorkbenchPanel, 3), new(0, -6), new(0, 3));
                dc.DrawEllipse(WorkbenchPanel, null, new(0, 7), 2, 2);
            }
        }
        dc.Pop();
        dc.Pop();
    }
}
