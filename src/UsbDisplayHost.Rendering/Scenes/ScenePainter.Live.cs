using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using UsbDisplayHost.Core.Themes;
using static System.Math;

namespace UsbDisplayHost.Rendering.Scenes;

internal sealed partial class ScenePainter
{
    private static readonly IReadOnlyDictionary<(ThemeBackdrop, bool), Lazy<BitmapSource>> LiveArt =
        (from kind in Enum.GetValues<ThemeBackdrop>()
         where kind is >= ThemeBackdrop.RainLoft and <= ThemeBackdrop.StarWhale
         from portrait in new[] { false, true }
         select (kind, portrait)).ToDictionary(key => key,
            key => new Lazy<BitmapSource>(() => LoadBackdrop(key.kind + (key.portrait ? "Portrait" : ""))));

    private static void DrawLiveScene(DrawingContext d, ThemeBackdrop kind, Rect area, double seconds)
    {
        bool tall = area.Height > area.Width;
        var art = LiveArt[(kind, tall)].Value;
        double scale = Min(area.Width, area.Height) / 600;
        d.PushTransform(new ScaleTransform(scale, scale));
        double w = area.Width / scale, h = area.Height / scale;
        DrawImage(d, art, ImageFit.Cover, w, h);
        double phase = seconds * Tau / 12;
        static double Wrap(double value) => value - Floor(value);

        void Light(double x, double y, double rx, double ry, Color color, double opacity)
        {
            var light = new RadialGradientBrush(color, Color.FromArgb(0, color.R, color.G, color.B))
                { Opacity = Clamp(opacity, 0, 1) };
            d.DrawEllipse(light, null, new Point(x, y), rx, ry);
        }

        // 使用固定种子和绝对时间，跳帧时粒子保持各自的连续轨迹。
        var random = new Random(47);
        if (kind == ThemeBackdrop.RainLoft)
        {
            var window = tall ? new Rect(.41*w, 0, .59*w, .58*h) : new Rect(.23*w, 0, .54*w, .47*h);
            d.PushClip(new RectangleGeometry(window));
            for (int i = 0; i < 152; i++)
            {
                double size = random.NextDouble();
                double x = window.Left + random.NextDouble() * window.Width;
                double y = Wrap(random.NextDouble() + seconds * (.14 + size * .54)) * window.Height;
                d.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb((byte)(50 + size * 105), 183, 220, 255)), 1 + size),
                    new Point(x, y), new Point(x - 1, y + 6 + size * 29));
            }
            d.Pop();
            Light(.15*w, .29*h, 190, 185, Colors.Orange, .24 + .08 * Sin(phase * 5));
        }
        if (kind == ThemeBackdrop.NightTrain)
        {
            for (int i = 0; i < 5; i++)
            {
                double x = w * Wrap(i * .213 - seconds / 3);
                double edge = Clamp((Abs(x / w - .5) - .16) * 6, 0, 1);
                Light(x, (.12 + i * .12) * h, 145, 24, i % 2 == 0 ? Colors.HotPink : Colors.Cyan, .75 * edge);
            }
            Light(w * Wrap(seconds / 6), h * .5, w * .14, h, Colors.DeepPink, .16);
        }
        if (kind == ThemeBackdrop.AuroraLake)
        {
            for (int i = 0; i < 36; i++)
            {
                double u = i / 35d;
                double y = .15 + .065 * Sin(phase + 7*u) + .04 * Cos(phase * 2 - u * 11);
                Light(w*u, h*y, w*.08, h*.18, i < 18 ? Colors.Aquamarine : Colors.SpringGreen,
                    .12 + .08 * Sin(phase * 2 + u * 9));
            }
        }
        if (kind == ThemeBackdrop.InkRiver)
        {
            for (int i = 0; i < 7; i++)
            {
                double u = Wrap(i / 7d + seconds / 44);
                Light(w*u, h*(.36 + .055 * (i % 4)), 330, 55, Colors.WhiteSmoke, .6 * Sin(PI*u));
            }
        }
        if (kind is ThemeBackdrop.SunsetSea or ThemeBackdrop.AuroraLake or ThemeBackdrop.InkRiver)
        {
            double horizon = kind == ThemeBackdrop.AuroraLake ? (tall ? .59 : .76)
                : kind == ThemeBackdrop.InkRiver ? (tall ? .66 : .79) : (tall ? .59 : .6);
            for (int i = 0; i < 110; i++)
            {
                double u = random.NextDouble();
                double v = random.NextDouble();
                double wave = phase * (3 + i % 4) + v * 40 + u * 16;
                double strength = Pow(Max(0, Sin(wave)), 3);
                var color = kind == ThemeBackdrop.SunsetSea ? Colors.PeachPuff :
                    kind == ThemeBackdrop.AuroraLake ? Colors.Cyan : Colors.White;
                Light(u*w + 13*Cos(wave), h*(horizon + v*(1-horizon)), 9 + v*36, 2 + 4*v, color, strength*.87);
            }
        }
        if (kind is ThemeBackdrop.RedMoon or ThemeBackdrop.StarWhale)
        {
            double p = Wrap(seconds / 7);
            var head = new Point(w*(.85 - p*.58), h*(.04 + .32*p));
            var trail = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), new Point(0,1), new Point(1,0))
                { Opacity = Sin(PI*p) };
            d.DrawLine(new Pen(trail, 3), head, new Point(head.X + w*.14, head.Y - h*.077));
            Light(head.X, head.Y, 11, 11, Colors.LightCyan, Sin(PI*p));
        }
        if (kind is ThemeBackdrop.SnowLane or ThemeBackdrop.FireflyBridge or ThemeBackdrop.RedMoon or ThemeBackdrop.StarWhale)
        {
            bool snow = kind == ThemeBackdrop.SnowLane;
            bool fireflies = kind == ThemeBackdrop.FireflyBridge;
            for (int i = 0; i < (snow ? 164 : 72); i++)
            {
                double depth = random.NextDouble();
                double u = random.NextDouble(), v = random.NextDouble();
                double beat = phase * (1 + i % 4) + u * 35;
                double x = u*w + (snow || fireflies ? 25 : 4) * Sin(beat * .5);
                double y = h * Wrap(v + seconds * (snow ? .036 + depth * .109 : fireflies ? -.022 : -.004));
                double radius = 1 + depth * (snow ? 5 : 3);
                double opacity = snow ? .4 + .55*depth : Pow(.5 + .5*Sin(beat), 2);
                var color = snow ? Colors.White : fireflies ? Colors.Gold : Colors.LightCyan;
                Light(x, y, radius*4, radius*4, color, opacity * .53);
                d.DrawEllipse(new SolidColorBrush(color) { Opacity = opacity }, null, new Point(x, y), radius, radius);
            }
        }
        d.Pop();
    }
}
