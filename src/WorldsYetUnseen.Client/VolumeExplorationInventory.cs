using System.Collections.Immutable;
using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using WorldsYetUnseen.Interface;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private const double InventoryReach = 3;
    private const double InventoryEyeHeight = 1.2;
    private readonly Guid _inventorySession = Guid.NewGuid();
    // The present panel has no mouse. Its room only sets how far Page Up and Page Down go.
    private static readonly InterfacePage PanelRoom = InterfacePage.Fit(1920, 1080);
    private readonly PackScreen _pack = new();
    private MenuState? _packShown;
    private string? _packText;
    private InventoryReceipt? _inventoryReceipt;

    internal CaveInventory? ReadInventory() => _ports.Committed.Read().Root switch
    {
        VolumeWorldRoot { State: CaveInventory inventory } => inventory,
        CaveInventory inventory => inventory,
        _ => null,
    };

    private async Task<bool> HandleInventoryAsync(VolumeStreamingCoordinator terrain, PlanetWalkState player,
        InputSnapshot input, CancellationToken token)
    {
        PackCommand? command = null;
        if (_pack.IsOpen)
            command = _pack.Handle(MenuKeys.Read(input), Keys, input.TransitionLoss);
        else if (Keys.Pressed(input, GameKey.Inventory))
            _pack.Open();
        else
            return false;
        if (!_pack.IsOpen)
        {
            if (overlay is not null)
                overlay.Menu = null;
            return true;
        }
        if (command is { } wanted)
        {
            var request = new InventoryRequest(_inventorySession, checked((_inventoryReceipt?.Request.Number ?? 0) + 1), wanted.Revision, wanted.TerrainRevision,
                wanted.Action, wanted.Source, wanted.Destination, wanted.Slot, wanted.Quantity, wanted.AllowOverload);
            _pack.Tell(slot?.ReadOnly != false ? "This world is read-only." : await SubmitInventoryAsync(terrain, request, token).ConfigureAwait(false));
        }
        if (ReadInventory() is { } root && overlay is not null)
        {
            var near = root.Items.Containers.Where(owner => InReach(player.Position, owner.Position)).ToImmutableArray();
            var state = _pack.Show(new(root.Items, _published.TerrainRevision, player.Position, near, slot?.ReadOnly != false), Keys, PanelRoom);
            if (!ReferenceEquals(state, _packShown))
                (_packShown, _packText) = (state, PackScreen.Panel(state));
            overlay.Menu = _packText;
        }
        return true;
    }

    private async Task<string> SubmitInventoryAsync(VolumeStreamingCoordinator terrain, InventoryRequest request, CancellationToken token)
    {
        if (request.Session != _inventorySession)
            return "Inventory request belongs to a previous session.";
        if (_inventoryReceipt is { } prior && request.Number <= prior.Request.Number)
            return request == prior.Request ? prior.Message : "Inventory request is out of date.";
        if (request.Number != (_inventoryReceipt?.Request.Number ?? 0) + 1)
            return "Inventory request is out of order.";

        var begin = await BeginAsync(token).ConfigureAwait(false);
        terrain.BeginTick(begin);
        var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
        var message = "Inventory or terrain changed. Review the current selection and try again.";
        if (slot?.ReadOnly == false && ReadInventory() is { } current && current.Items.Revision == request.Revision &&
            _published.TerrainRevision == request.TerrainRevision)
        {
            var plan = PlanInventory(terrain, current, request, out message);
            if (plan?.Status == InventoryChangeStatus.Applied)
            {
                message = CommitInventoryRoot(cut, current, current with { Items = plan.State, OreApproval = null }, token)
                    ? PackText.Result(plan, request.Action) : token.IsCancellationRequested
                        ? "Inventory action canceled. No items moved." : "Inventory commit held. No items moved.";
                _inventoryReceipt = new(request, message);
                return message;
            }
            if (plan is not null)
                message = PackText.Result(plan, request.Action);
        }
        Finish(cut);
        _inventoryReceipt = new(request, message);
        return message;
    }

    private InventoryChange? PlanInventory(VolumeStreamingCoordinator terrain, CaveInventory current, InventoryRequest request,
        out string failure)
    {
        failure = "Storage is blocked or out of reach. Move closer or clear the path.";
        var state = current.Items;
        var source = state.Containers.FirstOrDefault(owner => owner.Id == request.Source);
        var destination = state.Containers.FirstOrDefault(owner => owner.Id == request.Destination);
        var requiresSite = request.Action is InventoryAction.Drop or InventoryAction.PlaceChest or InventoryAction.Dismantle or InventoryAction.Relieve;
        PlanetVector? position = null;
        if (requiresSite || request.Source != 0 || request.Destination != 0)
        {
            using var lease = terrain.TryRead();
            if (lease is null || lease.Info != _published || terrain.Statistics.MovementHeld ||
                _ports.Committed.Read().Root is not VolumeWorldRoot { Player: { } player } worldRoot || worldRoot.Terrain != lease.Info)
            {
                failure = "Terrain coverage is pending. Try again when the ground is ready.";
                return null;
            }
            var construction = current.Construction.Blocks.IsEmpty ? null : Collision(current.Construction);
            if (request.Source != 0 && !CanAccessInventory(lease, player.Position, source, construction) ||
                request.Destination != 0 && !CanAccessInventory(lease, player.Position, destination, construction))
                return null;
            if (requiresSite)
            {
                var occupied = state.Containers.Where(owner => request.Action != InventoryAction.Dismantle || owner.Id != request.Source)
                    .Select(owner => owner.Position).ToArray();
                var origin = request.Action == InventoryAction.Dismantle ? source!.Position : player.Position;
                var status = InventoryDropSite.Find(lease, origin, player.Position, occupied, out var site, construction);
                if (status != InventoryDropSiteStatus.Found)
                {
                    failure = status switch
                    {
                        InventoryDropSiteStatus.CoverageUnavailable => "Safe drop held. Terrain coverage is pending.",
                        InventoryDropSiteStatus.QueryBudgetExceeded => "Safe drop held. Try again from another position.",
                        _ => "No supported free spot within 2 m. All items were kept.",
                    };
                    return null;
                }
                position = site;
            }
        }

        return request.Action switch
        {
            InventoryAction.Transfer => InventoryOperations.Transfer(state, request.Source, request.Destination,
                request.Slot, request.Quantity, request.AllowOverload),
            InventoryAction.MoveAll => InventoryOperations.MoveAll(state, request.Source, request.Destination, request.AllowOverload),
            InventoryAction.Equip => InventoryOperations.Equip(state, request.Slot),
            InventoryAction.Unequip => InventoryOperations.Unequip(state, request.Slot),
            InventoryAction.Drop => InventoryOperations.Drop(state, request.Slot, request.Quantity, position),
            InventoryAction.PlaceChest => InventoryOperations.PlaceChest(state, request.Slot, position),
            InventoryAction.Relieve => InventoryOperations.Relieve(state, position),
            InventoryAction.Dismantle => InventoryOperations.Dismantle(state, request.Source, position),
            _ => throw new ArgumentOutOfRangeException(nameof(request)),
        };
    }

    private static bool InReach(PlanetVector playerFoot, PlanetVector objectFoot) => Length(Subtract(playerFoot, objectFoot)) <= InventoryReach;

    private static bool CanAccessInventory(VolumeStreamingLease lease, PlanetVector playerFoot, InventoryContainer? owner,
        ConstructionCollision? construction) => owner is not null && CanAccessInventory(lease, playerFoot, owner.Position, construction);

    private static bool CanAccessInventory(VolumeStreamingLease lease, PlanetVector playerFoot, PlanetVector place, ConstructionCollision? construction)
    {
        if (!InReach(playerFoot, place))
            return false;
        var eye = Add(playerFoot, Scale(Unit(playerFoot), InventoryEyeHeight));
        var target = Add(place, Scale(Unit(place), 0.3));
        var ray = Subtract(target, eye);
        if (construction?.Raycast(eye, Unit(ray), Length(ray)) is not null)
            return false;
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[1];
        return lease.Raycast(eye, target, hits).Status == VolumeQueryStatus.Clear;
    }

    private async Task<bool> PublishInventoryAsync(CaveInventory expected, InventoryState items, CancellationToken token)
    {
        await BeginAsync(token).ConfigureAwait(false);
        var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
        return CommitInventoryRoot(cut, expected, expected with { Items = items, OreApproval = null }, token);
    }

    private bool CommitInventoryRoot(CandidateSet cut, CaveInventory expected, CaveInventory next, CancellationToken token)
    {
        PreparedBarrierPublication? prepared = null;
        if (!token.IsCancellationRequested && _ports.Committed.Read().Root is VolumeWorldRoot { State: CaveInventory current } root &&
            ReferenceEquals(current, expected))
        {
            var changed = root.WithState(next);
            var permit = _ports.RootChanges.TryReserve(cut, changed);
            if (permit is not null)
            {
                if (!token.IsCancellationRequested)
                    prepared = _ports.Preparation.TryPrepare(new BarrierPublicationDraft(cut, changed,
                        world.State.Read().PendingFaultGeneration, [], permit)).Publication;
                if (prepared is null)
                    permit.Revoke();
            }
        }
        var outcome = Finish(cut, prepared);
        return prepared is not null && outcome.Status == BarrierStatus.Committed;
    }

    private static string InventoryLoadText(InventoryLoad load) => FormattableString.Invariant(
        $"{load.Weight / 1000d:0.##}/{load.WeightCapacity / 1000d:0.##} kg · {load.Volume / 1000d:0.##}/{load.VolumeCapacity / 1000d:0.##} L\nLoad {load.Relative:P0} · {(load.Weight * load.VolumeCapacity >= load.Volume * load.WeightCapacity ? "weight" : "volume")} limits");

    private readonly record struct InventoryRequest(Guid Session, ulong Number, ulong Revision, ulong TerrainRevision,
        InventoryAction Action, ulong Source, ulong Destination, ushort Slot, ushort Quantity, bool AllowOverload);

    private sealed record InventoryReceipt(InventoryRequest Request, string Message);
}
