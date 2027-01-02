namespace WorldsYetUnseen.Client;

/// <summary>
/// Converts between the units of settings and layouts and the physical pixels of a window.
/// One unit is one pixel at 100 % Windows scaling.
/// </summary>
internal readonly record struct DisplayScale(uint Dpi)
{
    internal const uint StandardDpi = 96;

    // Windows reports zero for a window that is already gone.
    private uint Effective => Dpi == 0 ? StandardDpi : Dpi;

    /// <summary>Pixels for one unit.</summary>
    internal float Factor => Effective / (float)StandardDpi;

    internal int Pixels(int units) => (int)Math.Round(units * (double)Effective / StandardDpi);
    internal (int Width, int Height) Pixels((int Width, int Height) units) => (Pixels(units.Width), Pixels(units.Height));

    /// <summary>The whole units that fit into the pixels.</summary>
    internal int Units(int pixels) => (int)((long)pixels * StandardDpi / Effective);

    /// <summary>The units of a cursor movement. The same movement then turns the view equally far at every scaling.</summary>
    internal float Movement(int pixels) => pixels * (float)StandardDpi / Effective;
}
