using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Rendering.Textures;

// Derives a tileable gravel ground from the gravel parts of the bundled Rocks Ground 05 maps. Patches of gravel are laid
// on a torus and joined along the path of least visible difference. All three maps use the same source texel, so color,
// relief and roughness keep belonging together. No new image data is used.
const int Size = 512, Patch = 48, Overlap = 16, Step = Patch - Overlap, Mips = 10;
if (args.Length != 2) throw new ArgumentException("Supply <OrbitDemo-asset-directory> <output-directory>.");
var limits = new TextureLimits(2 << 20, 2 << 20, 2 << 20, Size, Mips);
using var sourceManifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(args[0], "manifest.json")));
string[] names = ["diff", "normal", "rough"];
var sources = Array.ConvertAll(names, Read);
var color = sources[0];

var luminance = new double[Size * Size];
for (var i = 0; i < luminance.Length; i++) luminance[i] = (color[4 * i] + color[4 * i + 1] + color[4 * i + 2]) / 765d;
var tone = Blur(luminance, 6);
var smooth = Blur(luminance, 2.5);
var grain = Blur(luminance.Select((value, i) => (value - smooth[i]) * (value - smooth[i])).ToArray(), 5);
// Bedrock is smooth and bright. The darkest damp soil is left out too, because it would show as a repeating stain.
var gravel = new bool[Size * Size];
for (var i = 0; i < gravel.Length; i++) gravel[i] = Math.Sqrt(grain[i]) >= 0.064 && tone[i] is >= 0.33 and <= 0.54;
var mean = new double[3];
for (var i = 0; i < gravel.Length; i++)
    if (gravel[i]) for (var c = 0; c < 3; c++) mean[c] += color[4 * i + c];
for (var c = 0; c < 3; c++) mean[c] /= gravel.Count(value => value);

var candidates = new List<(int X, int Y)>();
for (var y = 0; y < Size; y++)
for (var x = 0; x < Size; x++)
{
    var other = 0;
    for (var v = 0; v < Patch; v++) for (var u = 0; u < Patch; u++) if (!gravel[At(x + u, y + v)]) other++;
    if (other < Patch * Patch / 25) candidates.Add((x, y));
}
if (candidates.Count < 1000) throw new InvalidDataException("The source holds too little gravel.");

var random = 0x9e3779b97f4a7c15UL;
var origin = new int[Size * Size];
Array.Fill(origin, -1);
var used = new List<(int X, int Y)>();
for (var row = 0; row < Size / Step; row++)
for (var column = 0; column < Size / Step; column++)
{
    int left = column * Step, top = row * Step;
    var ranked = new List<(double Cost, int X, int Y)>();
    for (var trial = 0; trial < 500; trial++)
    {
        var (x, y) = candidates[(int)(Next() % (ulong)candidates.Count)];
        ranked.Add((Cost(x, y, left, top), x, y));
    }
    ranked.Sort();
    var (_, px, py) = ranked[(int)(Next() % 4)];
    used.Add((px, py));
    Lay(px, py, left, top);
}

// Even out broad light and dark areas, which the eye finds first when a tile repeats. Work in linear light.
var ground = new byte[Size * Size * 4];
for (var c = 0; c < 3; c++)
{
    var linear = origin.Select(from => ToLinear(color[4 * from + c])).ToArray();
    var broad = Blur(linear, 24);
    var average = broad.Average();
    for (var i = 0; i < linear.Length; i++)
        ground[4 * i + c] = ToSrgb(linear[i] * Math.Pow(average / broad[i], 0.85));
}
Directory.CreateDirectory(args[1]);
var entries = new List<object>();
for (var map = 0; map < 3; map++)
{
    var tga = new byte[18 + Size * Size * 4];
    tga[2] = 2; tga[16] = 32; tga[17] = 0x28;
    BinaryPrimitives.WriteUInt16LittleEndian(tga.AsSpan(12), Size);
    BinaryPrimitives.WriteUInt16LittleEndian(tga.AsSpan(14), Size);
    for (var i = 0; i < origin.Length; i++)
    {
        var (pixels, from) = map == 0 ? (ground, i) : (sources[map], origin[i]);
        for (var c = 0; c < 3; c++) tga[18 + 4 * i + c] = pixels[4 * from + 2 - c];
        tga[18 + 4 * i + 3] = 255;
    }
    var error = TextureCooker.CookTga32(tga, new(map == 0 ? TextureColorSpace.Srgb : TextureColorSpace.Linear, Semantic(map), Mips), limits, out var cooked);
    if (error != TextureCookError.None || cooked is null) throw new InvalidDataException($"Gravel {names[map]}: {error}.");
    var file = $"gravel_{names[map]}.gwtx";
    File.WriteAllBytes(Path.Combine(args[1], file), cooked.CanonicalBytes);
    entries.Add(new { file, derivedFrom = $"rocks_ground_05_{names[map]}.gwtx", derivedFromSha256 = Digest(names[map]), cookedSha256 = Hash(cooked.CanonicalBytes) });
}
File.WriteAllText(Path.Combine(args[1], "manifest.json"), JsonSerializer.Serialize(new
{
    version = 1,
    recipe = "wyu-gravel-quilting-v1: 48-texel gravel patches, 16-texel minimum-error seams, toroidal, linear-light tone evening",
    sourcePage = "https://polyhaven.com/a/rocks_ground_05", license = "CC0-1.0", licenseUrl = "https://polyhaven.com/license",
    assets = entries,
}, Output.Options).ReplaceLineEndings("\n") + "\n");
Console.WriteLine($"Gravel ground: {candidates.Count} candidate patches, {used.Count} laid.");
return;

double Cost(int x, int y, int left, int top)
{
    double difference = 0, tint = 0;
    var overlap = 0;
    Span<double> sum = stackalloc double[3];
    for (var v = 0; v < Patch; v++)
    for (var u = 0; u < Patch; u++)
    {
        var from = At(x + u, y + v);
        for (var c = 0; c < 3; c++) sum[c] += color[4 * from + c];
        var laid = origin[At(left + u, top + v)];
        if (laid < 0) continue;
        difference += Difference(from, laid);
        overlap++;
    }
    for (var c = 0; c < 3; c++) tint += Math.Pow((sum[c] / (Patch * Patch) - mean[c]) / 255, 2);
    var repeats = used.Count(other => Wrapped(other.X - x) < Patch / 3 && Wrapped(other.Y - y) < Patch / 3);
    return (overlap == 0 ? 0 : difference / overlap) + 0.5 * tint + 0.02 * repeats;
}

void Lay(int x, int y, int left, int top)
{
    var keep = new bool[Patch, Patch];
    // Each side that already has a neighbour gets its own seam. The last row and column also meet the first ones.
    if (Laid(Overlap / 2, Patch / 2)) Seam((along, across) => (across, along), fromStart: true);
    if (Laid(Patch - 1, Patch / 2)) Seam((along, across) => (Step + across, along), fromStart: false);
    if (Laid(Patch / 2, Overlap / 2)) Seam((along, across) => (along, across), fromStart: true);
    if (Laid(Patch / 2, Patch - 1)) Seam((along, across) => (along, Step + across), fromStart: false);
    for (var v = 0; v < Patch; v++)
    for (var u = 0; u < Patch; u++)
    {
        var to = At(left + u, top + v);
        if (origin[to] < 0 || !keep[u, v]) origin[to] = At(x + u, y + v);
    }

    bool Laid(int u, int v) => origin[At(left + u, top + v)] >= 0;

    void Seam(Func<int, int, (int U, int V)> cell, bool fromStart)
    {
        var cost = new double[Patch, Overlap];
        for (var along = 0; along < Patch; along++)
        for (var across = 0; across < Overlap; across++)
        {
            var (u, v) = cell(along, across);
            var laid = origin[At(left + u, top + v)];
            cost[along, across] = laid < 0 ? 0 : Difference(At(x + u, y + v), laid);
            if (along == 0) continue;
            var best = cost[along - 1, across];
            if (across > 0) best = Math.Min(best, cost[along - 1, across - 1]);
            if (across < Overlap - 1) best = Math.Min(best, cost[along - 1, across + 1]);
            cost[along, across] += best;
        }
        var position = 0;
        for (var along = Patch - 1; along >= 0; along--)
        {
            int low = along == Patch - 1 ? 0 : Math.Max(0, position - 1), high = along == Patch - 1 ? Overlap - 1 : Math.Min(Overlap - 1, position + 1);
            position = low;
            for (var across = low + 1; across <= high; across++) if (cost[along, across] < cost[along, position]) position = across;
            for (var across = 0; across < Overlap; across++)
                if (fromStart ? across < position : across > position) { var (u, v) = cell(along, across); keep[u, v] = true; }
        }
    }
}

double Difference(int a, int b)
{
    double sum = 0;
    for (var c = 0; c < 3; c++) { var delta = (color[4 * a + c] - color[4 * b + c]) / 255d; sum += delta * delta; }
    return sum;
}

byte[] Read(string map)
{
    var index = Array.IndexOf(names, map);
    var error = TextureCooker.ReadCooked(File.ReadAllBytes(Path.Combine(args[0], $"rocks_ground_05_{map}.gwtx")), "sha256:" + Digest(map), limits, out var texture);
    if (error != TextureCookError.None || texture is not { Width: Size, Height: Size, Format: TextureFormat.Rgba8 } || texture.Semantic != Semantic(index))
        throw new InvalidDataException($"Rocks Ground 05 {map}: {error}.");
    return texture.Payload.Slice(texture.Mips[0].Offset, texture.Mips[0].ByteLength).ToArray();
}

string Digest(string map) => sourceManifest.RootElement.GetProperty("assets").EnumerateArray()
    .Single(entry => entry.GetProperty("file").GetString() == $"rocks_ground_05_{map}.gwtx").GetProperty("cookedSha256").GetString()!;

ulong Next()
{
    random ^= random << 13; random ^= random >> 7; random ^= random << 17;
    return random >> 11;
}

static TextureSemantic Semantic(int map) => map switch { 0 => TextureSemantic.Color, 1 => TextureSemantic.Normal, _ => TextureSemantic.Data };
static int At(int x, int y) => (y & (Size - 1)) * Size + (x & (Size - 1));
static int Wrapped(int delta) => Math.Min(delta & (Size - 1), -delta & (Size - 1));
static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

static double[] Blur(double[] values, double sigma)
{
    var radius = (int)Math.Ceiling(3 * sigma);
    var weights = Enumerable.Range(-radius, 2 * radius + 1).Select(i => Math.Exp(-i * i / (2 * sigma * sigma))).ToArray();
    var total = weights.Sum();
    return Pass(Pass(values, true), false);

    double[] Pass(double[] input, bool horizontal)
    {
        var output = new double[input.Length];
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        {
            double sum = 0;
            for (var i = -radius; i <= radius; i++) sum += weights[i + radius] * input[horizontal ? At(x + i, y) : At(x, y + i)];
            output[At(x, y)] = sum / total;
        }
        return output;
    }
}

static double ToLinear(byte encoded)
{
    var sample = encoded / 255d;
    return sample <= 0.04045 ? sample / 12.92 : Math.Pow((sample + 0.055) / 1.055, 2.4);
}

static byte ToSrgb(double linear) => (byte)Math.Round(255 * Math.Clamp(
    linear <= 0.0031308 ? 12.92 * linear : 1.055 * Math.Pow(linear, 1 / 2.4) - 0.055, 0, 1));

internal static class Output
{
    internal static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
}
