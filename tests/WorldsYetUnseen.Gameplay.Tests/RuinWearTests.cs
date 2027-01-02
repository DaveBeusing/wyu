using System.Diagnostics;
using System.Numerics;
using Groundwork.Voxels;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class RuinWearTests
{
    /// <summary>Every patch lies at its own part, so it goes away with it, and the same place looks the same again.</summary>
    internal static void WearStaysAtItsParts()
    {
        var (most, patches, sites) = (0, 0, 0);
        foreach (var world in new[] { ReferenceWorld.FarHorizon, ReferenceWorld.SummitSea, ReferenceWorld.AlpineSummitSea })
        {
            var (first, second) = (new OutpostSites(new(Guid.NewGuid(), 7, world)), new OutpostSites(new(Guid.NewGuid(), 7, world)));
            foreach (var site in Enumerable.Range(0, first.Count).AsParallel().Select(first.Get).OfType<OutpostSite>().Where(static site => site.Number % 3 == 0).ToArray())
            {
                var (wear, name) = (site.Wear, $"{world} {site.Number}");
                var again = second.Get(site.Number)!;
                Check(wear.Colors.SequenceEqual(again.Wear.Colors) && wear.Patches.SequenceEqual(again.Wear.Patches), $"{name} looks different after another start.");
                Check(wear.Colors.Length == site.Plan.Parts.Length && wear.Colors.All(static color => Vector3.Min(color, Vector3.Zero) == Vector3.Zero &&
                    Vector3.Max(color, Vector3.One) == Vector3.One), $"{name} has wrong colors.");
                Check(wear.Patches.Length <= RuinWear.MaximumPatches, $"{name} has {wear.Patches.Length} patches.");
                for (var index = 0; index < wear.Patches.Length; index++)
                {
                    var patch = wear.Patches[index];
                    Check(index == 0 || wear.Patches[index - 1].Part <= patch.Part, $"The patches of {name} are not in the order of the parts.");
                    Check(Math.Abs(Dot(patch.Along, patch.Up)) < 1e-9 && Math.Abs(Length(patch.Along) - 1) < 1e-9 && Math.Abs(Length(patch.Up) - 1) < 1e-9, $"{name} has a skewed patch.");
                    var box = site.Plan.Parts[patch.Part].Bounds;
                    var reach = patch.Kind is WearKind.Plant or WearKind.Drift ? 1.1 : .5;
                    Check(patch.Place.X > box.MinX * .25 - reach && patch.Place.X < box.MaxX * .25 + reach &&
                        patch.Place.Z > box.MinZ * .25 - reach && patch.Place.Z < box.MaxZ * .25 + reach &&
                        (patch.Kind is not (WearKind.Layer or WearKind.Growth) || patch.Place.Y > box.MinY * .25 - .01 && patch.Place.Y < box.MaxY * .25 + .01),
                        $"A {patch.Kind} of {name} is away from its part.");
                    Check(patch.Kind is WearKind.Plant != (patch.Plant == ReferenceCoverKind.None), $"{name} has a patch without a kind.");
                }
                (most, patches, sites) = (Math.Max(most, wear.Patches.Length), patches + wear.Patches.Length, sites + 1);
            }
        }
        Console.WriteLine($"Wear of {sites} outposts: {patches / (double)sites:F0} patches on average, at most {most}.");
        Check(sites > 150 && patches > 40 * sites, "Old outposts look new.");
    }

    /// <summary>One building in all nine climates, each of which has its own look.</summary>
    internal static void EachClimateAgesInItsOwnWay()
    {
        var ground = new OutpostGround(static (_, _) => 0);
        var plans = Enumerable.Range(0, 40).Select(seed => OutpostPlanner.Create((ulong)seed, ground)).OfType<OutpostPlan>().ToArray();
        var looks = new (Vector3 Paint, Vector3 Layer, double Layers, double Growths, double Drifts)[ReferenceClimate.Zones];
        var clock = Stopwatch.StartNew();
        for (var zone = 0; zone < looks.Length; zone++)
        {
            var climate = Climate((ClimateZone)zone);
            var wears = plans.Select(plan => RuinWear.Create(plan, climate, ground.At, default, static (_, _, _) => ReferenceCoverKind.None)).ToArray();
            var layers = wears.SelectMany(static wear => wear.Patches).Where(static patch => patch.Kind == WearKind.Layer).ToArray();
            looks[zone] = (wears.SelectMany(static wear => wear.Colors).Aggregate(Vector3.Zero, static (sum, color) => sum + color) / wears.Sum(static wear => wear.Colors.Length),
                layers.Aggregate(Vector3.Zero, static (sum, patch) => sum + patch.Color) / layers.Length, layers.Length / (double)plans.Length,
                wears.Average(static wear => wear.Patches.Count(static patch => patch.Kind == WearKind.Growth)), wears.Average(static wear => wear.Patches.Count(static patch => patch.Kind == WearKind.Drift)));
            Console.WriteLine(FormattableString.Invariant($"{(ClimateZone)zone}: {looks[zone].Layers:F0} layers, {looks[zone].Growths:F0} growths, {looks[zone].Drifts:F0} drifts"));
        }
        Console.WriteLine(FormattableString.Invariant($"{clock.Elapsed.TotalMilliseconds / looks.Length / plans.Length:F2} ms for each building, with the first calls."));
        for (var zone = 0; zone < looks.Length; zone++)
            for (var other = 0; other < zone; other++)
                Check(Vector3.Distance(looks[zone].Layer, looks[other].Layer) + Vector3.Distance(looks[zone].Paint, looks[other].Paint) +
                    Math.Abs(looks[zone].Growths - looks[other].Growths) / 60 > .12, $"{(ClimateZone)zone} looks like {(ClimateZone)other}.");
        Check(looks[(int)ClimateZone.TropicalForest].Growths > 3 * looks[(int)ClimateZone.Meadow].Growths &&
            looks[(int)ClimateZone.Desert].Drifts > 1.5 * looks[(int)ClimateZone.Steppe].Drifts && looks[(int)ClimateZone.Ice].Layer.Z > .6f, "The climates do not follow their rules.");

        static ClimateSample Climate(ClimateZone zone)
        {
            var weights = new ClimateWeights();
            weights[(int)zone] = 255;
            return new(10, .5, 0, zone, weights);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
