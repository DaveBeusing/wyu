using System.Collections.Immutable;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

/// <summary>The outposts and wrecks around the player with what the player left of them. A new object means that something changed.</summary>
internal sealed record OutpostScene(ImmutableArray<OutpostSite> Sites, OutpostState Changes)
{
    // Blocks count up from 1 and never reach the upper half.
    private const uint FirstId = 0x8000_0000;
    private const int PartBits = 9;

    /// <summary>The number of a part for a view or a collision, apart from those of all blocks.</summary>
    internal static uint PartId(int site, int part) => FirstId | (uint)site << PartBits | (uint)part;

    internal static bool IsPart(uint id) => id >= FirstId;

    /// <summary>The boxes of all parts that are still there.</summary>
    internal IEnumerable<(uint Id, ConstructionBox Box)> Boxes()
    {
        foreach (var site in Sites)
        {
            var change = Changes.Find(site.Number);
            for (var part = 0; part < site.Plan.Parts.Length; part++)
                if (change?.IsTaken(part) != true)
                    yield return (PartId(site.Number, part), site.Plan.Parts[part].Box(site.Frame));
        }
    }

    internal bool Intersects(ConstructionBox box) => Boxes().Any(part => part.Box.Intersects(box));

    internal (OutpostSite Site, int Part)? Find(uint id)
    {
        if (!IsPart(id))
            return null;
        var (number, part) = ((int)((id & ~FirstId) >> PartBits), (int)(id & (1 << PartBits) - 1));
        foreach (var site in Sites)
            if (site.Number == number)
                return part < site.Plan.Parts.Length && !Changes.IsTaken(number, part) ? (site, part) : null;
        return null;
    }
}

/// <summary>Keeps the outposts and wrecks around the player ready. They are designed in the background long before the player sees them.</summary>
internal sealed class NearOutposts(IRuinSites sites)
{
    /// <summary>Most sites that are close enough at the same time. Outposts are about 1 km and wrecks about 1.3 km apart, so
    /// two of each can be within the reach. In 20 worlds there were never more than four sites.</summary>
    internal const int Maximum = 5;
    internal const double ReachMeters = 600;
    private const double RefreshMeters = 100, LatestMeters = 300;
    private PlanetVector? _center;
    private ImmutableArray<OutpostSite> _found = [];
    private Task<(PlanetVector Center, ImmutableArray<OutpostSite> Found)>? _search;

    /// <summary>Searches that somebody waited for.</summary>
    internal int Waits { get; private set; }

    /// <summary>The outposts around a position, nearest first. Only after a jump to another place does this wait for a search.</summary>
    internal ImmutableArray<OutpostSite> At(PlanetVector position)
    {
        if (_center is { } center && Length(Subtract(position, center)) < RefreshMeters)
            return _found;
        if (_search is { IsCompleted: true } finished)
        {
            _search = null;
            Take(finished.GetAwaiter().GetResult());
        }
        if (_center is { } known && Length(Subtract(position, known)) is var away && away < LatestMeters)
        {
            if (away >= RefreshMeters)
                _search ??= Task.Run(() => Search(position));
        }
        else
        {
            Waits++;
            Take(Search(position));
        }
        return _found;
    }

    private (PlanetVector, ImmutableArray<OutpostSite>) Search(PlanetVector position) => (position,
        [.. sites.FindNear(position, ReachMeters)
            .Select(site => (Site: site, Meters: Length(Subtract(site.Anchor.Position, position))))
            .Where(static near => near.Meters < ReachMeters).OrderBy(static near => near.Meters).ThenBy(static near => near.Site.Number)
            .Take(Maximum).Select(static near => near.Site)]);

    private void Take((PlanetVector Center, ImmutableArray<OutpostSite> Found) result)
    {
        _center = result.Center;
        // The same outposts stay the same array, so nothing that follows from them is made again.
        if (_found.Length != result.Found.Length || !_found.All(result.Found.Contains))
            _found = result.Found;
    }
}
