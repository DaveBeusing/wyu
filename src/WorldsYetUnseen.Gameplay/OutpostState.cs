using System.Collections.Immutable;

namespace WorldsYetUnseen.Gameplay;

/// <summary>What the player changed at one outpost.</summary>
/// <param name="Opened">One bit for each crate in the order of the plan.</param>
/// <param name="Taken">One bit for each part that was taken down. The last word is never zero.</param>
public sealed record OutpostChange(ushort Number, byte Opened, ImmutableArray<ulong> Taken)
{
    public const int MaximumWords = OutpostPlan.MaximumParts / 64;

    public bool IsTaken(int part) => part >> 6 < Taken.Length && (Taken[part >> 6] >> (part & 63) & 1) != 0;

    internal bool IsValid => !Taken.IsDefault && Taken.Length <= MaximumWords && (Taken.IsEmpty ? Opened != 0 : Taken[^1] != 0);
}

/// <summary>The changes of the player to the abandoned outposts of a world, sorted by their number. Everything else about them
/// follows from the world and is never saved.</summary>
public sealed record OutpostState(ImmutableArray<OutpostChange> Changes)
{
    public const int HeaderBytes = 4;
    public const int ChangeBytes = 4;
    /// <summary>Room for about 150 searched outposts, or a dozen that were taken down completely.</summary>
    public const int BytesLimit = 640;
    /// <summary>A plan has at most this many crates.</summary>
    public const int MaximumCrates = 8;

    public static OutpostState Empty { get; } = new([]);

    public int EncodedBytes
    {
        get
        {
            var bytes = Changes.IsEmpty ? 0 : HeaderBytes;
            foreach (var change in Changes)
                bytes += ChangeBytes + change.Taken.Length * sizeof(ulong);
            return bytes;
        }
    }

    public bool IsValid()
    {
        if (Changes.IsDefault)
            return false;
        var previous = -1;
        foreach (var change in Changes)
        {
            if (change is null || change.Number <= previous || !change.IsValid)
                return false;
            previous = change.Number;
        }
        return EncodedBytes <= BytesLimit;
    }

    public OutpostChange? Find(int number)
    {
        var index = IndexOf(number);
        return index >= 0 ? Changes[index] : null;
    }

    public bool IsTaken(int number, int part) => Find(number)?.IsTaken(part) == true;

    public bool IsOpened(int number, int crate) => Find(number) is { } change && (change.Opened >> crate & 1) != 0;

    internal OutpostState? WithTaken(int number, int part)
    {
        var old = Find(number) ?? new((ushort)number, 0, []);
        var words = old.Taken.ToBuilder();
        while (words.Count <= part >> 6)
            words.Add(0);
        words[part >> 6] |= 1UL << (part & 63);
        return With(old with { Taken = words.ToImmutable() });
    }

    internal OutpostState? WithOpened(int number, int crate)
    {
        var old = Find(number) ?? new((ushort)number, 0, []);
        return With(old with { Opened = (byte)(old.Opened | 1 << crate) });
    }

    private OutpostState? With(OutpostChange change)
    {
        var index = IndexOf(change.Number);
        var next = new OutpostState(index >= 0 ? Changes.SetItem(index, change) : Changes.Insert(~index, change));
        return next.EncodedBytes <= BytesLimit ? next : null;
    }

    private int IndexOf(int number)
    {
        var (low, high) = (0, Changes.Length - 1);
        while (low <= high)
        {
            var middle = (low + high) / 2;
            if (Changes[middle].Number == number)
                return middle;
            if (Changes[middle].Number < number)
                low = middle + 1;
            else
                high = middle - 1;
        }
        return ~low;
    }
}

public readonly record struct OutpostResult(ConstructionStatus Status, OutpostState Outposts, InventoryState Inventory,
    ImmutableArray<InventoryAmount> Received, InventoryLoad? ProjectedLoad = null);

/// <summary>Calculates one unpublished change of an outpost together with the inventory. Both apply or neither does.</summary>
public static class OutpostOperations
{
    /// <summary>Takes a part down. Like the player's own blocks it needs no tool, so nobody stays locked in, and parts above it stay.
    /// A crate that nobody searched gives its contents as well.</summary>
    public static OutpostResult TakeDown(OutpostState outposts, InventoryState inventory, OutpostSite site, int part, bool allowOverload = false)
    {
        ArgumentNullException.ThrowIfNull(outposts);
        ArgumentNullException.ThrowIfNull(site);
        if ((uint)part >= site.Plan.Parts.Length || outposts.IsTaken(site.Number, part))
            return new(ConstructionStatus.NotFound, outposts, inventory, []);
        var kind = site.Plan.Parts[part].Kind;
        var received = OutpostPart.Salvage(kind);
        if (kind == OutpostPartKind.Crate && !outposts.IsOpened(site.Number, CrateOf(site.Plan, part)))
            received = Merge(received, site.Plan.Contents(part));
        return Finish(outposts.WithTaken(site.Number, part), outposts, inventory, received, allowOverload);
    }

    /// <summary>Takes everything out of a crate.</summary>
    public static OutpostResult Search(OutpostState outposts, InventoryState inventory, OutpostSite site, int part, bool allowOverload = false)
    {
        ArgumentNullException.ThrowIfNull(outposts);
        ArgumentNullException.ThrowIfNull(site);
        if ((uint)part >= site.Plan.Parts.Length || site.Plan.Parts[part].Kind != OutpostPartKind.Crate ||
            outposts.IsTaken(site.Number, part) || outposts.IsOpened(site.Number, CrateOf(site.Plan, part)))
            return new(ConstructionStatus.NotFound, outposts, inventory, []);
        return Finish(outposts.WithOpened(site.Number, CrateOf(site.Plan, part)), outposts, inventory, site.Plan.Contents(part), allowOverload);
    }

    /// <summary>Number of a crate among the crates of its plan.</summary>
    public static int CrateOf(OutpostPlan plan, int part)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var crate = 0;
        for (var index = 0; index < part; index++)
            if (plan.Parts[index].Kind == OutpostPartKind.Crate)
                crate++;
        return crate;
    }

    private static OutpostResult Finish(OutpostState? changed, OutpostState outposts, InventoryState inventory,
        ImmutableArray<InventoryAmount> received, bool allowOverload)
    {
        if (changed is null)
            return new(ConstructionStatus.SaveBudget, outposts, inventory, []);
        var taken = InventoryOperations.Acquire(inventory, received, allowOverload);
        return taken.Status == InventoryChangeStatus.Applied
            ? new(ConstructionStatus.Applied, changed, taken.State, received, taken.ProjectedLoad)
            : new(ConstructionOperations.InventoryStatus(taken.Status), outposts, inventory, [], taken.ProjectedLoad);
    }

    private static ImmutableArray<InventoryAmount> Merge(ImmutableArray<InventoryAmount> first, ImmutableArray<InventoryAmount> second)
    {
        var result = first.ToBuilder();
        foreach (var amount in second)
        {
            var index = 0;
            while (index < result.Count && result[index].Item != amount.Item)
                index++;
            if (index < result.Count)
                result[index] = amount with { Quantity = amount.Quantity + result[index].Quantity };
            else
                result.Add(amount);
        }
        return result.ToImmutable();
    }
}
