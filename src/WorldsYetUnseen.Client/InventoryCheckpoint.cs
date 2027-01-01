using System.Collections.Immutable;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static System.Buffers.Binary.BinaryPrimitives;

namespace WorldsYetUnseen.Client;

/// <summary>Versioned game state inside the volumetric checkpoint. Terrain and player are separate fields.</summary>
internal static class InventoryCheckpoint
{
    internal const int HeaderBytes = 16;
    internal const int ConstructionBytesLimit = ConstructionCheckpoint.Limit;
    internal const int OtherBytesLimit = 8 * 1024;
    private const int EnvironmentBytes = 17;
    private const int EnvironmentWithLandingBytes = 53;
    private const int ExtendedOtherHeaderBytes = 12;
    private const int WaypointHeaderBytes = 12;
    private const int PowerHeaderBytes = 12;
    private const int LifeHeaderBytes = 12;
    private const int OutpostHeaderBytes = 12;

    internal static bool IsCurrent(ReadOnlySpan<byte> bytes) =>
        bytes.StartsWith("WYUGAME1"u8) || bytes.StartsWith("WYUGAME2"u8) || bytes.StartsWith("WYUGAME3"u8) ||
        bytes.StartsWith("WYUGAME4"u8) || bytes.StartsWith("WYUGAME5"u8) || bytes.StartsWith("WYUGAME6"u8) ||
        bytes.StartsWith("WYUGAME7"u8);

    internal static SaveGameValidation Validate(VolumeCheckpoint checkpoint)
    {
        if (checkpoint.Game.StartsWith("WYUGAME"u8))
            return Read(checkpoint, out _, out _, out _);
        if (IsLegacyCave(checkpoint))
            return CaveInventory.ReadLegacy(checkpoint, out _, out _);
        return ProceduralLanding.Read(checkpoint, checkpoint.Game, out _, out _);
    }

    internal static SaveGameValidation Read(VolumeCheckpoint checkpoint, out InventoryState? inventory,
        out ProceduralLanding? landing, out ulong environmentTick) =>
        Read(checkpoint, out inventory, out _, out landing, out environmentTick);

    internal static SaveGameValidation Read(VolumeCheckpoint checkpoint, out InventoryState? inventory,
        out ConstructionState? construction, out ProceduralLanding? landing, out ulong environmentTick) =>
        Read(checkpoint, out inventory, out construction, out landing, out environmentTick, out _);

    internal static SaveGameValidation Read(VolumeCheckpoint checkpoint, out InventoryState? inventory,
        out ConstructionState? construction, out ProceduralLanding? landing, out ulong environmentTick,
        out ModularCraftState? craft)
        => Read(checkpoint, out inventory, out construction, out landing, out environmentTick, out craft, out _);

    internal static SaveGameValidation Read(VolumeCheckpoint checkpoint, out InventoryState? inventory,
        out ConstructionState? construction, out ProceduralLanding? landing, out ulong environmentTick,
        out ModularCraftState? craft, out LooseBodySnapshot[]? looseBodies)
        => Read(checkpoint, out inventory, out construction, out landing, out environmentTick, out craft, out looseBodies, out _);

    internal static SaveGameValidation Read(VolumeCheckpoint checkpoint, out InventoryState? inventory,
        out ConstructionState? construction, out ProceduralLanding? landing, out ulong environmentTick,
        out ModularCraftState? craft, out LooseBodySnapshot[]? looseBodies, out WaypointState waypoints)
        => Read(checkpoint, out inventory, out construction, out landing, out environmentTick, out craft, out looseBodies,
            out waypoints, out _);

    internal static SaveGameValidation Read(VolumeCheckpoint checkpoint, out InventoryState? inventory,
        out ConstructionState? construction, out ProceduralLanding? landing, out ulong environmentTick,
        out ModularCraftState? craft, out LooseBodySnapshot[]? looseBodies, out WaypointState waypoints, out PowerState power)
        => Read(checkpoint, out inventory, out construction, out landing, out environmentTick, out craft, out looseBodies,
            out waypoints, out power, out _);

    internal static SaveGameValidation Read(VolumeCheckpoint checkpoint, out InventoryState? inventory,
        out ConstructionState? construction, out ProceduralLanding? landing, out ulong environmentTick,
        out ModularCraftState? craft, out LooseBodySnapshot[]? looseBodies, out WaypointState waypoints, out PowerState power,
        out PlayerLife life)
        => Read(checkpoint, out inventory, out construction, out landing, out environmentTick, out craft, out looseBodies,
            out waypoints, out power, out life, out _);

    internal static SaveGameValidation Read(VolumeCheckpoint checkpoint, out InventoryState? inventory,
        out ConstructionState? construction, out ProceduralLanding? landing, out ulong environmentTick,
        out ModularCraftState? craft, out LooseBodySnapshot[]? looseBodies, out WaypointState waypoints, out PowerState power,
        out PlayerLife life, out OutpostState outposts)
    {
        outposts = OutpostState.Empty;
        life = PlayerLife.New;
        power = PowerState.Empty;
        waypoints = WaypointState.Empty;
        looseBodies = null;
        craft = null;
        inventory = null;
        construction = null;
        landing = null;
        environmentTick = ReferenceWeather.InitialTick;
        var bytes = checkpoint.Game;
        if (!IsCurrent(bytes))
        {
            if (bytes.StartsWith("WYUGAME"u8))
                return SaveGameValidation.Unsupported;
            if (IsLegacyCave(checkpoint))
            {
                var cave = CaveInventory.ReadLegacy(checkpoint, out var ore, out var revision);
                if (cave != SaveGameValidation.Valid)
                    return cave;
                if (!InventoryState.TryFromLegacyOre(ore, revision, out var restored))
                    return SaveGameValidation.Unsupported;
                inventory = restored;
                construction = ConstructionState.Empty;
                return SaveGameValidation.Valid;
            }
            var legacy = ProceduralLanding.Read(checkpoint, bytes, out landing, out environmentTick);
            if (legacy == SaveGameValidation.Valid)
            {
                inventory = InventoryState.Empty;
                construction = ConstructionState.Empty;
            }
            return legacy;
        }

        if (bytes.Length < HeaderBytes || ReadUInt16LittleEndian(bytes[14..]) != 0)
            return SaveGameValidation.Malformed;
        var inventoryLength = ReadUInt16LittleEndian(bytes[8..]);
        var constructionLength = ReadUInt16LittleEndian(bytes[10..]);
        var otherLength = ReadUInt16LittleEndian(bytes[12..]);
        if (inventoryLength < InventoryState.SectionHeaderBytes || inventoryLength > InventoryState.SectionBytesLimit ||
            constructionLength > ConstructionBytesLimit || HeaderBytes + otherLength > OtherBytesLimit ||
            bytes.Length != HeaderBytes + inventoryLength + constructionLength + otherLength)
            return SaveGameValidation.Malformed;
        var inventoryEnd = HeaderBytes + inventoryLength;
        var other = bytes[(inventoryEnd + constructionLength)..];
        ModularCraftState? restoredCraft = null;
        var fleetEnvelope = bytes.StartsWith("WYUGAME3"u8);
        var craftEnvelope = bytes.StartsWith("WYUGAME2"u8);
        var restoredWaypoints = WaypointState.Empty;
        ReadOnlySpan<byte> powerSection = default;
        var powerEnvelope = bytes.StartsWith("WYUGAME5"u8);
        ReadOnlySpan<byte> lifeSection = default;
        var lifeEnvelope = bytes.StartsWith("WYUGAME6"u8);
        var restoredOutposts = OutpostState.Empty;
        var outpostEnvelope = bytes.StartsWith("WYUGAME7"u8);
        if (outpostEnvelope)
        {
            // The changed outposts wrap the section that the same world has without them.
            if (!other.StartsWith("WYUVOL09"u8))
                return SaveGameValidation.Unsupported;
            if (other.Length < OutpostHeaderBytes || ReadUInt16LittleEndian(other[10..]) != 0)
                return SaveGameValidation.Malformed;
            var outpostLength = ReadUInt16LittleEndian(other[8..]);
            if (other.Length < OutpostHeaderBytes + outpostLength)
                return SaveGameValidation.Malformed;
            var outpostStatus = OutpostCheckpoint.Read(other.Slice(OutpostHeaderBytes, outpostLength), out restoredOutposts);
            if (outpostStatus != SaveGameValidation.Valid)
                return outpostStatus;
            other = other[(OutpostHeaderBytes + outpostLength)..];
            lifeEnvelope = other.StartsWith("WYUVOL08"u8);
            powerEnvelope = other.StartsWith("WYUVOL07"u8);
            fleetEnvelope = other.StartsWith("WYUVOL05"u8);
            craftEnvelope = other.StartsWith("WYUVOL04"u8);
        }
        if (lifeEnvelope)
        {
            // The player's health wraps the section that the same world has without it.
            if (!other.StartsWith("WYUVOL08"u8))
                return SaveGameValidation.Unsupported;
            if (other.Length < LifeHeaderBytes || ReadUInt16LittleEndian(other[10..]) != 0)
                return SaveGameValidation.Malformed;
            var lifeLength = ReadUInt16LittleEndian(other[8..]);
            if (other.Length < LifeHeaderBytes + lifeLength)
                return SaveGameValidation.Malformed;
            lifeSection = other.Slice(LifeHeaderBytes, lifeLength);
            other = other[(LifeHeaderBytes + lifeLength)..];
            powerEnvelope = other.StartsWith("WYUVOL07"u8);
            fleetEnvelope = other.StartsWith("WYUVOL05"u8);
            craftEnvelope = other.StartsWith("WYUVOL04"u8);
        }
        if (powerEnvelope)
        {
            // The power supply wraps the section that the same world has without it.
            if (!other.StartsWith("WYUVOL07"u8))
                return SaveGameValidation.Unsupported;
            if (other.Length < PowerHeaderBytes || ReadUInt16LittleEndian(other[10..]) != 0)
                return SaveGameValidation.Malformed;
            var powerLength = ReadUInt16LittleEndian(other[8..]);
            if (powerLength > PowerCheckpoint.BytesLimit || other.Length < PowerHeaderBytes + powerLength)
                return SaveGameValidation.Malformed;
            powerSection = other.Slice(PowerHeaderBytes, powerLength);
            other = other[(PowerHeaderBytes + powerLength)..];
            fleetEnvelope = other.StartsWith("WYUVOL05"u8);
            craftEnvelope = other.StartsWith("WYUVOL04"u8);
        }
        if (bytes.StartsWith("WYUGAME4"u8) || (powerEnvelope || lifeEnvelope || outpostEnvelope) && other.StartsWith("WYUVOL06"u8))
        {
            // Waypoints wrap the section that the same world has without them.
            if (!other.StartsWith("WYUVOL06"u8))
                return SaveGameValidation.Unsupported;
            if (other.Length < WaypointHeaderBytes || ReadUInt16LittleEndian(other[10..]) != 0)
                return SaveGameValidation.Malformed;
            var waypointLength = ReadUInt16LittleEndian(other[8..]);
            if (waypointLength > WaypointState.BytesLimit || other.Length < WaypointHeaderBytes + waypointLength)
                return SaveGameValidation.Malformed;
            var waypointStatus = WaypointState.Read(other.Slice(WaypointHeaderBytes, waypointLength), out restoredWaypoints);
            if (waypointStatus != SaveGameValidation.Valid)
                return waypointStatus;
            other = other[(WaypointHeaderBytes + waypointLength)..];
            fleetEnvelope = other.StartsWith("WYUVOL05"u8);
            craftEnvelope = other.StartsWith("WYUVOL04"u8);
        }
        if (fleetEnvelope)
        {
            if (!other.StartsWith("WYUVOL05"u8)) return SaveGameValidation.Unsupported;
            if (other.Length < 14) return SaveGameValidation.Malformed;
            var envLength = ReadUInt16LittleEndian(other[8..]);
            var craftLength = ReadUInt16LittleEndian(other[10..]);
            var fleetLength = ReadUInt16LittleEndian(other[12..]);
            if (envLength is not (EnvironmentBytes or EnvironmentWithLandingBytes) || craftLength != 0 && craftLength != CraftCheckpoint.Bytes ||
                fleetLength > LooseBodyCheckpoint.Limit || other.Length != 14 + envLength + craftLength + fleetLength) return SaveGameValidation.Malformed;
            if (craftLength != 0 && CraftCheckpoint.Read(other.Slice(14 + envLength, craftLength), out restoredCraft) != SaveGameValidation.Valid)
                return SaveGameValidation.Malformed;
            var fleetStatus = LooseBodyCheckpoint.Read(other.Slice(14 + envLength + craftLength, fleetLength), out looseBodies);
            if (fleetStatus != SaveGameValidation.Valid) return fleetStatus;
            other = other.Slice(14, envLength);
        }
        if (craftEnvelope)
        {
            if (!other.StartsWith("WYUVOL04"u8))
                return SaveGameValidation.Unsupported;
        }
        else if (other.StartsWith("WYUVOL04"u8))
            return SaveGameValidation.Unsupported;
        if (craftEnvelope)
        {
            if (other.Length < ExtendedOtherHeaderBytes)
                return SaveGameValidation.Malformed;
            var environmentLength = ReadUInt16LittleEndian(other[8..]);
            var craftLength = ReadUInt16LittleEndian(other[10..]);
            if (environmentLength is not (EnvironmentBytes or EnvironmentWithLandingBytes) ||
                craftLength != CraftCheckpoint.Bytes || other.Length != ExtendedOtherHeaderBytes + environmentLength + craftLength)
                return SaveGameValidation.Malformed;
            var craftStatus = CraftCheckpoint.Read(other.Slice(ExtendedOtherHeaderBytes + environmentLength, craftLength), out restoredCraft);
            if (craftStatus != SaveGameValidation.Valid)
                return craftStatus;
            other = other.Slice(ExtendedOtherHeaderBytes, environmentLength);
        }
        else if (!fleetEnvelope)
        {
            if (other.Length < 8)
                return SaveGameValidation.Malformed;
            if (!other.StartsWith("WYUVOL03"u8))
                return SaveGameValidation.Unsupported;
            if (other.Length is not (EnvironmentBytes or EnvironmentWithLandingBytes))
                return SaveGameValidation.Malformed;
        }
        if (!other.StartsWith("WYUVOL03"u8))
            return SaveGameValidation.Unsupported;
        var constructionStatus = ConstructionCheckpoint.Read(bytes.Slice(inventoryEnd, constructionLength), out var buildings);
        if (constructionStatus != SaveGameValidation.Valid)
            return constructionStatus;
        var restoredPower = PowerState.Empty;
        if (powerEnvelope)
        {
            var powerStatus = PowerCheckpoint.Read(powerSection, buildings!, out restoredPower);
            if (powerStatus != SaveGameValidation.Valid)
                return powerStatus;
        }
        else if (!BaseOperations.Matches(buildings!, restoredPower))
            return SaveGameValidation.Malformed;
        var environment = ProceduralLanding.Read(checkpoint, other, out landing, out environmentTick);
        if (environment != SaveGameValidation.Valid)
            return environment;
        var inventoryStatus = ReadInventory(bytes.Slice(HeaderBytes, inventoryLength), out inventory);
        if (inventoryStatus == SaveGameValidation.Valid && lifeEnvelope)
        {
            inventoryStatus = LifeCheckpoint.Read(lifeSection, inventory!, buildings!, out life);
            if (inventoryStatus != SaveGameValidation.Valid)
                inventory = null;
        }
        if (inventoryStatus == SaveGameValidation.Valid)
        {
            construction = buildings;
            craft = restoredCraft;
            waypoints = restoredWaypoints;
            power = restoredPower;
            outposts = restoredOutposts;
        }
        return inventoryStatus;
    }

    internal static int Write(InventoryState inventory, ProceduralLanding? landing, PlanetWalkState? player,
        ulong terrainRevision, ulong environmentTick, Span<byte> destination) =>
        Write(inventory, ConstructionState.Empty, landing, player, terrainRevision, environmentTick, destination);

    internal static int Write(InventoryState inventory, ConstructionState construction, ProceduralLanding? landing,
        PlanetWalkState? player, ulong terrainRevision, ulong environmentTick, Span<byte> destination) =>
        Write(inventory, construction, landing, player, terrainRevision, environmentTick, null, destination);

    internal static int Write(InventoryState inventory, ConstructionState construction, ProceduralLanding? landing,
        PlanetWalkState? player, ulong terrainRevision, ulong environmentTick, ModularCraftState? craft,
        Span<byte> destination)
        => Write(inventory, construction, landing, player, terrainRevision, environmentTick, craft, [], destination);

    internal static int Write(InventoryState inventory, ConstructionState construction, ProceduralLanding? landing,
        PlanetWalkState? player, ulong terrainRevision, ulong environmentTick, ModularCraftState? craft,
        ReadOnlySpan<byte> looseSection, Span<byte> destination)
        => Write(inventory, construction, landing, player, terrainRevision, environmentTick, craft, looseSection,
            WaypointState.Empty, destination);

    internal static int Write(InventoryState inventory, ConstructionState construction, ProceduralLanding? landing,
        PlanetWalkState? player, ulong terrainRevision, ulong environmentTick, ModularCraftState? craft,
        ReadOnlySpan<byte> looseSection, WaypointState waypoints, Span<byte> destination)
        => Write(inventory, construction, landing, player, terrainRevision, environmentTick, craft, looseSection,
            waypoints, PowerState.Empty, destination);

    internal static int Write(InventoryState inventory, ConstructionState construction, ProceduralLanding? landing,
        PlanetWalkState? player, ulong terrainRevision, ulong environmentTick, ModularCraftState? craft,
        ReadOnlySpan<byte> looseSection, WaypointState waypoints, PowerState power, Span<byte> destination)
        => Write(inventory, construction, landing, player, terrainRevision, environmentTick, craft, looseSection,
            waypoints, power, PlayerLife.New, destination);

    /// <summary>Without waypoints, a power supply, damage, a bundle or a chosen bed the result is byte for byte the format before they existed.</summary>
    internal static int Write(InventoryState inventory, ConstructionState construction, ProceduralLanding? landing,
        PlanetWalkState? player, ulong terrainRevision, ulong environmentTick, ModularCraftState? craft,
        ReadOnlySpan<byte> looseSection, WaypointState waypoints, PowerState power, PlayerLife life,
        Span<byte> destination)
        => Write(inventory, construction, landing, player, terrainRevision, environmentTick, craft, looseSection,
            waypoints, power, life, OutpostState.Empty, destination);

    /// <summary>A world with untouched outposts has the same result as one without any.</summary>
    internal static int Write(InventoryState inventory, ConstructionState construction, ProceduralLanding? landing,
        PlanetWalkState? player, ulong terrainRevision, ulong environmentTick, ModularCraftState? craft,
        ReadOnlySpan<byte> looseSection, WaypointState waypoints, PowerState power, PlayerLife life, OutpostState outposts,
        Span<byte> destination)
    {
        if (!looseSection.IsEmpty && LooseBodyCheckpoint.Read(looseSection, out _) != SaveGameValidation.Valid) return -1;
        if (player is null || !inventory.IsValid() || !construction.IsValid() ||
            craft is { } craftState && !ModularCraftOperations.IsValid(craftState))
            return -1;
        var inventoryLength = inventory.EncodedBytes;
        var constructionLength = ConstructionCheckpoint.Measure(construction);
        if (constructionLength > ConstructionBytesLimit)
            return -1;
        var inventoryEnd = HeaderBytes + inventoryLength;
        var constructionEnd = inventoryEnd + constructionLength;
        Span<byte> section = stackalloc byte[OutpostHeaderBytes + OutpostState.BytesLimit + LifeHeaderBytes + LifeCheckpoint.BytesWithBed + PowerHeaderBytes + PowerCheckpoint.BytesLimit + WaypointHeaderBytes + WaypointState.BytesLimit +
            14 + EnvironmentWithLandingBytes + CraftCheckpoint.Bytes + LooseBodyCheckpoint.Limit];
        var wrapped = 0;
        var outpostLength = OutpostCheckpoint.Write(outposts, section[OutpostHeaderBytes..]);
        if (outpostLength < 0)
            return -1;
        if (outpostLength > 0)
        {
            "WYUVOL09"u8.CopyTo(section);
            WriteUInt16LittleEndian(section[8..], (ushort)outpostLength);
            WriteUInt16LittleEndian(section[10..], 0);
            wrapped = OutpostHeaderBytes + outpostLength;
        }
        var healthSection = section[wrapped..];
        var lifeLength = LifeCheckpoint.Write(life, inventory, construction, healthSection[LifeHeaderBytes..]);
        if (lifeLength < 0)
            return -1;
        if (lifeLength > 0)
        {
            "WYUVOL08"u8.CopyTo(healthSection);
            WriteUInt16LittleEndian(healthSection[8..], (ushort)lifeLength);
            WriteUInt16LittleEndian(healthSection[10..], 0);
            wrapped += LifeHeaderBytes + lifeLength;
        }
        var supplySection = section[wrapped..];
        var powerLength = PowerCheckpoint.Write(power, construction, supplySection[PowerHeaderBytes..]);
        if (powerLength < 0)
            return -1;
        if (powerLength > 0)
        {
            "WYUVOL07"u8.CopyTo(supplySection);
            WriteUInt16LittleEndian(supplySection[8..], (ushort)powerLength);
            WriteUInt16LittleEndian(supplySection[10..], 0);
            wrapped += PowerHeaderBytes + powerLength;
        }
        var waypointSection = section[wrapped..];
        if (waypoints.Write(waypointSection[WaypointHeaderBytes..]) is > 0 and var waypointLength)
        {
            "WYUVOL06"u8.CopyTo(waypointSection);
            WriteUInt16LittleEndian(waypointSection[8..], (ushort)waypointLength);
            WriteUInt16LittleEndian(waypointSection[10..], 0);
            wrapped += WaypointHeaderBytes + waypointLength;
        }
        var other = section[wrapped..];
        int otherLength;
        if (!looseSection.IsEmpty)
        {
            var envLength = ProceduralLanding.Write(landing, player, terrainRevision, environmentTick, other[14..]);
            if (envLength < 0) return -1;
            var craftLength = craft is { } saved ? CraftCheckpoint.Write(saved, other[(14 + envLength)..]) : 0;
            if (craftLength < 0) return -1;
            "WYUVOL05"u8.CopyTo(other); WriteUInt16LittleEndian(other[8..], (ushort)envLength);
            WriteUInt16LittleEndian(other[10..], (ushort)craftLength); WriteUInt16LittleEndian(other[12..], (ushort)looseSection.Length);
            looseSection.CopyTo(other[(14 + envLength + craftLength)..]);
            otherLength = 14 + envLength + craftLength + looseSection.Length;
        }
        else if (craft is { } savedCraft)
        {
            var environmentLength = ProceduralLanding.Write(landing, player, terrainRevision, environmentTick,
                other[ExtendedOtherHeaderBytes..]);
            "WYUVOL04"u8.CopyTo(other);
            WriteUInt16LittleEndian(other[8..], (ushort)environmentLength);
            WriteUInt16LittleEndian(other[10..], CraftCheckpoint.Bytes);
            if (CraftCheckpoint.Write(savedCraft, other[(ExtendedOtherHeaderBytes + environmentLength)..]) != CraftCheckpoint.Bytes)
                return -1;
            otherLength = ExtendedOtherHeaderBytes + environmentLength + CraftCheckpoint.Bytes;
        }
        else
            otherLength = ProceduralLanding.Write(landing, player, terrainRevision, environmentTick, other);
        if (otherLength < 0)
            return -1;
        otherLength += wrapped;
        var length = constructionEnd + otherLength;
        if (HeaderBytes + otherLength > OtherBytesLimit || length > destination.Length || length > VolumeCheckpoint.MaximumGameBytes)
            return -1;
        if (outpostLength > 0)
            "WYUGAME7"u8.CopyTo(destination);
        else if (lifeLength > 0)
            "WYUGAME6"u8.CopyTo(destination);
        else if (powerLength > 0)
            "WYUGAME5"u8.CopyTo(destination);
        else if (wrapped != 0)
            "WYUGAME4"u8.CopyTo(destination);
        else if (!looseSection.IsEmpty)
            "WYUGAME3"u8.CopyTo(destination);
        else if (craft.HasValue)
            "WYUGAME2"u8.CopyTo(destination);
        else
            "WYUGAME1"u8.CopyTo(destination);
        WriteUInt16LittleEndian(destination[8..], (ushort)inventoryLength);
        WriteUInt16LittleEndian(destination[10..], (ushort)constructionLength);
        WriteUInt16LittleEndian(destination[12..], (ushort)otherLength);
        WriteUInt16LittleEndian(destination[14..], 0);
        WriteInventory(inventory, destination.Slice(HeaderBytes, inventoryLength));
        ConstructionCheckpoint.Write(construction, destination.Slice(inventoryEnd, constructionLength));
        section[..otherLength].CopyTo(destination[constructionEnd..]);
        return length;
    }

    private static bool IsLegacyCave(VolumeCheckpoint checkpoint) =>
        checkpoint.Planet.GeneratorVersion is PlanetGeologyField.GeneratorVersion or PlanetGeologyField.ConnectedGeneratorVersion;

    private static SaveGameValidation ReadInventory(ReadOnlySpan<byte> bytes, out InventoryState? inventory)
    {
        inventory = null;
        var revision = ReadUInt64LittleEndian(bytes);
        var nextId = ReadUInt64LittleEndian(bytes[8..]);
        var carried = ReadUInt16LittleEndian(bytes[16..]);
        var equipped = ReadUInt16LittleEndian(bytes[18..]);
        var owners = ReadUInt16LittleEndian(bytes[20..]);
        if (revision == 0 || nextId == 0 || ReadUInt16LittleEndian(bytes[22..]) != 0 ||
            owners > InventoryState.MaximumContainers)
            return SaveGameValidation.Malformed;

        // Scan sizes, slot order, IDs, counts, and budgets before materializing collections.
        var remaining = bytes[InventoryState.SectionHeaderBytes..];
        var validation = ValidateStacks(ref remaining, carried, InventoryState.MaximumCarriedRecords);
        if (validation != SaveGameValidation.Valid)
            return validation;
        validation = ValidateStacks(ref remaining, equipped, InventoryState.EquipmentSlots, equipment: true);
        if (validation != SaveGameValidation.Valid)
            return validation;
        var relief = 0;
        ulong previousId = 0;
        for (var i = 0; i < owners; i++)
        {
            if (remaining.Length < InventoryState.ContainerBytes)
                return SaveGameValidation.Malformed;
            var id = ReadUInt64LittleEndian(remaining);
            var kind = (InventoryContainerKind)remaining[8];
            var count = ReadUInt16LittleEndian(remaining[10..]);
            var position = ReadPosition(remaining);
            if (id <= previousId || id >= nextId || remaining[9] != 0 ||
                !double.IsFinite(position.X) || !double.IsFinite(position.Y) || !double.IsFinite(position.Z) ||
                position == default)
                return SaveGameValidation.Malformed;
            if (kind is not (InventoryContainerKind.Chest or InventoryContainerKind.Drop or InventoryContainerKind.ReliefDrop))
                return SaveGameValidation.Unsupported;
            remaining = remaining[InventoryState.ContainerBytes..];
            if (kind != InventoryContainerKind.Chest && count == 0)
                return SaveGameValidation.Malformed;
            validation = ValidateStacks(ref remaining, count, kind == InventoryContainerKind.Chest
                ? InventoryState.ChestSlots : InventoryState.DropSlots, chest: kind == InventoryContainerKind.Chest);
            if (validation != SaveGameValidation.Valid)
                return validation;
            if (kind == InventoryContainerKind.ReliefDrop)
                relief += InventoryState.ContainerBytes;
            previousId = id;
        }
        var reserve = carried != 0 || equipped != 0 ? InventoryState.ContainerBytes : 0;
        if (!remaining.IsEmpty || bytes.Length - relief > InventoryState.RegularBytesLimit ||
            relief + reserve > InventoryState.ReliefBytesLimit)
            return SaveGameValidation.Malformed;

        remaining = bytes[InventoryState.SectionHeaderBytes..];
        var carriedStacks = ReadStacks(ref remaining, carried);
        var equippedStacks = ReadStacks(ref remaining, equipped);
        var containers = ImmutableArray.CreateBuilder<InventoryContainer>(owners);
        for (var i = 0; i < owners; i++)
        {
            var id = ReadUInt64LittleEndian(remaining);
            var kind = (InventoryContainerKind)remaining[8];
            var count = ReadUInt16LittleEndian(remaining[10..]);
            var position = ReadPosition(remaining);
            remaining = remaining[InventoryState.ContainerBytes..];
            containers.Add(new(id, kind, position, ReadStacks(ref remaining, count)));
        }
        var candidate = new InventoryState(revision, nextId, carriedStacks, equippedStacks, containers.MoveToImmutable());
        if (!candidate.IsValid())
            return SaveGameValidation.Malformed;
        inventory = candidate;
        return SaveGameValidation.Valid;
    }

    private static SaveGameValidation ValidateStacks(ref ReadOnlySpan<byte> bytes, int count, int slotLimit,
        bool equipment = false, bool chest = false)
    {
        if (count > slotLimit || bytes.Length < count * InventoryState.StackBytes)
            return SaveGameValidation.Malformed;
        var previousSlot = -1;
        long weight = 0;
        long volume = 0;
        for (var i = 0; i < count; i++)
        {
            var stack = ReadStack(bytes);
            if (!InventoryItems.TryGet(stack.Item, out var definition))
                return SaveGameValidation.Unsupported;
            if (stack.Slot <= previousSlot || stack.Slot >= slotLimit || stack.Quantity == 0 ||
                stack.Quantity > definition.StackLimit || equipment && definition.EquipmentSlot != stack.Slot)
                return SaveGameValidation.Malformed;
            if (chest)
            {
                weight = checked(weight + (long)definition.Grams * stack.Quantity);
                volume = checked(volume + (long)definition.Milliliters * stack.Quantity);
            }
            previousSlot = stack.Slot;
            bytes = bytes[InventoryState.StackBytes..];
        }
        return weight > 80_000 || volume > 120_000 ? SaveGameValidation.Malformed : SaveGameValidation.Valid;
    }

    private static InventoryStack ReadStack(ReadOnlySpan<byte> bytes) => new(ReadUInt16LittleEndian(bytes),
        (InventoryItem)ReadUInt16LittleEndian(bytes[2..]), ReadUInt16LittleEndian(bytes[4..]));

    private static ImmutableArray<InventoryStack> ReadStacks(ref ReadOnlySpan<byte> bytes, int count)
    {
        var result = ImmutableArray.CreateBuilder<InventoryStack>(count);
        for (var i = 0; i < count; i++)
        {
            result.Add(ReadStack(bytes));
            bytes = bytes[InventoryState.StackBytes..];
        }
        return result.MoveToImmutable();
    }

    private static PlanetVector ReadPosition(ReadOnlySpan<byte> bytes) => new(ReadDoubleLittleEndian(bytes[12..]),
        ReadDoubleLittleEndian(bytes[20..]), ReadDoubleLittleEndian(bytes[28..]));

    private static void WriteInventory(InventoryState inventory, Span<byte> bytes)
    {
        WriteUInt64LittleEndian(bytes, inventory.Revision);
        WriteUInt64LittleEndian(bytes[8..], inventory.NextContainerId);
        WriteUInt16LittleEndian(bytes[16..], (ushort)inventory.Carried.Length);
        WriteUInt16LittleEndian(bytes[18..], (ushort)inventory.Equipped.Length);
        WriteUInt16LittleEndian(bytes[20..], (ushort)inventory.Containers.Length);
        WriteUInt16LittleEndian(bytes[22..], 0);
        bytes = bytes[InventoryState.SectionHeaderBytes..];
        WriteStacks(inventory.Carried, ref bytes);
        WriteStacks(inventory.Equipped, ref bytes);
        foreach (var container in inventory.Containers)
        {
            WriteUInt64LittleEndian(bytes, container.Id);
            bytes[8] = (byte)container.Kind;
            bytes[9] = 0;
            WriteUInt16LittleEndian(bytes[10..], (ushort)container.Stacks.Length);
            WriteDoubleLittleEndian(bytes[12..], container.Position.X);
            WriteDoubleLittleEndian(bytes[20..], container.Position.Y);
            WriteDoubleLittleEndian(bytes[28..], container.Position.Z);
            bytes = bytes[InventoryState.ContainerBytes..];
            WriteStacks(container.Stacks, ref bytes);
        }
    }

    private static void WriteStacks(ImmutableArray<InventoryStack> stacks, ref Span<byte> bytes)
    {
        foreach (var stack in stacks)
        {
            WriteUInt16LittleEndian(bytes, stack.Slot);
            WriteUInt16LittleEndian(bytes[2..], (ushort)stack.Item);
            WriteUInt16LittleEndian(bytes[4..], stack.Quantity);
            bytes = bytes[InventoryState.StackBytes..];
        }
    }
}
