namespace WorldsYetUnseen.Client.Tests;

internal static class DisplayScaleTests
{
    private static readonly uint[] CommonDpi = [96, 120, 144, 168, 192, 240, 288];

    internal static void WindowSizesKeepTheirShapeAtCommonScales()
    {
        for (var index = 0; index < AlphaSettings.SizeCount; index++)
            foreach (var dpi in CommonDpi)
            {
                var size = (AlphaSettings.Defaults with { SizeIndex = index }).Size;
                var (width, height) = new DisplayScale(dpi).Pixels(size);
                Require(width == size.Width * dpi / 96f && width * 9 == height * 16, $"{size} at {dpi} DPI became {width}x{height}.");
            }
        Require(new DisplayScale(144).Pixels((1280, 720)) == (1920, 1080), "1280x720 at 150 % must fill 1920x1080 pixels.");
    }

    internal static void UnitsNeverExceedTheWindow()
    {
        foreach (var dpi in CommonDpi)
            for (var pixels = 0; pixels < 4000; pixels += 7)
            {
                var scale = new DisplayScale(dpi);
                Require(scale.Pixels(scale.Units(pixels)) <= pixels, $"{pixels} pixels at {dpi} DPI overflow.");
            }
    }

    internal static void MouseTurnsTheViewEquallyFar()
    {
        foreach (var dpi in CommonDpi)
        {
            var scale = new DisplayScale(dpi);
            Require(MathF.Abs(scale.Movement(scale.Pixels(80)) - 80) < 1e-3f, $"Movement differs at {dpi} DPI.");
        }
        Require(new DisplayScale(144).Movement(1) > 0, "A single pixel must still move the view.");
    }

    internal static void MissingScaleMeansStandardPixels() =>
        Require(new DisplayScale(0).Pixels(18) == 18 && new DisplayScale(0).Units(18) == 18, "Zero DPI must mean 96.");

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
