using System.Windows;
using System.Windows.Media;
using UsbDisplayHost.Core.Themes;

namespace UsbDisplayHost.Rendering.Scenes;

internal sealed partial class ScenePainter
{
    private static bool DrawStudioBackdrop(DrawingContext drawing, ThemeBackdrop kind, Rect area)
    {
        double w = area.Width, h = area.Height, unit = Math.Min(w, h);
        bool tall = h > w;
        static SolidColorBrush Fill(string hex) => new((Color)ColorConverter.ConvertFromString(hex));
        switch (kind)
        {
            case ThemeBackdrop.Ribbons:
                drawing.DrawRectangle(Gradient("#10102B", "#040419"), null, area);
                for (int i = 0; i < 90; i++)
                {
                    double t = i / 89.0;
                    var curve = new StreamGeometry();
                    using (var path = curve.Open())
                    {
                        path.BeginFigure(new Point(tall ? -w * .3 : w * .39, tall ? h * (.08 + .13 * t) : h * 1.25), false, false);
                        path.BezierTo(tall ? new Point(.55 * w, .56 * h) : new Point(w * (.48 + .48 * t), -.65 * h),
                            tall ? new Point(.62 * w, .13 * h) : new Point(.73 * w, h * (1.1 - t)),
                            tall ? new Point(1.35 * w, h * (.76 - .41 * t)) : new Point(w * (1.15 - t * .36), -.4 * h), true, true);
                    }
                    var ink = new SolidColorBrush(Color.FromArgb(186, (byte)(68 + 145 * t), (byte)(63 + 48 * t), 246));
                    drawing.DrawGeometry(null, new Pen(ink, unit * .003), curve);
                }
                return true;
            case ThemeBackdrop.Vermilion:
                drawing.DrawRectangle(Fill("#FF562D"), null, area);
                var separator = new Pen(Fill("#34190D"), unit / 220);
                drawing.DrawLine(separator, tall ? new Point(.08 * w, .5 * h) : new Point(.5 * w, 0),
                    tall ? new Point(.92 * w, .5 * h) : new Point(.5 * w, h));
                drawing.DrawEllipse(Brushes.White, null, new Point(w / 2, h / 2), unit * .036, unit * .036);
                return true;
            case ThemeBackdrop.Pixels:
                drawing.DrawRectangle(Gradient("#291652", "#180D37"), null, area);
                for (int i = 1; i < 44; i++)
                {
                    drawing.DrawRectangle(Fill("#876CB8"), null,
                        new Rect((i * 137 % 101) * w / 101, (i * i % 103) * h / 103, 4, 4));
                }
                string[] rows = ["00000100000", "00000200000", "01111111110", "01333333310", "11322322311",
                    "01333333310", "01111111110", "00022222000", "00221212200", "02222222220", "00011011000"];
                Brush[] inks = [Brushes.Transparent, Brushes.White, Fill("#47E3BD"), Fill("#432D79")];
                double block = unit * .056;
                for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < rows[y].Length; x++)
                {
                    drawing.DrawRectangle(inks[rows[y][x] - '0'], null, new Rect(
                        w * (tall ? .5 : .76) + (x - 5.5) * block, h * (tall ? .71 : .5) + (y - 5.5) * block, block, block));
                }
                return true;
            case ThemeBackdrop.Sunflower:
                drawing.DrawRectangle(Fill("#FBE68D"), null, area);
                var flower = new Point(w * (tall ? .48 : .77), h * (tall ? .62 : .33));
                var green = Fill("#124836");
                drawing.DrawLine(new Pen(green, unit * .025), flower, new Point(w * .57, h * 1.1));
                for (int i = 0; i < 12; i++)
                {
                    drawing.PushTransform(new RotateTransform(i * 30, flower.X, flower.Y));
                    if (i == 0) { drawing.DrawEllipse(green, null, new Point(flower.X + unit * .1, flower.Y + unit * .49), unit * .22, unit * .085); }
                    drawing.DrawEllipse(Fill("#FFFCE4"), null, new Point(flower.X, flower.Y - unit * .2), unit * .08, unit * .19);
                    drawing.Pop();
                }
                drawing.DrawEllipse(Fill("#FF6228"), null, flower, unit * .16, unit * .16);
                return true;
            case ThemeBackdrop.Rings:
                drawing.DrawRectangle(Fill("#091225"), null, area);
                return true;
            case ThemeBackdrop.Weather:
                drawing.DrawRectangle(Gradient("#347FFF", "#ABD9FF"), null, area);
                var sun = new Point(w * (tall ? .52 : .8), h * (tall ? .69 : .39));
                drawing.DrawEllipse(Fill("#FFDC5E"), null, sun, unit * .16, unit * .16);
                for (int i = 0; i < 18; i++)
                { drawing.DrawLine(new Pen(Brushes.White, 6), OnDial(sun, i / 18.0, unit * .2), OnDial(sun, i / 18.0, unit * .25)); }
                drawing.DrawRoundedRectangle(Fill("#E1F2FF"), null, new Rect(sun.X - unit * .13, sun.Y + unit * .13,
                    unit * .44, unit * .19), unit * .095, unit * .095);
                return true;
            case ThemeBackdrop.Paper:
                drawing.DrawRectangle(Fill("#F5F2E8"), null, area);
                return true;
            default: return false;
        }
    }

    private static readonly string[] PixelDigits =
    [
        "111101101101111", "010110010010111", "111001111100111", "111001111001111",
        "101101111001001", "111100111001111", "111100111101111", "111001001001001",
        "111101111101111", "111101111001111", "000010000010000"
    ];

    private static void DrawPixelTime(DrawingContext drawing, Rect area, DateTimeOffset time, Brush color, ThemeElement element)
    {
        string digits = time.ToString(element.Use24HourClock ? "HH:mm" : "hh:mm", System.Globalization.CultureInfo.InvariantCulture);
        bool stacked = area.Height > area.Width;
        double pixel = element.FontSize / 5.0;
        int columns = stacked ? 7 : 19;
        int rows = stacked ? 12 : 5;
        double left = (area.Width - columns * pixel) / 2, top = (area.Height - rows * pixel) / 2;
        for (int i = 0; i < digits.Length; i++)
        {
            if (stacked && i == 2) { continue; }
            string bitmap = PixelDigits[digits[i] == ':' ? 10 : digits[i] - '0'];
            int x = (stacked && i > 2 ? i - 3 : i) * 4;
            int y = stacked && i > 2 ? 7 : 0;
            for (int p = 0; p < bitmap.Length; p++)
            {
                if (bitmap[p] == '1')
                {
                    drawing.DrawRectangle(color, null, new Rect(left + (x + p % 3) * pixel,
                        top + (y + p / 3) * pixel, pixel, pixel));
                }
            }
        }
    }

    private static void DrawCalendar(DrawingContext drawing, Rect area, DateTimeOffset date, Brush foreground, double size)
    {
        double cell = Math.Min(area.Width / 7, area.Height / 6);
        double left = (area.Width - cell * 7) / 2, top = (area.Height - cell * 6) / 2;
        int offset = ((int)new DateTime(date.Year, date.Month, 1).DayOfWeek + 6) % 7;
        for (int day = 1; day <= DateTime.DaysInMonth(date.Year, date.Month); day++)
        {
            int index = offset + day - 1;
            double x = left + (index % 7 + .5) * cell, y = top + (index / 7 + .5) * cell;
            if (date.Day == day) { drawing.DrawEllipse(foreground, null, new Point(x, y), cell * .46, cell * .46); }
            var text = FittedText(day.ToString(), date.Day == day ? Brushes.White : foreground, Math.Min(size, cell * .68), cell);
            drawing.DrawText(text, new Point(x - text.Width / 2, y - text.Height / 2));
        }
    }
}
