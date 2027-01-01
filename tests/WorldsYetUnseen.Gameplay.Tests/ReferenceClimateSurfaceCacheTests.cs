using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class ReferenceClimateSurfaceCacheTests
{
    private const double Radius = 8192;
    private static readonly Guid World = new("7db4a081-27e1-47fc-9fc7-776418bf104b");
    private static readonly ushort[] Materials = [1, 2, 26, 28];
    private static readonly Vector3[] Normals =
    [
        Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitX, -Vector3.UnitY, Vector3.Zero,
        new(1, .001f, 0), new(.89879405f, .43837115f, 0), new(.7547096f, .656059f, 0),
        new(.9f, .4f, .2f), new(.89f, .45f, .13f), new(-.2f, .9f, -.3f),
        new(7.25f, 2.5f, -1), new(.0001f, -.0003f, .0002f),
        new(1e-30f, 0, 0), new(1e30f, 2e30f, 0), new(-0f, 0, -0f),
    ];
    private readonly record struct Query(PlanetVector Position, Vector3 Normal, ushort Material, bool Surface = true, double Level = 1);

    internal static void SurfaceNormalsMatchTheUnchangedLevelFormula()
    {
        var (surface, climate, oracle) = Create(42);
        var queries = Matrix(24);
        // Compute all expectations first, on a separate owner through the old public level API.
        // An oracle call between surface calls would evict the thread-local owner and hide stale-cache regressions.
        var expected = Expected(oracle, queries);
        for (var pass = 0; pass < 3; pass++)
            for (var index = 0; index < queries.Length; index++)
            {
                var at = pass % 2 == 0 ? index : queries.Length - index - 1;
                for (var repeat = 0; repeat < 6; repeat++)
                    Require(Actual(surface, climate, queries[at]) == expected[at], "A repeated surface input differed from the old level API.");
            }
        Require(expected.Where((_, index) => queries[index].Material == 26).Distinct().Count() == 1 &&
            expected.Where((_, index) => queries[index].Material == 28).Distinct().Count() == 1 &&
            expected[Array.FindIndex(queries, query => query.Material == 26)] != expected[Array.FindIndex(queries, query => query.Material == 28)],
            "The matrix must include distinct bare ore and coal colors.");
    }

    internal static void ExplicitLevelsInvalidateRememberedNormals()
    {
        var (surface, climate, oracle) = Create(42);
        var place = new PlanetVector(Radius + 45, 0, 0);
        Query[] queries =
        [
            new(place, Vector3.UnitX, 1), new(place, default, 1, false, .2), new(place, Vector3.UnitX, 1),
            new(place, new(7, 0, 0), 1), new(place, default, 1, false, .8), new(place, new(7, 0, 0), 1),
            new(place, Vector3.UnitY, 1), new(place, default, 1, false, 1), new(place, Vector3.UnitY, 1),
            new(place, Vector3.Zero, 2), new(place, default, 2, false, 0), new(place, Vector3.Zero, 2),
            new(place, -Vector3.UnitX, 2), new(place, default, 2, false, .9), new(place, -Vector3.UnitX, 2),
            new(place, Vector3.UnitX, 26), new(place, default, 28, false, 0), new(place, Vector3.UnitX, 1),
            // An explicit level hit may retain the remembered normal, because the stored color is still identical.
            new(place, Vector3.UnitX, 1), new(place, default, 1, false, 1), new(place, Vector3.UnitX, 1),
        ];
        var expected = Expected(oracle, queries);
        Require(expected[0] != expected[1] && expected[6] != expected[7], "The stale-normal fixture must distinguish snowy ground from a wall.");
        for (var pass = 0; pass < 8; pass++)
            for (var index = 0; index < queries.Length; index++)
                Require(Actual(surface, climate, queries[index]) == expected[index], "A level/material change left a stale normal/color pair.");
    }

    internal static void CollidingPositionsEvictTheWholeSurfaceKey()
    {
        var (surface, climate, oracle) = Create(42);
        var occupied = new bool[1024];
        var positions = new PlanetVector[1024];
        PlanetVector first = default, second = default;
        var found = false;
        // This bounded search constructs a cache collision, not a generator/seed study.
        for (var index = 0; index < 4096; index++)
        {
            var place = Place(index, 4096);
            var slot = CacheSlot(place);
            if (occupied[slot] && oracle.Color(positions[slot], 1) != oracle.Color(place, 1))
            {
                (first, second, found) = (positions[slot], place, true);
                break;
            }
            occupied[slot] = true;
            positions[slot] = place;
        }
        Require(found && first != second && CacheSlot(first) == CacheSlot(second), "No bounded distinguishable surface-cache collision was found.");
        var queries = new List<Query>();
        foreach (var normal in Normals)
            foreach (var material in Materials)
            {
                queries.Add(new(first, normal, material));
                queries.Add(new(second, normal, material));
                queries.Add(new(first, normal, material));
                queries.Add(new(second, default, material, false, .35));
                queries.Add(new(first, normal, material));
            }
        var input = queries.ToArray();
        var expected = Expected(oracle, input);
        for (var pass = 0; pass < 4; pass++)
            for (var index = 0; index < input.Length; index++)
                Require(Actual(surface, climate, input[index]) == expected[index], "A colliding position reused another position's surface cache entry.");
    }

    internal static void OwnersAndFourThreadsKeepSurfaceResultsSeparate()
    {
        var a = Create(42);
        var b = Create(20261111);
        var queries = Matrix(8);
        var expectedA = Expected(a.Oracle, queries);
        var expectedB = Expected(b.Oracle, queries);
        Require(!expectedA.SequenceEqual(expectedB), "The owner fixture must distinguish the two climate palettes.");
        var failures = new Exception?[4];
        using var start = new ManualResetEventSlim(false);
        var workers = new Thread[4];
        for (var worker = 0; worker < workers.Length; worker++)
        {
            var owner = worker;
            workers[worker] = new Thread(() =>
            {
                try
                {
                    start.Wait();
                    for (var pass = 0; pass < 3; pass++)
                    {
                        CheckOwner(a.Surface, a.Climate, expectedA);
                        CheckOwner(b.Surface, b.Climate, expectedB);
                        CheckOwner(a.Surface, a.Climate, expectedA);
                    }
                }
                catch (Exception error) { failures[owner] = error; }
                void CheckOwner(ReferenceBiomes surface, ReferenceClimate climate, uint[] expected)
                {
                    for (var index = 0; index < queries.Length; index++)
                    {
                        var at = owner % 2 == 0 ? index : queries.Length - index - 1;
                        Require(Actual(surface, climate, queries[at]) == expected[at], "Owner A/B/A or parallel history changed a surface color.");
                    }
                }
            }) { IsBackground = true };
            workers[worker].Start();
        }
        start.Set();
        foreach (var worker in workers) Require(worker.Join(TimeSpan.FromSeconds(30)), "A bounded surface-cache worker did not finish.");
        foreach (var failure in failures)
            if (failure is not null) throw new InvalidOperationException("A surface-cache worker failed.", failure);
    }

    internal static void WarmSurfaceQueriesAllocateNoCallingThreadBytes()
    {
        var (surface, _, oracle) = Create(42);
        var place = new PlanetVector(Radius + 45, 0, 0);
        var queries = Normals.SelectMany(normal => Materials.Select(material => new Query(place, normal, material))).ToArray();
        var expected = Expected(oracle, queries);
        for (var pass = 0; pass < 4; pass++)
            for (var index = 0; index < queries.Length; index++)
                Require(surface.Color(queries[index].Position, queries[index].Normal, queries[index].Material) == expected[index], "Warm surface setup lost parity.");
        uint sum = 1;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var pass = 0; pass < 64; pass++)
            foreach (var query in queries)
                sum = unchecked(sum * 16777619u ^ surface.Color(query.Position, query.Normal, query.Material));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(sum);
        // Observe actual managed entry size after the allocation bracket; no layout-dependent acceptance limit.
        var known = typeof(ReferenceClimate).GetNestedType("Known", BindingFlags.NonPublic);
        if (known is not null)
        {
            var bytes = (int)typeof(Unsafe).GetMethod(nameof(Unsafe.SizeOf))!.MakeGenericMethod(known).Invoke(null, null)!;
            Console.WriteLine($"Climate surface cache audit: managed entry={bytes} bytes; 1024 entry payload={bytes * 1024} bytes; " +
                $"payload change from previous 40-byte entry={(bytes - 40) * 1024} bytes per thread cache.");
        }
        Require(allocated == 0, $"Warm surface queries allocated {allocated} calling-thread bytes.");
    }

    internal static void WorldsWithoutClimateKeepTheirSurfaceColors()
    {
        var surface = new ReferenceBiomes(new ReferencePlanet(World, 42));
        var points = Enumerable.Range(0, 12).Select(index => Place(index, 12))
            .Select(point => new PlanetVector(point.X / 2, point.Y / 2, point.Z / 2)).ToArray();
        foreach (var place in points)
            foreach (var material in Materials)
            {
                var expected = surface.Color(place, material);
                foreach (var normal in Normals)
                    Require(surface.Color(place, normal, material) == expected, "A world without climate changed its surface colors.");
            }
    }

    private static (ReferenceBiomes Surface, ReferenceClimate Climate, ReferenceClimate Oracle) Create(ulong seed)
    {
        var planet = new ReferencePlanet(World, seed, ReferenceWorld.SummitSea);
        var oracle = new ReferencePlanet(World, seed, ReferenceWorld.SummitSea);
        return (new ReferenceBiomes(planet), planet.Climate!, oracle.Climate!);
    }

    private static Query[] Matrix(int count) => Enumerable.Range(0, count).SelectMany(index => Normals.SelectMany(normal =>
        Materials.Select(material => new Query(Place(index, count), normal, material)))).ToArray();
    private static uint[] Expected(ReferenceClimate oracle, Query[] queries) => queries.Select(query =>
        oracle.Color(query.Position, query.Material, query.Surface ? LegacyLevel(query.Position, query.Normal) : query.Level)).ToArray();
    private static uint Actual(ReferenceBiomes surface, ReferenceClimate climate, Query query) => query.Surface
        ? surface.Color(query.Position, query.Normal, query.Material) : climate.Color(query.Position, query.Material, query.Level);

    // Independent copy of the pre-cache surface arithmetic; expectations use only the unchanged public level API.
    private static double LegacyLevel(PlanetVector position, Vector3 normal)
    {
        var along = position.X * normal.X + position.Y * normal.Y + position.Z * normal.Z;
        var square = (position.X * position.X + position.Y * position.Y + position.Z * position.Z) * normal.LengthSquared();
        return square > 0 && along > 0 ? along / Math.Sqrt(square) : square > 0 ? 0 : 1;
    }

    // Only the fixture selector knows the fixed direct-map slot; it never supplies expected colors.
    private static int CacheSlot(PlanetVector position)
    {
        var hash = BitConverter.DoubleToUInt64Bits(position.X) ^ BitOperations.RotateLeft(BitConverter.DoubleToUInt64Bits(position.Y), 21) ^
            BitOperations.RotateLeft(BitConverter.DoubleToUInt64Bits(position.Z), 42);
        return (int)(unchecked(hash * 0x9E3779B97F4A7C15UL) >> 54);
    }

    private static PlanetVector Place(int index, int count)
    {
        var x = 1 - (2 * index + 1d) / count;
        var (sin, cos) = Math.SinCos(index * 2.399963229728653);
        var side = Math.Sqrt(1 - x * x);
        var radius = Radius + ((index % 7) switch { 0 => -18, 1 => .2, 2 => .4, 3 => 2.6, 4 => 12, 5 => 56, _ => 120 });
        return new(x * radius, side * sin * radius, side * cos * radius);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
