using System.Windows;
using System.Windows.Media;
using UsbDisplayHost.Core.Themes;
using static System.Math;

namespace UsbDisplayHost.Rendering.Scenes;

internal sealed partial class ScenePainter
{
    private static void DrawMotion(DrawingContext d, ThemeBackdrop kind, Rect area, double t)
    {
        static SolidColorBrush Paint(string hex) => new((Color)ColorConverter.ConvertFromString(hex));
        void Oval(string color, double x, double y, double rx, double ry) =>
            d.DrawEllipse(Paint(color), null, new Point(x, y), rx, ry);
        void Shape(string color, string path) => d.DrawGeometry(Paint(color), null, Geometry.Parse(path));
        void Stroke(string color, double size, string path) => d.DrawGeometry(null,
            new Pen(Paint(color), size) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Geometry.Parse(path));

        var sky = kind switch
        {
            ThemeBackdrop.Kitten => Gradient("#FFDFAC", "#FFF3D4"),
            ThemeBackdrop.Breeze => Gradient("#97D8F5", "#FFE0EB"),
            _ => Gradient("#100D34", "#39347E")
        };
        d.DrawRectangle(sky, null, area);
        bool wide = area.Width > area.Height;
        double scale = Min(area.Width, area.Height) / 600;
        d.PushTransform(new ScaleTransform(scale, scale));
        double w = area.Width / scale, h = area.Height / scale;
        double x = wide ? w * .7 : w / 2, y = wide ? h / 2 : h * .65;
        const string ink = "#302039";
        double wave = Sin(t * 2 * PI / 4);
        bool blink = t % 4 < .32;
        if (kind == ThemeBackdrop.Orbit)
        {
            for (int i = 0; i < 85; i++)
            {
                double r = 1 + i % 3;
                Oval(i % 2 == 0 ? "#B5CAFF" : "#88FFFFFF", w - (i * 193 + t * r * 4) % w, i * 317 % h, r, r);
            }
            d.PushTransform(new TranslateTransform(x, y));
            d.PushTransform(new RotateTransform(-21));
            Oval("#B585FF", 0, 0, 217, 217);
            d.DrawEllipse(Gradient("#EFADFF", "#6847D0"), null, new Point(0, 6), 215, 211);
            Stroke("#FFD0A0", 18, "M-216,-58 C-545,-22 -341,87 0,87 S545,-22 216,-58");
            Oval("#FFC477", 322 * Cos(t * PI / 6), 87 * Sin(t * PI / 6), 14, 14);
            d.Pop();
            d.PushTransform(new TranslateTransform(0, 24 * wave));
            d.PushTransform(new RotateTransform(12 + 7 * wave));
            Stroke("#E7ECFF", 56, "M-45,87 L-63,178 M43,87 L65,162 M-68,36 Q-124,39 -146,-22 M68,34 L140,75");
            Stroke("#F58F53", 12, "M-87,152 L-36,162 M35,149 L90,134 M-149,9 L-112,-11 M105,35 L83,79");
            d.DrawRoundedRectangle(Paint("#FFFFFF"), null, new Rect(-86, -25, 172, 154), 44, 44);
            d.DrawRoundedRectangle(Paint("#53568F"), null, new Rect(-43, 50, 86, 46), 10, 10);
            Oval("#89FFEB", -20, 73, 9, 9);
            Oval("#FFAE68", 8, 73, 9, 9);
            Oval("#E8F3FF", 0, -71, 133, 110);
            d.DrawEllipse(Gradient("#171A47", "#3857B4"), null, new Point(-5, -67), 109, 84);
            Stroke("#B1E9FF", 10, "M-83,-99 Q-63,-129 -25,-131");
            Oval("#82FCF5", -39, -61, 8, blink ? 2 : 16);
            Oval("#82FCF5", 22, -61, 8, blink ? 2 : 16);
            d.Pop();
            d.Pop();
            d.Pop();
        }
        else if (kind == ThemeBackdrop.Kitten)
        {
            Oval("#FFF8E7", x, y, 277, 277);
            d.DrawRectangle(Paint("#F3AE74"), null, new Rect(0, y + 178, w, h - y - 178));
            d.DrawRectangle(Paint("#D88662"), null, new Rect(0, y + 221, w, 10));
            d.PushTransform(new TranslateTransform(x, y));
            Oval("#BD654C", 0, 192, 206, 20);
            d.PushTransform(new RotateTransform(18 * wave, 118, 165));
            Stroke("#F67C38", 47, "M120,169 Q224,156 223,54");
            Stroke("#FFFAE3", 47, "M223,54 Q221,23 237,6");
            d.Pop();
            Oval("#F67C38", 0, 104, 144, 94);
            d.PushTransform(new TranslateTransform(0, 6 * wave));
            d.PushTransform(new RotateTransform(5 * Sin(t * PI / 4)));
            Shape("#FA873D", "M-172,-27 L-160,-170 Q-158,-199 -129,-181 L-53,-130 L53,-130 L129,-181 Q158,-199 160,-170 L172,-27 Z");
            Shape("#FCA998", "M-141,-62 L-136,-156 L-60,-97 M141,-62 L136,-156 L60,-97");
            Oval("#FA873D", 0, -3, 178, 139);
            Shape("#D75B28", "M-58,-133 Q-32,-64 -29,-141 L-14,-141 Q0,-36 14,-141 L29,-141 Q32,-64 58,-133 Q0,-154 -58,-133");
            Oval("#FFF6DE", 0, 61, 125, 76);
            for (int side = -1; side <= 1; side += 2)
            {
                double eye = side * 78 + 7 * wave;
                Oval(ink, eye, -4, 15, blink ? 3 : 23);
                if (!blink) { Oval("#FFFFFF", eye - 4, -13, 5, 5); }
                Oval("#FFB09E", side * 113, 27, 23, 10);
                d.PushTransform(new ScaleTransform(side, 1));
                Stroke(ink, 4, "M138,31 L197,23 M139,48 L193,57 M0,36 Q18,63 36,38");
                d.Pop();
            }
            Oval(ink, 0, 28, 13, 9);
            d.Pop();
            d.Pop();
            Oval("#FFF6DE", -75, 178, 47, 29);
            Oval("#FFF6DE", 75, 170 - 34 * Max(0, wave), 47, 32);
            d.PushTransform(new TranslateTransform(236 * wave, -207 + 32 * Sin(t * PI)));
            double wing = 13 + 6 * Cos(t * 2 * PI);
            Oval("#348C97", -wing, 0, wing, 23);
            Oval("#49BFB0", wing, 0, wing, 23);
            d.Pop();
            d.Pop();
        }
        else
        {
            Oval("#FFF7DC", x + 90, y - 109, 197, 197);
            for (int i = 0; i < 12; i++)
            {
                Oval("#66FFFFFF", w - (i * 261 + t * 10) % w, y - 162 + i % 4 * 97, 97, 12);
            }
            d.PushTransform(new TranslateTransform(x, y));
            d.PushTransform(new RotateTransform(4 * wave, -60, -90));
            Shape("#392B60", "M-154,-86 C-182,-318 137,-323 155,-86 C164,48 345,-43 438,117 Q330,74 295,100 Q381,110 426,180 Q157,113 43,221 L-180,222 Z");
            Stroke("#725390", 8, "M127,-52 C176,107 307,-45 385,107");
            d.Pop();
            Shape("#2A254B", "M-207,700 L-177,251 Q-170,136 -55,121 L58,121 Q169,123 183,248 L221,700 Z");
            Shape("#FFDBC2", "M-49,19 L52,19 L60,149 L-58,149 Z");
            Oval("#FFE4D1", -15, -32, 130, 147);
            Shape("#352953", "M-164,95 Q-219,-236 -32,-240 Q179,-273 156,111 Q63,-18 53,-143 Q28,-69 -87,-42 L-46,-106 Q-135,-45 -164,95");
            Shape("#6E5487", "M-141,-146 Q-95,-237 22,-207 Q-70,-203 -141,-146");
            for (int i = 0; i < 2; i++)
            {
                d.PushTransform(new TranslateTransform(-83 + 126 * i, 0));
                if (!blink)
                {
                    Oval(ink, 0, 2, 17, 28);
                    Oval("#576BBD", 0, 14, 13, 13);
                    Oval("#FFFFFF", 5, -10, 7, 7);
                }
                Stroke(ink, 7, blink ? "M-21,3 Q0,18 21,3" : "M-25,-18 Q-6,-32 18,-18");
                Oval("#FFB8AF", 2, 41, 26, 7);
                d.Pop();
            }
            Stroke("#AC5560", 4, "M-42,65 Q-26,77 -11,65");
            d.PushTransform(new RotateTransform(8 * wave, 95, 167));
            Shape("#E94164", "M49,131 C204,196 204,27 446,90 L390,116 L453,157 Q334,121 244,194 Q153,248 53,184 Z");
            d.Pop();
            Shape("#FD6079", "M-120,99 Q-2,161 104,97 L125,169 Q39,255 -127,170 Z");
            Stroke("#FFA495", 9, "M-98,149 Q-30,195 59,166");
            d.Pop();
            for (int i = 0; i < 35; i++)
            {
                d.PushTransform(new TranslateTransform(w - (i * 283 + t * 74) % w, (i * 193 + t * 48) % h));
                d.PushTransform(new RotateTransform(t * 90 + i * 61));
                Oval(i % 2 == 0 ? "#FFF5FA" : "#FF96BE", 0, 0, 14, 6);
                d.Pop();
                d.Pop();
            }
        }
        d.Pop();
    }
}
