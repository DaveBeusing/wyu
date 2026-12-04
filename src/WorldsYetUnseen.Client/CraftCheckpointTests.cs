using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static System.Buffers.Binary.BinaryPrimitives;

namespace WorldsYetUnseen.Client;

internal static class CraftCheckpointTests
{
    internal static void Run()
    {
        CanonicalRoundTripAndRejections();
        SharedEnvelopeCompatibility();
        Console.WriteLine("Craft checkpoint proof passed: canonical state/debit, malformed and future data, shared bounds and legacy compatibility.");
    }

    private static void CanonicalRoundTripAndRejections()
    {
        var craft = State();
        Span<byte> bytes = stackalloc byte[CraftCheckpoint.Bytes];
        Check(CraftCheckpoint.Write(craft, bytes) == bytes.Length, "craft write");
        Check(CraftCheckpoint.Read(bytes, out var restored) == SaveGameValidation.Valid && restored == craft, "canonical craft round trip");
        Span<byte> canonical = stackalloc byte[CraftCheckpoint.Bytes];
        Check(CraftCheckpoint.Write(restored!.Value, canonical) == canonical.Length && bytes.SequenceEqual(canonical), "canonical craft encoding");
        for (int length = 0; length < bytes.Length; length++)
            Check(CraftCheckpoint.Read(bytes[..length], out var missing) != SaveGameValidation.Valid && missing is null, "truncated craft accepted");
        Check(CraftCheckpoint.Read(new byte[CraftCheckpoint.Bytes + 1], out _) != SaveGameValidation.Valid, "oversized craft accepted");
        Check(CraftCheckpoint.Write(craft, bytes[..^1]) == -1, "small craft destination accepted");
        var invalid = craft with { EnergyMilliJoules = ModularCraftFixture.MaximumEnergyMilliJoules + 1 };
        canonical.Fill(0x5a);
        Check(CraftCheckpoint.Write(invalid, canonical) == -1 && canonical[0] == 0x5a, "invalid writer mutated destination");
        WriteUInt16LittleEndian(bytes[8..], 2);
        Check(CraftCheckpoint.Read(bytes, out _) == SaveGameValidation.Unsupported, "future craft version accepted");
        CraftCheckpoint.Write(craft, bytes); WriteUInt16LittleEndian(bytes[10..], 2);
        Check(CraftCheckpoint.Read(bytes, out _) == SaveGameValidation.Unsupported, "future fixture accepted");
        CraftCheckpoint.Write(craft, bytes); WriteUInt64LittleEndian(bytes[16..], 999);
        Check(CraftCheckpoint.Read(bytes, out _) == SaveGameValidation.Unsupported, "unknown body accepted");
        CraftCheckpoint.Write(craft, bytes); WriteUInt64LittleEndian(bytes[24..], 2);
        Check(CraftCheckpoint.Read(bytes, out _) == SaveGameValidation.Unsupported, "unknown definition revision accepted");
        CraftCheckpoint.Write(craft, bytes); WriteDoubleLittleEndian(bytes[40..], double.NaN);
        Check(CraftCheckpoint.Read(bytes, out _) == SaveGameValidation.Malformed, "nonfinite anchor accepted");
        CraftCheckpoint.Write(craft, bytes); WriteDoubleLittleEndian(bytes[64..], 0);
        Check(CraftCheckpoint.Read(bytes, out _) == SaveGameValidation.Malformed, "nonunit orientation accepted");
        CraftCheckpoint.Write(craft, bytes); WriteInt64LittleEndian(bytes[144..], -1);
        Check(CraftCheckpoint.Read(bytes, out _) == SaveGameValidation.Malformed, "negative energy accepted");
        CraftCheckpoint.Write(craft, bytes); WriteInt64LittleEndian(bytes[144..], ModularCraftFixture.MaximumEnergyMilliJoules + 1);
        Check(CraftCheckpoint.Read(bytes, out _) == SaveGameValidation.Malformed, "over-capacity energy accepted");
        CraftCheckpoint.Write(craft, bytes); bytes[12] = 1;
        Check(CraftCheckpoint.Read(bytes, out _) == SaveGameValidation.Malformed, "reserved craft field accepted");
    }

    private static void SharedEnvelopeCompatibility()
    {
        var planet = new ReferencePlanet(new Guid("00112233-4455-6677-8899-aabbccddeeff"), 42).Descriptor;
        var player = new PlanetWalkState(new(0, planet.RadiusMeters, 0), new(1, 0, 0), default);
        var landing = new ProceduralLanding(player.Position, 5, 100);
        var craft = State();
        var original = new byte[VolumeCheckpoint.MaximumGameBytes];
        var legacyLength = InventoryCheckpoint.Write(InventoryState.Starter, ConstructionState.Empty, landing, player, 5, 123, original);
        var explicitNull = new byte[original.Length];
        Check(InventoryCheckpoint.Write(InventoryState.Starter, ConstructionState.Empty, landing, player, 5, 123, null, explicitNull) == legacyLength &&
            original.AsSpan(0, legacyLength).SequenceEqual(explicitNull.AsSpan(0, legacyLength)), "normal saves changed bytes");
        Check(InventoryCheckpoint.Read(Checkpoint(planet, player, original.AsSpan(0, legacyLength)), out _, out _, out _, out _, out var absent) ==
            SaveGameValidation.Valid && absent is null, "old envelope did not restore without a craft");
        original[7] = (byte)'2';
        Check(InventoryCheckpoint.Validate(Checkpoint(planet, player, original.AsSpan(0, legacyLength))) == SaveGameValidation.Unsupported,
            "craft envelope accepted an unversioned old environment section");
        original[7] = (byte)'3';
        Check(InventoryCheckpoint.Validate(Checkpoint(planet, player, original.AsSpan(0, legacyLength))) == SaveGameValidation.Unsupported,
            "future outer envelope not protected");
        original[7] = (byte)'1';

        var length = InventoryCheckpoint.Write(InventoryState.Starter, ConstructionState.Empty, landing, player, 5, 123, craft, original);
        Check(length == legacyLength + 12 + CraftCheckpoint.Bytes && original.AsSpan(0, length).StartsWith("WYUGAME2"u8),
            "unexpected bounded craft overhead/version");
        var futureForLegacy = Checkpoint(planet, player, original.AsSpan(0, length));
        Check(!futureForLegacy.Game.StartsWith("WYUGAME1"u8) &&
            ProceduralLanding.Read(futureForLegacy, futureForLegacy.Game, out _, out _) == SaveGameValidation.Unsupported &&
            CaveInventory.ReadLegacy(futureForLegacy, out _, out _) == SaveGameValidation.Unsupported,
            "legacy environment reader did not protect the newer game envelope");
        Check(InventoryCheckpoint.Read(Checkpoint(planet, player, original.AsSpan(0, length)), out var inventory, out var buildings,
            out var restoredLanding, out var tick, out var restoredCraft) == SaveGameValidation.Valid && inventory is not null &&
            buildings == ConstructionState.Empty && restoredLanding == landing && tick == 123 && restoredCraft == craft, "shared craft envelope round trip");
        var repeated = new byte[original.Length];
        var repeatedLength = InventoryCheckpoint.Write(inventory!, buildings!, restoredLanding, player, 5, tick, restoredCraft, repeated);
        Check(repeatedLength == length && original.AsSpan(0, length).SequenceEqual(repeated.AsSpan(0, length)), "shared canonical re-encoding");
        // Existing callers must still validate optional craft data, even when discarding the value.
        var otherStart = InventoryCheckpoint.HeaderBytes + ReadUInt16LittleEndian(original.AsSpan(8)) + ReadUInt16LittleEndian(original.AsSpan(10));
        var craftStart = otherStart + 12 + ReadUInt16LittleEndian(original.AsSpan(otherStart + 8));
        WriteDoubleLittleEndian(original.AsSpan(craftStart + 40), double.PositiveInfinity);
        Check(InventoryCheckpoint.Validate(Checkpoint(planet, player, original.AsSpan(0, length))) == SaveGameValidation.Malformed,
            "legacy read path bypassed malformed optional craft");
        repeated.AsSpan(0, length).CopyTo(original);
        original[otherStart + 7] = (byte)'5';
        Check(InventoryCheckpoint.Validate(Checkpoint(planet, player, original.AsSpan(0, length))) == SaveGameValidation.Unsupported,
            "future environment wrapper not protected");
        repeated.AsSpan(0, length).CopyTo(original);
        WriteUInt16LittleEndian(original.AsSpan(otherStart + 10), ushort.MaxValue);
        Check(InventoryCheckpoint.Validate(Checkpoint(planet, player, original.AsSpan(0, length))) == SaveGameValidation.Malformed,
            "unbounded nested craft length accepted");
        Check(InventoryCheckpoint.Write(InventoryState.Starter, ConstructionState.Empty, landing, player, 5, 123, craft, repeated.AsSpan(0, length - 1)) == -1,
            "small envelope destination accepted");
        Check(InventoryCheckpoint.HeaderBytes + ReadUInt16LittleEndian(repeated.AsSpan(12)) <= InventoryCheckpoint.OtherBytesLimit,
            "craft exceeded reserved other-section budget");
    }

    private static ModularCraftState State()
    {
        var craft = ModularCraftFixture.Create(new(2, 129, 3), new(0.5, 0.5, 0.5, 0.5));
        return craft with { Body = craft.Body with { Tick = 123, LinearMomentum = new(4, 5, 6), AngularMomentum = new(0.1, 0.2, 0.3) }, EnergyMilliJoules = 765432 };
    }
    private static VolumeCheckpoint Checkpoint(PlanetDescriptor planet, PlanetWalkState player, ReadOnlySpan<byte> game) =>
        new(new(new Guid("10213243-5465-7687-98a9-bacbdcedfe0f"), 0, new Guid("20314253-6475-8697-a8b9-cadbecfd0e1f")),
            new Guid("30415263-7485-96a7-b8c9-dabecfd0e1f2"), planet, 1, 5, new byte[8], game, player: player);
    private static void Check(bool success, string message) { if (!success) throw new InvalidOperationException(message); }
}
