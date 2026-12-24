using System.Collections.Immutable;
using UsbDisplayHost.Core.Configuration;

namespace UsbDisplayHost.Core.Themes;

public readonly record struct SceneCanvas(int Width, int Height)
{
    public static SceneCanvas FromPanel(int width, int height, DisplayRotation rotation) =>
        rotation is DisplayRotation.Degrees90 or DisplayRotation.Degrees270 ? new(height, width) : new(width, height);

    public SceneCanvas Transpose() => new(Height, Width);
}

public readonly record struct LayerBox(int X, int Y, int Width, int Height, int CanvasWidth, int CanvasHeight)
{
    public bool Fits() => CanvasWidth is > 0 and <= 8192 && CanvasHeight is > 0 and <= 8192
        && Width > 0 && Height > 0 && X >= 0 && Y >= 0 && X <= CanvasWidth - Width && Y <= CanvasHeight - Height;

    // 三列概览的底板和独立图层共用边界，跨比例时同步映射每条边。
    public LayerBox OnWorkbench(SceneCanvas target)
    {
        double sx = (double)target.Width / CanvasWidth, sy = (double)target.Height / CanvasHeight;
        int left = Math.Min(target.Width - 1, (int)Math.Round(X * sx));
        int top = Math.Min(target.Height - 1, (int)Math.Round(Y * sy));
        return new(left, top, Math.Max(1, (int)Math.Round((X + Width) * sx) - left),
            Math.Max(1, (int)Math.Round((Y + Height) * sy) - top), target.Width, target.Height);
    }

    public LayerBox On(SceneCanvas target)
    {
        if (CanvasWidth == target.Width && CanvasHeight == target.Height) { return this; }
        double scale = Math.Min((double)target.Width / CanvasWidth, (double)target.Height / CanvasHeight);
        int width = Math.Clamp((int)Math.Round(Width * scale), 1, target.Width);
        int height = Math.Clamp((int)Math.Round(Height * scale), 1, target.Height);
        int x = (int)Math.Round((X + Width / 2.0) * target.Width / CanvasWidth - width / 2.0);
        int y = (int)Math.Round((Y + Height / 2.0) * target.Height / CanvasHeight - height / 2.0);
        return new(Math.Clamp(x, 0, target.Width - width), Math.Clamp(y, 0, target.Height - height),
            width, height, target.Width, target.Height);
    }
}

public static class SceneLayout
{
    public static LayerBox Bounds(this ThemeElement element, SceneCanvas canvas, ThemeBackdrop? backdrop = null)
    {
        var box = canvas.Width > canvas.Height ? element.Landscape : element.Portrait;
        if (box is { } layout)
        {
            if (backdrop == ThemeBackdrop.Workbench) { return layout.OnWorkbench(canvas); }
            if (backdrop == ThemeBackdrop.Overview) { layout = OverviewLayout.Adapt(layout, canvas); }
            return layout.On(canvas);
        }
        var size = element.GetSize();
        if (element.Kind == ThemeElementKind.Image)
        {
            return new(0, 0, canvas.Width, canvas.Height, canvas.Width, canvas.Height);
        }
        return new LayerBox(element.X, element.Y, size.Width, size.Height,
            ThemeElement.CanvasWidth, ThemeElement.CanvasHeight).On(canvas);
    }

    public static ThemeElement WithBounds(this ThemeElement element, LayerBox box) =>
        box.CanvasWidth > box.CanvasHeight ? element with { Landscape = box } : element with { Portrait = box };

    public static ThemeContent.Scene Upgrade(this ThemeContent.Scene scene)
    {
        var landscape = new SceneCanvas(ThemeElement.CanvasWidth, ThemeElement.CanvasHeight);
        var portrait = new SceneCanvas(600, 1600);
        return scene with { Elements = scene.Elements.Select((element, index) => element with
        {
            Id = element.Id == Guid.Empty ? new Guid(index + 1, 0, 0, new byte[8]) : element.Id,
            Landscape = element.Landscape ?? element.Bounds(landscape),
            Portrait = element.Portrait ?? element.Bounds(portrait)
        }).ToImmutableArray() };
    }
}
