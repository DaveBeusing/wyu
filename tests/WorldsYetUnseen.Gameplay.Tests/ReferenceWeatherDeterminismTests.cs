using System.Numerics;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>Package E portable checks: weather is a pure function of (seed, canonical position, tick, fraction).
/// Frame pacing, cache history, restore and path order cannot change it, and its change rate is bounded.</summary>
internal static class ReferenceWeatherDeterminismTests
{
    private static readonly Guid World = new("aa0567e4-de48-416b-a55d-e21caf4fef6a");
    // Density is a 60-tick linear blend of targets in [0, 1]; daylight is a smoothstep (peak slope 1.5 / 0.35)
    // of the solar elevation sine, which moves at most Tau / 36,000 per tick, scaled by 0.82 ambient.
    private const double DensityPerTick = 1.0 / 60;
    private const double TintPerTick = 0.82 * 1.5 / 0.35 * Math.Tau / 36_000;
    // Trilinear blend of 256 m regions: each axis contributes at most 1/256 per metre.
    private const double DensityPerMetre = 1.0 / 256;

    internal static void ChangeRateIsBoundedThroughDayNightAndRegions()
    {
        foreach (var seed in new ulong[] { 42, 20261111 })
        {
            var planet = new ReferencePlanet(World, seed);
            var weather = new ReferenceWeather(planet);
            double maxDensity = 0, maxTint = 0, maxSpatial = 0;
            // A full day at quarter-tick steps on the spawn face and on a region corner.
            foreach (var position in new PlanetVector[] { new(0, ReferencePlanet.RadiusMeters, 0), new(128, 4094, -128) })
            {
                var previous = weather.Evaluate(position, 0);
                for (var step = 1; step <= 36_000 * 4; step++)
                {
                    var current = weather.Evaluate(position, (ulong)(step / 4), step % 4 / 4.0);
                    maxDensity = Math.Max(maxDensity, Math.Abs(current.FogOpacity - previous.FogOpacity));
                    maxTint = Math.Max(maxTint, Math.Abs(current.Tint.X - previous.Tint.X));
                    previous = current;
                }
            }
            Require(maxDensity <= DensityPerTick / 4 + 1e-6, $"Seed {seed}: fog changed {maxDensity} per quarter tick.");
            Require(maxTint <= TintPerTick / 4 + 1e-6, $"Seed {seed}: daylight changed {maxTint} per quarter tick.");
            Require(maxDensity > 0 && maxTint > 0, $"Seed {seed}: the day had no weather or daylight change.");

            // A ground-level great circle through all six faces crosses many region boundaries in every axis.
            const double stepMetres = 1;
            var steps = (int)(Math.Tau * ReferencePlanet.RadiusMeters / stepMetres);
            var axis = Vector3.Normalize(new(1, 0.37f, -0.61f));
            var start = Vector3.Normalize(Vector3.Cross(axis, Vector3.UnitZ));
            ReferenceAtmosphere? last = null;
            var crossings = 0;
            (long, long, long) lastRegion = default;
            for (var i = 0; i <= steps; i++)
            {
                var direction = Vector3.Transform(start, Quaternion.CreateFromAxisAngle(axis, (float)(i * stepMetres / ReferencePlanet.RadiusMeters)));
                var position = new PlanetVector(direction.X * (double)ReferencePlanet.RadiusMeters,
                    direction.Y * (double)ReferencePlanet.RadiusMeters, direction.Z * (double)ReferencePlanet.RadiusMeters);
                var current = weather.Evaluate(position, 1_234, 0.5);
                var region = ((long)Math.Floor(position.X / 256 - .5), (long)Math.Floor(position.Y / 256 - .5), (long)Math.Floor(position.Z / 256 - .5));
                if (i > 0 && region != lastRegion)
                    crossings++;
                lastRegion = region;
                if (last is { } before)
                    maxSpatial = Math.Max(maxSpatial, Math.Abs(current.FogOpacity - before.FogOpacity));
                last = current;
            }
            // The float rotation adds a little to the nominal one-metre step.
            Require(crossings >= 100, $"Seed {seed}: the path crossed only {crossings} region boundaries.");
            Require(maxSpatial <= Math.Sqrt(3) * DensityPerMetre * stepMetres * 1.01, $"Seed {seed}: fog changed {maxSpatial} per metre.");
            Console.WriteLine(FormattableString.Invariant(
                $"Package E seed {seed}: max fog {maxDensity:F6}/quarter tick, tint {maxTint:F6}/quarter tick, fog {maxSpatial:F6}/m across {crossings} region crossings."));
        }
    }

    internal static void FramePacingCacheHistoryAndRestoreDoNotChangeWeather()
    {
        foreach (var seed in new ulong[] { 42, 20261111 })
        {
            var planet = new ReferencePlanet(World, seed);
            var slow = new ReferenceWeather(planet);
            var fast = new ReferenceWeather(planet);
            var compared = 0;
            // Seven simulated minutes walking across regions: 30 Hz frames advance two ticks, 144 Hz frames 5/12 tick.
            // Every ten ticks both frame rates land on the same exact time and must agree bit for bit.
            for (var frame = 0; frame <= 7 * 60 * 144; frame++)
            {
                var tick = (ulong)(frame * 5 / 12);
                var fraction = frame * 5 % 12 / 12.0;
                var fastSample = fast.Evaluate(Walk(tick, fraction), tick, fraction);
                if (fraction == 0 && tick % 2 == 0)
                {
                    var slowSample = slow.Evaluate(Walk(tick, 0), tick);
                    if (tick % 10 == 0)
                    {
                        Require(slowSample == fastSample, $"Seed {seed}: frame pacing changed tick {tick}.");
                        compared++;
                    }
                }
            }
            Require(compared > 2_000, $"Seed {seed}: only {compared} shared frames.");

            // Restore is a fresh instance; replaying in reverse fills the cache in the opposite order.
            var restored = new ReferenceWeather(planet);
            for (var tick = 25_200UL; tick > 0; tick -= 30)
            {
                var position = Walk(tick, 0.25);
                var expected = fast.Evaluate(position, tick, 0.25);
                Require(restored.Evaluate(position, tick, 0.25) == expected && new ReferenceWeather(planet).Evaluate(position, tick, 0.25) == expected,
                    $"Seed {seed}: restore or replay order changed tick {tick}.");
                Require(restored.EvaluateCloudiness(position, tick, 0.25) == fast.EvaluateCloudiness(position, tick, 0.25),
                    $"Seed {seed}: cloudiness depended on history at tick {tick}.");
            }
        }

        static PlanetVector Walk(ulong tick, double fraction)
        {
            // 4 m/s along +X across the spawn face; the canonical position is all the weather sees.
            var x = (tick + fraction) / 60 * 4 - 800;
            var y = Math.Sqrt((double)ReferencePlanet.RadiusMeters * ReferencePlanet.RadiusMeters - x * x);
            return new(x, y, 37.5);
        }
    }

    internal static void OldSavesStartAtTheDocumentedNoonPhase()
    {
        // Saves without an environment clock restore at InitialTick: the sun stands at the +Y spawn zenith.
        Require(ReferenceWeather.InitialTick == 9_000, "The documented start phase changed.");
        var sun = ReferenceWeather.SunDirection(ReferenceWeather.InitialTick);
        Require(Vector3.Distance(sun, Vector3.UnitY) < 1e-6f, $"Start-phase sun was {sun}.");
        var weather = new ReferenceWeather(new ReferencePlanet(World, 42));
        var spawn = new PlanetVector(0, ReferencePlanet.RadiusMeters, 0);
        var noon = weather.Evaluate(spawn, ReferenceWeather.InitialTick);
        // Daylight repeats each 36,000-tick day; regional weather deliberately does not.
        Require(noon.Tint.X >= 0.9999f && noon.Tint == weather.Evaluate(spawn, ReferenceWeather.InitialTick + 36_000).Tint,
            "The start phase was not full daylight or the day length changed.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
