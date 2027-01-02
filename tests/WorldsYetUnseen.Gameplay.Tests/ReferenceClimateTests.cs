using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class ReferenceClimateTests
{
    private const double Radius = 8192;
    private static readonly ulong[] Seeds = [42, 20261111, ulong.MaxValue];

    internal static void ZonesFollowLatitudeAndHeight()
    {
        foreach (var seed in Seeds)
        {
            var climate = new ReferenceClimate(seed, Radius);
            var alps = new ReferenceClimate(seed, Radius, highMountains: true);
            double equator = 0, middle = 0, pole = 0;
            const int count = 400;
            for (var i = 0; i < count; i++)
            {
                equator += climate.Evaluate(At(0, i, count, 0)).Temperature / count;
                middle += climate.Evaluate(At(45, i, count, 0)).Temperature / count;
                pole += climate.Evaluate(At(i % 2 == 0 ? 84 : -84, i, count, 0)).Temperature / count;
            }
            Require(equator is > 23 and < 33 && middle is > 6 and < 16 && pole is > -19 and < -9,
                $"Seed {seed}: {equator:F1}, {middle:F1} and {pole:F1} °C.");
            for (var i = 0; i < 100; i++)
            {
                var low = climate.Evaluate(At(45, i, 100, 0));
                var high = climate.Evaluate(At(45, i, 100, 130));
                // Small patches differ by up to 2.2 °C between two heights.
                Require(Math.Abs(low.Temperature - high.Temperature - 130 * ReferenceClimate.LossPerMeter) < 2.3, "Height did not cool the air as documented.");
                // High mountains are as cold at 416 m, so their snow lies higher.
                var alpine = alps.Evaluate(At(45, i, 100, 130 * ReferenceClimate.LossPerMeter / ReferenceClimate.HighMountainLossPerMeter));
                Require(Math.Abs(alpine.Temperature - high.Temperature) < 2.3, "High mountains did not cool the air as documented.");
                Require(climate.Evaluate(At(0, i, 100, 1)).Snow == 0, "Snow lay on warm low ground.");
            }
            Require(Enumerable.Range(0, 100).All(i => climate.Evaluate(At(88, i, 100, 40)).Snow > .5), "A pole had no snow.");
            Require(Enumerable.Range(0, 100).Count(i => climate.Evaluate(At(45, i, 100, 130)).Snow > .5) > 50, "Mountains of the middle latitudes had no snow.");
        }
    }

    internal static void EveryZoneAppearsAndBlends()
    {
        var found = new Dictionary<ClimateZone, int>();
        foreach (var seed in Seeds)
        {
            var climate = new ReferenceClimate(seed, Radius);
            var counts = new int[ReferenceClimate.Zones];
            const int total = 40_000;
            for (var i = 0; i < total; i++)
            {
                var sample = climate.Evaluate(Spread(i, total, 6));
                counts[(int)sample.Dominant]++;
                var sum = 0;
                foreach (var weight in sample.Weights)
                    sum += weight;
                Require(sum == 255, "Zone weights did not sum to 255.");
                Require(sample.Weights[(int)ClimateZone.Desert] == 0 ||
                    sample.Weights[(int)ClimateZone.Ice] + sample.Weights[(int)ClimateZone.Tundra] == 0, "A desert touched the ice.");
                Require(sample.Moisture is >= 0 and <= 1 && sample.Snow is >= 0 and <= 1, "A climate value left its range.");
            }
            Console.WriteLine($"Climate {seed}: " + string.Join(", ", counts.Select((n, zone) => $"{(ClimateZone)zone} {100.0 * n / total:F1} %")));
            for (var zone = 0; zone < counts.Length; zone++)
                if (counts[zone] > total / 200)
                    found[(ClimateZone)zone] = found.GetValueOrDefault((ClimateZone)zone) + 1;
        }
        Require(Enum.GetValues<ClimateZone>().All(zone => found.GetValueOrDefault(zone) >= 2), "A zone was missing on two of three planets.");
    }

    internal static void NeighboursNeverJump()
    {
        var climate = new ReferenceClimate(42, Radius);
        for (var walk = 0; walk < 60; walk++)
        {
            var angle = walk * .7;
            var previous = Place(0);
            for (var step = 1; step < 800; step++)
            {
                // A quarter of a metre per step, with a slope of 45 degrees. A shore is never that steep without turning to rock.
                var next = Place(step);
                var a = climate.Color(previous, 1);
                var b = climate.Color(next, 1);
                for (var shift = 0; shift < 24; shift += 8)
                    Require(Math.Abs(Display(a >> shift) - Display(b >> shift)) <= 28, $"The ground color jumped from {a:x8} to {b:x8}.");
                Require(Math.Abs((climate.Surface(previous, 1) >> 24) - (double)(climate.Surface(next, 1) >> 24)) <= 24, "The strength of the fine structure jumped.");
                previous = next;
            }

            static double Display(uint channel) => 255 * Math.Pow((channel & 255) / 255d, 1 / 2.2);

            PlanetVector Place(int step)
            {
                var latitude = -80 + walk * 2.7 + step * .25 / Radius * 180 / Math.PI;
                // One in five from below the seaweed to above the beach.
                return At(latitude, angle, Math.Tau, step <= 560 ? -24 + step * .05 : 4 + (step - 560) * .25);
            }
        }
    }

    internal static void OrderThreadsAndHistoryDoNotMatter()
    {
        var points = Enumerable.Range(0, 20_000).Select(i => Spread(i, 20_000, i % 90)).ToArray();
        foreach (var seed in Seeds)
        {
            var climate = new ReferenceClimate(seed, Radius, position => Math.Abs(position.Z) / Radius);
            var serial = points.Select(point => climate.Color(point, 1, .9)).ToArray();
            var shared = new ReferenceClimate(seed, Radius, position => Math.Abs(position.Z) / Radius);
            var parallel = new uint[points.Length];
            Parallel.For(0, points.Length, i => parallel[points.Length - 1 - i] = shared.Color(points[points.Length - 1 - i], 1, .9));
            Require(serial.SequenceEqual(parallel), "The order of evaluation changed the climate.");

            // Repeated questions of one thread must keep planet, material and steepness apart.
            var other = new ReferenceClimate(seed ^ 1, Radius);
            for (var i = 0; i < 200; i++)
            {
                Require(shared.Color(points[i * 100], 1, .9) == serial[i * 100], "A recent color was wrong.");
                var plain = shared.Color(points[i * 100], 1);
                var foreign = other.Color(points[i * 100], 1);
                Require(plain == new ReferenceClimate(seed, Radius, position => Math.Abs(position.Z) / Radius).Color(points[i * 100], 1) &&
                    foreign == new ReferenceClimate(seed ^ 1, Radius).Color(points[i * 100], 1) &&
                    other.Color(points[i * 100], 1) == foreign && shared.Color(points[i * 100], 1) == plain, "Recent colors mixed two questions.");
            }
        }
    }

    internal static void WarmPlacesDoNotAllocate()
    {
        var climate = new ReferenceClimate(42, Radius);
        var points = Enumerable.Range(0, 1024).Select(i => new PlanetVector(i % 32, Radius + 3, i / 32)).ToArray();
        uint sum = 0;
        foreach (var point in points)
            sum |= climate.Color(point, 1);
        var before = GC.GetAllocatedBytesForCurrentThread();
        foreach (var point in points)
            sum |= climate.Color(point, 1) + (uint)climate.Evaluate(point).Dominant;
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Require(allocated == 0 && sum != 0, $"The climate allocated {allocated} bytes.");
    }

    internal static void SnowRockAndShoresColorTheGround()
    {
        var climate = new ReferenceClimate(42, Radius);
        var pole = new PlanetVector(Radius + 30, 0, 0);
        Require(Green(climate.Color(pole, 1)) > 215, "Level ground at the pole was not white.");
        Require(Green(climate.Color(pole, 1, .3)) < 60, "A wall held snow.");
        Require(climate.Color(new(0, Radius + 20, 0), (ushort)ReferenceTerrainMaterial.OchreStone) != climate.Color(new(0, Radius + 20, 0), 1), "Ochre had no tint.");
        var beach = climate.Color(new(0, Radius + 1, 0), 1);
        var deep = climate.Color(new(0, Radius - 40, 0), 1);
        Require(new[] { pole, new(0, Radius + .2, 0), new(0, Radius + 20, 0) }.All(place => climate.Color(place, 1) >> 24 == 255 &&
            climate.Color(place, 1) == (0xff000000u | climate.Surface(place, 1))), "The strength of the fine structure leaked into the ground color.");
        Require(Grain(pole) is > 70 and < 85 && Grain(new(0, Radius + .2, 0)) is > 110 and < 120 && Grain(new(0, Radius - 40, 0)) is > 110 and < 120 &&
            Grain(new(0, Radius + 20, 0)) == 255 && Grain(pole, .3) == 255 && Grain(new(0, Radius + .2, 0), .3) == 255,
            "Snow and sand must be smoother than soil and rock.");
        uint Grain(PlanetVector place, double level = 1) => climate.Surface(place, 1, level) >> 24;
        Require((beach & 255) > 140 && (deep & 255) < 40, "A warm beach was not sand, or the deep sea floor not dark.");
        Require(ReferenceClimate.SnowShare(3) == 0 && ReferenceClimate.SnowShare(-2) == 1 && ReferenceClimate.SnowShare(.5) is > .4 and < .6,
            "Rain and snow changed at the wrong temperature.");
        var sample = climate.Evaluate(new(0, Radius, 0));
        Require(ReferenceClimate.AirTemperature(sample, 1, 0) > ReferenceClimate.AirTemperature(sample, -1, 0), "Noon was not warmer than midnight.");
        Rejects(() => ReferenceClimate.AirTemperature(sample, 2, 0));
        Rejects(() => ReferenceClimate.AirTemperature(sample, 0, double.NaN));
        Rejects(() => climate.Evaluate(default));
        Rejects(() => _ = new ReferenceClimate(1, double.NaN));

        static uint Green(uint color) => color >> 8 & 255;
    }

    internal static void SlopesShowEarthAndLayersOfRock()
    {
        var climate = new ReferenceClimate(42, Radius);
        int dry = 0, cold = 0, earth = 0, places = 0;
        double warmRed = 0, coldRed = 0, range = 0, jump = 0;
        for (var index = 0; index < 400; index++)
        {
            // From the equator to the pole.
            double angle = index / 400d * Math.PI / 2, turn = index * 2.399963;
            PlanetVector At(double height) => new((Radius + height) * Math.Sin(angle), (Radius + height) * Math.Cos(angle) * Math.Cos(turn),
                (Radius + height) * Math.Cos(angle) * Math.Sin(turn));
            var sample = climate.Evaluate(At(40));
            var wall = climate.Color(At(40), 1, .4);
            var redness = (double)(wall & 255) / (wall >> 16 & 255);
            if (sample.Temperature > 20 && sample.Moisture < .4)
                (dry, warmRed) = (dry + 1, warmRed + redness);
            if (sample.Temperature < 2)
                (cold, coldRed) = (cold + 1, coldRed + redness);
            if (sample.Snow == 0)
            {
                places++;
                // A slope of 23 degrees has less green than level ground. It is no rock yet.
                uint level = climate.Color(At(40), 1), slope = climate.Color(At(40), 1, .92);
                earth += (slope >> 8 & 255) * (level & 255) < (level >> 8 & 255) * (slope & 255) ? 1 : 0;
            }
            // Layers change the light of a wall with the height, without an edge between two vertices.
            double low = 255, high = 0, last = double.NaN;
            for (var height = 20d; height < 100; height++)
            {
                var light = (double)(climate.Color(At(height), 1, .4) >> 8 & 255);
                (low, high) = (Math.Min(low, light), Math.Max(high, light));
                jump = double.IsNaN(last) ? jump : Math.Max(jump, Math.Abs(light - last));
                last = light;
            }
            range += high / low / 400;
        }
        // A flat icy coast is bright before its snow closes. No pattern may lighten it beyond white.
        double brightest = 0;
        for (var index = 0; index < 400_000; index++)
        {
            double angle = 1.1 + index % 2000 * .0002, turn = index * .0003, height = Radius + 1.3 + index % 7 * .1;
            brightest = Math.Max(brightest, climate.Color(new(height * Math.Sin(angle), height * Math.Cos(angle) * Math.Cos(turn),
                height * Math.Cos(angle) * Math.Sin(turn)), 1) >> 16 & 255);
        }
        Require(brightest == 255, $"The coast reaches {brightest} only, so it does not test the limit.");
        Console.WriteLine($"{dry} dry places {warmRed / dry:F2}, {cold} cold places {coldRed / cold:F2}, earth on {earth} of {places}, layers {range:F2}, step {jump}");
        Require(dry > 5 && cold > 20 && warmRed / dry > 1.5 && coldRed / cold < 1.25, "Rock has the same color in hot and in cold land.");
        Require(earth > .6 * places, "Slopes keep their grass.");
        Require(range > 1.25 && jump < 24, "Walls have no layers, or hard edges between them.");
    }

    internal static void ShoresHaveWetSandDriftLinesAndSeaweed()
    {
        var climate = new ReferenceClimate(42, Radius);
        double wet = 0, dry = 0, lowest = double.MaxValue, highest = 0;
        int drift = 0, weed = 0, inland = 0, places = 0;
        for (var index = 0; index < 4_000; index++)
        {
            // A warm coast of 400 m. Every height of one place has the same patches.
            var angle = index * .1 / Radius;
            PlanetVector At(double height) => new((Radius + height) * Math.Sin(angle), (Radius + height) * Math.Cos(angle), 0);
            uint Red(double height) => climate.Color(At(height), 1) & 255;
            uint Green(double height) => climate.Color(At(height), 1) >> 8 & 255;
            places++;
            wet += Red(.1);
            dry += Red(1.15);
            // The sand ends where it stops to be smooth.
            var end = 0d;
            for (var height = .5; height < 3.2; height += .1)
                if (climate.Surface(At(height), 1) >> 24 > 185) { end = height; break; }
            (lowest, highest) = (Math.Min(lowest, end), Math.Max(highest, end));
            drift += Red(.9) < .75 * Red(1.3) ? 1 : 0;
            weed += Green(-6) > 1.1 * Red(-6) ? 1 : 0;
            inland += climate.Surface(At(3.1), 1) >> 24 == 255 ? 1 : 0;
            Require(Green(-40) < Red(-40), "Seaweed grows without light.");
        }
        Require(wet < .75 * dry, $"Wet sand is not darker: {wet / places:F0} and {dry / places:F0}.");
        Require(lowest is > .5 and < 1.4 && highest is > 1.7 and < 3, $"The edge of the beach follows one height: {lowest:F1} to {highest:F1} m.");
        Require(drift > places / 50 && drift < places / 2 && weed > places / 10 && weed < places / 2, $"{drift} drift lines and {weed} seaweed in {places} places.");
        Require(inland == places, "Sand lies above the beach.");

        // The globe shows the mean of the patches. Between distant vertices, the ground does not turn into random spots.
        double near = 0, wide = 0, jumps = 0;
        const int spots = 4_000;
        uint last = 0;
        for (var index = 0; index < spots; index++)
        {
            var angle = index * 16 / Radius;
            var place = new PlanetVector((Radius - 8) * Math.Sin(angle) * .8, (Radius - 8) * Math.Cos(angle), (Radius - 8) * Math.Sin(angle) * .6);
            var color = climate.Color(place, 1) >> 8 & 255;
            near += color;
            wide += climate.WideColor(place, 1) >> 8 & 255;
            jumps += index == 0 ? 0 : Math.Abs((double)color - last);
            last = color;
        }
        Require(Math.Abs(near - wide) < .08 * near, $"The globe has a mean of {wide / spots:F0}, the ground {near / spots:F0}.");
        Require(jumps / spots < 18, $"Neighbours at 16 m differ by {jumps / spots:F1} on average.");
    }

    internal static void ForestsShadeTheirFloor()
    {
        var climate = new ReferenceClimate(42, Radius);
        var groves = new ReferenceGroves(42, Radius);
        int shaded = 0, open = 0;
        double inside = 0, clearing = 0;
        for (var i = 0; i < 200_000; i++)
        {
            var place = Spread(i, 200_000, 10);
            var sample = climate.Evaluate(place);
            if (sample.Weights[(int)ClimateZone.TemperateForest] < 250)
                continue;
            var density = groves.Density(place, .95);
            Require(density is >= 0 and <= 1 && Math.Abs(density - groves.Density(new(place.X * 2, place.Y * 2, place.Z * 2), .95)) < 1e-6, "The height changed a group of trees.");
            // The green part of the color, which grass has and the floor of a forest lacks.
            var color = climate.Color(place, 1);
            var green = (color >> 8 & 255) / (double)Math.Max(1, color & 255);
            if (density == 1) (shaded, inside) = (shaded + 1, inside + green);
            else if (density == 0) (open, clearing) = (open + 1, clearing + green);
        }
        Require(shaded > 100 && open > 10 && inside / shaded < .75 * clearing / open, $"{shaded} groups and {open} clearings have the greens {inside / shaded:F2} and {clearing / open:F2}.");
    }

    internal static void RainTurnsToSnowInTheCold()
    {
        var planet = new ReferencePlanet(Guid.NewGuid(), 42, ReferenceWorld.SummitSea);
        var climate = planet.Climate!;
        var (snow, sleet, rain, covered) = (0, 0, 0, 0);
        foreach (var tick in new ulong[] { 0, 9_000, 18_000, 27_000 })
            for (var index = 0; index < 2_000; index++)
            {
                var place = Spread(index, 2_000, index % 5 * 40);
                var sun = ReferenceWeather.SunDirection(tick);
                var elevation = (place.X * sun.X + place.Y * sun.Y + place.Z * sun.Z) / (Radius + index % 5 * 40);
                var air = ReferenceClimate.AirTemperature(climate.Evaluate(place), elevation, 1);
                var share = ReferenceSnowfall.Share(planet, place, tick, 1);
                Require(share is >= 0 and <= 1 && (air > -2 || share == 1) && (air < 3 || share == 0), $"At {air} °C the frozen part is {share}.");
                Require(share == ReferenceSnowfall.Share(planet, place, tick, 1), "The same place and time give another part.");
                (snow, sleet, rain) = share == 1 ? (snow + 1, sleet, rain) : share == 0 ? (snow, sleet, rain + 1) : (snow, sleet + 1, rain);
                covered += ReferenceSnowfall.Covers(planet, place) ? 1 : 0;
                Require(!ReferenceSnowfall.Covers(planet, Spread(index, 2_000, .5)), "Snow lies on the beach.");
            }
        Require(snow > 400 && sleet > 100 && rain > 2_000 && covered > 400, $"{snow} snow, {sleet} sleet, {rain} rain, {covered} covered.");

        // From a meadow up to a summit nothing jumps, and it only gets whiter.
        var before = -1d;
        var (first, last) = (0d, 0d);
        for (var height = 2.0; height <= 160; height += .25)
        {
            var share = ReferenceSnowfall.Share(planet, At(38, 1, 4, height), 0, .7);
            Require(before < 0 || share >= before && share - before < .03, $"At {height} m the frozen part jumps from {before} to {share}.");
            (first, last, before) = (before < 0 ? share : first, share, share);
        }
        Require(first == 0 && last == 1, $"The climb leads from {first} to {last}.");

        // Snow lies where snow falls: the weather over cold ground has rain clouds.
        var weather = new ReferenceWeather(planet);
        var (seen, showers) = (0, 0);
        for (var index = 0; index < 1_500; index += 3)
        {
            var place = Spread(index, 1_500, 10);
            if (!ReferenceSnowfall.Covers(planet, place))
                continue;
            for (var tick = 0UL; tick < 144_000; tick += 3_600)
            {
                seen++;
                showers += ReferenceRain.Strength(weather, planet.Descriptor, place, tick, 0) is var strength and > .05f &&
                    ReferenceSnowfall.Share(planet, place, tick, strength) > .5 ? 1 : 0;
            }
        }
        Require(showers > seen / 100 && showers < seen / 5, $"Snow falls in {showers} of {seen} looks at white ground.");

        var far = new ReferencePlanet(Guid.NewGuid(), 42);
        for (var index = 0; index < 200; index++)
            Require(ReferenceSnowfall.Share(far, Spread(index, 200, 80), 27_000, 1) == 0 && !ReferenceSnowfall.Covers(far, Spread(index, 200, 80)),
                "It snows in a world without a climate.");
    }

    private static PlanetVector At(double latitude, double index, double count, double height)
    {
        var (sin, cos) = Math.SinCos(latitude * Math.PI / 180);
        var (y, z) = Math.SinCos(index / count * Math.Tau);
        var radius = Radius + height;
        return new(sin * radius, cos * y * radius, cos * z * radius);
    }

    // Even spread over the sphere.
    private static PlanetVector Spread(int index, int count, double height)
    {
        var x = 1 - (2 * index + 1.0) / count;
        var (sin, cos) = Math.SinCos(index * 2.399963229728653);
        var side = Math.Sqrt(1 - x * x);
        var radius = Radius + height;
        return new(x * radius, side * sin * radius, side * cos * radius);
    }

    private static void Rejects(Action action)
    {
        try
        {
            action();
        }
        catch (ArgumentOutOfRangeException)
        {
            return;
        }
        throw new InvalidOperationException("An invalid value was accepted.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
