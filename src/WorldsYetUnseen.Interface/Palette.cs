namespace WorldsYetUnseen.Interface;

/// <summary>A display color with straight alpha, as in an sRGB image file.</summary>
public readonly record struct Tone(byte Red, byte Green, byte Blue, byte Alpha = 255)
{
    public static Tone FromHex(uint rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    public Tone WithOpacity(float opacity) => this with { Alpha = (byte)(Math.Clamp(opacity, 0, 1) * 255 + 0.5f) };

    /// <summary>This color over an opaque one.</summary>
    public Tone Over(Tone below)
    {
        var alpha = Alpha / 255f;
        return new(Mix(Red, below.Red), Mix(Green, below.Green), Mix(Blue, below.Blue));

        byte Mix(byte above, byte under) => (byte)(above * alpha + under * (1 - alpha) + 0.5f);
    }
}

/// <summary>The colors of docs/ui-design.md. Each one has a fixed meaning, and none is the only sign of a state.</summary>
public sealed class Palette
{
    private static readonly Tone InkTone = Tone.FromHex(0x0E1416);

    private Palette(float panel, float menu) => (Panel, Menu) = (InkTone.WithOpacity(panel), InkTone.WithOpacity(menu));

    /// <summary>Range of the panel opacity in percent. Below it, text over a bright sky falls under a contrast of 4.5:1.</summary>
    public const int MinimumOpacity = 86, MaximumOpacity = 100;
    private const int MenuOpacity = 93;

    private static readonly Palette[] Opacities =
        [.. Enumerable.Range(MinimumOpacity, MaximumOpacity - MinimumOpacity + 1).Select(panel => new Palette(panel / 100f, Math.Max(panel, MenuOpacity) / 100f))];

    public static Palette Standard { get; } = WithOpacity(MinimumOpacity);

    /// <param name="panel">Opacity of the panels in percent. Menus are never more transparent than in the standard.</param>
    public static Palette WithOpacity(int panel) => Opacities[Math.Clamp(panel, MinimumOpacity, MaximumOpacity) - MinimumOpacity];

    /// <summary>Solid panels. They alone bring every text to a contrast of 7:1.</summary>
    public static Palette HighContrast { get; } = new(1, 1);

    /// <summary>Background of the HUD. Every text has it or <see cref="Menu"/> behind it.</summary>
    public Tone Panel { get; }
    public Tone Menu { get; }
    /// <summary>Text on a row that is filled with <see cref="Signal"/>.</summary>
    public Tone Ink { get; } = InkTone;
    public Tone Paper { get; } = Tone.FromHex(0xECE6D8);
    /// <summary>Secondary text and entries that are not available.</summary>
    public Tone Muted { get; } = Tone.FromHex(0xB4BBB6);
    /// <summary>Focus, chosen target and warning.</summary>
    public Tone Signal { get; } = Tone.FromHex(0xF2A33A);
    /// <summary>Lost health and errors.</summary>
    public Tone Danger { get; } = Tone.FromHex(0xFF7A66);
    /// <summary>Cold and water.</summary>
    public Tone Cold { get; } = Tone.FromHex(0x7CC4F0);
    public Tone Heat { get; } = Tone.FromHex(0xFF9A5C);
    /// <summary>Done and recovering.</summary>
    public Tone Good { get; } = Tone.FromHex(0x8FD19E);
}
