using System.Collections.Immutable;
using Groundwork.Core;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private const int ReturnAttempts = 3;
    private static readonly (double X, double Z, double Height)[] ReturnOffsets = BuildReturnOffsets();
    // Steps since the last whole second. They stand still in menus, lists and a closed world.
    private int? _lifeSteps;
    // Steps of a flight that ended after the last committed step on the ground.
    private int _craftSteps;
    private int _fallDamage;
    private double? _airTemperature;
    // Set while the feet are in water that has a temperature.
    private double? _waterTemperature;
    private ReferenceBiomes? _airBiomes;
    private int _returnAttempts;
    private int _bedAttempts;
    private PlanetVector? _lastStand;

    /// <summary>What one planned step does to the player. The caller publishes the result together with the step, so a
    /// save holds either both or none. Returns null when nothing changes that anyone can see.</summary>
    /// <param name="falling">Whether the ground can end a fall. The rope carries the player.</param>
    private CaveInventory? PlanLife(VolumeStreamingCoordinator terrain, PlanetWalkState before, PlanetWalkResult movement, bool falling)
    {
        var after = movement.State;
        if (slot?.ReadOnly == true || ReadInventory() is not { Life.State.IsDead: false } current)
            return null;
        _lifeSteps ??= current.Life.State.Steps;
        UpdateRoom(terrain, current, after.Position);
        var state = SurvivalOperations.AddSteps(current.Life.State with { Steps = 0 }, checked(_lifeSteps.Value + _craftSteps + 1), out var seconds);
        var crafted = Math.Min(seconds, _craftSteps / SurvivalState.StepsPerSecond);
        if (seconds > 0)
            _airTemperature = WarmAir(current, after.Position, ReadAirTemperature(terrain, after.Position));
        var depth = WaterDepth(after.Position);
        var felt = seconds == 0 ? 0 : _airTemperature!.Value;
        if (seconds > 0)
            _waterTemperature = depth > 0 && reference?.Climate is { } climate
                ? ReferenceSwimming.WaterTemperature(climate.Evaluate(after.Position).Temperature) : null;
        if (seconds > 0 && _waterTemperature is { } water)
            felt = ReferenceSwimming.Felt(felt, water, depth);
        var breath = _breath.After(1, IsUnderWater(after.Position));
        for (var second = 0; second < seconds; second++)
        {
            var inCraft = second < crafted;
            state = SurvivalOperations.AfterSecond(state, inCraft ? ReferenceTemperature.Craft : felt,
                current.Items.WearsCoat && (inCraft || ReferenceSwimming.CoatHelps(depth)));
            if (!inCraft && breath.IsEmpty && IsUnderWater(after.Position))
                state = SurvivalOperations.AfterSecondWithoutAir(state);
        }
        var standing = state.Health;
        // Water drag is not an impact. Shallow water can still end a fall on the ground.
        if (falling && (WaterDepth(before.Position) <= 0 || movement.Grounded))
            state = SurvivalOperations.Land(state, DownwardSpeed(before) - DownwardSpeed(after));
        _fallDamage = standing - state.Health;
        if (state with { Steps = 0 } == current.Life.State with { Steps = 0 })
            return null;
        var next = current with { Life = current.Life with { State = state } };
        return state.IsDead ? LeaveBundle(terrain, next, after.Position) : next;
    }

    /// <summary>Accepts the committed step that <see cref="PlanLife"/> has seen.</summary>
    private void FinishLife(CaveInventory? before, CaveInventory? published, PlanetWalkResult step)
    {
        _lifeSteps = ((_lifeSteps ?? 0) + _craftSteps + 1) % SurvivalState.StepsPerSecond;
        _craftSteps = 0;
        if (step.Grounded)
            _lastStand = step.State.Position;
        if (before is null || published is null)
            return;
        KeepBuildPreview(before, published);
        var warning = WarmthNotice(before.Life.State, published, WaterDepth(step.State.Position) > 0);
        if (_fallDamage > 0)
            Notice(FormattableString.Invariant($"The fall cost {(_fallDamage + 50) / 100} health.{(warning is null ? "" : $"\n{warning}")}"));
        else if (warning is not null)
            Notice(warning);
        if (published.Life.State.IsDead)
            diagnostics?.Write("death", FormattableString.Invariant(
                $"bundle={published.Life.Bundle} carried={published.Items.Carried.Length} equipped={published.Items.Equipped.Length}"));
    }

    /// <summary>One warning when the body gets too cold or too hot, and one when that starts to cost health.</summary>
    private string? WarmthNotice(SurvivalState before, CaveInventory now, bool inWater)
    {
        var state = now.Life.State;
        if (state.IsDead || (!state.IsExhausted || before.IsExhausted) && (!state.IsWarned || before.IsWarned))
            return null;
        var inventory = Keys.Name(GameKey.Inventory);
        var help = state.Warmth < 0 && inWater ? "Get out of the water." : state.Warmth < 0
            ? now.Items.WearsCoat || now.Items.Count(InventoryItem.Coat) == 0 ? "It is warmer below the ground." : $"Put on your coat ({inventory}) or go below the ground."
            : now.Items.WearsCoat ? $"Take off your coat ({inventory})." : "It is cooler below the ground.";
        return (state.Warmth < 0, state.IsExhausted) switch
        {
            (true, false) => $"You are getting cold. {help}",
            (true, true) => $"Hypothermia costs health. {help}",
            (false, false) => $"You are getting too hot. {help}",
            _ => $"Heat stroke costs health. {help}",
        };
    }

    /// <summary>Air at the player's feet in degrees Celsius. Rain counts only while the world shows it.</summary>
    private double ReadAirTemperature(VolumeStreamingCoordinator terrain, PlanetVector foot)
    {
        if (cave is not null)
            return ReferenceTemperature.AtDepth(ReferenceTemperature.CaveWorldSurface, cave.Depth(foot));
        var rain = !RainEnabled ? 0 : ReferenceRain.Strength(_opticalWeather!, Descriptor, foot, _environmentTick, 0);
        if (rain > 0)
        {
            UpdateRainShelter(terrain, foot);
            rain *= _rainShelter!.Exposure(foot);
        }
        if (reference?.Climate is { } climate)
        {
            var sun = ReferenceWeather.SunDirection(_environmentTick);
            var elevation = Dot(foot, new(sun.X, sun.Y, sun.Z)) / Length(foot);
            return ReferenceTemperature.AtDepth(ReferenceClimate.AirTemperature(climate.Evaluate(foot), elevation,
                Math.Clamp(rain, 0, 1)), ReferenceTemperature.Depth(planet, foot));
        }
        return ReferenceTemperature.AtDepth(ReferenceTemperature.Surface(planet, _airBiomes ??= new(planet), foot, _environmentTick,
            Math.Clamp(rain, 0, 1)), ReferenceTemperature.Depth(planet, foot));
    }

    private static double DownwardSpeed(PlanetWalkState state) => -Dot(state.Velocity, Unit(state.Position));

    /// <summary>Puts everything carried and worn into one bundle where the player died, or else where the player last
    /// stood. Without ground at both places the player keeps it all.</summary>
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
            var level = InventoryDropSite.Find(lease, origin, foot, occupied, out var site, construction) == InventoryDropSiteStatus.Found;
            if (!level || !CanAccessInventory(lease, origin, site, construction))
            {
                // The dead player leaves this place, so the bundle can take it. A pit often has no level ground beside it,
                // and level ground can lie behind a wall. The place where the player last stood can be filled by now.
                if (InventoryDropSite.TryReplace(lease, origin, out var place, construction) && (origin == foot || IsOpen(lease, origin)) &&
                    CanAccessInventory(lease, origin, place, construction))
                    site = place;
                else if (!level)
                    continue;
            }
            var left = InventoryOperations.Relieve(current.Items, site);
            if (left.Status == InventoryChangeStatus.Applied)
                return current with { Items = left.State, OreApproval = null, Life = current.Life with { Bundle = left.State.Containers[^1].Id } };
        }
        return current;
    }

    private bool IsOpen(VolumeStreamingLease lease, PlanetVector foot) =>
        lease.TryReadDensity(Descriptor.SampleAt(Add(foot, Scale(Unit(foot), InventoryEyeHeight))), out var density) && density >= 0;

    /// <summary>Brings a dead player back to the chosen bed, or else to the start of the world. Health 0
    /// stays in the world state until the player stands there, so a game that ends in between resumes here. What was carried has left the player before.</summary>
    private async Task<PlanetWalkState> ReturnToStartAsync(VolumeStreamingCoordinator terrain, D3D12Renderer renderer,
        PlanetWalkState state, CancellationToken token)
    {
        SuspendAudio();
        ClosePanels();
        var (places, toBed) = NextReturn();
        var arrived = false;
        if (places is not null)
        {
            await OpenMovementAsync(terrain, token).ConfigureAwait(false);
            var (pose, status, outcome) = await RelocateAsync(terrain, renderer, state, places, token).ConfigureAwait(false);
            arrived = pose is not null;
            diagnostics?.Write("return", FormattableString.Invariant(
                $"outcome={outcome} status={status} attempts={(toBed ? _bedAttempts : _returnAttempts)} bed={toBed} arrived={arrived}"));
            if (!arrived && RetryReturn(toBed, status))
                return state;
            state = pose ?? state;
        }
        if (await ReviveAsync(terrain, token).ConfigureAwait(false))
            Notice($"You died. {(!arrived ? "The start cannot be reached, so you recover where you fell." : toBed ? "You are back at your bed."
                : "You are back at the start of this world.")}{(ReadInventory() is { } current && current.Life.FindBundle(current.Items) is not null
                ? "\nYour things lie in a bundle. The display shows the way." : "")}");
        return state;
    }

    /// <summary>Where the next attempt leads: to the chosen bed until it is given up, then to the start of the world.</summary>
    private (IEnumerable<PlanetVector>? Places, bool ToBed) NextReturn()
    {
        if (_bedAttempts < ReturnAttempts && ReadInventory() is { } current && FindBedPlaces(current) is { Length: > 0 } bed)
            return (bed, true);
        return (FindHome() is { } start ? ReturnPlaces(start) : null, false);
    }

    /// <summary>Counts an attempt that failed. Returns false when the player recovers where the fall ended.</summary>
    private bool RetryReturn(bool toBed, VolumeRelocationStatus status)
    {
        if (!toBed)
            return ++_returnAttempts < ReturnAttempts;
        // A place that is filled by now stays so. Anything else can pass.
        _bedAttempts = status is VolumeRelocationStatus.Obstructed or VolumeRelocationStatus.Unsupported or VolumeRelocationStatus.InvalidDestination
            ? ReturnAttempts : _bedAttempts + 1;
        return true;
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
        _returnAttempts = _bedAttempts = 0;
        _lastStand = null;
        _breath = default;
        _footing = false;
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

    /// <summary>Health and body warmth, each only while it is not normal.</summary>
    private string? DescribeLife()
    {
        if (ReadInventory()?.Life.State is not { IsHealthy: false } state)
            return null;
        var health = state.Health == SurvivalState.FullHealth ? null : FormattableString.Invariant($"Health {(state.Health + 99) / 100}");
        if (Math.Abs((int)state.Warmth) < 100)
            return health;
        var name = (state.Warmth < 0, state.IsExhausted) switch
        {
            (true, false) => "Cold",
            (true, true) => "HYPOTHERMIA",
            (false, false) => "Heat",
            _ => "HEAT STROKE",
        };
        var warmth = FormattableString.Invariant($"{name} {Math.Abs((int)state.Warmth) / 100}{(_waterTemperature is { } water ? $" · water {Celsius(water)}" : _airTemperature is { } air ? $" · air {Celsius(air)}" : "")}");
        return health is null ? warmth : $"{health}\n{warmth}";
    }

    private static string Celsius(double temperature) => FormattableString.Invariant($"{Math.Round(temperature) + 0d:0} °C");

    private string? DescribeBundle(PlanetWalkState state) =>
        ReadInventory() is { } current && current.Life.FindBundle(current.Items) is { } bundle &&
        PlanetBearing.Measure(state.Position, bundle.Position, () => ReadLookDirection(state)) is { } bearing
            ? FormattableString.Invariant($"Your bundle {bearing.Distance:0} m\n{bearing.Direction ?? "You are here."}") : null;
}
