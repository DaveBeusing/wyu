using System.Numerics;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>Portable checks of the composed cloud path used by the client: regional cloudiness and biome blend
/// feed the cloud recipe. Formations change without a jump, and only (seed, position, tick, fraction) select them.</summary>
internal static class ReferenceCloudWeatherContinuityTests
{
    private static readonly Guid World = new("aa0567e4-de48-416b-a55d-e21caf4fef6a");
    private static readonly ulong[] Seeds = [42, 20261111];
    // Cloudiness moves at most 1/60 per tick and sqrt(3)/256 per metre (see ReferenceWeatherDeterminismTests).
    private const double CloudinessPerTick = 1.0 / 60;
    private static readonly double CloudinessPerMetre = Math.Sqrt(3) / 256;
    // Coverage is 0.85 * smoothstep(cloudiness), with a peak slope of 1.5.
    private const double CoverageSlope = 0.85 * 1.5;
    // A weight is a / T with T >= 1, so its slope is at most the larger slope of a and T - a. The raw storm,
    // stratus and cirrus slopes are at most 1.5 / 0.35, 0.75 * (1 + storm) and 0.7; cumulus adds all three.
    private const double StormSlope = 1.5 / 0.35;
    private const double StratusSlope = 0.75 * (1 + StormSlope);
    private const double CirrusSlope = 0.7;
    private const double WeightSlope = 2 * (StormSlope + StratusSlope + CirrusSlope);
    // The biome palette holds 1,024 entries. Neighbours differ by at most a smoothstep over 32 entries plus byte
    // rounding, and the raw stratus and cirrus weights follow the blend with slope 0.5 each, never both at once.
    private const double PaletteStep = 0.5 * (1.5 / 32 + 1.0 / 255);

    internal static void FormationsChangeWithoutJumpsThroughDayAndRegions()
    {
        foreach (var seed in Seeds)
        {
            var weather = new ReferenceWeather(new ReferencePlanet(World, seed));
            var time = new Change();
            // A full day at quarter-tick steps on the spawn face and on a region corner.
            foreach (var position in new PlanetVector[] { new(0, ReferencePlanet.RadiusMeters, 0), new(128, 4094, -128) })
            {
                var previous = Recipe(weather, seed, position, 0, 0);
                for (var step = 1; step <= 36_000 * 4; step++)
                {
                    var current = Recipe(weather, seed, position, (ulong)(step / 4), step % 4 / 4.0);
                    time.Add(previous, current);
                    previous = current;
                }
            }
            Require(time.Coverage > 0 && time.Weight > 0, $"Seed {seed}: the day had no cloud change.");
            Require(time.Coverage <= CoverageSlope * CloudinessPerTick / 4 + 1e-6,
                $"Seed {seed}: coverage changed {time.Coverage} per quarter tick.");
            Require(time.Weight <= WeightSlope * CloudinessPerTick / 4 + 1e-6,
                $"Seed {seed}: a formation weight changed {time.Weight} per quarter tick.");

            // The same great circle crosses region and biome boundaries on all six faces. At 0.25 m a weight may
            // move by its cloudiness slope and one palette entry; switching formations at a boundary exceeds that.
            var coarse = Circle(weather, seed, 1);
            var fine = Circle(weather, seed, 0.25);
            Require(fine.Regions >= 100 && fine.Biomes >= 2, $"Seed {seed}: {fine.Regions} region and {fine.Biomes} biome crossings.");
            Require(coarse.Coverage <= CoverageSlope * CloudinessPerMetre * 1.01 && fine.Coverage <= coarse.Coverage,
                $"Seed {seed}: coverage changed {coarse.Coverage} per metre.");
            Require(fine.Weight <= WeightSlope * CloudinessPerMetre / 4 * 1.01 + PaletteStep,
                $"Seed {seed}: a formation weight changed {fine.Weight} per 0.25 m.");
            Console.WriteLine(FormattableString.Invariant(
                $"Clouds seed {seed}: coverage {time.Coverage:F6}, weight {time.Weight:F6} per quarter tick; coverage {coarse.Coverage:F6}, weight {coarse.Weight:F6} per metre, weight {fine.Weight:F6} per 0.25 m across {fine.Regions} regions and {fine.Biomes} dominant-biome changes."));
        }
    }

    internal static void PacingRestoreAndRevisitKeepTheRecipe()
    {
        foreach (var seed in Seeds)
        {
            var planet = new ReferencePlanet(World, seed);
            var fast = new ReferenceWeather(planet);
            var slow = new ReferenceWeather(planet);
            var visited = new List<(ulong Tick, CloudWeatherRecipe Recipe)>();
            // Seven minutes across regions at 144 Hz; the 30 Hz run shares every tenth tick.
            for (var frame = 0; frame <= 7 * 60 * 144; frame++)
            {
                var tick = (ulong)(frame * 5 / 12);
                var fraction = frame * 5 % 12 / 12.0;
                var sample = Recipe(fast, seed, Walk(tick, fraction), tick, fraction);
                if (fraction != 0 || tick % 2 != 0)
                    continue;
                var other = Recipe(slow, seed, Walk(tick, 0), tick, 0);
                if (tick % 10 != 0)
                    continue;
                Require(other == sample, $"Seed {seed}: frame pacing changed the clouds at tick {tick}.");
                visited.Add((tick, sample));
            }
            Require(visited.Count > 2_000, $"Seed {seed}: only {visited.Count} shared frames.");

            // Returning in reverse fills the weather cache in the opposite order; a restored game starts it empty.
            for (var i = visited.Count - 1; i >= 0; i--)
            {
                var (tick, expected) = visited[i];
                var position = Walk(tick, 0);
                Require(Recipe(slow, seed, position, tick, 0) == expected, $"Seed {seed}: a revisit changed tick {tick}.");
                Require(Recipe(new ReferenceWeather(planet), seed, position, tick, 0) == expected,
                    $"Seed {seed}: a restore changed tick {tick}.");
            }
        }

        static PlanetVector Walk(ulong tick, double fraction)
        {
            var x = (tick + fraction) / 60 * 4 - 800;
            return new(x, Math.Sqrt((double)ReferencePlanet.RadiusMeters * ReferencePlanet.RadiusMeters - x * x), 37.5);
        }
    }

    private static Change Circle(ReferenceWeather weather, ulong seed, double stepMetres)
    {
        var axis = Vector3.Normalize(new(1, 0.37f, -0.61f));
        var start = Vector3.Normalize(Vector3.Cross(axis, Vector3.UnitZ));
        var side = Vector3.Cross(axis, start);
        const double radius = ReferencePlanet.RadiusMeters;
        var change = new Change();
        CloudWeatherRecipe previous = default;
        (long, long, long) lastRegion = default;
        ReferenceBiome lastBiome = default;
        var steps = (int)(Math.Tau * radius / stepMetres);
        for (var i = 0; i <= steps; i++)
        {
            var (sin, cos) = Math.SinCos(i * stepMetres / radius);
            var position = new PlanetVector((start.X * cos + side.X * sin) * radius,
                (start.Y * cos + side.Y * sin) * radius, (start.Z * cos + side.Z * sin) * radius);
            var region = ((long)Math.Floor(position.X / 256 - .5), (long)Math.Floor(position.Y / 256 - .5), (long)Math.Floor(position.Z / 256 - .5));
            var biome = weather.EvaluateCloudBiome(position).Dominant;
            var current = Recipe(weather, seed, position, 1_234, 0.5);
            if (i > 0)
            {
                change.Add(previous, current);
                change.Regions += region != lastRegion ? 1 : 0;
                change.Biomes += biome != lastBiome ? 1 : 0;
            }
            (previous, lastRegion, lastBiome) = (current, region, biome);
        }
        return change;
    }

    private static CloudWeatherRecipe Recipe(ReferenceWeather weather, ulong seed, PlanetVector position, ulong tick, double fraction)
    {
        Require(ReferenceCloudWeather.TryEvaluate(seed, ReferencePlanet.RadiusMeters, tick, fraction,
            (float)weather.EvaluateCloudiness(position, tick, fraction), weather.EvaluateCloudBiome(position), out var recipe),
            $"Seed {seed}: no cloud recipe at tick {tick}.");
        return recipe;
    }

    private sealed class Change
    {
        internal double Coverage, Weight;
        internal int Regions, Biomes;

        internal void Add(in CloudWeatherRecipe a, in CloudWeatherRecipe b)
        {
            Coverage = Math.Max(Coverage, Math.Abs(b.Cumulus.Coverage - a.Cumulus.Coverage));
            Weight = Math.Max(Weight, Math.Max(
                Math.Max(Math.Abs(b.Cumulus.Weight - a.Cumulus.Weight), Math.Abs(b.Stratus.Weight - a.Stratus.Weight)),
                Math.Max(Math.Abs(b.Cirrus.Weight - a.Cirrus.Weight), Math.Abs(b.Cumulonimbus.Weight - a.Cumulonimbus.Weight))));
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
