using System.Diagnostics;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class RainTests
{
    private static readonly Guid Id = new("87ac32eb-b206-4aa9-8a58-c066e950e678");

    // Two hours of play for each world, sampled twice a second. The upper bound keeps meadows from raining all day.
    internal static void ShowersStayOccasionalAndSoft()
    {
        var wet = 0;
        foreach (var seed in new ulong[] { 42, 173, 351, 704, 7, 20261111 })
        {
            var planet = new ReferencePlanet(Id, seed);
            var weather = new ReferenceWeather(planet);
            var position = planet.FindSpawnCandidates().First();
            int samples = 0, rain = 0;
            float last = ReferenceRain.Strength(weather, planet.Descriptor, position, ReferenceWeather.InitialTick, 0), step = 0;
            for (var tick = ReferenceWeather.InitialTick; tick < ReferenceWeather.InitialTick + 7200 * 60; tick += 30, samples++)
            {
                var strength = ReferenceRain.Strength(weather, planet.Descriptor, position, tick, 0);
                Check(strength is >= 0 and <= 1, $"Rain strength {strength} is out of range.");
                step = Math.Max(step, Math.Abs(strength - last));
                last = strength;
                if (strength > 0) rain++;
            }
            var share = (double)rain / samples;
            Check(share < .3, $"It rains {share:P0} of the time in world {seed}.");
            Check(step < .12f, $"Rain in world {seed} jumps by {step} within half a second.");
            if (share > .02) wet++;
            Console.WriteLine(FormattableString.Invariant($"Rain in world {seed}: {100 * share:F0} % of the time, fastest change {2 * step:F2} per second"));
        }
        Check(wet >= 4, "Rain never falls in most worlds.");
    }

    internal static void RainFallsOnlyFromRainCloudsAndBelowThem()
    {
        Check(ReferenceRain.Strength(1, 1) == 1 && ReferenceRain.Strength(.7f, 1) == 0 && ReferenceRain.Strength(1, .5f) == 0,
            "Rain needs dense rain clouds.");
        var planet = new ReferencePlanet(Id, 351);
        var weather = new ReferenceWeather(planet);
        var ground = planet.FindSpawnCandidates().First();
        var tick = ReferenceWeather.InitialTick;
        while (ReferenceRain.Strength(weather, planet.Descriptor, ground, tick, 0) < .5f)
        {
            tick += 30;
            Check(tick < 7200 * 60, "This world never gets heavy rain.");
        }
        var fresh = new ReferenceWeather(new ReferencePlanet(Id, 351));
        Check(ReferenceRain.Strength(fresh, planet.Descriptor, ground, tick, 0) == ReferenceRain.Strength(weather, planet.Descriptor, ground, tick, 0),
            "A loaded world has other rain than the saved one.");
        var length = Math.Sqrt(ground.X * ground.X + ground.Y * ground.Y + ground.Z * ground.Z);
        var above = (planet.Descriptor.RadiusMeters + 200) / length;
        Check(ReferenceRain.Strength(weather, planet.Descriptor, new(ground.X * above, ground.Y * above, ground.Z * above), tick, 0) == 0,
            "It rains above the clouds.");
    }

    internal static void GroundSoaksInRainAndDriesSlowly()
    {
        Check(ReferenceWetGround.Step(0, 1, 60) is > 0 and < .05f && ReferenceWetGround.Step(0, 1, 60 * 60) == 1, "Full rain soaks the ground at once or never.");
        Check(ReferenceWetGround.Step(0, .1f, 60_000) == 0, "Drizzle makes puddles.");
        Check(ReferenceWetGround.Step(1, 0, 120 * 60) is > .49f and < .51f && ReferenceWetGround.Step(1, 0, 241 * 60) == 0, "Ground does not dry within four minutes.");

        var planet = new ReferencePlanet(Id, 351);
        var weather = new ReferenceWeather(planet);
        var ground = planet.FindSpawnCandidates().First();
        // A player who watches a shower and one who lands after it see the same ground.
        float seen = 0, worst = 0, wettest = 0;
        for (ulong tick = ReferenceWeather.InitialTick, end = tick + 3600 * 60; tick < end; tick += 15)
        {
            if (tick % 3600 == 0 && tick > ReferenceWeather.InitialTick + 300 * 60)
                worst = Math.Max(worst, Math.Abs(seen - ReferenceWetGround.Evaluate(weather, planet, ground, tick)));
            seen = ReferenceWetGround.Step(seen, ReferenceWetGround.Rain(weather, planet, ground, tick), 15);
            wettest = Math.Max(wettest, seen);
        }
        Check(wettest > .7f, $"An hour with heavy rain wets the ground only to {wettest}.");
        Check(worst < .1f, $"A landing changes how wet the ground is by {worst}.");
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        var clock = Stopwatch.StartNew();
        for (ulong look = 0; look < 200; look++) ReferenceWetGround.Evaluate(weather, planet, ground, ReferenceWeather.InitialTick + look * 977);
        var each = clock.Elapsed.TotalMicroseconds / 200;
        Check((allocated = GC.GetAllocatedBytesForCurrentThread() - allocated) == 0, $"Wet ground allocated {allocated} bytes.");
        Console.WriteLine(FormattableString.Invariant($"Wet ground: landing differs by {worst:F3}, {each:F0} us for the first look"));
    }

    internal static void RoofsCavesAndHolesDecideWhereRainEnds()
    {
        var foot = new PlanetVector(0, 4096, 0);
        var open = Settle(new World(), foot, out _);
        Check(open.TopAbove(foot) is { } ground && Math.Abs(ground) < 1e-6 && open.Exposure(foot) == 1, "Open ground is not open.");

        // A roof of 5 by 5 metres, 3 metres above the player.
        var hut = Settle(new World { Roof = 2.5, RoofHeight = 3 }, foot, out var hutWorld);
        Check(hut.TopAbove(foot) is { } roof && Math.Abs(roof - 3) < .01, "The roof does not stop the rain.");
        var under = hut.Exposure(foot);
        var beside = hut.Exposure(new(8, 4096, 0));
        Check(under is > .3f and < 1 && beside > under, $"The hut sounds wrong: {under} inside, {beside} beside it.");

        // A hole in the roof counts once the version changes. Until then the old values stay.
        hutWorld.Roof = -1;
        hut.Update(foot, 1, RainShelter.Columns, ref hutWorld);
        Check(hut.TopAbove(foot) > 2, "A column changed without a new version.");
        Check(hut.Update(foot, 2, 1, ref hutWorld) == 1 && hut.TopAbove(foot) is { } hole && Math.Abs(hole) < .01, "The nearest column was not measured first.");

        var cave = Settle(new World { Roof = 100, RoofHeight = 10 }, foot, out _);
        Check(cave.Exposure(foot) < .3f, $"A cave ten metres down lets {cave.Exposure(foot)} of the rain through.");
        var hall = Settle(new World { Roof = 100, RoofHeight = 90 }, foot, out _);
        Check(hall.TopAbove(foot) is { } ceiling && Math.Abs(ceiling - 90) < .01 && hall.Exposure(foot) == 0, "It rains through the ceiling of a high hall.");
        Check(Settle(new World { InRock = true }, foot, out _).Exposure(foot) == 0, "Rain is audible deep in the rock.");
    }

    internal static void UnknownPlacesStayDryAndWorkStaysBounded()
    {
        var foot = new PlanetVector(0, 4096, 0);
        var shelter = new RainShelter();
        var missing = new World { Missing = true };
        Check(shelter.Update(foot, 1, 16, ref missing) == 16 && shelter.TopAbove(foot) is null && shelter.Exposure(foot) == 0, "An unknown place is wet.");

        var world = new World();
        var calls = 0;
        while (shelter.Update(foot, 1, 16, ref world) > 0) calls++;
        Check(calls == 36 && shelter.Update(foot, 1, 16, ref world) == 0, $"The map took {calls} calls.");
        // One metre further only one new edge appears, and nothing that was known is measured again.
        Check(shelter.Update(new(1, 4096, 0), 1, RainShelter.Columns, ref world) == RainShelter.Width, "A step measured more than the new edge.");
        Check(shelter.Update(new(1, 4103, 0), 1, RainShelter.Columns, ref world) == RainShelter.Columns, "A climb kept old heights.");
        // Terrain that is unloaded for a moment keeps the known heights.
        Check(shelter.Update(new(1, 4103, 0), 2, RainShelter.Columns, ref missing) == RainShelter.Columns && shelter.TopAbove(new(1, 4103, 0)) is not null,
            "Known heights were lost.");

        // Far away the map starts again, without a gap in the sound.
        var far = new PlanetVector(300, 4096, 0);
        Check(shelter.Exposure(new(1, 4103, 0)) == 1, "The rain on open ground is not audible.");
        shelter.Update(far, 2, 4, ref world);
        Check(shelter.Exposure(far) == 1, "The rain stops while the map starts again.");
        Settle(shelter, world, far, 2);
        Check(shelter.TopAbove(far) is not null, "The map did not follow the player.");

        long allocated = GC.GetAllocatedBytesForCurrentThread();
        var clock = Stopwatch.StartNew();
        for (var i = 0; i < 2_000; i++)
        {
            shelter.Update(new(300 + i * .07, 4096, 0), 2, 16, ref world);
            shelter.Exposure(new(300 + i * .07, 4096, 0));
        }
        Check((allocated = GC.GetAllocatedBytesForCurrentThread() - allocated) == 0, $"Walking allocated {allocated} bytes.");
        Console.WriteLine(FormattableString.Invariant($"Rain map: {clock.Elapsed.TotalMicroseconds / 2_000:F1} us per step without the terrain rays"));
    }

    internal static void ALongWalkKeepsTheMapKnown()
    {
        var foot = new PlanetVector(0, 4096, 0);
        // A long walk moves the fixed point of the map. The ground around the player stays known, also below a roof.
        var walked = Settle(new World { Roof = 140, RoofHeight = 5 }, foot, out var roofed);
        var tops = new float[RainShelter.Columns];
        for (var x = 0d; x < 135; x += .07)
        {
            walked.Update(new(x, 4096, 0), 1, 16, ref roofed);
            if (x < 1) continue;
            walked.ReadTops(tops);
            Check(tops.Count(float.IsNaN) <= RainShelter.Width * 3, $"The map forgot {tops.Count(float.IsNaN)} columns after {x:F1} m.");
            Check(walked.TopAbove(new(x, 4096, 0)) is { } carried && Math.Abs(carried - 5) < .2, $"The roof moved to {walked.TopAbove(new(x, 4096, 0))} m after {x:F1} m.");
        }
    }

    internal static void HeightsForThePictureFollowTheMap()
    {
        var foot = new PlanetVector(0, 4096, 0);
        var tops = new float[RainShelter.Columns];
        Check(new RainShelter().Locate(foot) is null, "A frame exists before the first look.");
        var shelter = Settle(new World { Roof = 2.5, RoofHeight = 3 }, foot, out var world);
        Check(shelter.Locate(foot) is { East: .5, North: .5 } start && Math.Abs(start.Up) < 1e-9, "The frame does not start at the player.");
        // North in the engine is the cross product of up and east.
        var north = new PlanetVector(shelter.Up.Y * shelter.East.Z - shelter.Up.Z * shelter.East.Y,
            shelter.Up.Z * shelter.East.X - shelter.Up.X * shelter.East.Z, shelter.Up.X * shelter.East.Y - shelter.Up.Y * shelter.East.X);
        Check(shelter.Locate(new(foot.X + 2 * north.X, foot.Y + 2 * north.Y, foot.Z + 2 * north.Z)) is { } moved &&
            Math.Abs(moved.North - 2.5) < 1e-9 && Math.Abs(moved.East - .5) < 1e-9, "The frame has another north than the engine.");

        Check(shelter.ReadTops(tops) == (-12, -12), "The player is not in the middle of the map.");
        for (var index = 0; index < tops.Length; index++)
        {
            int x = index % RainShelter.Width - 12, y = index / RainShelter.Width - 12;
            var expected = Math.Abs(x) <= 2 && Math.Abs(y) <= 2 ? 3 : 0;
            Check(Math.Abs(tops[index] - expected) < .01, $"Column {x}, {y} ends the rain at {tops[index]}.");
        }

        // The host makes a new map only for a new revision.
        var revision = shelter.Revision;
        Settle(shelter, world, foot, 2);
        Check(shelter.Revision == revision, "The same heights count as a change.");
        world.Roof = -1;
        Settle(shelter, world, foot, 3);
        shelter.ReadTops(tops);
        Check(shelter.Revision > revision && tops.All(top => Math.Abs(top) < .01), "The missing roof is still in the map.");
        revision = shelter.Revision;
        var missing = new World { Missing = true };
        shelter.Update(new(1, 4096, 0), 3, 16, ref missing);
        shelter.ReadTops(tops);
        Check(shelter.Revision > revision && tops.Count(float.IsNaN) == RainShelter.Width, "A new edge is not unknown.");
    }

    private static RainShelter Settle(World world, PlanetVector foot, out World same)
    {
        var shelter = new RainShelter();
        Settle(shelter, world, foot, 1);
        same = world;
        return shelter;
    }

    private static void Settle(RainShelter shelter, World world, PlanetVector foot, ulong version)
    {
        for (var i = 0; i < 100 && shelter.Update(foot, version, 16, ref world) > 0; i++) { }
    }

    // Flat ground at Y 4096 with an optional square roof around the origin.
    private struct World : IRainProbe
    {
        internal double Roof, RoofHeight;
        internal bool InRock, Missing;

        public readonly RainColumn Probe(PlanetVector top, PlanetVector bottom, out double distance)
        {
            distance = 0;
            if (Missing) return RainColumn.Unknown;
            if (InRock) return RainColumn.Covered;
            var surface = Math.Abs(top.X) <= Roof && Math.Abs(top.Z) <= Roof ? 4096 + RoofHeight : 4096;
            distance = top.Y - surface;
            return bottom.Y > surface ? RainColumn.Open : RainColumn.Covered;
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
