using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace WorldsYetUnseen.PlayCheck;

/// <summary>A part of a picture, as shares of its width and height.</summary>
internal readonly record struct Region(double Left, double Top, double Right, double Bottom);

/// <summary>A captured client area with 4 bytes per pixel: blue, green, red, unused.</summary>
internal sealed class Picture
{
    private readonly byte[] _pixels;

    internal Picture(int width, int height, byte[] pixels)
    {
        if (width <= 0 || height <= 0 || pixels.Length != width * height * 4)
            throw new ArgumentException("The pixels do not match the picture size.", nameof(pixels));
        (Width, Height, _pixels) = (width, height, pixels);
    }

    internal int Width { get; }
    internal int Height { get; }

    /// <summary>Mean brightness and its standard deviation, each from 0 to 255.</summary>
    internal (double Mean, double Deviation) Brightness(Region region)
    {
        double sum = 0, squares = 0;
        long count = 0;
        var (left, top, right, bottom) = Bounds(region);
        for (var y = top; y < bottom; y++)
            for (var x = left; x < right; x++)
            {
                var value = Luminance((y * Width + x) * 4);
                sum += value;
                squares += value * value;
                count++;
            }
        var mean = sum / count;
        return (mean, Math.Sqrt(Math.Max(0, squares / count - mean * mean)));
    }

    /// <summary>Mean absolute difference per color channel, from 0 to 255.</summary>
    internal double Difference(Picture other, Region region)
    {
        if (other.Width != Width || other.Height != Height)
            throw new ArgumentException("Only pictures of the same size can be compared.", nameof(other));
        long sum = 0, count = 0;
        var (left, top, right, bottom) = Bounds(region);
        for (var y = top; y < bottom; y++)
            for (var x = left; x < right; x++)
                for (var channel = 0; channel < 3; channel++)
                {
                    var index = (y * Width + x) * 4 + channel;
                    sum += Math.Abs(_pixels[index] - other._pixels[index]);
                    count++;
                }
        return sum / (double)count;
    }

    /// <summary>Share of pixels that are darker here by at least <paramref name="levels"/> of 255, minus the share that is
    /// brighter by as much. Drifting fog and flicker change both and cancel out. A shadow only darkens.</summary>
    internal double Darkened(Picture before, Region region, double levels)
    {
        if (before.Width != Width || before.Height != Height)
            throw new ArgumentException("Only pictures of the same size can be compared.", nameof(before));
        long balance = 0, count = 0;
        var (left, top, right, bottom) = Bounds(region);
        for (var y = top; y < bottom; y++)
            for (var x = left; x < right; x++)
            {
                var index = (y * Width + x) * 4;
                var change = before.Luminance(index) - Luminance(index);
                balance += change >= levels ? 1 : change <= -levels ? -1 : 0;
                count++;
            }
        return balance / (double)count;
    }

    /// <summary>The largest difference in any band of a tenth of the height. The horizon moves with the slope of the ground.</summary>
    internal double LargestBandDifference(Picture other, double left, double right) =>
        Enumerable.Range(0, 19).Max(step => Difference(other, new(left, step / 20d, right, step / 20d + .1)));

    internal void WritePng(Stream stream)
    {
        stream.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), Height);
        (header[8], header[9]) = (8, 2);
        WriteChunk(stream, "IHDR", header);
        using var data = new MemoryStream();
        using (var packed = new ZLibStream(data, CompressionLevel.Fastest, leaveOpen: true))
        {
            var row = new byte[1 + Width * 3];
            for (var y = 0; y < Height; y++)
            {
                for (var x = 0; x < Width; x++)
                    for (var channel = 0; channel < 3; channel++)
                        row[1 + x * 3 + channel] = _pixels[(y * Width + x) * 4 + 2 - channel];
                packed.Write(row);
            }
        }
        WriteChunk(stream, "IDAT", data.ToArray());
        WriteChunk(stream, "IEND", []);
    }

    private double Luminance(int index) => 0.0722 * _pixels[index] + 0.7152 * _pixels[index + 1] + 0.2126 * _pixels[index + 2];

    private (int Left, int Top, int Right, int Bottom) Bounds(Region region)
    {
        var (left, top) = ((int)(region.Left * Width), (int)(region.Top * Height));
        var (right, bottom) = ((int)(region.Right * Width), (int)(region.Bottom * Height));
        return left >= 0 && top >= 0 && right <= Width && bottom <= Height && left < right && top < bottom
            ? (left, top, right, bottom) : throw new ArgumentOutOfRangeException(nameof(region));
    }

    private static void WriteChunk(Stream stream, string name, byte[] data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        stream.Write(number);
        byte[] body = [.. Encoding.ASCII.GetBytes(name), .. data];
        stream.Write(body);
        var crc = uint.MaxValue;
        foreach (var value in body)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
                crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
        }
        BinaryPrimitives.WriteUInt32BigEndian(number, ~crc);
        stream.Write(number);
    }
}
