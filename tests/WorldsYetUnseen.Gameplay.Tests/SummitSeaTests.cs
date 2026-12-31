using System.Diagnostics;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>The world with continents and a sea needs a dry start for every seed, and its ground may never change.</summary>
internal static class SummitSeaTests
{
    private static readonly Guid World = new("5d0f6d0a-0c7c-4a53-9a0e-5a1f6f7a4c11");

    internal static void IdentityIsFrozen()
    {
        var planet = new ReferencePlanet(World, 42, ReferenceWorld.SummitSea);
        var far = new ReferencePlanet(World, 42);
        Check(planet.Descriptor.PlanetId != far.Descriptor.PlanetId && planet.HasSea && !far.HasSea && far.Climate is null,
            "The two worlds share an identity.");
        Check(planet.Descriptor.ParameterSha256 == "e63be41bcc3beb507659d52020e3bf5162cf5080e146ff3ed0d18929f09c7f0b", $"The ground of saved worlds changed: {planet.Descriptor.ParameterSha256}.");
    }

    // The whole suite checks fewer seeds, because each one builds its first terrain.
    internal static void SeedsStartDryAndLevel(int seeds)
    {
        var (scenic, second, longest) = (0, 0, 0d);
        Parallel.For(0, seeds, new ParallelOptions { MaxDegreeOfParallelism = 2 }, index =>
        {
            // Small numbers and scattered ones, as players type them and as the menu draws them.
            var seed = index % 2 == 0 ? (ulong)index : unchecked((ulong)index * 0x9E3779B97F4A7C15UL);
            var planet = new ReferencePlanet(World, seed, ReferenceWorld.SummitSea);
            var search = Stopwatch.StartNew();
            Check(planet.PredictSpawn() is not null, $"Seed {seed} has no start.");
            var spent = search.Elapsed.TotalMilliseconds;
            PlanetVector? foot = null;
            var loads = 0;
            foreach (var candidate in planet.FindSpawnCandidates())
            {
                loads++;
                ConnectedPlanetTests.PublishAsync(planet.Field, VolumeStreamingSelection.Select(planet.Descriptor, candidate, planet.StartHeading(candidate)),
                    terrain => foot = planet.TryConfirmSpawn(terrain, candidate, out var spawn) ? spawn.Foot : null).GetAwaiter().GetResult();
                if (foot is not null || loads == 8)
                    break;
            }
            Check(foot is not null, $"Seed {seed} has no confirmed start.");
            var start = foot!.Value;
            var height = Length(start) - planet.Descriptor.RadiusMeters;
            var climate = planet.Climate!.Evaluate(start);
            Check(height is > 2.5 and < 42, $"Seed {seed} starts at a height of {height}.");
            Check(climate.Temperature is > 7.5 and < 22.5 && climate.Snow == 0, $"Seed {seed} starts at {climate.Temperature} °C.");
            Check(start.Y > .65 * planet.Descriptor.RadiusMeters && start.Y > Math.Abs(start.X), $"Seed {seed} does not start at noon.");
            var heading = planet.StartHeading(start);
            Check(Math.Abs(Length(heading) - 1) < 1e-9 && Math.Abs(Dot(heading, start)) < 1e-6, $"Seed {seed} looks into the ground.");
            lock (World.GetType())
            {
                scenic += Enumerable.Range(1, 40).Any(step => planet.GroundHeight(Along(start, heading, step * 10)) < -2) ? 1 : 0;
                second += loads > 1 ? 1 : 0;
                longest = Math.Max(longest, spent);
            }
        });
        Console.WriteLine(FormattableString.Invariant(
            $"{seeds} starts, {scenic} look at the water, {second} needed a second place, longest search {longest:0} ms"));
        Check(scenic >= seeds * 9 / 10, "Too few starts look at the water.");
        Check(second <= seeds / 20, "Too many starts load terrain for nothing.");
    }

    internal static void NearFarAndOrbitAgree()
    {
        var planet = new ReferencePlanet(World, 42, ReferenceWorld.SummitSea);
        var biomes = new ReferenceBiomes(planet);
        int sea = 0, snow = 0, mountains = 0;
        var worst = 0d;
        const int samples = 4000;
        for (var index = 0; index < samples; index++)
        {
            var x = (2 * index + 1d) / samples - 1;
            var ring = Math.Sqrt(1 - x * x);
            var direction = new PlanetVector(x, ring * Math.Cos(index * 2.399963229728653), ring * Math.Sin(index * 2.399963229728653));
            var place = Along(default, direction, planet.Descriptor.RadiusMeters);
            place = Along(default, direction, planet.Descriptor.RadiusMeters + planet.DistantHeight(place));
            var height = planet.DistantHeight(place);
            Check(planet.SampleDistantLandform(planet.Descriptor.SampleAt(place).Vertex).Elevation == Math.Round(height * PlanetDensityField.UnitsPerCell),
                "The globe has another height.");
            if (index % 20 == 0)
                worst = Math.Max(worst, Math.Abs(planet.GroundHeight(place) - height));
            sea += height < 0 ? 1 : 0;
            mountains += height > 60 ? 1 : 0;
            var climate = planet.Climate!.Evaluate(place);
            snow += height > 3 && climate.Snow > .5 ? 1 : 0;
            Check(biomes.Color(place, 1) == planet.Climate.Color(place, 1), "The globe and the ground use other colors.");
            var blend = biomes.Evaluate(place);
            Check(blend.Meadow + blend.Steppe + blend.Highland == 255, "The three biomes do not share the whole place.");
        }
        Console.WriteLine(FormattableString.Invariant($"sea {sea * 100d / samples:0} %, high mountains {mountains * 100d / samples:0.0} %, snow on land {snow * 100d / samples:0.0} %, the globe differs by at most {worst:0.0} m"));
        Check(worst < 10, "Coasts and mountains from orbit are not those on the ground.");
        Check(sea is > samples * 40 / 100 and < samples * 65 / 100, "The sea has the wrong size.");
        Check(mountains > samples / 100 && snow > samples / 50, "The world has no mountains or no snow.");
    }

    internal static void PlantsFollowTheClimate()
    {
        var random = new Random(7);
        var groves = new ReferenceGroves(42, 8192);
        double Share(ClimateSample climate, double height, ReferencePlant plant, uint ordinal)
        {
            var count = 0;
            for (var index = 0; index < 4000; index++)
            {
                // Trees stand in groups, so only places all over the planet show the share of a climate.
                var up = Along(default, new(random.NextDouble() - .5, random.NextDouble() - .5, random.NextDouble() - .5), 1);
                up = Along(default, up, 1 / Length(up));
                count += ReferencePlants.Choose(climate, groves, up, height, ordinal, unchecked((ulong)random.NextInt64()), out _) == plant ? 1 : 0;
            }
            return count / 4000d;
        }
        static ClimateSample Pure(ClimateZone zone, double snow = 0)
        {
            var weights = new ClimateWeights();
            weights[(int)zone] = 255;
            return new(10, .5, snow, zone, weights);
        }

        double Trees(ClimateZone zone) => Share(Pure(zone), 10, ReferencePlant.Tree, 7);
        double Grass(ClimateZone zone) => Share(Pure(zone), 10, ReferencePlant.Grass, 0);
        Check(Trees(ClimateZone.TropicalForest) > .6 && Trees(ClimateZone.TemperateForest) > .6 && Trees(ClimateZone.Taiga) > .5,
            $"Forests have no trees: {Trees(ClimateZone.TropicalForest):F2}, {Trees(ClimateZone.TemperateForest):F2}, {Trees(ClimateZone.Taiga):F2}.");
        Check(Trees(ClimateZone.Meadow) is > .1 and < .5 && Trees(ClimateZone.Savanna) is > .05 and < .3, $"Open land is a forest: {Trees(ClimateZone.Meadow):F2}, {Trees(ClimateZone.Savanna):F2}.");
        Check(Trees(ClimateZone.Desert) == 0 && Trees(ClimateZone.Ice) == 0 && Trees(ClimateZone.Tundra) == 0, "Trees grow in the desert or on the ice.");
        Check(Grass(ClimateZone.Meadow) > .85 && Grass(ClimateZone.Desert) < .1 && Grass(ClimateZone.Ice) == 0, "Grass ignores the climate.");
        foreach (var plant in new[] { ReferencePlant.Fern, ReferencePlant.Bush })
        {
            Check(Share(Pure(ClimateZone.TemperateForest), 10, plant, 0) > .05 && Share(Pure(ClimateZone.TropicalForest), 10, plant, 0) > .05, $"No {plant} grows in a forest.");
            Check(Share(Pure(ClimateZone.Desert), 10, plant, 0) + Share(Pure(ClimateZone.Tundra), 10, plant, 0) + Share(Pure(ClimateZone.Taiga, 1), 10, plant, 0) == 0,
                $"{plant} grows in the desert or in snow.");
        }
        Check(Share(Pure(ClimateZone.TemperateForest), 10, ReferencePlant.DeadWood, 7) is > .02 and < .15 &&
            Share(Pure(ClimateZone.TemperateForest), 10, ReferencePlant.DeadWood, 0) == 0 && Share(Pure(ClimateZone.Steppe), 10, ReferencePlant.DeadWood, 7) == 0,
            "Fallen trunks lie in the wrong places.");
        Check(Share(Pure(ClimateZone.Taiga, 1), 10, ReferencePlant.Grass, 0) == 0, "Grass stands on closed snow.");
        foreach (var zone in Enum.GetValues<ClimateZone>())
        for (var ordinal = 0u; ordinal < 8; ordinal++)
        {
            Check(Share(Pure(zone), 1.2, ReferencePlant.Tree, ordinal) + Share(Pure(zone), 1.2, ReferencePlant.Grass, ordinal) + Share(Pure(zone), 1.2, ReferencePlant.Fern, ordinal) == 0, "Plants grow on the beach.");
            Check(Share(Pure(zone), -5, ReferencePlant.Tree, ordinal) + Share(Pure(zone), -5, ReferencePlant.Grass, ordinal) == 0, "Plants grow in the sea.");
        }
    }

    private static PlanetVector Along(PlanetVector place, PlanetVector direction, double distance) =>
        new(place.X + direction.X * distance, place.Y + direction.Y * distance, place.Z + direction.Z * distance);

    private static double Dot(PlanetVector a, PlanetVector b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    private static double Length(PlanetVector place) => Math.Sqrt(Dot(place, place));

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
