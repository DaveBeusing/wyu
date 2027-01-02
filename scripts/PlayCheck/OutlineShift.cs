namespace WorldsYetUnseen.PlayCheck;

/// <param name="Blocks">Blocks with an outline in the first picture.</param>
/// <param name="Lost">Share of them that the second picture does not show nearby.</param>
internal readonly record struct ShiftResult(int Blocks, double Lost, double Median, double P95, double Largest);

/// <summary>Measures in pixels how far outlines move between two pictures of the same view.</summary>
/// <remarks>Blocks are compared by correlation, so a change of brightness or contrast alone is no movement.</remarks>
internal static class OutlineShift
{
    private const int Block = 32, Reach = 8;
    // Standard deviation in levels of 255. Sky, haze and dark ground stay below it.
    private const double MinimumContrast = 6;
    private const double Found = 0.6;
    // Along a straight edge many places match equally well. The nearest of them counts.
    private const double Equal = 0.01;

    internal static ShiftResult Measure(byte[] before, byte[] after, int width, int height)
    {
        if (before.Length != width * height * 4 || after.Length != before.Length)
            throw new ArgumentException("Only pictures of the same size can be compared.", nameof(after));
        var (first, second) = (Luminance(before), Luminance(after));
        var columns = (width - 2 * Reach) / Block;
        var rows = (height - 2 * Reach) / Block;
        var shifts = new double?[Math.Max(0, columns * rows)];
        var used = new bool[shifts.Length];
        Parallel.For(0, shifts.Length, index =>
        {
            var (left, top) = (Reach + index % columns * Block, Reach + index / columns * Block);
            var (mean, deviation) = Describe(first, left, top);
            if (deviation < MinimumContrast)
                return;
            used[index] = true;
            shifts[index] = Find(left, top, mean, deviation);
        });
        var found = shifts.Where(static shift => shift.HasValue).Select(static shift => shift!.Value).Order().ToArray();
        var blocks = used.Count(static value => value);
        return new(blocks, blocks == 0 ? 0 : 1 - found.Length / (double)blocks, At(.5), At(.95), At(1));

        double At(double share) => found.Length == 0 ? 0 : found[Math.Max(0, (int)Math.Ceiling(share * found.Length) - 1)];

        double? Find(int left, int top, double mean, double deviation)
        {
            Span<double> scores = stackalloc double[(2 * Reach + 1) * (2 * Reach + 1)];
            var best = double.NegativeInfinity;
            for (var index = 0; index < scores.Length; index++)
            {
                var (x, y) = (left + index % (2 * Reach + 1) - Reach, top + index / (2 * Reach + 1) - Reach);
                var (otherMean, otherDeviation) = Describe(second, x, y);
                double product = 0;
                for (var row = 0; row < Block; row++)
                {
                    var (a, b) = ((top + row) * width + left, (y + row) * width + x);
                    for (var column = 0; column < Block; column++)
                        product += first[a + column] * second[b + column];
                }
                scores[index] = otherDeviation < 1e-3 ? -1 : (product / (Block * Block) - mean * otherMean) / (deviation * otherDeviation);
                best = Math.Max(best, scores[index]);
            }
            if (best < Found)
                return null;
            var nearest = double.PositiveInfinity;
            for (var index = 0; index < scores.Length; index++)
                if (scores[index] >= best - Equal)
                    nearest = Math.Min(nearest, double.Hypot(index % (2 * Reach + 1) - Reach, index / (2 * Reach + 1) - Reach));
            return nearest;
        }

        (double Mean, double Deviation) Describe(float[] picture, int left, int top)
        {
            double sum = 0, squares = 0;
            for (var row = top; row < top + Block; row++)
                for (var column = left; column < left + Block; column++)
                {
                    double value = picture[row * width + column];
                    (sum, squares) = (sum + value, squares + value * value);
                }
            var mean = sum / (Block * Block);
            return (mean, Math.Sqrt(Math.Max(0, squares / (Block * Block) - mean * mean)));
        }
    }

    private static float[] Luminance(byte[] pixels)
    {
        var values = new float[pixels.Length / 4];
        for (var index = 0; index < values.Length; index++)
            values[index] = .0722f * pixels[index * 4] + .7152f * pixels[index * 4 + 1] + .2126f * pixels[index * 4 + 2];
        return values;
    }
}
