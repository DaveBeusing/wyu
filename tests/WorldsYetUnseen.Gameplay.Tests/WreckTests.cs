using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Groundwork.Voxels;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>Checks finished crash sites: only the boxes of their parts and the ground count.</summary>
internal static class WreckTests
{
    private const int Seeds = 10_000;
    private static readonly ConstructionFrame Flat = new(default, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1));

    private static readonly ReferenceWorld[] Worlds = [ReferenceWorld.SummitSea, ReferenceWorld.AlpineSummitSea];

    private static ReferencePlanet World(ReferenceWorld world, ulong seed, bool wrecks = true) => new(Guid.NewGuid(), seed, world, wrecks);

    internal static void CrashesLeaveTheRestOfTheWorldAlone()
    {
        foreach (var kind in Worlds)
            CrashesLeaveTheRestAlone(kind);
    }

    private static void CrashesLeaveTheRestAlone(ReferenceWorld kind)
    {
        int found = 0, capsules = 0;
        var nearest = double.MaxValue;
        foreach (var seed in new ulong[] { 42, 7, 1234 })
        {
            var watch = Stopwatch.StartNew();
            var (plain, world) = (World(kind, seed, wrecks: false), World(kind, seed));
            var created = watch.ElapsedMilliseconds;
            Check(plain.Crashes.IsEmpty && plain.Scorch(new(0, 8192, 0)) == 0, "A world without wrecks has some.");
            Check(plain.Descriptor.GeneratorVersion == PlanetDensityField.DepositGeneratorVersion &&
                world.Descriptor.GeneratorVersion == PlanetDensityField.ShapeDepositGeneratorVersion &&
                plain.Descriptor.ParameterSha256 != world.Descriptor.ParameterSha256, "A save of one world would load into the other.");
            Check(World(kind, seed).Crashes.SequenceEqual(world.Crashes), "The same seed has other crashes.");
            Check(world.Crashes.Select(static crash => crash.Number).Distinct().Count() == world.Crashes.Length &&
                world.Crashes.All(crash => crash.Number >= new OutpostSites(plain).Count && crash.Number <= ushort.MaxValue), "Two sites share a number.");
            var start = world.PredictSpawn()!.Value;
            Check(!world.IsNearCrash(start), "A game begins in a crash site.");
            var outposts = new OutpostSites(world).FindNear(start, 3000).ToArray();
            foreach (var crash in world.Crashes)
            {
                var impact = Scale(crash.Up, world.Descriptor.RadiusMeters);
                nearest = Math.Min(nearest, outposts.Min(site => Length(Subtract(Scale(Unit(site.Anchor.Position), world.Descriptor.RadiusMeters), impact))));
                Check(world.GroundHeight(impact) < plain.GroundHeight(impact) - .6 * crash.Depth, $"Crash {crash.Number} of seed {seed} has no crater.");
                // The distant ground is what a player sees from far away.
                Check(Math.Abs(world.DistantHeight(impact) - world.GroundHeight(impact)) < 2.5, $"The crater of crash {crash.Number} is different from far away.");
            }
            var random = new Random(3);
            for (var sample = 0; sample < 2000; sample++)
            {
                var place = Scale(Unit(new(random.NextDouble() - .5, random.NextDouble() - .5, random.NextDouble() - .5)), 8192 + random.Next(-20, 60));
                if (!world.IsNearCrash(place))
                    Check(world.Field.SampleDensity(world.Descriptor.SampleAt(place)) == plain.Field.SampleDensity(plain.Descriptor.SampleAt(place)) &&
                        world.Scorch(place) == 0, "The ground far from all crashes changed.");
            }
            (found, capsules) = (found + world.Crashes.Length, capsules + world.Crashes.Count(static crash => crash.IsCapsule));
            Console.WriteLine($"{kind}, seed {seed}: {world.Crashes.Length} crashes, two worlds created in {created} ms.");
        }
        Check(nearest > OutpostSites.RadiusMeters + 120, $"An outpost stands {nearest:F0} m from an impact.");
        Check(found > 150 && capsules > found / 5 && capsules < found * 3 / 5, $"{found} crashes, {capsules} of them capsules.");
    }

    /// <summary>Crashes on slopes and humps, as <see cref="WreckCrash"/> accepts them, with the crater that the planet would have.</summary>
    internal static void TenThousandSeedsLieInTheGround()
    {
        var (least, most, parts, gate) = (int.MaxValue, 0, 0L, new Lock());
        var different = new HashSet<string>();
        Parallel.For(0, Seeds, seed =>
        {
            var random = new Random(seed);
            var (slopeX, slopeZ, phase) = ((random.NextDouble() - .5) * .25, (random.NextDouble() - .5) * .25, random.NextDouble() * 6);
            var capsule = seed % 3 == 0;
            var crash = new WreckCrash(seed, new(0, 1, 0), new(1, 0, 0), capsule, random.NextDouble(), 16 + random.NextDouble() * 10, 2 + random.NextDouble() * 4,
                18 + random.NextDouble() * 48, (ulong)seed);
            var turn = random.NextDouble() * Math.Tau;
            double Ground(double x, double z)
            {
                var away = Math.Sqrt(x * x + z * z) / crash.Radius;
                return slopeX * x + slopeZ * z + 1.2 * Math.Sin(.09 * x + .05 * z + phase) -
                    (away < 1 ? crash.Depth * (1 - 1.35 * away * away) : away < 2 ? -.35 * crash.Depth * (2 - away) * (2 - away) : 0);
            }

            var plan = WreckPlanner.Create(crash, Ground, (Math.Cos(turn), Math.Sin(turn)), seed % 8);
            Verify(plan, Ground, $"seed {seed}");
            lock (gate)
            {
                (least, most, parts) = (Math.Min(least, plan.Parts.Length), Math.Max(most, plan.Parts.Length), parts + plan.Parts.Length);
                different.Add(string.Join(';', plan.Parts));
            }
        });
        Console.WriteLine($"Crash sites of {Seeds} seeds: {least} to {most} parts, {parts / (double)Seeds:F1} on average.");
        Check(different.Count == Seeds && least >= 8, "A crash site is missing or occurs twice.");

        // The check must notice the faults it looks for.
        var crash = new WreckCrash(0, new(0, 1, 0), new(1, 0, 0), false, .5, 20, 4, 40, 5);
        var good = WreckPlanner.Create(crash, static (_, _) => 0, (1, 0), 4);
        foreach (var (fault, ground) in new (string, Func<double, double, double>)[] { ("floating parts", static (_, _) => -4), ("buried parts", static (_, _) => 4) })
            Check(Refuses(() => Verify(good, ground, fault)), $"The test did not notice {fault}.");
        Check(Refuses(() => Verify(good with { Parts = good.Parts.Add(good.Parts[0]) }, static (_, _) => 0, "twice")), "The test did not notice two parts in one place.");
    }

    private static void Verify(OutpostPlan plan, Func<double, double, double> ground, string name)
    {
        var boxes = plan.Parts.Select(static part => part.Box(Flat)).ToArray();
        for (var index = 0; index < boxes.Length; index++)
        {
            var heights = Enumerable.Range(0, 8).Select(corner => Corner(boxes[index], corner)).Select(point => point.Y - ground(point.X, point.Z)).ToArray();
            Check(heights.Min() < 0 && heights.Max() > 0, $"Part {index} ({plan.Parts[index].Kind}) of {name} does not lie in the ground.");
            var away = Math.Sqrt(boxes[index].Center.X * boxes[index].Center.X + boxes[index].Center.Z * boxes[index].Center.Z);
            Check(away < WreckCrash.ReachMeters, $"Part {index} of {name} is {away:F0} m away.");
            for (var other = 0; other < index; other++)
                Check(!boxes[index].Intersects(boxes[other]), $"Parts {index} and {other} of {name} are inside each other.");
        }
        Check(plan.Parts.Length <= WreckPlanner.MaximumParts && plan.Parts.Count(static part => part.Kind == OutpostPartKind.Crate) <= OutpostState.MaximumCrates, $"{name} has too many parts.");
        Check(plan.Parts.Any(static part => part.Kind is OutpostPartKind.Section or OutpostPartKind.Capsule), $"{name} has no large part.");
    }

    /// <summary>Real sites on real ground: parts touch it, a player can take them and the site comes back from its save.</summary>
    internal static void SitesLieOnTheirOwnGround()
    {
        foreach (var kind in Worlds)
            SitesLieOnTheGroundOf(World(kind, 42));
    }

    private static void SitesLieOnTheGroundOf(ReferencePlanet world)
    {
        var sites = new WreckSites(world);
        var watch = Stopwatch.StartNew();
        var slowest = 0d;
        var (beyond, clear) = (0, 0);
        for (var index = 0; index < Math.Min(40, world.Crashes.Length); index++)
        {
            var begin = watch.Elapsed.TotalMilliseconds;
            var site = sites.Get(index) ?? throw new InvalidOperationException("A crash has no site.");
            slowest = Math.Max(slowest, watch.Elapsed.TotalMilliseconds - begin);
            foreach (var (part, number) in site.Plan.Parts.Select(static (part, number) => (part, number)))
            {
                var box = part.Box(site.Frame);
                // No tree or stone may stand in a part, also where it flew beyond the burned ground.
                beyond += world.Scorch(box.Center) <= .6 ? 1 : 0;
                Check(sites.Covers(box.Center) && Enumerable.Range(0, 8).All(corner => sites.Covers(Corner(box, corner))),
                    $"A tree can stand in part {number} ({part.Kind}) of crash {site.Number}.");
                var solid = Enumerable.Range(0, 8).Count(corner => world.Field.SampleDensity(world.Descriptor.SampleAt(Corner(box, corner))) < 0);
                Check(solid is > 0 and < 8 || Enumerable.Range(0, 8).Select(corner => Corner(box, corner))
                    .Select(point => Length(point) - 8192 - world.GroundHeight(point)).ToArray() is var heights && heights.Min() < .6 && heights.Max() > -.6,
                    $"Part {number} ({part.Kind}) of crash {site.Number} does not touch the ground.");
            }
        }
        var random = new Random(8);
        for (var sample = 0; sample < 4000; sample++)
        {
            var site = sites.Get(sample % Math.Min(40, world.Crashes.Length))!;
            var (x, z) = (240 * random.NextDouble() - 120, 240 * random.NextDouble() - 120);
            var place = site.Frame.ToWorld(new(x, 0, z));
            var distance = site.Plan.Parts.Min(part => Math.Sqrt(Math.Pow(part.Pose!.X - x, 2) + Math.Pow(part.Pose.Z - z, 2)) - Length(part.Box(Flat).HalfExtent));
            if (world.Scorch(place) > .6 || distance < 2)
                continue;
            clear++;
            Check(!sites.Covers(place), $"Nothing grows {distance:F0} m away from every part of crash {site.Number}.");
        }
        Check(beyond > 50 && clear > 1000, $"Only {beyond} parts beyond the burned ground and {clear} free places.");
        var nearest = sites.Get(0)!.Anchor.Position;
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (var sample = 0; sample < 1000; sample++)
            _ = sites.Covers(nearest) | sites.Covers(Scale(nearest, -1));
        Check(GC.GetAllocatedBytesForCurrentThread() == allocated, "Asking for the ground of a wreck allocates.");
        Console.WriteLine($"{beyond} parts of {world.World} lie beyond the burned ground.");
        var (first, state) = (sites.Get(0)!, OutpostState.Empty);
        var taken = OutpostOperations.TakeDown(state, InventoryState.Empty, first, 0, allowOverload: true);
        Check(taken.Status == ConstructionStatus.Applied && taken.Outposts.IsTaken(first.Number, 0) && !taken.Received.IsEmpty, "A player cannot take a part of a wreck.");
        Check(sites.FindNear(first.Anchor.Position, 10).Single() == first && sites.Covers(first.Anchor.Position), "The nearest crash site is another.");
        Console.WriteLine($"A crash site of {world.World} takes at most {slowest:F0} ms to design.");
    }

    /// <summary>Saved worlds have the crater in their ground and name parts by their number, so the version freezes both.</summary>
    internal static void CrashesStayTheSameUnderTheirVersion()
    {
        foreach (var (kind, frozen) in new[] { (ReferenceWorld.SummitSea, "12CDC9EAD8FD4AAB"), (ReferenceWorld.AlpineSummitSea, "2E0F61DBC5C29E94") })
            CrashesStayTheSame(World(kind, 42), frozen);
    }

    private static void CrashesStayTheSame(ReferencePlanet world, string frozen)
    {
        var sites = new WreckSites(world);
        var lines = world.Crashes.Select(static crash => FormattableString.Invariant(
            $"{crash.Number} {crash.Up.X:F6} {crash.Up.Y:F6} {crash.Heading.X:F4} {crash.Heading.Y:F4} {crash.IsCapsule} {crash.Radius:F3} {crash.Depth:F3} {crash.Trail:F3}"))
            .Concat(Enumerable.Range(0, 20).SelectMany(index => sites.Get(index)!.Plan.Parts).Select(static part =>
            {
                var (pose, size) = (part.Pose!, OutpostPart.Size(part.Kind));
                return FormattableString.Invariant($"{(int)part.Kind} {pose.X:F2} {pose.Y:F2} {pose.Z:F2} {pose.Along.X:F2} {pose.Up.X:F2} {size.X} {size.Y} {size.Z}");
            })).Prepend(world.Descriptor.ParameterSha256);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))))[..16];
        Check((WreckPlanner.Version, hash) == (1, frozen), $"The crashes of {world.World} in version {WreckPlanner.Version} are {hash}.");
    }

    /// <summary>The last bits of a sine differ between processors, but the digest of the craters must not: a save opens only with the same one.</summary>
    internal static void CratersAreTheSameOnEveryProcessor()
    {
        var random = new Random(5);
        var crashes = 0;
        foreach (var (kind, seed) in Worlds.SelectMany(static _ => new ulong[] { 42, 7, 1234, 99, 100 }, static (kind, seed) => (kind, seed)))
        {
            var world = World(kind, seed);
            crashes += world.Crashes.Length;
            var exact = Digest(kind, world.Crashes);
            Check(exact == world.Descriptor.ParameterSha256, "The digest is not the one of the world.");
            Check(Digest(kind, world.Crashes.Select(crash => crash with
            {
                Up = Other(crash.Up), Heading = Other(crash.Heading), Radius = Bits(crash.Radius), Depth = Bits(crash.Depth), Trail = Bits(crash.Trail),
            })) == exact, $"Another processor gives seed {seed} of {kind} another ground.");
            // A change that is larger than the rounding must still count.
            Check(Digest(kind, world.Crashes.Select(static crash => crash with { Trail = crash.Trail + .01 })) != exact, "The digest ignores a longer trail.");
        }
        Check(crashes > 800, $"Only {crashes} crashes.");

        PlanetVector Other(PlanetVector value) => new(Bits(value.X), Bits(value.Y), Bits(value.Z));
        double Bits(double value) => value * (1 + (random.Next(9) - 4) * 2.3e-16);
        static string Digest(ReferenceWorld kind, IEnumerable<WreckCrash> crashes) => new PlanetShapeRecipe(ReferencePlanet.GroundOf(kind),
            crashes.SelectMany(static (crash, index) => crash.Shapes((uint)index * 2, ReferencePlanet.SummitSeaRadiusMeters))).ParameterSha256;
    }

    private static PlanetVector Corner(ConstructionBox box, int corner) => Add(box.Center, Add(Scale(box.XAxis, (corner & 1) == 0 ? -box.HalfExtent.X : box.HalfExtent.X),
        Add(Scale(box.YAxis, (corner & 2) == 0 ? -box.HalfExtent.Y : box.HalfExtent.Y), Scale(box.ZAxis, (corner & 4) == 0 ? -box.HalfExtent.Z : box.HalfExtent.Z))));

    private static bool Refuses(Action verify)
    {
        try { verify(); }
        catch (InvalidOperationException) { return true; }
        return false;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
