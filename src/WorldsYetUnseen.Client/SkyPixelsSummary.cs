namespace WorldsYetUnseen.Client;

internal sealed partial class SkyPixels
{
    /// <summary>Mean red, green and blue of the upper, middle and lower third, each from 0 to 255.</summary>
    internal double[] MeanBands()
    {
        var means = new double[9];
        for (var band = 0; band < 3; band++)
        {
            var (top, bottom) = (Height * band / 3, Height * (band + 1) / 3);
            long red = 0, green = 0, blue = 0;
            for (var index = top * Width * 4; index < bottom * Width * 4; index += 4)
                (blue, green, red) = (blue + Colors[index], green + Colors[index + 1], red + Colors[index + 2]);
            double count = (bottom - top) * (long)Width;
            (means[band * 3], means[band * 3 + 1], means[band * 3 + 2]) = (red / count, green / count, blue / count);
        }
        return means;
    }

    /// <summary>A picture whose pixels are the means of squares with <paramref name="scale"/> pixels per side.</summary>
    internal SkyPixels Shrink(int scale)
    {
        var (width, height) = (Width / scale, Height / scale);
        var colors = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                for (var channel = 0; channel < 4; channel++)
                {
                    var sum = 0;
                    for (var row = y * scale; row < (y + 1) * scale; row++)
                        for (var column = x * scale; column < (x + 1) * scale; column++)
                            sum += Colors[(row * Width + column) * 4 + channel];
                    colors[(y * width + x) * 4 + channel] = (byte)((sum + scale * scale / 2) / (scale * scale));
                }
        return new(width, height, colors);
    }
}
