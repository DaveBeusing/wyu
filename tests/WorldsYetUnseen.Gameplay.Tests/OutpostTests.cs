using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Groundwork.Voxels;
using WorldsYetUnseen.Client;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>Checks finished outposts without the rules that made them: only the boxes of their parts and the ground count.</summary>
internal static class OutpostTests
{
    private const int Seeds = 10_000;
    private const double Cell = ConstructionGridBounds.CellMeters, Body = PlanetSurfaceWalker.BodyHeight, Climb = 0.13;
    private const int Half = OutpostGround.Reach * 4, Corners = 2 * Half + 1;
    private static readonly ConstructionFrame Flat = new(default, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1));

    /// <summary>Natural ground with slopes, humps and hollows from nearly level to too rough for a building.</summary>
    private static OutpostGround Rolling(int seed)
    {
        var random = new Random(seed);
        var (slopeX, slopeZ, rough) = ((random.NextDouble() - .5) * .3, (random.NextDouble() - .5) * .3, random.NextDouble() * .8);
        var waves = Enumerable.Range(0, 3).Select(_ =>
            (X: random.NextDouble() * .6, Z: random.NextDouble() * .6, Phase: random.NextDouble() * 6, Height: random.NextDouble() * rough)).ToArray();
        return new((x, z) => slopeX * x + slopeZ * z + waves.Sum(wave => wave.Height * Math.Sin(wave.X * x + wave.Z * z + wave.Phase)));
    }

    internal static void TenThousandSeedsStandAndCanBeWalked()
    {
        var (attempts, kinds, most) = (new int[OutpostPlanner.MaximumAttempts + 1], new int[4], 0);
        var different = new HashSet<string>();
        var gate = new Lock();
        _ = OutpostPlanner.Create(1, Rolling(1));
        Parallel.For(0, Seeds, seed =>
        {
            var ground = Rolling(seed);
            var plan = OutpostPlanner.Create((ulong)seed, ground);
            if (plan is not null)
            {
                VerifyStanding(plan, ground, seed);
                VerifyRooms(plan, FindWay(plan, ground), seed);
                Check(plan.Parts.Length <= OutpostPlan.MaximumParts, $"Seed {seed}: {plan.Parts.Length} parts.");
                Check(plan.Parts.Count(static part => part.Kind == OutpostPartKind.Crate) <= OutpostState.MaximumCrates, $"Seed {seed}: too many crates.");
            }
            lock (gate)
            {
                attempts[plan?.Attempt ?? OutpostPlanner.MaximumAttempts]++;
                if (plan is null)
                    return;
                kinds[plan.Areas.Length]++;
                most = Math.Max(most, plan.Parts.Length);
                different.Add(string.Join(';', plan.Parts));
            }
        });
        Console.WriteLine($"Outposts of {Seeds} seeds: attempts 1 to 8 {string.Join('/', attempts[..^1])}, too rough {attempts[^1]}, " +
            $"1/2/3 buildings {string.Join('/', kinds[1..])}, at most {most} parts.");
        Check(different.Count == Seeds - attempts[^1], "Two seeds gave the same outpost.");
        Check(attempts[^1] is > 0 and < Seeds / 2 && attempts[1..^1].Sum() > 0, "The grounds of this test do not reach the limits of the planner.");
        Check(kinds[1] > 0 && kinds[2] > 0 && kinds[3] > 0, "A layout never occurs.");
    }

    /// <summary>The check above must notice the faults it looks for.</summary>
    internal static void BrokenOutpostsAreNoticed()
    {
        var ground = new OutpostGround(static (_, _) => 0);
        var plan = OutpostPlanner.Create(5, ground)!;
        VerifyStanding(plan, ground, 5);
        var room = plan.Rooms[0];
        Refuses(() => VerifyStanding(plan with { Parts = plan.Parts.Add(new(OutpostPartKind.Plate, 0, 20, 0, 0)) }, ground, 5), "a floating plate");
        Refuses(() => VerifyStanding(plan, new((_, _) => -3), 5), "ground below the foundation");
        // Walls on both sides of every door, in either direction.
        var closed = plan.Parts.ToBuilder();
        foreach (var ramp in plan.Parts.Where(part => part is { Kind: OutpostPartKind.Ramp, Step: 0 }))
            foreach (var (x, z, turn) in new[] { (-2, -1, 0), (-2, 0, 0), (-1, -2, 1), (0, -2, 1) })
                closed.Add(new(OutpostPartKind.Wall, (short)(ramp.X + x), ramp.Y, (short)(ramp.Z + z), (byte)turn));
        var shut = plan with { Parts = closed.ToImmutable() };
        Refuses(() => VerifyRooms(shut, FindWay(shut, ground), 5), "closed doors");
        var full = plan with { Parts = [.. plan.Parts, .. from x in Enumerable.Range(room.MinX, room.MaxX - room.MinX)
            from z in Enumerable.Range(room.MinZ, room.MaxZ - room.MinZ) select new OutpostPart(OutpostPartKind.Junction, (short)x, (short)room.Level, (short)z, 0)] };
        Refuses(() => VerifyRooms(full, FindWay(full, ground), 5), "a full room");

        static void Refuses(Action verify, string fault)
        {
            try { verify(); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException($"The test did not notice {fault}.");
        }
    }

    /// <summary>Places, plans and contents depend on the seed alone, never on the order in which a player meets them.</summary>
    internal static void EveryDirectionFindsTheSameOutposts()
    {
        foreach (var world in new[] { ReferenceWorld.FarHorizon, ReferenceWorld.SummitSea, ReferenceWorld.AlpineSummitSea })
        {
            var (first, second) = (Sites(world, 42), Sites(world, 42));
            var start = new ReferencePlanet(Guid.NewGuid(), 42, world).PredictSpawn()!.Value;
            var near = first.FindPlaces(start, 2500).ToArray();
            var sites = near.Select(first.Get).ToArray();
            var again = new OutpostSite?[near.Length];
            Parallel.For(0, near.Length, index => again[near.Length - 1 - index] = second.Get(near[^(index + 1)]));
            var found = 0;
            for (var index = 0; index < near.Length; index++)
            {
                var (a, b) = (sites[index], again[index]);
                Check(a?.Anchor == b?.Anchor && (a is null || a.Plan.Parts.AsSpan().SequenceEqual(b!.Plan.Parts.AsSpan())), $"{world}: place {near[index]} differs.");
                if (a is null)
                    continue;
                found++;
                Check(Length(Subtract(a.Anchor.Position, start)) > OutpostSites.StartClearance - OutpostSites.RadiusMeters, $"{world}: outpost {a.Number} stands at the start.");
                foreach (var part in a.Plan.Parts)
                {
                    var box = part.Box(a.Frame);
                    Check(Length(Subtract(box.Center, a.Anchor.Position)) + Length(box.HalfExtent) < OutpostSites.RadiusMeters, $"{world}: part outside the radius.");
                }
                // From every side the outpost is in the list before a player can see it.
                for (var turn = 0; turn < 8; turn++)
                {
                    var (sine, cosine) = Math.SinCos(turn * Math.Tau / 8);
                    var from = a.Frame.ToWorld(new(300 * cosine, 0, 300 * sine));
                    Check(second.FindPlaces(from, 301).Contains(a.Number), $"{world}: outpost {a.Number} is missing from one side.");
                }
            }
            Check(found > 0, $"{world}: no outpost within 2.5 km.");
            Check(Sites(world, 7).FindPlaces(start, 2500).Select(Sites(world, 7).Get).OfType<OutpostSite>().All(other =>
                sites.All(site => site?.Anchor != other.Anchor)), $"{world}: two seeds share an outpost.");
        }
    }

    /// <summary>
    /// A save names parts by their number, so a plan must never change under its version. When this fails, the blocks, the ground or the
    /// rules changed: give the changed planner a new version as docs/outposts.md says, and never only a new hash.
    /// </summary>
    internal static void PlansStayTheSameUnderTheirVersion()
    {
        const int Version = 1;
        const string Flat = "F9776FC0CABE38F3", FarHorizon = "85C37584F0269837", SummitSea = "DA3821DF4D3FC629",
            AlpineSummitSea = "68D8B1F9CD728A53";
        var level = new OutpostGround(static (_, _) => 0);
        var flat = Hash(Enumerable.Range(0, 200).Select(seed => Describe(OutpostPlanner.Create((ulong)seed, level))));
        var worlds = new[] { ReferenceWorld.FarHorizon, ReferenceWorld.SummitSea, ReferenceWorld.AlpineSummitSea }.Select(static world => Hash(new ulong[] { 42, 7 }.SelectMany(seed =>
        {
            var sites = Sites(world, seed);
            var start = new ReferencePlanet(Guid.NewGuid(), seed, world).PredictSpawn()!.Value;
            return sites.FindPlaces(start, 2500).Select(number => sites.Get(number) is { } site
                ? FormattableString.Invariant($"{number} {site.Anchor.Position.X:F2} {site.Anchor.Position.Y:F2} {site.Anchor.Position.Z:F2} {Describe(site.Plan)}")
                : FormattableString.Invariant($"{number} empty"));
        }))).ToArray();
        Check(OutpostPlanner.Version == Version && flat == Flat && worlds[0] == FarHorizon && worlds[1] == SummitSea && worlds[2] == AlpineSummitSea,
            $"The plans of version {OutpostPlanner.Version} are {flat}, {string.Join(" and ", worlds)}.");

        static string Describe(OutpostPlan? plan) => plan is null ? "none" : string.Join(';', plan.Parts.Select((part, index) =>
        {
            var size = OutpostPart.Size(part.Kind);
            return FormattableString.Invariant($"{(int)part.Kind} {part.X} {part.Y} {part.Z} {part.Turn} {part.Step} {size.X} {size.Y} {size.Z} ") +
                string.Join(',', plan.Contents(index).Select(static found => FormattableString.Invariant($"{(int)found.Item}x{found.Quantity}")));
        }));

        static string Hash(IEnumerable<string> lines) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))))[..16];
    }

    /// <summary>Thousands of plants ask for their ground at once.</summary>
    internal static void AskingForTheGroundAllocatesNothing()
    {
        var sites = Sites(ReferenceWorld.FarHorizon, 42);
        var site = Enumerable.Range(0, sites.Count).Select(sites.Get).First(static site => site is not null)!;
        var area = site.Plan.Areas[0];
        var inside = site.Frame.ToWorld(new((area.MinX + area.MaxX) * Cell / 2, 0, (area.MinZ + area.MaxZ) * Cell / 2));
        var outside = site.Frame.ToWorld(new(OutpostSites.RadiusMeters + 5, 0, 0));
        Check(sites.Covers(inside) && !sites.Covers(outside), "An outpost covers the wrong ground.");
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var call = 0; call < 1000; call++)
            _ = sites.Covers(inside) | sites.Covers(outside);
        Check(GC.GetAllocatedBytesForCurrentThread() == before, $"2000 calls allocate {GC.GetAllocatedBytesForCurrentThread() - before} bytes.");
    }

    /// <summary>Every crate and part gives its items once, whatever the order, and a refused change changes nothing.</summary>
    internal static void PartsAndCratesGiveTheirItemsOnce()
    {
        var flat = new OutpostGround(static (_, _) => 0);
        var plan = Enumerable.Range(5, 100).Select(seed => OutpostPlanner.Create((ulong)seed, flat)!)
            .First(static plan => plan.Parts.Count(static part => part.Kind == OutpostPartKind.Crate) > 2);
        Check(ConstructionAnchor.TryCreate(new(0, 4000, 0), out var anchor), "The fixture has no grid.");
        var site = new OutpostSite(7, anchor, anchor.Frame, plan);
        var crates = Enumerable.Range(0, plan.Parts.Length).Where(part => plan.Parts[part].Kind == OutpostPartKind.Crate).ToArray();
        Check(crates.Select(crate => OutpostOperations.CrateOf(plan, crate)).SequenceEqual(Enumerable.Range(0, crates.Length)), "The crates are numbered wrong.");

        // One crate is searched and then taken down, the others are taken down with their contents.
        var (state, got) = (OutpostState.Empty, new Dictionary<InventoryItem, int>());
        Apply(OutpostOperations.Search(state, InventoryState.Empty, site, crates[0]));
        Check(state.IsOpened(7, 0) && !state.IsOpened(7, 1) && !state.IsOpened(8, 0), "Another crate is open.");
        Refused(OutpostOperations.Search(state, InventoryState.Empty, site, crates[0]), ConstructionStatus.NotFound);
        foreach (var part in Enumerable.Range(0, plan.Parts.Length).Reverse())
        {
            Apply(OutpostOperations.TakeDown(state, InventoryState.Empty, site, part, allowOverload: true));
            Check(state.IsValid() && state.IsTaken(7, part), "A part is still there.");
            Refused(OutpostOperations.TakeDown(state, InventoryState.Empty, site, part), ConstructionStatus.NotFound);
            Refused(OutpostOperations.Search(state, InventoryState.Empty, site, part), ConstructionStatus.NotFound);
        }
        var expected = Enumerable.Range(0, plan.Parts.Length).SelectMany(part => OutpostPart.Salvage(plan.Parts[part].Kind).Concat(plan.Contents(part)))
            .GroupBy(static amount => amount.Item).ToDictionary(static group => group.Key, static group => group.Sum(static amount => amount.Quantity));
        Check(expected.Count == got.Count && expected.All(pair => got[pair.Key] == pair.Value), "An outpost gave more or less than it holds.");
        Refused(OutpostOperations.TakeDown(state, InventoryState.Empty, site, plan.Parts.Length), ConstructionStatus.NotFound);
        Refused(OutpostOperations.TakeDown(state, InventoryState.Empty, site, -1), ConstructionStatus.NotFound);

        // A load that is full keeps the part where it is.
        var loaded = InventoryState.Empty;
        while (InventoryOperations.Acquire(loaded, [new(InventoryItem.Ore, 1)], false) is { Status: InventoryChangeStatus.Applied } more)
            loaded = more.State;
        var wall = Enumerable.Range(0, plan.Parts.Length).First(part => plan.Parts[part].Kind == OutpostPartKind.Wall);
        Refused(OutpostOperations.TakeDown(OutpostState.Empty, loaded, site, wall), ConstructionStatus.OverloadConfirmation, loaded);

        // The list ends at its limit. What is in it stays and can still grow where there is room.
        var full = OutpostState.Empty;
        for (var number = 0; ; number++)
        {
            var next = OutpostOperations.Search(full, InventoryState.Empty, site with { Number = number }, crates[0], allowOverload: true);
            if (next.Status != ConstructionStatus.Applied)
            {
                Check(next.Status == ConstructionStatus.SaveBudget && ReferenceEquals(next.Outposts, full) && number >= 150, $"{number} outposts fill the save.");
                break;
            }
            full = next.Outposts;
        }
        Check(full.IsValid() && OutpostOperations.Search(full, InventoryState.Empty, site, crates[1], allowOverload: true).Status == ConstructionStatus.Applied, "A full list cannot change.");
        foreach (var broken in new OutpostState[] { new([new(1, 0, [])]), new([new(1, 1, [0])]), new([new(2, 1, []), new(1, 1, [])]), new([new(1, 1, []), new(1, 1, [])]),
            new([new(1, 1, default)]), new(default(System.Collections.Immutable.ImmutableArray<OutpostChange>)), new([new(1, 1, [1, 1, 1, 1, 1, 1, 1])]) })
            Check(!broken.IsValid(), "A broken list of changes is valid.");

        void Apply(OutpostResult result)
        {
            Check(result.Status == ConstructionStatus.Applied, $"A part cannot be taken: {result.Status}.");
            state = result.Outposts;
            foreach (var amount in result.Received)
                got[amount.Item] = got.GetValueOrDefault(amount.Item) + amount.Quantity;
            Check(result.Received.All(amount => result.Inventory.Count(amount.Item) == amount.Quantity), "The items did not reach the player.");
        }

        void Refused(OutpostResult result, ConstructionStatus status, InventoryState? items = null) => Check(result.Status == status && result.Received.IsEmpty &&
            ReferenceEquals(result.Inventory, items ?? InventoryState.Empty), $"A refused change gave something: {result.Status}.");
    }

    /// <summary>A player walks on the published ground from outside into every room, with the movement and the collision of the game.</summary>
    internal static void APlayerWalksIntoEveryRoom()
    {
        foreach (var world in new[] { ReferenceWorld.FarHorizon, ReferenceWorld.SummitSea, ReferenceWorld.AlpineSummitSea })
        {
            var planet = new ReferencePlanet(Guid.NewGuid(), 42, world);
            var sites = new OutpostSites(planet);
            foreach (var site in Enumerable.Range(3, 200).Select(sites.Get).OfType<OutpostSite>().Take(3))
            {
                var selection = VolumeStreamingSelection.Select(planet.Descriptor, site.Anchor.Position, site.Frame.XAxis, width: 4);
                ConnectedPlanetTests.PublishAsync(planet.Field, selection, terrain => Walk(terrain, planet, site)).GetAwaiter().GetResult();
            }
        }
    }

    private static void Walk(VolumeStreamingCoordinator terrain, ReferencePlanet planet, OutpostSite site)
    {
        var (frame, plan) = (site.Frame, site.Plan);
        var boxes = plan.Parts.Select(part => part.Box(frame)).ToArray();
        // The published mesh, not the heights that the planner used.
        OutpostGround ground;
        using (var lease = terrain.TryRead() ?? throw new InvalidOperationException("No terrain."))
            ground = new((x, z) => Ray(lease, frame, x, z));
        VerifyStanding(plan, ground, site.Number);
        var way = FindWay(plan, ground);
        VerifyRooms(plan, way, site.Number);
        foreach (var room in plan.Rooms)
        {
            var goal = Inner(room).Where(corner => way[corner.Z * Corners + corner.X] >= 0)
                .MinBy(corner => Math.Abs(corner.X - Half - (room.MinX + room.MaxX) / 2) + Math.Abs(corner.Z - Half - (room.MinZ + room.MaxZ) / 2));
            var path = new List<PlanetVector>();
            for (var at = goal.Z * Corners + goal.X; ; at = way[at])
            {
                path.Add(frame.ToWorld(new((at % Corners - Half) * Cell, 0, (at / Corners - Half) * Cell)));
                if (way[at] == at)
                    break;
            }
            path.Reverse();
            var up = Unit(path[0]);
            var state = new PlanetWalkState(Scale(up, Length(frame.ToWorld(new(0, 0, 0))) + 4), frame.XAxis, default);
            for (var step = 0; step < 240; step++)
                state = Step(state, 0);
            var (next, left) = (1, 60 * (path.Count + 20));
            while (next < path.Count)
            {
                var ahead = Subtract(path[next], state.Position);
                up = Unit(state.Position);
                ahead = Subtract(ahead, Scale(up, Dot(ahead, up)));
                if (Length(ahead) < .08)
                {
                    next++;
                    continue;
                }
                Check(left-- > 0, FormattableString.Invariant($"{planet.Name}, outpost {site.Number}: the player is stuck {Length(ahead):F2} m before point {next} of {path.Count} on the way to {room.Kind} at {frame.ToLocal(state.Position)}."));
                state = Step(state with { Heading = Unit(ahead) }, Math.Min(1, Length(ahead) * 15));
            }
            var end = frame.ToLocal(state.Position);
            Check(Math.Abs(end.Y - room.Level * Cell) < .1, $"{planet.Name}, outpost {site.Number}: the player stands at {end.Y:F2} m instead of on the floor.");
        }
        Console.WriteLine($"{planet.Name}, outpost {site.Number}: a player reached {plan.Rooms.Length} rooms in {plan.Areas.Length} buildings.");

        PlanetWalkState Step(PlanetWalkState state, double forward) =>
            ReferenceWalking.TryPlanMovement(terrain, state, forward, 0, out _, obstacles: Obstacles)?.Result.State ?? state;

        VolumeSweepResult Obstacles(VolumeCapsule start, VolumeCapsule end)
        {
            var first = new VolumeSweepResult(VolumeQueryStatus.Clear, 1, default, default, 0);
            foreach (var box in boxes)
            {
                var hit = ConstructionCollision.SweepBox(box, start, end);
                if (hit.Status is not (VolumeQueryStatus.Clear or VolumeQueryStatus.Contact))
                    return hit;
                if (hit.Status == VolumeQueryStatus.Contact && (first.Status == VolumeQueryStatus.Clear || hit.Fraction < first.Fraction))
                    first = hit;
            }
            return first;
        }
    }

    private static double Ray(VolumeStreamingLease lease, ConstructionFrame frame, int x, int z)
    {
        var place = frame.ToWorld(new(x, 0, z));
        var up = Unit(place);
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[4];
        var ray = lease.Raycast(Add(place, Scale(up, 12)), Add(place, Scale(up, -12)), hits);
        Check(ray.Status == VolumeQueryStatus.Contact, $"No ground at an outpost ({ray.Status}).");
        return frame.ToLocal(hits[0].Position).Y;
    }

    /// <summary>Every part is in the ground or touches, over other parts, one that is. The foundation leaves no gap above the ground.</summary>
    private static void VerifyStanding(OutpostPlan plan, OutpostGround ground, int seed)
    {
        var boxes = plan.Parts.Select(part => part.Box(Flat)).ToArray();
        var low = boxes.Select(Lowest).ToArray();
        var open = new Stack<int>();
        var carried = new bool[boxes.Length];
        for (var index = 0; index < boxes.Length; index++)
            if (carried[index] = low[index].Y < ground.At(low[index].X, low[index].Z))
                open.Push(index);
        // Two millimetres bridge the rounding between parts that touch.
        var wide = boxes.Select(box => box with { HalfExtent = new(box.HalfExtent.X + .001, box.HalfExtent.Y + .001, box.HalfExtent.Z + .001) }).ToArray();
        while (open.TryPop(out var index))
            for (var other = 0; other < boxes.Length; other++)
                if (!carried[other] && wide[index].Intersects(wide[other]))
                {
                    carried[other] = true;
                    open.Push(other);
                }
        var loose = Array.IndexOf(carried, false);
        Check(loose < 0, $"Seed {seed}: {(loose < 0 ? default : plan.Parts[loose])} floats.");
        foreach (var room in plan.Rooms)
            for (var z = room.MinZ - 1; z <= room.MaxZ + 1; z++)
                for (var x = room.MinX - 1; x <= room.MaxX + 1; x++)
                {
                    var height = ground.At(x * Cell, z * Cell);
                    Check(height < room.Level * Cell, $"Seed {seed}: the ground rises through the floor.");
                    Check(height > (room.Level - 10) * Cell, $"Seed {seed}: a gap below the foundation.");
                }

        static PlanetVector Lowest(ConstructionBox box)
        {
            var corner = box.Center;
            foreach (var (axis, half) in new[] { (box.XAxis, box.HalfExtent.X), (box.YAxis, box.HalfExtent.Y), (box.ZAxis, box.HalfExtent.Z) })
                corner = Add(corner, Scale(axis, axis.Y > 0 ? -half : half));
            return corner;
        }
    }

    private static IEnumerable<(int X, int Z)> Inner(OutpostRoom room) =>
        from z in Enumerable.Range(room.MinZ + 1 + Half, room.MaxZ - room.MinZ - 1)
        from x in Enumerable.Range(room.MinX + 1 + Half, room.MaxX - room.MinX - 1)
        select (x, z);

    private static void VerifyRooms(OutpostPlan plan, int[] way, int seed)
    {
        foreach (var room in plan.Rooms)
            Check(Inner(room).Any(corner => way[corner.Z * Corners + corner.X] >= 0), $"Seed {seed}: nobody can enter the {room.Kind} room.");
        foreach (var part in plan.Parts.Where(part => part.Kind is OutpostPartKind.Crate))
        {
            var box = part.Bounds;
            var near = from z in Enumerable.Range(box.MinZ - 3 + Half, box.MaxZ - box.MinZ + 7)
                from x in Enumerable.Range(box.MinX - 3 + Half, box.MaxX - box.MinX + 7)
                select way[z * Corners + x];
            Check(near.Any(from => from >= 0), $"Seed {seed}: nobody can reach a crate.");
        }
    }

    /// <summary>Spreads from the edge of the site over every corner of the 25 cm grid where a body fits and no step is higher than
    /// a ramp makes it. Returns where each reached corner came from, or -1.</summary>
    private static int[] FindWay(OutpostPlan plan, OutpostGround ground)
    {
        const int width = Corners - 1;
        var stacks = new List<(double Bottom, double Top)>?[width * width];
        foreach (var part in plan.Parts)
            if (part.Kind != OutpostPartKind.Ramp)
            {
                var box = part.Bounds;
                for (var z = box.MinZ; z < box.MaxZ; z++)
                    for (var x = box.MinX; x < box.MaxX; x++)
                        (stacks[(z + Half) * width + x + Half] ??= []).Add((box.MinY * Cell, box.MaxY * Cell));
            }
        var heights = new double[width * width];
        for (var index = 0; index < heights.Length; index++)
        {
            var height = ground.At((index % width - Half + .5) * Cell, (index / width - Half + .5) * Cell);
            // A floor can lie a body above the ground, because its foundation closes the space below.
            var head = height + 2.3;
            if (stacks[index] is { } stack)
                foreach (var (bottom, top) in stack.Order())
                    if (bottom < head)
                        (height, head) = (Math.Max(height, top), Math.Max(height, top) + Body);
            heights[index] = height;
        }
        foreach (var part in plan.Parts)
            if (part.Kind == OutpostPartKind.Ramp)
            {
                var box = part.Box(Flat);
                for (var z = (int)((box.Center.Z - 1) / Cell); z <= (box.Center.Z + 1) / Cell; z++)
                    for (var x = (int)((box.Center.X - 1) / Cell); x <= (box.Center.X + 1) / Cell; x++)
                    {
                        var (dx, dz) = ((x + .5) * Cell - box.Center.X, (z + .5) * Cell - box.Center.Z);
                        // The upper side of the leaning box over the middle of the cell.
                        var y = (box.HalfExtent.Y - box.YAxis.X * dx - box.YAxis.Z * dz) / box.YAxis.Y;
                        var beside = Math.Abs(box.ZAxis.X * dx + box.ZAxis.Y * y + box.ZAxis.Z * dz) - box.HalfExtent.Z;
                        if (Math.Abs(box.XAxis.X * dx + box.XAxis.Y * y + box.XAxis.Z * dz) > box.HalfExtent.X + .001 || beside > Cell)
                            continue;
                        ref var height = ref heights[(z + Half) * width + x + Half];
                        // A player can get caught on the edge at its side, so nobody may have to step over it.
                        if (beside > .001)
                            height += box.Center.Y + y > height + .03 ? 10 : 0;
                        else
                            height = Math.Max(height, box.Center.Y + y);
                    }
            }

        var from = new int[Corners * Corners];
        Array.Fill(from, -1);
        var open = new Queue<int>();
        for (var at = 1; at < width; at++)
            foreach (var corner in new[] { Corners + at, (width - 1) * Corners + at, at * Corners + 1, at * Corners + width - 1 })
                if (from[corner] < 0 && Stand(corner) is not null)
                {
                    from[corner] = corner;
                    open.Enqueue(corner);
                }
        while (open.TryDequeue(out var at))
            foreach (var next in new[] { at - 1, at + 1, at - Corners, at + Corners })
                if (next % Corners is > 0 and < width && next / Corners is > 0 and < width && from[next] < 0 &&
                    Stand(next) is { } there && Stand(at) is { } here && Math.Abs(there - here) <= Climb)
                {
                    from[next] = at;
                    open.Enqueue(next);
                }
        return from;

        // The height of a body over four cells, or null where they differ too much.
        double? Stand(int corner)
        {
            var cell = corner / Corners * width + corner % Corners;
            var (a, b, c, d) = (heights[cell], heights[cell - 1], heights[cell - width], heights[cell - width - 1]);
            var (low, high) = (Math.Min(Math.Min(a, b), Math.Min(c, d)), Math.Max(Math.Max(a, b), Math.Max(c, d)));
            return high - low <= 2 * Climb ? high : null;
        }
    }

    private static OutpostSites Sites(ReferenceWorld world, ulong seed) => new(new(Guid.NewGuid(), seed, world));

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
