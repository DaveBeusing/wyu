using System.Collections.Immutable;
using System.Numerics;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

public enum WearKind : byte
{
    /// <summary>Dust, sand, snow, leaves or moss on a level part.</summary>
    Layer,
    /// <summary>Moss, vines, rime or rust on the side of a wall.</summary>
    Growth,
    /// <summary>What the wind left at the foot of a wall.</summary>
    Drift,
    /// <summary>A plant of the ground cover.</summary>
    Plant
}

/// <summary>Something that time left on a part. It goes with the part when a player takes that one.</summary>
/// <param name="Part">Number of the part in its plan.</param>
/// <param name="Place">Its foot in the frame of the site, in metres.</param>
/// <param name="Along">Its own first axis.</param>
/// <param name="Up">Away from the surface that it lies on.</param>
/// <param name="Color">Linear color. Plants have the color of their ground instead.</param>
/// <param name="Plant">Only for a plant.</param>
public readonly record struct WearPatch(int Part, WearKind Kind, PlanetVector Place, PlanetVector Along, PlanetVector Up, float Scale, Vector3 Color,
    ReferenceCoverKind Plant = ReferenceCoverKind.None)
{
    public PlanetVector Across => ConstructionMath.Cross(Along, Up);
}

/// <summary>How an abandoned place looks after many years. It is a picture only: it has no collision and no part in a save, so its rule
/// may change.</summary>
/// <param name="Colors">What the paint of each part is multiplied with.</param>
/// <param name="Patches">In the order of their parts.</param>
public sealed record RuinWear(ImmutableArray<Vector3> Colors, ImmutableArray<WearPatch> Patches)
{
    public const int MaximumPatches = 288;
    public static readonly RuinWear None = new([], []);
    private const double Cell = ConstructionGridBounds.CellMeters;

    /// <summary>What one climate does to a building. The shares are chances for a fully open place. Damp walls in the
    /// shade can lower them, so one above 1 covers nearly all walls.</summary>
    private readonly record struct Ageing(Vector3 Paint, Vector3 Layer, double Layers, double Indoors, Vector3 Growth, double Growths, Vector3 Drift, double Drifts,
        double Rust);

    private static readonly Vector3 Rust = new(.17f, .062f, .022f);

    // In the order of the zones.
    private static readonly Ageing[] Zones =
    [
        // Ice: snow lies on everything, and rime covers the walls.
        new(new(.86f, .95f, 1), new(.74f, .80f, .88f), .96, .10, new(.64f, .71f, .79f), .40, new(.74f, .80f, .88f), .90, .02),
        // Tundra: gray lichen and thin dust.
        new(new(.84f, .84f, .82f), new(.25f, .25f, .17f), .45, .20, new(.20f, .205f, .135f), .22, new(.15f, .125f, .09f), .30, .20),
        // Taiga: needles, and dark moss low on the walls.
        new(new(.58f, .59f, .54f), new(.105f, .075f, .038f), .62, .15, new(.055f, .078f, .032f), .48, new(.10f, .070f, .036f), .50, .45),
        // Steppe: pale dust and dry grass.
        new(new(.95f, .86f, .70f), new(.34f, .27f, .155f), .55, .45, new(.34f, .27f, .155f), .05, new(.33f, .26f, .15f), .50, .18),
        // Meadow: some moss, much grass.
        new(new(.80f, .81f, .72f), new(.10f, .135f, .042f), .42, .15, new(.075f, .125f, .032f), .30, new(.095f, .075f, .045f), .30, .40),
        // Temperate forest: brown leaves and ivy.
        new(new(.52f, .54f, .45f), new(.145f, .072f, .030f), .70, .22, new(.038f, .070f, .022f), .85, new(.115f, .060f, .027f), .70, .60),
        // Desert: bleached paint under sand.
        new(new(1, .86f, .64f), new(.48f, .33f, .18f), .88, .75, new(.48f, .33f, .18f), .10, new(.48f, .33f, .18f), 1, .04),
        // Savanna: red dust.
        new(new(.92f, .68f, .50f), new(.30f, .145f, .065f), .66, .50, new(.30f, .145f, .065f), .12, new(.29f, .14f, .065f), .62, .25),
        // Rain forest: everything is overgrown.
        new(new(.36f, .41f, .28f), new(.045f, .088f, .022f), .95, .45, new(.034f, .076f, .019f), 1.6, new(.065f, .058f, .026f), .55, .90),
    ];

    /// <param name="ground">Height of the ground in the frame of the site, in metres.</param>
    /// <param name="shade">Direction in the frame of the site that the sun never comes from, of length 0 to 1. Damp walls face it.</param>
    /// <param name="plant">The plant of the ground cover at a place, by its hash.</param>
    public static RuinWear Create(OutpostPlan plan, in ClimateSample climate, Func<double, double, double> ground, PlanetVector shade,
        Func<double, double, ulong, ReferenceCoverKind> plant)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(plant);
        var weights = climate.Weights;
        var paint = Vector3.Zero;
        for (var zone = 0; zone < Zones.Length; zone++)
            paint += Zones[zone].Paint * (weights[zone] / 255f);
        // Nobody sees these numbers again, so the plan of the site stays as it is.
        var random = new OutpostRandom(plan.Seed ^ 0x77656172UL);
        var colors = ImmutableArray.CreateBuilder<Vector3>(plan.Parts.Length);
        var patches = ImmutableArray.CreateBuilder<WearPatch>();
        for (var number = 0; number < plan.Parts.Length; number++)
        {
            var part = plan.Parts[number];
            // Things under a roof keep more of their color.
            var indoors = part.Pose is null && part.Kind >= OutpostPartKind.Crate;
            colors.Add(Vector3.Lerp(paint, Vector3.One, (float)((indoors ? .45 : 0) + .18 * Share(ref random))));
            // A wreck burned, and its parts lie at any angle. Only its paint ages.
            if (part.Pose is not null)
                continue;
            switch (part.Kind)
            {
                case OutpostPartKind.Plate:
                    Cover(number, part, .5, 1);
                    break;
                case OutpostPartKind.Crate or OutpostPartKind.Bed or OutpostPartKind.Workbench or OutpostPartKind.Generator:
                    Cover(number, part, .45, .8);
                    break;
                case OutpostPartKind.Wall:
                    Side(number, part);
                    break;
                case OutpostPartKind.HalfWall:
                    Stain(number, part);
                    break;
            }
        }
        return new(colors.MoveToImmutable(), patches.Count <= MaximumPatches ? patches.ToImmutable() :
            // The same share of every building.
            [.. Enumerable.Range(0, MaximumPatches).Select(index => patches[(int)((long)index * patches.Count / MaximumPatches)])]);

        // The layer on top of a level part, and a plant where rain reaches the joints of a floor.
        void Cover(int number, OutpostPart part, double width, double chance)
        {
            var bounds = part.Bounds;
            var open = IsOpen(bounds);
            var zone = Pick(ref random, weights);
            var (x, z) = (Middle(bounds.MinX, bounds.MaxX), Middle(bounds.MinZ, bounds.MaxZ));
            var top = bounds.MaxY * Cell;
            var roll = Share(ref random);
            if (roll < chance * (open ? Zones[zone].Layers : Zones[zone].Indoors))
            {
                var (sine, cosine) = Math.SinCos(random.Next(4) * Math.PI / 2);
                var size = part.Kind == OutpostPartKind.Plate ? 1 + .10 * Share(ref random) : width;
                patches.Add(new(number, WearKind.Layer, new(x, top, z), new(cosine, 0, sine), new(0, 1, 0), (float)size, Vary(Zones[zone].Layer, ref random)));
            }
            if (!open || part.Kind != OutpostPartKind.Plate || Share(ref random) > .35)
                return;
            var hash = random.Next();
            var (edgeX, edgeZ) = random.Next(2) == 0 ? (bounds.MinX * Cell, z) : (x, bounds.MinZ * Cell);
            if (plant(edgeX, edgeZ, hash) is var kind and not (ReferenceCoverKind.None or ReferenceCoverKind.Pebbles or ReferenceCoverKind.Reeds))
                Grow(number, kind, edgeX, top, edgeZ, .28 + .2 * Share(ref random), hash);
        }

        // Growth from the ground up, and drifts and plants at the foot. Each wall field has one wall below the floor that decides.
        void Side(int number, OutpostPart part)
        {
            var bounds = part.Bounds;
            var (x, z) = (Middle(bounds.MinX, bounds.MaxX), Middle(bounds.MinZ, bounds.MaxZ));
            if (Outside(part, x, z, bounds) is not { } way)
                return;
            var along = new PlanetVector(-way.Z, 0, way.X);
            var zone = Pick(ref random, weights);
            var damp = .6 + .4 * ConstructionMath.Dot(way, shade);
            var foundation = bounds.MaxY <= FloorOf(x, z);
            var foot = ground(x + way.X * .3, z + way.Z * .3);
            if (!foundation)
            {
                // It climbs from the ground, so a patch needs the one below.
                var lush = damp * Spread(x, z);
                // Where little grows, it stays small.
                var size = Math.Clamp(.35 + .75 * Zones[zone].Growths, .45, 1);
                for (var level = 0; level < 3; level++)
                {
                    var high = bounds.MinY * Cell + .42 + .82 * level;
                    if (high < foot + .2)
                        continue;
                    if (Share(ref random) >= Zones[zone].Growths * lush * (1 - .15 * level))
                        break;
                    var aside = .5 * (Share(ref random) - .5);
                    var (sine, cosine) = Math.SinCos(Share(ref random) * Math.Tau);
                    patches.Add(new(number, WearKind.Growth, new(x + way.X * .10 + along.X * aside, high, z + way.Z * .10 + along.Z * aside),
                        new(along.X * cosine, sine, along.Z * cosine), way, (float)((1.05 + .35 * Share(ref random) - .15 * level) * size), Vary(Zones[zone].Growth, ref random)));
                }
                return;
            }
            if (bounds.MaxY * Cell < foot - .1 || NearRamp(x + way.X * .7, z + way.Z * .7))
                return;
            var reach = .125 + .02;
            if (Share(ref random) < Zones[zone].Drifts)
                patches.Add(new(number, WearKind.Drift, new(x + way.X * reach, ground(x + way.X * .4, z + way.Z * .4) - .04, z + way.Z * reach), ConstructionMath.Scale(along, -1), new(0, 1, 0),
                    (float)(.8 + .6 * Share(ref random)), Vary(Zones[zone].Drift, ref random)));
            for (var count = 0; count < 2; count++)
            {
                var hash = random.Next();
                var (aside, away) = (Share(ref random) - .5, .38 + .5 * Share(ref random));
                var (px, pz) = (x + way.X * away + along.X * aside, z + way.Z * away + along.Z * aside);
                if (plant(px, pz, hash) is var kind and not (ReferenceCoverKind.None or ReferenceCoverKind.Reeds))
                    Grow(number, kind, px, ground(px, pz), pz, .45 + .35 * Share(ref random), hash);
            }
        }

        // Growth stands in groups that are wider than one wall field.
        double Spread(double x, double z) => 1 + .75 * Math.Sin(x * .55 + z * .31 + (plan.Seed & 255)) * Math.Sin(z * .62 - x * .24 + (plan.Seed >> 8 & 255));

        // Rain washes rust from the edge of an opening.
        void Stain(int number, OutpostPart part)
        {
            var bounds = part.Bounds;
            var (x, z) = (Middle(bounds.MinX, bounds.MaxX), Middle(bounds.MinZ, bounds.MaxZ));
            if (Outside(part, x, z, bounds) is not { } way)
                return;
            var zone = Pick(ref random, weights);
            var along = new PlanetVector(-way.Z, 0, way.X);
            for (var side = -1; side <= 1; side += 2)
                if (Share(ref random) < Zones[zone].Rust)
                    patches.Add(new(number, WearKind.Growth, new(x + way.X * .115 + along.X * side * .24, bounds.MaxY * Cell - .30, z + way.Z * .115 + along.Z * side * .24),
                        new(0, 1, 0), way, (float)(.42 + .16 * Share(ref random)), Vary(Rust, ref random)));
        }

        void Grow(int number, ReferenceCoverKind kind, double x, double y, double z, double size, ulong hash)
        {
            var (sine, cosine) = Math.SinCos((hash & 1023) * Math.Tau / 1024);
            patches.Add(new(number, WearKind.Plant, new(x, y - .02, z), new(cosine, 0, sine), new(0, 1, 0), (float)size, Vector3.One, kind));
        }

        // Whether nothing lies above the middle of a part.
        bool IsOpen(ConstructionGridBounds below)
        {
            foreach (var part in plan.Parts)
                if (part.Kind == OutpostPartKind.Plate && part.Y >= below.MaxY + 4 && part.Bounds is var above &&
                    above.MinX < below.MaxX && above.MaxX > below.MinX && above.MinZ < below.MaxZ && above.MaxZ > below.MinZ)
                    return false;
            return true;
        }

        // The side of a wall that faces away from all rooms, or null for a wall between two of them.
        PlanetVector? Outside(OutpostPart part, double x, double z, ConstructionGridBounds bounds)
        {
            var flat = bounds.MaxX - bounds.MinX > bounds.MaxZ - bounds.MinZ;
            var way = flat ? new PlanetVector(0, 0, 1) : new PlanetVector(1, 0, 0);
            var (ahead, behind) = (InRoom(x + way.X * .5, z + way.Z * .5), InRoom(x - way.X * .5, z - way.Z * .5));
            return ahead == behind ? null : ahead ? ConstructionMath.Scale(way, -1) : way;
        }

        bool InRoom(double x, double z) => FloorOf(x, z, margin: 0) != int.MinValue;

        // The level of the room at a place or beside it.
        int FloorOf(double x, double z, double margin = .5)
        {
            foreach (var room in plan.Rooms)
                if (x > room.MinX * Cell - margin && x < room.MaxX * Cell + margin && z > room.MinZ * Cell - margin && z < room.MaxZ * Cell + margin)
                    return room.Level;
            return int.MinValue;
        }

        bool NearRamp(double x, double z)
        {
            foreach (var part in plan.Parts)
            {
                if (part.Kind != OutpostPartKind.Ramp)
                    continue;
                var (outX, outZ) = OutpostPart.Outward(part.Turn);
                var (rampX, rampZ) = (part.X * Cell + outX * (part.Step + .5), part.Z * Cell + outZ * (part.Step + .5));
                if (Math.Abs(x - rampX) < 1.05 && Math.Abs(z - rampZ) < 1.05)
                    return true;
            }
            return false;
        }
    }

    private static double Middle(int low, int high) => (low + high) * Cell / 2;

    private static double Share(ref OutpostRandom random) => (random.Next() >> 11) * (1d / (1UL << 53));

    // Each patch belongs to one zone. So the edge of two zones shows both and no mud of their colors.
    private static int Pick(ref OutpostRandom random, in ClimateWeights weights)
    {
        var rest = random.Next(255);
        for (var zone = 0; zone < Zones.Length - 1; zone++)
            if ((rest -= weights[zone]) < 0)
                return zone;
        return Zones.Length - 1;
    }

    private static Vector3 Vary(Vector3 color, ref OutpostRandom random) => color * (float)(.78 + .34 * Share(ref random));
}
