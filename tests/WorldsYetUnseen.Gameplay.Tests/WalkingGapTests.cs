using Groundwork.Voxels;
using WorldsYetUnseen.Client;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>Steps of a player who hangs between steep cave ground and built walls.</summary>
internal static class WalkingGapTests
{
    private const int Directions = 16;
    private static readonly double[] Leans = [0, 0.03, 0.06, 0.2, 0.5, 0.75];

    /// <summary>Captured ends of walks in the cave chamber. The player hangs in the gap below, and every way out leads up at first.</summary>
    private static readonly (ulong Seed, string Name, PlanetWalkState State, ConstructionBox[] Walls)[] Gaps =
    [
        (42, "leaning wall", new(new(4121.7310145821575, 36.7034235826126, 35.88063619329806), new(0.008903808905181257, -0.9999603571237665, 7.97990570833095E-05), new(0, 0, 0)),
            [new(new(4122.678765316254, 36.02883738018047, 36.56862859339143), new(0.04889972627673866, -0.9224533234297394, -0.3829995859834426), new(0.9987919747303948, 0.043303750082400644, 0.023224479390488953), new(-0.004838179845592112, -0.3836725834904409, 0.9234565180307907), new(0.1, 1.6, 2.5))]),
        (20261111, "upright wall", new(new(4122.2193990806145, 37.19232117202941, 35.92860861248391), new(0.009021330324010108, -0.9999593037033911, 8.084685878239828E-05), new(0, 0, 0)),
            [new(new(4122.853317732884, 36.33106463230601, 36.451691693708774), new(0.012408574010455396, -0.7784143831416684, -0.6276281346539548), new(0.9999220974489146, 0.008811430228049937, 0.00884068609891203), new(-0.0013514156985692779, -0.627688941128894, 0.7784630799595429), new(0.1, 1.6, 2.5))]),
        (20261111, "two parallel walls", new(new(4122.286181201942, 36.38167261082593, 36.83782439951275), new(0.008824555011586077, -0.9999610597260271, 7.912299536574781E-05), new(0, 0, 0)),
            [new(new(4124.10191585691, 38.08878519990268, 35.90585148413177), new(0.012661181380124693, -0.6785460985581216, -0.7344486957014843), new(0.999919460847028, 0.009234911827704303, 0.008705643165417882), new(0.0008753887414421554, -0.7344997675527791, 0.6786083739237713), new(0.1, 1.6, 2)), new(new(4123.014675205129, 37.53513762881027, 35.308006243814845), new(0.012466936388907888, -0.6785469187201728, -0.7344512608692523), new(0.9999219015317358, 0.00910309789042603, 0.0085629694589562), new(0.000875405181969954, -0.7345006553463086, 0.6786074129875174), new(0.1, 1.6, 2))])
    ];

    /// <summary>At least one direction must lead the player out of every gap, beside blocks and beside trees and rocks.</summary>
    internal static void SteepGroundAndWallsDoNotTrapThePlayer()
    {
        foreach (var gaps in Gaps.GroupBy(gap => gap.Seed))
            InChamber(gaps.Key, gaps.First().State, terrain =>
            {
                foreach (var (seed, name, start, walls) in gaps)
                foreach (var (kind, obstacles) in new[] { ("blocks", Obstacles(walls)), ("props", new SolidProps(walls).Sweep) })
                {
                    var (ways, farthest) = (0, 0d);
                    for (var direction = 0; direction < Directions; direction++)
                    {
                        var (right, forward) = Math.SinCos(direction * Math.Tau / Directions);
                        var state = start;
                        for (var step = 0; step < 90; step++)
                            state = CaveTerrain.TryPlanMovement(terrain, state, forward, right, out _, obstacles)?.Result.State ?? state;
                        var way = Length(Subtract(state.Position, start.Position));
                        farthest = Math.Max(farthest, way);
                        if (way > 0.5) ways++;
                    }
                    Console.WriteLine(FormattableString.Invariant($"Cave {seed}, {name} of {kind}: {ways} of {Directions} directions lead out, farthest {farthest:F2} m."));
                    Check(ways > 0, $"Cave {seed}: the player is trapped in the gap {name} of {kind}.");
                }
            });
    }

    /// <summary>Random input for a player who falls beside leaning walls. Without walkable ground nobody may gain height.</summary>
    internal static void LeaningWallsAreNotClimbed()
    {
        var (seed, _, start, _) = Gaps[0];
        InChamber(seed, start, terrain =>
        {
            var up = Unit(start.Position);
            var side = Unit(Subtract(start.Heading, Scale(up, Dot(start.Heading, up))));
            var across = new PlanetVector(side.Y * up.Z - side.Z * up.Y, side.Z * up.X - side.X * up.Z, side.X * up.Y - side.Y * up.X);
            foreach (var lean in Leans)
            for (var walls = 1; walls <= 2; walls++)
            {
                double highest = 0, lowest = 0;
                for (var run = 0; run < 6; run++)
                {
                    var random = new Random(run);
                    var foot = Add(start.Position, Scale(up, 1));
                    // Two walls form a trough whose groove rises, so that every contact could push the player along it.
                    var planes = Enumerable.Range(0, walls).Select(index =>
                    {
                        var normal = Unit(Add(Scale(Unit(Add(Scale(side, index == 0 ? 1 : -1), Scale(across, 0.3))), Math.Cos(lean)), Scale(up, Math.Sin(lean))));
                        var body = CaveTerrain.Body(foot);
                        return (Normal: normal, Offset: Math.Min(Dot(body.A, normal), Dot(body.B, normal)) - body.Radius);
                    }).ToArray();
                    var state = start with { Position = foot };
                    for (var step = 0; step < 300; step++)
                    {
                        var (right, forward) = Math.SinCos((step / 25 % 2 == 0 ? random.Next(16) : run) * Math.Tau / 16);
                        if (CaveTerrain.TryPlanMovement(terrain, state, forward, right, out _, (from, to) => Planes(planes, from, to)) is not { } draft)
                            break;
                        state = draft.Result.State;
                        if (draft.Result.Grounded) break;
                        highest = Math.Max(highest, Length(state.Position) - Length(foot));
                        lowest = Math.Min(lowest, Length(state.Position) - Length(foot));
                    }
                }
                Console.WriteLine(FormattableString.Invariant($"{walls} walls lean {lean}: highest {highest:F5} m, lowest {lowest:F2} m."));
                Check(highest < 0.02, $"A player climbed {highest:F2} m between {walls} walls with lean {lean}.");
            }
        });
    }

    private static VolumeSweepResult Planes((PlanetVector Normal, double Offset)[] planes, VolumeCapsule start, VolumeCapsule end)
    {
        const double tolerance = 1e-7;
        var first = new VolumeSweepResult(VolumeQueryStatus.Clear, 1, default, default, 0);
        foreach (var (normal, offset) in planes)
        {
            var from = Math.Min(Dot(start.A, normal), Dot(start.B, normal)) - start.Radius - offset;
            var to = Math.Min(Dot(end.A, normal), Dot(end.B, normal)) - end.Radius - offset;
            if (from < -tolerance)
                return new(VolumeQueryStatus.InitialOverlap, 0, normal, default, 0);
            var fraction = from <= tolerance ? 0 : (from - tolerance / 2) / (from - to);
            if (to < -tolerance && (first.Status == VolumeQueryStatus.Clear || fraction < first.Fraction))
                first = new(VolumeQueryStatus.Contact, fraction, normal, default, 0);
        }
        return first;
    }

    private static void InChamber(ulong seed, PlanetWalkState at, Action<VolumeStreamingCoordinator> verify)
    {
        var planet = new CavePlanet(new Guid("00112233-4455-6677-8899-aabbccddeeff"), seed, connected: true);
        ConnectedPlanetTests.PublishAsync(planet.Field, CaveTerrain.Select(planet.Descriptor, at.Position, at.Heading), verify)
            .GetAwaiter().GetResult();
    }

    private static Func<VolumeCapsule, VolumeCapsule, VolumeSweepResult> Obstacles(ConstructionBox[] walls) => (start, end) =>
    {
        var first = new VolumeSweepResult(VolumeQueryStatus.Clear, 1, default, default, 0);
        foreach (var wall in walls)
        {
            var hit = ConstructionCollision.SweepBox(wall, start, end);
            if (hit.Status is not (VolumeQueryStatus.Clear or VolumeQueryStatus.Contact))
                return hit;
            if (hit.Status == VolumeQueryStatus.Contact && (first.Status == VolumeQueryStatus.Clear || hit.Fraction < first.Fraction))
                first = hit;
        }
        return first;
    };

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
