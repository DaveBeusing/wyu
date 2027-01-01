using System.Buffers.Binary;
using System.Collections.Immutable;
using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>The immutable game state is composed into the same root as terrain depletion.</summary>
internal sealed record CaveInventory(WorldId World, InventoryState Items, ProceduralLanding? Landing = null) : IVolumeOreInventoryState
{
    private const int Bytes = 20;
    internal CaveInventory(WorldId world, int ore = 0, ulong revision = 1)
        : this(world, InventoryState.TryFromLegacyOre(ore, revision, out var items)
            ? items : throw new ArgumentException("Invalid legacy ore state.")) { }

    internal int Ore => Items.OreCount;
    internal ConstructionState Construction { get; init; } = ConstructionState.Empty;
    internal ModularCraftState? Craft { get; init; }
    internal WaypointState Waypoints { get; init; } = WaypointState.Empty;
    internal PowerState Power { get; init; } = PowerState.Empty;
    internal PlayerLife Life { get; init; } = PlayerLife.New;
    internal OutpostState Outposts { get; init; } = OutpostState.Empty;
    public ulong OreInventoryRevision => Items.Revision;
    internal InventoryOreApproval? OreApproval { get; init; }

    public ComponentTarget OreInventoryTarget => new(new(World, 1, 1), new(1));

    /// <summary>Digging gives stone and filling costs it, so every edit that moves ground reaches the inventory.</summary>
    public bool TracksSolidPoints => !FreeGround;

    /// <summary>Scripted runs change terrain to set up their scene. They neither get nor pay stone.</summary>
    internal bool FreeGround { get; init; }

    /// <summary>The ground that the last terrain edit moved. It is feedback for the player and is not saved.</summary>
    internal GroundMove LastGround { get; init; }

    // An edit that changes no terrain point does not reach the inventory, so an older move can still be here.
    private ulong LastGroundRevision { get; init; }

    /// <summary>The ground that was moved after an inventory revision, or nothing.</summary>
    internal GroundMove GroundSince(ulong revision) => LastGroundRevision > revision ? LastGround : default;

    public IWorldStateRoot? StageOreDepletion(in VolumeOreDepletion depletion)
    {
        if (depletion.Deposits > 0 && depletion.Material != CavePlanet.Ore ||
            depletion.SeamDeposits > 0 && depletion.SeamMaterial != CavePlanet.Coal)
            return null;
        var items = Items;
        var mined = new MinedDeposits(depletion.Deposits, depletion.SeamDeposits);
        if (!mined.IsEmpty)
        {
            // Ore and coal go first. Stone only takes the room that is left.
            var deposits = InventoryOperations.Acquire(items, mined.Amounts,
                OreApproval == new InventoryOreApproval(depletion.Edit, Items.Revision, mined));
            if (deposits.Status != InventoryChangeStatus.Applied)
                return null;
            items = deposits.State;
        }
        if (depletion.SolidPointChange == 0 || FreeGround)
            return !mined.IsEmpty ? this with { Items = items, OreApproval = null } : null;
        var ground = InventoryOperations.ApplyGround(items, depletion.SolidPointChange, out var stone);
        return ground.Status == InventoryChangeStatus.Applied
            ? this with { Items = ground.State with { Revision = Items.Revision + 1 }, OreApproval = null,
                LastGround = new(depletion.SolidPointChange, stone), LastGroundRevision = Items.Revision + 1 } : null;
    }

    internal static SaveGameValidation Read(VolumeCheckpoint checkpoint, out int ore, out ulong revision)
    {
        var status = InventoryCheckpoint.Read(checkpoint, out var inventory, out _, out _);
        ore = inventory?.OreCount ?? 0;
        revision = inventory?.Revision ?? 1;
        return status;
    }

    internal static SaveGameValidation ReadLegacy(VolumeCheckpoint checkpoint, out int ore, out ulong revision)
    {
        ore = 0;
        revision = 0;
        var bytes = checkpoint.Game;
        if (bytes.Length < 8 || !bytes[..8].SequenceEqual("WYUCAVE1"u8))
            return SaveGameValidation.Unsupported;
        if (bytes.Length != Bytes || checkpoint.Player is null)
            return SaveGameValidation.Malformed;
        ore = BinaryPrimitives.ReadInt32LittleEndian(bytes[8..]);
        revision = BinaryPrimitives.ReadUInt64LittleEndian(bytes[12..]);
        return ore >= 0 && revision > 0 && revision - 1 <= (ulong)ore && (ore == 0 || revision > 1)
            ? SaveGameValidation.Valid : SaveGameValidation.Malformed;
    }
}

/// <param name="Points">Change of the number of solid terrain points.</param>
/// <param name="Stone">Change of the carried stone. It is smaller than the removed ground when the bag was full.</param>
internal readonly record struct GroundMove(int Points, int Stone);

internal readonly record struct InventoryOreApproval(VolumeBrushIntent Edit, ulong InventoryRevision, MinedDeposits Deposits);

/// <summary>What one terrain edit mines. Both amounts reach the inventory together or the edit is rejected.</summary>
internal readonly record struct MinedDeposits(int Ore, int Coal)
{
    internal bool IsEmpty => Ore == 0 && Coal == 0;
    internal ImmutableArray<InventoryAmount> Amounts => (Ore, Coal) switch
    {
        ( > 0, > 0) => [new(InventoryItem.Ore, Ore), new(InventoryItem.Coal, Coal)],
        ( > 0, _) => [new(InventoryItem.Ore, Ore)],
        _ => [new(InventoryItem.Coal, Coal)],
    };
}
