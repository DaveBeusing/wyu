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
        Check(planet.Descriptor.ParameterSha256 == "873e8cb449ac1288d383ec109faf5fe0a1d18afa498328f335801ff3ee92d4fa", $"The ground of saved worlds changed: {planet.Descriptor.ParameterSha256}.");
        var alpine = new ReferencePlanet(World, 42, ReferenceWorld.AlpineSummitSea);
        Check(alpine.Descriptor.PlanetId == planet.Descriptor.PlanetId && alpine.HasSea && alpine.Name == planet.Name, "New worlds are not Summit Sea.");
        Check(alpine.HasHighMountains && !planet.HasHighMountains && !far.HasHighMountains, "The wrong world has high mountains.");
        // It covers every height of the relief maps.
        Check(alpine.Descriptor.ParameterSha256 == "8adc6bb61fcd12cb7d3ac3a9c03881e354389a1923fb4c88e3d86f08cab2b42d", $"The ground of saved worlds with high mountains changed: {alpine.Descriptor.ParameterSha256}.");
    }

    // The home beacon of a loaded world comes from its seed again. A different search would move it away from where the player began.
    internal static void StartsAreFrozen()
    {
        (ulong Seed, PlanetVector Start, PlanetVector High)[] frozen =
        [
            (0, new(-4226.685, 6422.440, -2879.041), new(-4183.799, 6978.490, -1082.769)),
            (1, new(-5167.615, 5741.368, 2741.198), new(5410.774, 6060.160, -1120.255)),
            (66, new(4450.893, 6540.646, 2142.564), new(-4571.596, 6800.618, 374.552)),
            (ulong.MaxValue, new(-4715.876, 5796.807, -3404.606), new(-4826.553, 6619.253, -441.927)),
            // The first places of the low world: one has water before the ore.
            (1906020184575502131, new(-5017.181, 5750.871, -2997.434), new(-5017.181, 5750.871, -2997.434)),
            // Only the finer search finds a place at the sea.
            (2, new(3276.715, 7445.494, -1022.450), new(3786.471, 7225.973, 804.182)),
            (150, new(3253.023, 7102.718, -2519.015), new(3954.822, 6338.039, -3408.079)),
            // Ore is rare in the mild parts of this planet.
            (1590, new(3607.854, 7030.266, -2180.125), new(3947.669, 6326.576, -3401.914)),
            // No place at the sea has ore and coal.
            (16911503352091354625, new(3030.904, 6015.357, -4683.314), new(3030.904, 6015.357, -4683.314)),
        ];
        foreach (var (seed, start, high) in frozen)
        {
            var found = new ReferencePlanet(World, seed, ReferenceWorld.SummitSea).PredictSpawn()!.Value;
            Check(Length(Along(found, start, -1)) < .01, $"The start of saved worlds with seed {seed} moved to {found}.");
            var alpine = new ReferencePlanet(World, seed, ReferenceWorld.AlpineSummitSea).PredictSpawn()!.Value;
            Check(Length(Along(alpine, high, -1)) < .01, $"The start of saved worlds with high mountains and seed {seed} moved to {alpine}.");
        }
    }

    // The whole suite checks fewer seeds, because each one builds its first terrain.
    internal static void SeedsStartDryAndLevel(int seeds)
    {
        var (scenic, mountains, second, longest, supplied, farthest) = (0, 0, 0, 0d, 0, 0d);
        Parallel.For(0, seeds, new ParallelOptions { MaxDegreeOfParallelism = 2 }, index =>
        {
            // Small numbers and scattered ones, as players type them and as the menu draws them.
            var seed = index % 2 == 0 ? (ulong)index : unchecked((ulong)index * 0x9E3779B97F4A7C15UL);
            var planet = new ReferencePlanet(World, seed, ReferenceWorld.AlpineSummitSea);
            var search = Stopwatch.StartNew();
            Check(planet.PredictSpawn() is not null, $"Seed {seed} has no start.");
            var spent = search.Elapsed.TotalMilliseconds;
            // The host and the plants use the same search. The places after the first one continue it.
            if (index < 8)
            {
                var places = planet.FindSpawnCandidates().Take(3).ToArray();
                Check(places[0] == planet.PredictSpawn() && places.Distinct().Count() == places.Length, $"Seed {seed} has two different starts.");
            }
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
            var (ore, coal) = (Nearest(planet, start, ReferenceTerrainMaterial.EmberOre), Nearest(planet, start, ReferenceTerrainMaterial.Coal));
            Check(CanWalk(planet, start, ReferenceTerrainMaterial.EmberOre) && CanWalk(planet, start, ReferenceTerrainMaterial.Coal),
                $"Seed {seed} has water between the start and ore or coal.");
            lock (World.GetType())
            {
                supplied += ore is not null && coal is not null ? 1 : 0;
                farthest = Math.Max(farthest, Math.Max(ore ?? 0, coal ?? 0));
                // More than 14 degrees above the horizon, beyond the curve of the planet.
                var mountain = Enumerable.Range(4, 13).Select(static step => step * 200d).Any(distance =>
                    planet.DistantHeight(Along(start, heading, distance)) - height > distance * (.25 + distance / (2 * planet.Descriptor.RadiusMeters)) - 3);
                mountains += mountain ? 1 : 0;
                scenic += mountain || Enumerable.Range(1, 40).Any(step => planet.GroundHeight(Along(start, heading, step * 10)) < -2) ? 1 : 0;
                second += loads > 1 ? 1 : 0;
                longest = Math.Max(longest, spent);
            }
        });
        Console.WriteLine(FormattableString.Invariant(
            $"{seeds} starts, {mountains} look at a high mountain and {scenic - mountains} at the water, {second} needed a second place, {supplied} have ore and coal within {farthest:0} m, longest search {longest:0} ms"));
        Check(supplied == seeds, "A start has no ore or no coal nearby.");
        Check(scenic >= seeds * 95 / 100 && mountains >= seeds * 80 / 100, "Too few starts look at a mountain or the water.");
        Check(second <= seeds / 20, "Too many starts load terrain for nothing.");
    }

    // Distance along the ground to the nearest deposit of a kind.
    private static double? Nearest(ReferencePlanet planet, PlanetVector place, ReferenceTerrainMaterial material)
    {
        var found = new PlanetDeposit[32];
        foreach (var deposit in found.AsSpan(0, planet.FindDeposits(place, ReferencePlanet.DepositReachMeters, found)))
            if (deposit.Material == (ushort)material)
                return Math.Acos(Math.Min(1, Dot(place, new(deposit.X, deposit.Y, deposit.Z)) / Length(place))) * planet.Descriptor.RadiusMeters;
        return null;
    }

    // Follows the exact ground in steps of 8 m. Water deeper than 1.3 m makes a player swim, and walking ends at 45 degrees.
    private static bool CanWalk(ReferencePlanet planet, PlanetVector start, ReferenceTerrainMaterial material)
    {
        const double step = 8;
        const int reach = 75;
        var radius = planet.Descriptor.RadiusMeters;
        var up = Along(default, start, 1 / Length(start));
        var east = Along(default, new(up.Y, -up.X, 0), 1 / Math.Sqrt(up.X * up.X + up.Y * up.Y));
        var north = new PlanetVector(up.Y * east.Z - up.Z * east.Y, up.Z * east.X - up.X * east.Z, up.X * east.Y - up.Y * east.X);
        var found = new PlanetDeposit[32];
        var goals = found[..planet.FindDeposits(start, ReferencePlanet.DepositReachMeters, found)].Where(deposit => deposit.Material == (ushort)material)
            .Select(deposit => Along(default, new(deposit.X, deposit.Y, deposit.Z), radius)).ToArray();
        var seen = new HashSet<(int, int)> { (0, 0) };
        var open = new PriorityQueue<(int X, int Y, double Height), double>();
        open.Enqueue((0, 0, Length(start) - radius), 0);
        while (open.TryDequeue(out var at, out _))
            for (var turn = 0; turn < 4; turn++)
            {
                var (x, y) = (at.X + (turn == 0 ? 1 : turn == 1 ? -1 : 0), at.Y + (turn == 2 ? 1 : turn == 3 ? -1 : 0));
                if (x * x + y * y > reach * reach || seen.Contains((x, y)))
                    continue;
                var place = Along(Along(Along(default, up, radius), east, x * step), north, y * step);
                place = Along(default, place, radius / Length(place));
                var height = planet.GroundHeight(place);
                if (planet.WaterLevel(place) - height > 1.3 || height - at.Height > step)
                    continue;
                seen.Add((x, y));
                var left = goals.Min(goal => Length(Along(goal, place, -1)));
                if (left < step)
                    return true;
                open.Enqueue((x, y, height), left);
            }
        return false;
    }

    internal static void NearFarAndOrbitAgree()
    {
        var planet = new ReferencePlanet(World, 42, ReferenceWorld.AlpineSummitSea);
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

    // The ground adds small forms that the globe leaves out. They may move a coast by a few steps, never a continent or a snow field.
    internal static void CoastsAndSnowFieldsFromOrbitAreThoseOnTheGround()
    {
        foreach (var seed in new ulong[] { 42, 20261110 })
        {
            var planet = new ReferencePlanet(World, seed, ReferenceWorld.AlpineSummitSea);
            var radius = planet.Descriptor.RadiusMeters;
            const int samples = 4000;
            int coasts = 0, sea = 0, white = 0, moved = 0, zones = 0;
            double highest = 0, warmer = 0;
            for (var index = 0; index < samples; index++)
            {
                var place = Scattered(index, samples, radius);
                var distant = planet.DistantHeight(place);
                var ground = planet.GroundHeight(place);
                if (distant < 0 != ground < 0)
                {
                    coasts++;
                    highest = Math.Max(highest, Math.Max(Math.Abs(distant), Math.Abs(ground)));
                }
                sea += ground < 0 ? 1 : 0;
                var far = planet.Climate!.Evaluate(Along(default, place, (radius + distant) / radius));
                var near = planet.Climate.Evaluate(Along(default, place, (radius + ground) / radius));
                warmer = Math.Max(warmer, Math.Abs(far.Temperature - near.Temperature));
                white += ground > 3 && near.Snow > .5 ? 1 : 0;
                moved += ground > 3 && near.Snow > .5 != far.Snow > .5 ? 1 : 0;
                zones += far.Dominant != near.Dominant ? 1 : 0;
            }
            Console.WriteLine(FormattableString.Invariant(
                $"seed {seed}: of {samples} places {sea} lie in the sea and {white} under snow on land; from orbit {coasts} change between land and sea (up to {highest:0.0} m high), {moved} between snow and bare ground, {zones} their zone, at most {warmer:0.0} °C"));
            Check(coasts <= samples / 100 && highest < 1, "From orbit a coast lies elsewhere than on the ground.");
            Check(sea > samples / 3 && white > samples / 50 && moved <= white / 50, "From orbit a snow field lies elsewhere than on the ground.");
            Check(zones <= samples / 100 && warmer < 1.5, "From orbit another climate shows than on the ground.");
        }
    }

    // Near meshes store a place as an offset from a render origin. The globe asks for the whole planet at once from several threads.
    internal static void OriginOrderAndThreadsDoNotChangeTheClimate()
    {
        const int samples = 6000;
        foreach (var seed in new ulong[] { 42, 20261110 })
        {
            var planet = new ReferencePlanet(World, seed, ReferenceWorld.AlpineSummitSea);
            var places = Enumerable.Range(0, samples).Select(index =>
            {
                var place = Scattered(index, samples, planet.Descriptor.RadiusMeters);
                return Along(default, place, 1 + planet.DistantHeight(place) / planet.Descriptor.RadiusMeters);
            }).ToArray();
            var first = new ReferenceBiomes(planet);
            var expected = places.Select(place => Look(planet, first, place)).ToArray();

            var second = new ReferencePlanet(World, seed, ReferenceWorld.AlpineSummitSea);
            var biomes = new ReferenceBiomes(second);
            var found = new PlaceLook[samples];
            Parallel.For(0, samples, index => found[samples - 1 - index] = Look(second, biomes, places[samples - 1 - index]));
            Check(found.SequenceEqual(expected), "The order or the thread changed a place.");

            // The offset loses less than a hundredth of a millimetre. Neither climate nor color may depend on that.
            var (moved, farthest, warmer, otherZone, color) = (0, 0d, 0d, 0, 0);
            foreach (var origin in new PlanetVector[] { new(0, 0, 0), new(32.1, 8160.7, 16.3), new(-2048.9, 3504.2, 976.6), new(8192.3, 0, -8192.3) })
                for (var index = 0; index < samples; index++)
                {
                    var place = places[index];
                    // As a mesh does it: an offset in single precision beside a corner that moves with the origin.
                    PlanetVector corner = new(Math.Floor(place.X / 32) * 32, Math.Floor(place.Y / 32) * 32, Math.Floor(place.Z / 32) * 32);
                    var (x, y, z) = ((float)(place.X - corner.X), (float)(place.Y - corner.Y), (float)(place.Z - corner.Z));
                    PlanetVector drawn = new(corner.X - origin.X, corner.Y - origin.Y, corner.Z - origin.Z);
                    PlanetVector back = new(drawn.X + origin.X + x, drawn.Y + origin.Y + y, drawn.Z + origin.Z + z);
                    var look = Look(second, biomes, back);
                    moved += back != place ? 1 : 0;
                    farthest = Math.Max(farthest, Length(Along(back, place, -1)));
                    warmer = Math.Max(warmer, Math.Abs(look.Temperature - expected[index].Temperature));
                    otherZone += look.Zone != expected[index].Zone ? 1 : 0;
                    color = Math.Max(color, Math.Max(Step(look.Color, expected[index].Color), Step(look.Globe, expected[index].Globe)));

                    int Step(uint a, uint b) => Enumerable.Range(0, 3).Max(part => Math.Abs((int)(a >> 8 * part & 0xff) - (int)(b >> 8 * part & 0xff)));
                }
            Console.WriteLine(FormattableString.Invariant(
                $"seed {seed}: {moved} of {4 * samples} places move by up to {farthest * 1e6:0.0} µm with the render origin; at most {warmer:0.0000000} °C, {otherZone} other zones and {color} color steps"));
            Check(moved > 2 * samples && farthest < 1e-5 && warmer < 1e-4 && otherZone == 0 && color <= 1, "The render origin changed the climate or a color.");
        }
    }

    private readonly record struct PlaceLook(double Temperature, double Moisture, double Snow, ClimateZone Zone, ulong Weights, byte Last, uint Color, uint Globe);

    private static PlaceLook Look(ReferencePlanet planet, ReferenceBiomes biomes, PlanetVector place)
    {
        var climate = planet.Climate!.Evaluate(place);
        var copy = climate.Weights;
        ReadOnlySpan<byte> weights = copy;
        return new(climate.Temperature, climate.Moisture, climate.Snow, climate.Dominant, BitConverter.ToUInt64(weights), weights[8],
            biomes.Color(place, 1), biomes.GlobeColor(place, 1));
    }

    private static PlanetVector Scattered(int index, int samples, double radius)
    {
        var x = (2 * index + 1d) / samples - 1;
        var ring = Math.Sqrt(1 - x * x);
        return new(x * radius, ring * Math.Cos(index * 2.399963229728653) * radius, ring * Math.Sin(index * 2.399963229728653) * radius);
    }

    internal static void LakesHoldWaterAboveTheSea()
    {
        LakesHoldWaterAboveTheSea(ReferenceWorld.SummitSea);
        LakesHoldWaterAboveTheSea(ReferenceWorld.AlpineSummitSea);
    }

    private static void LakesHoldWaterAboveTheSea(ReferenceWorld world)
    {
        // Close enough to find a narrow way out. Steps of 15 degrees miss some on a few lakes of both worlds.
        const int sides = 96;
        var planet = new ReferencePlanet(World, 42, world);
        var radius = planet.Descriptor.RadiusMeters;
        Check(new ReferencePlanet(World, 42).WaterLevel(new(0, 4096, 0)) is null, "Far Horizon has water.");
        var lakes = new HashSet<PlanetLake>();
        var found = new PlanetLake[64];
        for (var index = 0; index < 600; index++)
        {
            var x = (2 * index + 1d) / 600 - 1;
            var ring = Math.Sqrt(1 - x * x);
            var place = new PlanetVector(x * radius, radius * ring * Math.Cos(index * 2.399963229728653), radius * ring * Math.Sin(index * 2.399963229728653));
            foreach (var lake in found.AsSpan(0, planet.FindLakes(place, 1200, found)))
                lakes.Add(lake);
        }
        var fewest = sides;
        double lowestBank = 99, farBank = 99, deepest = 0, highest = 0;
        var white = 0;
        foreach (var lake in lakes)
        {
            var axis = new PlanetVector(lake.X, lake.Y, lake.Z);
            var side = Along(default, new(axis.Y, -axis.X, 0), 1 / Length(new(axis.Y, -axis.X, 0)));
            var other = new PlanetVector(axis.Y * side.Z - axis.Z * side.Y, axis.Z * side.X - axis.X * side.Z, axis.X * side.Y - axis.Y * side.X);
            var middle = Along(default, axis, radius);
            var bed = planet.GroundHeight(middle);
            Check(planet.WaterLevel(middle) == lake.LevelCells && bed < lake.LevelCells - 3, $"A lake at {lake.LevelCells:0} m has its bed at {bed:0} m.");
            deepest = Math.Max(deepest, lake.LevelCells - bed);
            highest = Math.Max(highest, lake.LevelCells);
            // The bed is shore and floor, never grass or snow. Its color comes from the depth below its own water.
            var floor = planet.Climate!.Color(Along(default, axis, radius + bed), (ushort)ReferenceTerrainMaterial.Basalt);
            white += (floor & 0xff) > 170 ? 1 : 0;
            Check(!ReferenceSnowfall.Covers(planet, Along(default, axis, radius + bed)), "Snow covers the bed of a lake.");
            var exits = 0;
            for (var turn = 0; turn < sides; turn++)
            {
                var (sine, cosine) = Math.SinCos(turn * Math.Tau / sides);
                PlanetVector At(double distance) => Along(Along(middle, side, cosine * distance), other, sine * distance);
                Check(planet.WaterLevel(At(lake.RadiusCells - 1)) == lake.LevelCells && planet.WaterLevel(At(lake.RadiusCells + 1)) != lake.LevelCells,
                    "The water does not end at the radius of the lake.");
                // From where a swimmer begins to stand to two metres above the water. Walking ends at 45 degrees.
                var steepest = 0d;
                var previous = planet.GroundHeight(At(0)) - lake.LevelCells;
                for (var distance = 1; distance < lake.RadiusCells && previous < 2; distance++)
                {
                    var next = planet.GroundHeight(At(distance)) - lake.LevelCells;
                    if (next > -1.2) steepest = Math.Max(steepest, next - previous);
                    previous = next;
                }
                exits += steepest < .9 ? 1 : 0;
                lowestBank = Math.Min(lowestBank, planet.GroundHeight(At(lake.RadiusCells)) - lake.LevelCells);
                farBank = Math.Min(farBank, planet.DistantHeight(At(lake.RadiusCells)) - lake.LevelCells);
            }
            fewest = Math.Min(fewest, exits);
        }
        Console.WriteLine(FormattableString.Invariant(
            $"{world}: {lakes.Count} lakes up to {highest:0} m above the sea and {deepest:0} m deep, banks at least {lowestBank:0.0} m high, {farBank:0.0} m from afar, {fewest} of {sides} sides lead out"));
        Check(lakes.Count > 60 && highest > 40, "The mountains have no lakes.");
        Check(lowestBank > 2, "The water of a lake ends in the air.");
        // About 13 m of the shore.
        Check(fewest >= 4, "A swimmer cannot leave a lake.");
        Check(farBank > 0, "From afar the water of a lake ends in the air.");
        Check(white == 0, $"{white} lakes have snow on their bed.");
    }

    internal static void SmallThingsFollowTheClimate()
    {
        var detail = new ReferenceDetail(42, 8192);
        double[] Shares(ClimateZone zone, ClimateZone other = default, byte part = 0, double snow = 0, double height = 10, bool lake = false, double level = 1, double temperature = 10)
        {
            var weights = new ClimateWeights();
            weights[(int)other] = part;
            weights[(int)zone] = (byte)(255 - part);
            var climate = new ClimateSample(temperature, .5, snow, zone, weights);
            var random = new Random(12);
            var shares = new double[(int)ReferenceDetailKind.None + 1];
            for (var index = 0; index < 4000; index++)
            {
                var up = Along(default, new(random.NextDouble() - .5, random.NextDouble() - .5, random.NextDouble() - .5), 1);
                up = Along(default, up, 1 / Length(up));
                shares[(int)detail.Choose(climate, up, height, lake, level, unchecked((ulong)random.NextInt64(long.MinValue, long.MaxValue)))] += 1 / 4000d;
            }
            return shares;
        }

        // The mark of each land, and what never grows there.
        foreach (var (zone, marks, missing) in new (ClimateZone, ReferenceDetailKind[], ReferenceDetailKind[])[]
        {
            (ClimateZone.Tundra, [ReferenceDetailKind.Moss, ReferenceDetailKind.Stones], [ReferenceDetailKind.Branches, ReferenceDetailKind.Mushrooms, ReferenceDetailKind.YoungSpruce]),
            (ClimateZone.Taiga, [ReferenceDetailKind.YoungSpruce, ReferenceDetailKind.Branches, ReferenceDetailKind.Moss], [ReferenceDetailKind.Agave, ReferenceDetailKind.LargeLeaves]),
            (ClimateZone.Steppe, [ReferenceDetailKind.DryShrub, ReferenceDetailKind.TallHerbs], [ReferenceDetailKind.Mushrooms, ReferenceDetailKind.Moss]),
            (ClimateZone.Meadow, [ReferenceDetailKind.TallHerbs], [ReferenceDetailKind.Agave, ReferenceDetailKind.DryShrub]),
            (ClimateZone.TemperateForest, [ReferenceDetailKind.Branches, ReferenceDetailKind.YoungBroadleaf, ReferenceDetailKind.Mushrooms], [ReferenceDetailKind.Agave, ReferenceDetailKind.DryShrub]),
            (ClimateZone.Desert, [ReferenceDetailKind.Stones, ReferenceDetailKind.DryShrub, ReferenceDetailKind.Agave], [ReferenceDetailKind.YoungBroadleaf, ReferenceDetailKind.Moss, ReferenceDetailKind.TallHerbs]),
            (ClimateZone.Savanna, [ReferenceDetailKind.DryShrub], [ReferenceDetailKind.YoungSpruce, ReferenceDetailKind.Moss]),
            (ClimateZone.TropicalForest, [ReferenceDetailKind.LargeLeaves, ReferenceDetailKind.Branches], [ReferenceDetailKind.YoungSpruce, ReferenceDetailKind.Agave]),
        })
        {
            var found = Shares(zone);
            Check(marks.All(kind => found[(int)kind] > .05) && missing.All(kind => found[(int)kind] == 0) && found[(int)ReferenceDetailKind.Seaweed] == 0,
                $"{zone} has the wrong things on its ground: {string.Join(' ', found.Select(static share => share.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)))}.");
        }
        Check(Shares(ClimateZone.Ice)[(int)ReferenceDetailKind.None] > .85, "Things lie on the ice.");

        // A border has the marks of both lands, each rarer than in its own.
        var (border, meadow, savanna) = (Shares(ClimateZone.Meadow, ClimateZone.Savanna, 127), Shares(ClimateZone.Meadow), Shares(ClimateZone.Savanna));
        Check(border[(int)ReferenceDetailKind.TallHerbs] is var herbs && herbs > .05 && herbs < meadow[(int)ReferenceDetailKind.TallHerbs] &&
            border[(int)ReferenceDetailKind.DryShrub] is var shrubs && shrubs > .05 && shrubs < savanna[(int)ReferenceDetailKind.DryShrub], "A border does not mix its lands.");

        // Snow buries plants, walls stay bare, and only the sea throws something ashore.
        var winter = Shares(ClimateZone.Taiga, snow: 1);
        Check(winter[(int)ReferenceDetailKind.YoungSpruce] + winter[(int)ReferenceDetailKind.Moss] + winter[(int)ReferenceDetailKind.Mushrooms] == 0, "Plants stand on closed snow.");
        Check(Shares(ClimateZone.Meadow, level: .7)[(int)ReferenceDetailKind.None] > .999 && Shares(ClimateZone.Meadow, height: .1)[(int)ReferenceDetailKind.None] > .999, "Things lie on a wall or in the water.");
        Check(Shares(ClimateZone.Meadow, height: .6)[(int)ReferenceDetailKind.Seaweed] > .2 && Shares(ClimateZone.Meadow, height: 1.2) is var high &&
            high[(int)ReferenceDetailKind.Seaweed] == 0 && high[(int)ReferenceDetailKind.Branches] > .2, "The sea leaves nothing on its beach.");
        Check(Shares(ClimateZone.Meadow, height: .6, lake: true)[(int)ReferenceDetailKind.None] > .999 && Shares(ClimateZone.Ice, height: .6, temperature: -8)[(int)ReferenceDetailKind.None] > .999,
            "Seaweed lies at a lake or on ice.");
    }

    internal static void GroundCoverFollowsTheClimate()
    {
        var cover = new ReferenceCover(42, 8192);
        static ClimateSample Mixed(ClimateZone zone, ClimateZone other = default, byte part = 0, double snow = 0)
        {
            var weights = new ClimateWeights();
            weights[(int)other] = part;
            weights[(int)zone] = (byte)(255 - part);
            return new(10, .5, snow, zone, weights);
        }

        // The same places for every climate, all over the planet.
        double[] Shares(ClimateSample climate, double height = 10, bool lake = false, double level = 1)
        {
            var random = new Random(11);
            var shares = new double[(int)ReferenceCoverKind.None + 1];
            for (var index = 0; index < 4000; index++)
            {
                var up = Along(default, new(random.NextDouble() - .5, random.NextDouble() - .5, random.NextDouble() - .5), 1);
                up = Along(default, up, 1 / Length(up));
                shares[(int)cover.Choose(climate, up, height, lake, level, unchecked((ulong)random.NextInt64(long.MinValue, long.MaxValue)))] += 1 / 4000d;
            }
            return shares;
        }
        static double Of(double[] shares, params ReadOnlySpan<ReferenceCoverKind> kinds)
        {
            var sum = 0d;
            foreach (var kind in kinds)
                sum += shares[(int)kind];
            return sum;
        }

        var meadow = Shares(Mixed(ClimateZone.Meadow));
        Check(Of(meadow, ReferenceCoverKind.None) < .1 && Of(meadow, ReferenceCoverKind.Turf) > .5 &&
            Of(meadow, ReferenceCoverKind.Flowers) > .05, "A meadow is not a closed cover with flowers.");
        Check(Of(Shares(Mixed(ClimateZone.Savanna)), ReferenceCoverKind.TallGrass) > .4 && Of(Shares(Mixed(ClimateZone.Steppe)), ReferenceCoverKind.TallGrass) > .3, "Dry grassland has no tall grass.");
        Check(Of(Shares(Mixed(ClimateZone.TropicalForest)), ReferenceCoverKind.ForestFloor) > .5, "The rain forest has no forest floor.");
        Check(Of(Shares(Mixed(ClimateZone.Tundra)), ReferenceCoverKind.Heath) > .3, "Tundra has no heath.");
        var desert = Shares(Mixed(ClimateZone.Desert));
        Check(Of(desert, ReferenceCoverKind.None) > .35 && Of(desert, ReferenceCoverKind.Pebbles) > .35 && Of(desert, ReferenceCoverKind.Turf, ReferenceCoverKind.Flowers, ReferenceCoverKind.ForestFloor) == 0,
            "A desert is green.");
        Check(Of(Shares(Mixed(ClimateZone.Ice)), ReferenceCoverKind.None) > .9, "Plants grow on the ice.");

        // A border has both covers, each thinner than in its own land.
        var (border, savanna) = (Shares(Mixed(ClimateZone.Meadow, ClimateZone.Savanna, 127)), Shares(Mixed(ClimateZone.Savanna)));
        foreach (var kind in new[] { ReferenceCoverKind.Turf, ReferenceCoverKind.TallGrass, ReferenceCoverKind.Pebbles })
            Check(Of(border, kind) > Math.Min(Of(meadow, kind), Of(savanna, kind)) && Of(border, kind) < Math.Max(Of(meadow, kind), Of(savanna, kind)), $"{kind} does not blend at the border of two climates.");

        var snow = Shares(Mixed(ClimateZone.Meadow, snow: 1));
        Check(Of(snow, ReferenceCoverKind.None) > .95, "Grass stands on closed snow.");
        Check(Of(Shares(Mixed(ClimateZone.Meadow), level: .7), ReferenceCoverKind.None) > .9999, "Cover grows on steep rock.");
        Check(Of(Shares(Mixed(ClimateZone.Meadow), height: -.1), ReferenceCoverKind.None) > .9999, "Cover grows in the sea.");
        var beach = Shares(Mixed(ClimateZone.Meadow), height: .6);
        Check(Of(beach, ReferenceCoverKind.Pebbles) is > .1 and < .25 && Of(beach, ReferenceCoverKind.Pebbles, ReferenceCoverKind.None) > .9999, "A beach has more than pebbles.");
        Check(Of(Shares(Mixed(ClimateZone.Meadow), height: 0, lake: true), ReferenceCoverKind.Reeds) is > .1 and < .75, "No reeds grow in groups at a lake.");
        Check(Of(Shares(Mixed(ClimateZone.Meadow), height: -.5, lake: true), ReferenceCoverKind.None) > .9999, "Reeds grow in deep water.");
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

        double Crowns(ClimateZone zone, ReferencePlant plant, double height = 20) => Share(Pure(zone), height, plant, 7);
        double Broadleaves(ClimateZone zone) => Crowns(zone, ReferencePlant.Broadleaf) + Crowns(zone, ReferencePlant.Acacia) + Crowns(zone, ReferencePlant.Palm);
        double Spruces(ClimateZone zone) => Share(Pure(zone), 20, ReferencePlant.Tree, 7);
        double Trees(ClimateZone zone) => Spruces(zone) + Broadleaves(zone);
        double Grass(ClimateZone zone) => Share(Pure(zone), 10, ReferencePlant.Grass, 0);
        Check(Trees(ClimateZone.TropicalForest) > .6 && Trees(ClimateZone.TemperateForest) > .6 && Trees(ClimateZone.Taiga) > .5,
            $"Forests have no trees: {Trees(ClimateZone.TropicalForest):F2}, {Trees(ClimateZone.TemperateForest):F2}, {Trees(ClimateZone.Taiga):F2}.");
        Check(Trees(ClimateZone.Meadow) is > .1 and < .5 && Trees(ClimateZone.Savanna) is > .05 and < .3, $"Open land is a forest: {Trees(ClimateZone.Meadow):F2}, {Trees(ClimateZone.Savanna):F2}.");
        Check(Trees(ClimateZone.Desert) == 0 && Trees(ClimateZone.Ice) == 0 && Trees(ClimateZone.Tundra) == 0, "Trees grow in the desert or on the ice.");
        Check(Grass(ClimateZone.Meadow) > .85 && Grass(ClimateZone.Desert) < .1 && Grass(ClimateZone.Ice) == 0, "Grass ignores the climate.");
        double Mix(ClimateZone zone) => 1 / (1 + Spruces(zone) / Broadleaves(zone));
        Check(Mix(ClimateZone.Taiga) < .02 && Mix(ClimateZone.TemperateForest) is > .4 and < .8 && Mix(ClimateZone.TropicalForest) == 1 && Mix(ClimateZone.Savanna) == 1,
            $"Trees ignore the climate: {Mix(ClimateZone.Taiga):F2}, {Mix(ClimateZone.TemperateForest):F2}, {Mix(ClimateZone.TropicalForest):F2}, {Mix(ClimateZone.Savanna):F2}.");
        Check(Crowns(ClimateZone.Savanna, ReferencePlant.Acacia) > .7 * Trees(ClimateZone.Savanna), "Savannas have no flat trees.");
        Check(Crowns(ClimateZone.TropicalForest, ReferencePlant.Palm) / Trees(ClimateZone.TropicalForest) is > .1 and < .4 &&
            Crowns(ClimateZone.TropicalForest, ReferencePlant.Palm, 3) > .6 * Trees(ClimateZone.TropicalForest), "Palms do not stand in rain forests and most of all at their coast.");
        Check(Crowns(ClimateZone.TemperateForest, ReferencePlant.Acacia) + Crowns(ClimateZone.TemperateForest, ReferencePlant.Palm, 3) == 0 && Crowns(ClimateZone.Meadow, ReferencePlant.Palm, 3) == 0, "Warm trees grow in cool land.");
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
            Check(Share(Pure(zone), 1.2, ReferencePlant.Tree, ordinal) + Share(Pure(zone), 1.2, ReferencePlant.Broadleaf, ordinal) + Share(Pure(zone), 1.2, ReferencePlant.Grass, ordinal) + Share(Pure(zone), 1.2, ReferencePlant.Fern, ordinal) == 0, "Plants grow on the beach.");
            Check(Share(Pure(zone), -5, ReferencePlant.Tree, ordinal) + Share(Pure(zone), -5, ReferencePlant.Broadleaf, ordinal) + Share(Pure(zone), -5, ReferencePlant.Grass, ordinal) == 0, "Plants grow in the sea.");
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
