using System.Collections.Immutable;
using Groundwork.Core;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private const double ComfortableTemperature = 20;
    private const int ReturnAttempts = 3;
    private static readonly (double X, double Z, double Height)[] ReturnOffsets = BuildReturnOffsets();
    // Steps since the last whole second. They stand still in menus, lists and a closed world.
    private int? _lifeSteps;
    private int _returnAttempts;
    private PlanetVector? _lastStand;

    private void CountLifeSteps(int steps)
    {
        if (ReadInventory() is { } current)
            _lifeSteps = checked((_lifeSteps ?? current.Life.State.Steps) + steps);
    }

    /// <summary>What one planned step does to the player. The caller publishes the result together with the step, so a
    /// save holds either both or none. Returns null when nothing changes that anyone can see.</summary>
    /// <param name="falling">Whether the ground can end a fall. The rope carries the player.</param>
    private CaveInventory? PlanLife(VolumeStreamingCoordinator terrain, PlanetWalkState before, PlanetWalkState after, bool falling)
    {
        if (slot?.ReadOnly == true || ReadInventory() is not { Life.State.IsDead: false } current)
            return null;
        _lifeSteps ??= current.Life.State.Steps;
        var state = SurvivalOperations.AddSteps(current.Life.State with { Steps = 0 }, _lifeSteps.Value + 1, out var seconds);
        for (; seconds > 0; seconds--)
            state = SurvivalOperations.AfterSecond(state, ComfortableTemperature, current.Items.WearsCoat);
        if (falling)
            state = SurvivalOperations.Land(state, DownwardSpeed(before) - DownwardSpeed(after));
        if (state with { Steps = 0 } == current.Life.State with { Steps = 0 })
            return null;
        var next = current with { Life = current.Life with { State = state } };
        return state.IsDead ? LeaveBundle(terrain, next, after.Position) : next;
    }

    /// <summary>Accepts the committed step that <see cref="PlanLife"/> has seen.</summary>
    private void FinishLife(CaveInventory? before, CaveInventory? published, PlanetWalkResult step)
    {
        CountLifeSteps(1);
        _lifeSteps %= SurvivalState.StepsPerSecond;
        if (step.Grounded)
            _lastStand = step.State.Position;
        if (before is null || published is null)
            return;
        KeepBuildPreview(before, published);
        var lost = before.Life.State.Health - published.Life.State.Health;
        if (lost > 0)
            Notice(FormattableString.Invariant($"The fall cost {(lost + 50) / 100} health."));
        if (published.Life.State.IsDead)
            diagnostics?.Write("death", FormattableString.Invariant(
                $"bundle={published.Life.Bundle} carried={published.Items.Carried.Length} equipped={published.Items.Equipped.Length}"));
    }

    private static double DownwardSpeed(PlanetWalkState state) => -Dot(state.Velocity, Unit(state.Position));

    /// <summary>Puts everything carried and worn into one bundle where the player died, or else where the player last
    /// stood. Without a free spot at both places the player keeps it all.</summary>
    private CaveInventory LeaveBundle(VolumeStreamingCoordinator terrain, CaveInventory current, PlanetVector foot)
    {
        if (current.Items.Carried.IsEmpty && current.Items.Equipped.IsEmpty)
            return current;
        using var lease = terrain.TryRead();
        if (lease is null || lease.Info != _published)
            return current;
        var occupied = current.Items.Containers.Select(static owner => owner.Position).ToArray();
        var construction = current.Construction.Blocks.IsEmpty ? null : Collision(current.Construction);
        foreach (var origin in _lastStand is { } stand ? [foot, stand] : new[] { foot })
        {
            if (InventoryDropSite.Find(lease, origin, foot, occupied, out var site, construction) != InventoryDropSiteStatus.Found)
                continue;
            var left = InventoryOperations.Relieve(current.Items, site);
            if (left.Status == InventoryChangeStatus.Applied)
                return current with { Items = left.State, OreApproval = null, Life = current.Life with { Bundle = left.State.Containers[^1].Id } };
        }
        return current;
    }

    /// <summary>Brings a dead player back to the start of the world. Health 0 stays in the world state until the player
    /// stands there, so a game that ends in between resumes here. What was carried has left the player before.</summary>
    private async Task<PlanetWalkState> ReturnToStartAsync(VolumeStreamingCoordinator terrain, D3D12Renderer renderer,
        PlanetWalkState state, CancellationToken token)
    {
        SuspendAudio();
        ClosePanels();
        var home = FindHome();
        if (home is { } start)
        {
            await OpenMovementAsync(terrain, token).ConfigureAwait(false);
            var (pose, _, outcome) = await RelocateAsync(terrain, renderer, state, ReturnPlaces(start), token).ConfigureAwait(false);
            if (pose is null && ++_returnAttempts < ReturnAttempts)
                return state;
            diagnostics?.Write("return", FormattableString.Invariant($"outcome={outcome} attempts={_returnAttempts} home={pose is not null}"));
            if (pose is { } stand)
                state = stand;
            else
                home = null;
        }
        if (await ReviveAsync(terrain, token).ConfigureAwait(false))
            Notice($"You died. {(home is null ? "The start cannot be reached, so you recover where you fell."
                : "You are back at the start of this world.")}{(ReadInventory() is { } current && current.Life.FindBundle(current.Items) is not null
                ? "\nYour things lie in a bundle. The display shows the way." : "")}");
        return state;
    }

    /// <summary>New terrain holds the player until the next tick. A continued world has not run one yet.</summary>
    private async Task OpenMovementAsync(VolumeStreamingCoordinator terrain, CancellationToken token)
    {
        terrain.BeginTick(await BeginAsync(token).ConfigureAwait(false));
        Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
    }

    private async Task<bool> ReviveAsync(VolumeStreamingCoordinator terrain, CancellationToken token)
    {
        if (ReadInventory() is not { Life.State.IsDead: true } dead || !await CommitStateAsync(terrain, dead,
            dead with { Life = dead.Life with { State = SurvivalState.Healthy } }, token).ConfigureAwait(false))
            return false;
        _lifeSteps = 0;
        _returnAttempts = 0;
        _lastStand = null;
        _nextWayfinding = 0;
        return true;
    }

    private void ClosePanels()
    {
        _caveExitWaypoint = -1;
        _testMenu = _inventoryOpen = _constructionOpen = false;
        _workbench = _cableFrom = 0;
        _buildPreview = null;
        _buildRefund = null;
        _buildPanel = null;
        _inventoryConfirmation = null;
        CloseWaypoints();
        if (overlay is not null)
            overlay.Reticle = cave is not null;
    }

    /// <summary>Places to stand at the start, nearest first. The ground there can be dug away or built over.</summary>
    private static IEnumerable<PlanetVector> ReturnPlaces(PlanetVector home)
    {
        var up = Unit(home);
        var forward = LevelHeading(default, up);
        var side = new PlanetVector(up.Y * forward.Z - up.Z * forward.Y, up.Z * forward.X - up.X * forward.Z,
            up.X * forward.Y - up.Y * forward.X);
        foreach (var (x, z, height) in ReturnOffsets)
            yield return Add(home, Add(Scale(up, height), Add(Scale(forward, x), Scale(side, z))));
    }

    /// <summary>The level part of a heading. One that points straight up or down is replaced.</summary>
    private static PlanetVector LevelHeading(PlanetVector heading, PlanetVector up)
    {
        var level = Subtract(heading, Scale(up, Dot(heading, up)));
        if (Length(level) is >= 1e-9 and < double.PositiveInfinity)
            return Unit(level);
        var axis = Math.Abs(up.X) < 0.9 ? new PlanetVector(1, 0, 0) : new PlanetVector(0, 1, 0);
        return Unit(Subtract(axis, Scale(up, Dot(axis, up))));
    }

    private static (double X, double Z, double Height)[] BuildReturnOffsets()
    {
        // A relocated player settles by up to one metre, so steps of 0.9 m leave no gap between two heights.
        const double lift = 0.5, step = 0.9, spacing = 2;
        return [.. from x in Enumerable.Range(-4, 9)
            from z in Enumerable.Range(-4, 9)
            from level in Enumerable.Range(-13, 27)
            let distance = spacing * Math.Sqrt(x * x + z * z)
            where distance <= 8
            orderby distance + step * Math.Abs(level), -level, x, z
            select (x * spacing, z * spacing, lift + step * level)];
    }

    private string? DescribeLife() => ReadInventory()?.Life.State is { Health: < SurvivalState.FullHealth } state
        ? FormattableString.Invariant($"Health {(state.Health + 99) / 100}") : null;

    private string? DescribeBundle(PlanetWalkState state) =>
        ReadInventory() is { } current && current.Life.FindBundle(current.Items) is { } bundle &&
        PlanetBearing.Measure(state.Position, bundle.Position, () => ReadLookDirection(state)) is { } bearing
            ? FormattableString.Invariant($"Your bundle {bearing.Distance:0} m\n{bearing.Direction ?? "You are here."}") : null;
}
