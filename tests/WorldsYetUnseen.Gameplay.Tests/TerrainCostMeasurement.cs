using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Groundwork.Voxels;
using WorldsYetUnseen.Client;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>CPU cost of terrain windows without a renderer. It reports times and never judges them.</summary>
/// <remarks>
/// Every window goes through the engine's admission and one worker, like in the game. A new world adds one <see cref="Case"/>
/// with its source and its color function to <see cref="Cases"/>. Run one case with <c>--measure-terrain NAME</c>.
/// </remarks>
internal static class TerrainCostMeasurement
{
    private const int Units = PlanetDensityField.UnitsPerCell;
    private const int Rounds = 3;
    // 75 m cross at least two brick edges, where the window moves.
    private const int Steps = 6;
    private const double StepMeters = 12.5;
    private const int Samples = 200_000;
    private const long MeshBytes = 32L * 1024 * 1024;
    private static readonly Guid World = new("aa0567e4-de48-416b-a55d-e21caf4fef6a");
    private static readonly PlanetVector East = new(1, 0, 0);
    private static readonly ulong[] Seeds = [42, 20261111, 20261110];

    // Higher and wider relief than Far Horizon. It prices mountains and sea floors and is not a proposal for their shape.
    private static readonly PlanetLandformRecipe HighRelief = new(1024, -160 * Units, 160 * Units,
        new(384, 160 * Units), new(96, 12 * Units), new(24, 2 * Units), 48,
        (ushort)ReferenceTerrainMaterial.Basalt, (ushort)ReferenceTerrainMaterial.OchreStone);

    private sealed record Case(IPlanetBrickSource Source, Func<PlanetVector, Vector3, ushort, uint>? Color, PlanetVector Start,
        Func<PlanetVector, VolumeStreamingSelection> Near, Func<double, double, PlanetVector> At, bool OneBuild = false);

    private static readonly (string Name, Func<ulong, Case> Create)[] Cases =
    [
        ("far-horizon", FarHorizon),
        ("summit-sea", static seed => SummitSea(seed, summit: false)),
        ("summit-sea-peak", static seed => SummitSea(seed, summit: true)),
        ("high-mountains", static seed => SummitSea(seed, summit: false, ReferenceWorld.AlpineSummitSea)),
        ("high-mountains-peak", static seed => SummitSea(seed, summit: true, ReferenceWorld.AlpineSummitSea)),
        ("high-relief", static seed => Landform(HighRelief, seed, sampled: false)),
        ("caves", Caves),
        ("sampled-only", static seed => Landform(FarHorizonRecipe(seed), seed, sampled: true)),
    ];

    private readonly record struct Row(double Total, double Bricks, double Plan, double Mesh, double Allocated,
        int Deferred, int Reused, int Triangles);

    internal static void Run(string? only)
    {
        var cases = Cases.Where(item => only is null || item.Name == only).ToArray();
        if (cases.Length == 0)
            throw new ArgumentException($"Unknown terrain {only}. Known: {string.Join(", ", Cases.Select(static item => item.Name))}.");
        Write($"processors={Environment.ProcessorCount} seeds={Seeds.Length} rounds={Rounds}, one window = 64 bricks = 128 x 128 x 128 cells, one worker");
        Write($"Terrain,Case,Builds,P50Ms,P95Ms,BricksMs,PlanMs,MeshMs,MsPerBrick,AllocatedMB,DeferredBricks,ReusedBricks,Triangles");
        foreach (var (name, create) in cases)
        {
            // The first pass only compiles and warms up.
            Measure(name, create, [Seeds[0]], rounds: 1, write: false);
            Measure(name, create, Seeds, Rounds, write: true);
        }
        MeasureSamples();
    }

    private static void Measure(string name, Func<ulong, Case> create, ulong[] seeds, int rounds, bool write)
    {
        var rows = new Dictionary<string, List<Row>>(StringComparer.Ordinal);
        var colors = new List<(double Milliseconds, double Each)>();
        foreach (var seed in seeds)
        {
            var terrain = create(seed);
            if (terrain.OneBuild)
            {
                // One warm window is enough where a build takes seconds.
                if (write && seed == seeds[0])
                    Publish(terrain.Start, coordinator => Add("load", Build(coordinator, terrain, terrain.Near(terrain.Start), false)));
                continue;
            }
            for (var round = 0; round < rounds; round++)
            {
                Publish(terrain.Start, coordinator =>
                {
                    Add("load", Build(coordinator, terrain, terrain.Near(terrain.Start), reuse: false));
                    // Caves load the same window for takeoff and landing.
                    if (terrain.Source is not PlanetGeologyField)
                        Add("flight", Build(coordinator, terrain, VolumeStreamingSelection.Select(terrain.Source.Descriptor,
                            LandingFootprint.CoverageCenter(terrain.Source.Descriptor, terrain.Start), East,
                            supportCells: LandingFootprint.SupportCells), reuse: false));
                    if (terrain.Color is { } color)
                        colors.Add(MeasureColors(coordinator, color));
                });
                if (terrain.Source is PlanetDensityField or PlanetGeologyField)
                    foreach (var range in new[] { 400, 800 })
                        Add($"hills {range} m", BuildHills(terrain, range));
            }
            // A straight walk. Every step publishes its window, and the next one is built from there.
            for (var step = 0; step < (write ? Steps : 1); step++)
            {
                var here = terrain.At(terrain.Start.X + step * StepMeters, terrain.Start.Z);
                var next = terrain.Near(terrain.At(terrain.Start.X + (step + 1) * StepMeters, terrain.Start.Z));
                // Within a brick only the detail around the player changes. Past its edge the window moves by one brick.
                var kind = next.Minimum == terrain.Near(here).Minimum ? "walk, same bricks" : "walk, moved bricks";
                Publish(here, coordinator =>
                {
                    for (var round = 0; round < rounds; round++)
                    {
                        Add(kind, Build(coordinator, terrain, next, reuse: false));
                        Add($"{kind}, reusing them", Build(coordinator, terrain, next, reuse: true));
                    }
                });
            }

            void Publish(PlanetVector position, Action<VolumeStreamingCoordinator> measure) =>
                ConnectedPlanetTests.PublishAsync(terrain.Source, terrain.Near(position), measure).GetAwaiter().GetResult();
        }
        if (!write)
            return;
        foreach (var (window, values) in rows)
            Write($"{name},\"{window}\",{values.Count},{Median(values, static row => row.Total):F1},{At(values, static row => row.Total, .95):F1},{Median(values, static row => row.Bricks):F1},{Median(values, static row => row.Plan):F1},{Median(values, static row => row.Mesh):F1},{Median(values, static row => row.Total) / 64:F2},{Median(values, static row => row.Allocated):F1},{Median(values, static row => row.Deferred):F0},{Median(values, static row => row.Reused):F0},{Median(values, static row => row.Triangles):F0}");
        if (colors.Count != 0)
            Write($"{name},colors of the near window,{colors.Count},{Median(colors, static color => color.Milliseconds):F2},{At(colors, static color => color.Milliseconds, .95):F2},ns per vertex={Median(colors, static color => color.Each):F1}");

        void Add(string window, Row row)
        {
            if (!rows.TryGetValue(window, out var values))
                rows[window] = values = [];
            values.Add(row);
        }
    }

    private static Row Build(VolumeStreamingCoordinator terrain, Case planet, VolumeStreamingSelection selection, bool reuse)
    {
        // The plain build gives total and memory. The profiled one adds fingerprints and gives only the parts.
        // The engine offers brick reuse for private work only with a profile.
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var total = reuse || planet.OneBuild ? 0 : Execute(profiled: false).Milliseconds;
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        var profile = Execute(profiled: true).Profile;
        var timing = profile.Timing;
        var bricks = Milliseconds(timing.OverlayPrepared, timing.BricksGenerated);
        var plan = Milliseconds(timing.BricksGenerated, timing.PlanCreated);
        var meshes = Milliseconds(timing.PlanCreated, timing.MeshBuilt);
        return new(total == 0 ? bricks + plan + meshes : total, bricks, plan, meshes, total == 0 ? double.NaN : allocated / 1048576d,
            profile.BrickTiming.DeferredPayloadBricks, profile.Bricks.ToArray().Count(static brick => brick.Reused),
            profile.Meshes.ToArray().Sum(static mesh => mesh.TriangleCount));

        (double Milliseconds, VolumeStreamingWorkDetailedProfile Profile) Execute(bool profiled)
        {
            var charge = new VolumeResources(VolumeStreamingCoordinator.RequiredCpuBytes(selection, MeshBytes),
                100, 20, 100, 1, 1, 1, selection.Requests.Length, 1);
            var result = terrain.TryStagePrivate(VolumeWorkClass.Movement, selection, 1, 1, MeshBytes, charge, planet.Source, out var staged);
            if (result != VolumeAdmission.Accepted || staged is null)
                throw new InvalidOperationException($"The window was not admitted ({result}).");
            using var work = staged;
            VolumeStreamingWorkDetailedProfile profile = default;
            var started = Stopwatch.GetTimestamp();
            var built = reuse ? work.ExecuteDetailedProfiledReusingPublishedBricks(out profile) :
                profiled ? work.ExecuteDetailedProfiled(out profile) : work.Execute();
            var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            if (!built || reuse && profile.ReuseSourceGeneration == 0)
                throw new InvalidOperationException("The window was not built as asked.");
            return (elapsed, profile);
        }
    }

    private static Row BuildHills(Case planet, double range)
    {
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var started = Stopwatch.GetTimestamp();
        var hills = PlanetDistantTerrain.Build(planet.Source, planet.Near(planet.Start), range);
        var total = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        return new(total, 0, 0, total, allocated / 1048576d, 0, 0, hills.Mesh.Triangles.Length);
    }

    /// <summary>Colors every corner of every triangle once, which is what the renderer asks for when it packs a window.</summary>
    private static (double Milliseconds, double Each) MeasureColors(VolumeStreamingCoordinator terrain, Func<PlanetVector, Vector3, ushort, uint> color)
    {
        using var lease = terrain.TryRead() ?? throw new InvalidOperationException("The window was not published.");
        uint sink = 0;
        long vertices = 0;
        var started = Stopwatch.GetTimestamp();
        foreach (var mesh in lease.Meshes)
        foreach (var triangle in mesh.Triangles)
        {
            sink ^= Of(triangle.A) ^ Of(triangle.B) ^ Of(triangle.C);
            vertices += 3;

            uint Of(in VolumeVertex vertex) => color(Place(mesh.Origin, vertex), vertex.Normal, vertex.Material);
        }
        var elapsed = Stopwatch.GetElapsedTime(started);
        GC.KeepAlive(sink);
        return (elapsed.TotalMilliseconds, elapsed.TotalNanoseconds / vertices);

        // All measured planets have cells of one metre.
        static PlanetVector Place(LatticeCoordinate origin, VolumeVertex vertex) =>
            new(origin.X + vertex.Position.X, origin.Y + vertex.Position.Y, origin.Z + vertex.Position.Z);
    }

    private static void MeasureSamples()
    {
        var planet = new ReferencePlanet(World, Seeds[0]);
        var caves = new CavePlanet(World, Seeds[0], connected: true);
        long sink = 0;
        Write($"Call,NanosecondsEach");
        Each("landform", i => sink += planet.Field.SampleLandform(Point(i)).Elevation);
        Each("density", i => sink += planet.Field.SampleDensity(Point(i)));
        Each("material", i => sink += planet.Field.SampleMaterial(Point(i)));
        Each("density in caves", i => sink += caves.Field.SampleDensity(Point(i)));
        GC.KeepAlive(sink);

        static LatticeCoordinate Point(int i) => new(i * 7 % 2048 - 1024, ReferencePlanet.RadiusMeters + i % 48, i * 13 % 2048 - 1024);

        static void Each(string name, Action<int> call)
        {
            var times = new List<double>();
            for (var round = -1; round < Rounds; round++)
            {
                var started = Stopwatch.GetTimestamp();
                for (var i = 0; i < Samples; i++)
                    call(i);
                if (round >= 0)
                    times.Add(Stopwatch.GetElapsedTime(started).TotalNanoseconds / Samples);
            }
            Write($"{name},{Median(times, static time => time):F0}");
        }
    }

    private static Case FarHorizon(ulong seed)
    {
        var planet = new ReferencePlanet(World, seed);
        return Surface(planet.Field, planet.Field.SampleLandform, new ReferenceBiomes(planet).Color, planet.FindSpawnCandidates().First());
    }

    // The start lies at a coast. The peak has the steepest and highest ground, and the walk leads down from it.
    private static Case SummitSea(ulong seed, bool summit, ReferenceWorld world = ReferenceWorld.SummitSea)
    {
        var planet = new ReferencePlanet(World, seed, world);
        var start = summit ? Summit(planet) : planet.PredictSpawn() ?? throw new InvalidOperationException("Summit Sea has no start.");
        var up = Scale(start, 1 / Length(start));
        var heading = Math.Abs(up.X) < .9 ? new PlanetVector(1 - up.X * up.X, -up.X * up.Y, -up.X * up.Z)
            : new PlanetVector(-up.Y * up.X, 1 - up.Y * up.Y, -up.Y * up.Z);
        heading = Scale(heading, 1 / Length(heading));
        return new(planet.Field, new ReferenceBiomes(planet).Color, start,
            position => VolumeStreamingSelection.Select(planet.Descriptor, position, heading), At);

        // The walk goes straight ahead. It asks for places along x only.
        PlanetVector At(double x, double z)
        {
            var ahead = x - start.X;
            var place = new PlanetVector(start.X + heading.X * ahead, start.Y + heading.Y * ahead, start.Z + heading.Z * ahead);
            return Ground(planet, Scale(place, 1 / Length(place)));
        }
    }

    private static PlanetVector Summit(ReferencePlanet planet)
    {
        const int places = 60_000;
        var (highest, summit) = (double.MinValue, default(PlanetVector));
        for (var index = 0; index < places; index++)
        {
            var x = (2 * index + 1) / (double)places - 1;
            var ring = Math.Sqrt(1 - x * x);
            var up = new PlanetVector(x, ring * Math.Cos(index * 2.399963229728653), ring * Math.Sin(index * 2.399963229728653));
            var height = planet.DistantHeight(Scale(up, planet.Descriptor.RadiusMeters));
            if (height > highest)
                (highest, summit) = (height, up);
        }
        return Ground(planet, summit);
    }

    private static PlanetVector Ground(ReferencePlanet planet, PlanetVector up)
    {
        var radius = planet.Descriptor.RadiusMeters;
        var height = 0d;
        // The landform changes with the height too, so sample it at the ground found so far.
        for (var step = 0; step < 4; step++)
            height = planet.GroundHeight(Scale(up, radius + height));
        return Scale(up, radius + height);
    }

    private static PlanetVector Scale(PlanetVector value, double factor) => new(value.X * factor, value.Y * factor, value.Z * factor);

    private static double Length(PlanetVector value) => Math.Sqrt(value.X * value.X + value.Y * value.Y + value.Z * value.Z);

    private static PlanetLandformRecipe FarHorizonRecipe(ulong seed)
    {
        // The game keeps its recipe private. The digest proves that this copy is the same.
        var recipe = new PlanetLandformRecipe(1024, -24 * Units, 32 * Units, new(192, 24 * Units), new(96, 12 * Units),
            new(24, 2 * Units), 48, (ushort)ReferenceTerrainMaterial.Basalt, (ushort)ReferenceTerrainMaterial.OchreStone);
        return recipe.ParameterSha256 == new ReferencePlanet(World, seed).Descriptor.ParameterSha256 ? recipe
            : throw new InvalidOperationException("The measured recipe is not the one of the game.");
    }

    private static Case Landform(PlanetLandformRecipe recipe, ulong seed, bool sampled)
    {
        var field = new PlanetDensityField(new(World, ReferencePlanet.PlanetId, seed, PlanetDensityField.GeneratorVersion,
            PlanetDensityField.TerrainSchemaVersion, ReferencePlanet.MaterialCatalogVersion, recipe.ParameterSha256,
            ReferencePlanet.RadiusMeters), recipe);
        return Surface(sampled ? new SampledSource(field) : field, field.SampleLandform, null, new(16, 0, 16)) with { OneBuild = sampled };
    }

    private static Case Surface(IPlanetBrickSource source, Func<LatticeCoordinate, PlanetLandform> landform,
        Func<PlanetVector, Vector3, ushort, uint>? color, PlanetVector start)
    {
        return new(source, color, At(start.X, start.Z), position => VolumeStreamingSelection.Select(source.Descriptor, position, East), At);

        // The ground above one place near the pole, close enough to centre a window.
        PlanetVector At(double x, double z)
        {
            var level = Math.Sqrt((double)ReferencePlanet.RadiusMeters * ReferencePlanet.RadiusMeters - x * x - z * z);
            var height = level;
            for (var step = 0; step < 8; step++)
                height = level + landform(new((long)Math.Round(x), (long)Math.Round(height), (long)Math.Round(z))).Elevation / (double)Units;
            return new(x, height, z);
        }
    }

    private static Case Caves(ulong seed)
    {
        var planet = new CavePlanet(World, seed, connected: true);
        var start = CaveTerrain.Probes().First();
        return new(planet.Field, null, start, position => CaveTerrain.Select(planet.Descriptor, position, CavePlanet.Heading),
            (x, z) => new(x, start.Y, z));
    }

    /// <summary>The same terrain through the public sampler alone, without the row sampler and interval proofs of a known field.</summary>
    private sealed class SampledSource(PlanetDensityField canonical) : IPlanetBrickSource
    {
        public PlanetDescriptor Descriptor => canonical.Descriptor;
        public long SampleDensity(LatticeCoordinate vertex) => canonical.SampleDensity(vertex);
        public ushort SampleMaterial(LatticeCoordinate cell) => canonical.SampleMaterial(cell);
    }

    private static void Write(FormattableString text) =>
        Console.WriteLine("TERRAIN COST " + text.ToString(CultureInfo.InvariantCulture));

    private static double Milliseconds(long from, long to) => Stopwatch.GetElapsedTime(from, to).TotalMilliseconds;

    private static double Median<T>(List<T> values, Func<T, double> read) => At(values, read, .5);

    private static double At<T>(List<T> values, Func<T, double> read, double share)
    {
        var sorted = values.Select(read).Order().ToArray();
        return sorted[(int)Math.Ceiling(share * sorted.Length) - 1];
    }
}
