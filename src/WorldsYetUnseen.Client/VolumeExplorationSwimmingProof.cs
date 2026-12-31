using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LooseBodyProofHost;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    internal static void VerifySwimming()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        foreach (var seed in new ulong[] { 42, 20261110 })
            foreach (var landing in new[] { false, true })
                Console.WriteLine("PASS: " + RunEditProofWorld(world => VolumeExploration.VerifySwimmingAsync(world, seed, landing, cancel.Token)));
    }
}

internal sealed partial class VolumeExploration
{
    /// <summary>On real terrain: a fall into the sea, a dive to the ground and the end of the air, or the way out over the beach.
    /// Each takes one window.</summary>
    internal static async Task<string> VerifySwimmingAsync(WorldSafetyPorts world, ulong seed, bool landing, CancellationToken token)
    {
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), seed, ReferenceWorld.SummitSea);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null, freeTestWorld: true);
        using var terrain = exploration.CreateTerrain(restore: false);
        var (deep, shore, distance) = FindBeach(landing ? 1.45 : 2.6);
        // The window reaches about sixty metres. On the way out it lies ahead, because flat beaches are long.
        var ahead = Scale(Unit(Subtract(shore, deep)), Math.Min(40, distance / 2));
        _ = await exploration.PublishScanTerrainAsync(terrain, landing ? Add(deep, ahead) : deep, token).ConfigureAwait(false);
        var floor = -planet.GroundHeight(deep);
        var up = Unit(deep);
        var heading = Unit(Subtract(shore, Scale(up, Dot(shore, up))));

        // Out of the air into the water, without input.
        var state = new PlanetWalkState(Scale(up, planet.Descriptor.RadiusMeters + 3), heading, default);
        exploration._footing = false;
        var deepest = 0d;
        for (var step = 0; step < 600; step++)
        {
            Move(0, 0);
            deepest = Math.Max(deepest, exploration.WaterDepth(state.Position));
        }
        var rest = exploration.WaterDepth(state.Position);
        Check(Math.Abs(rest - ReferenceSwimming.FloatMeters) < .02 && deepest > ReferenceSwimming.FloatMeters && exploration._breath.Used == 0,
            $"The swimmer rests {rest:0.00} m deep after {deepest:0.00} m.");

        var steps = 0;
        if (landing)
        {
            // Forward alone leads out of the water.
            for (; exploration.WaterDepth(state.Position) > -.05; steps++)
            {
                Move(1, 0);
                Check(steps < 60 * 60, $"The swimmer is stuck {exploration.WaterDepth(state.Position):0.00} m deep.");
            }
            Check(exploration._footing, "The player leaves the water without ground.");
            exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
            return FormattableString.Invariant($"swimming on Summit Sea seed {seed}: out of the water over a beach {distance:0} m away in {steps / 60d:0} s.");
        }

        // Down to the ground, until the air ends. Then the body rises against the input.
        var touched = false;
        while (!exploration._breath.IsEmpty)
        {
            Move(0, -1);
            touched |= exploration._footing;
            Check(++steps < 70 * 60, "The air does not end.");
        }
        Check(touched && Math.Abs(exploration.WaterDepth(state.Position) - floor) < .4, $"The dive ends at {exploration.WaterDepth(state.Position):0.0} m of {floor:0.0} m.");
        for (steps = 0; exploration.IsUnderWater(state.Position); steps++)
        {
            Move(0, -1);
            Check(steps < 20 * 60, "The diver without air stays below.");
        }
        while (exploration._breath.Used > 0)
            Move(0, 0);

        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        return FormattableString.Invariant(
            $"swimming on Summit Sea seed {seed}: rests {rest:0.00} m deep, dives to {floor:0.0} m and rises when the air ends.");

        void Move(double forward, double vertical)
        {
            var draft = exploration.PlanWalkingStep(terrain, state, forward, 0, out var status, vertical);
            Check(draft is not null, $"A step in the water has no answer ({status}) at {exploration.WaterDepth(state.Position):0.00} m.");
            state = draft!.Result.State;
            exploration.ObserveSwimming(draft.Result);
        }

        // Water of this depth with land behind it.
        (PlanetVector Deep, PlanetVector Shore, double Distance) FindBeach(double water)
        {
            var start = planet.FindSpawnCandidates().First();
            var ahead = planet.StartHeading(start);
            PlanetVector? land = null;
            for (var meters = 0; meters < 600; meters++)
            {
                var place = Add(start, Scale(ahead, meters));
                place = Scale(Unit(place), planet.Descriptor.RadiusMeters);
                var height = planet.GroundHeight(place);
                if (height > .6) land = place;
                if (height < -water && land is { } beach)
                    return (place, beach, Length(Subtract(place, beach)));
            }
            throw new InvalidOperationException("The start has no beach.");
        }
    }
}
