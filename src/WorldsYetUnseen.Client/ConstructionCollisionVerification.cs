using System.Reflection;
using static WorldsYetUnseen.Client.FlightVector;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static class ConstructionCollisionVerification
{
    private const double Epsilon = 0.00001;
    private static readonly ConstructionAnchor Anchor = new(1, 0, 2_048_000, 0, ConstructionAnchor.CurrentFrameVersion);
    private static readonly ConstructionBlock Cube = new(2, Anchor.Id, 0, 0, 0, ConstructionBlockType.Cube, 0);

    internal static int Run()
    {
        (string Name, Action Test)[] cases =
        [
            (nameof(StationaryTouchAndWithdrawal), StationaryTouchAndWithdrawal),
            (nameof(WallAndFloorContacts), WallAndFloorContacts),
            (nameof(TangentFaceAndDiagonalClearance), TangentFaceAndDiagonalClearance),
            (nameof(NearestRayAndRebase), NearestRayAndRebase),
            (nameof(RangeOnlyShortensTheRay), RangeOnlyShortensTheRay),
            (nameof(CrossAnchorOverlap), CrossAnchorOverlap),
            (nameof(InventoryContainerClearance), InventoryContainerClearance),
            (nameof(CapturedShallowWallSupport), CapturedShallowWallSupport),
            (nameof(ShallowEdgeSupportAnswers), ShallowEdgeSupportAnswers),
            (nameof(DifferentEndpointWallCrossing), DifferentEndpointWallCrossing),
            (nameof(PlaneCertificateRefusesUncertainCoordinatesAndSkewOverlap), PlaneCertificateRefusesUncertainCoordinatesAndSkewOverlap),
            (nameof(PlaneBoundsRejectNonFiniteAndOverflow), PlaneBoundsRejectNonFiniteAndOverflow),
        ];

        var failures = 0;
        foreach (var (name, test) in cases)
        {
            try
            {
                test();
                Console.WriteLine($"PASS: {name}");
            }
            catch (InvalidOperationException error)
            {
                failures++;
                Console.Error.WriteLine($"FAIL: {name} · {error.Message}");
            }
        }
        return failures == 0 ? 0 : 1;
    }

    private static void StationaryTouchAndWithdrawal()
    {
        var scene = Scene(Cube);
        var penetrating = Capsule(-0.06, 0.03, 0.125, 0.08);
        RequireContact(scene.Sweep(penetrating, penetrating), VolumeQueryStatus.InitialOverlap, 0,
            new(-1, 0, 0), "stationary capsule protrudes 2 cm into the wall");

        var touching = Capsule(-0.08, 0.03, 0.125, 0.08);
        RequireClear(scene.Sweep(touching, touching), "stationary capsule on the wall plane");
        RequireClear(scene.Sweep(touching, Capsule(-0.25, 0.03, 0.125, 0.08)),
            "withdrawal from an initially touching wall");
        RequireContact(scene.Sweep(touching, penetrating), VolumeQueryStatus.Contact, 0,
            new(-1, 0, 0), "inward movement from an initially touching wall");
    }

    private static void WallAndFloorContacts()
    {
        var scene = Scene(Cube);
        var wall = scene.Sweep(Capsule(-0.30, 0.03, 0.125, 0.08), Capsule(0.70, 0.03, 0.125, 0.08));
        RequireContact(wall, VolumeQueryStatus.Contact, 0.22, new(-1, 0, 0), "first wall face in a 1 m sweep");

        var floor = scene.Sweep(Capsule(0.125, 0.55, 0.125, 0.10), Capsule(0.125, 0.15, 0.125, 0.10));
        RequireContact(floor, VolumeQueryStatus.Contact, 0.5, new(0, 1, 0), "fall onto the top face");
        var standing = Capsule(0.125, 0.35, 0.125, 0.10);
        RequireClear(scene.Sweep(standing, standing), "reconstructed pose after the floor contact");
        RequireContact(scene.Sweep(standing, Capsule(0.125, 0.33, 0.125, 0.10)), VolumeQueryStatus.Contact, 0,
            new(0, 1, 0), "downward support probe at the resting pose");
        RequireClear(scene.Sweep(standing, Capsule(0.195, 0.35, 0.125, 0.10)), "horizontal walking on the top face");
    }

    private static void TangentFaceAndDiagonalClearance()
    {
        var scene = Scene(Cube);
        // The capsule's swept bounds intersect the cube, but its circular section misses the corner.
        RequireClear(scene.Sweep(Capsule(-0.065, 0.40, -0.065, 0.075), Capsule(-0.065, -0.40, -0.065, 0.075)),
            "vertical sweep past the diagonal corner outside the capsule radius");
        // This sweep grazes the front face after coming around the corner. Touching should not hold motion.
        RequireClear(scene.Sweep(Capsule(-0.50, 0.03, -0.10, 0.10), Capsule(0.75, 0.03, -0.10, 0.10)),
            "complete tangential sweep past the face and both corners");
    }

    private static void NearestRayAndRebase()
    {
        // Give the farther cube the lower ID so enumeration alone cannot pass the nearest-face check.
        var scene = Scene(Cube with { X = 4 }, Cube with { Id = 3 });
        var origin = Anchor.Frame.ToWorld(new(-0.50, 0.125, 0.125));
        var direction = Anchor.Frame.XAxis;
        var hit = scene.Raycast(origin, direction, 4);
        Verify(hit is { BlockId: 3 }, "ray selects the nearer block");
        Near(hit.GetValueOrDefault().Distance, 0.50, "near face distance");
        Near(hit.GetValueOrDefault().Point, Anchor.Frame.ToWorld(new(0, 0.125, 0.125)), "near face point");
        Near(hit.GetValueOrDefault().Normal, new(-1, 0, 0), "near face normal");
        Verify(scene.Raycast(origin, direction, 0.49) is null, "out-of-range face is rejected");

        var frame = PlanetLocalFrame.Create(Anchor.Position);
        Verify(frame.TryRebase(Anchor.Frame.ToWorld(new(24, 0, 0)), out var rebased), "a new render origin was selected");
        var localBefore = frame.ToLocalDouble(origin);
        var localAfter = rebased.ToLocalDouble(origin);
        Verify(localBefore != localAfter, "the rebase changed render-local coordinates");
        var reconstructed = rebased.ToPlanetDouble(localAfter);
        var after = scene.Raycast(reconstructed, direction, 4);
        Verify(after == hit, "reconstructing planet coordinates after rebase preserves the exact hit");
        var start = Capsule(-0.25, 0.0625, 0.125, 0.0625);
        var end = Capsule(0.75, 0.0625, 0.125, 0.0625);
        Verify(scene.Sweep(start, end) == scene.Sweep(ThroughFrame(start, rebased), ThroughFrame(end, rebased)),
            "planet-space collision result survives render-origin translation");
    }

    // A long ray skips hardly any block by its bounds. Every shorter ray must find the same block or none.
    private static void RangeOnlyShortensTheRay()
    {
        var random = new Random(366);
        var scene = Scene([.. Enumerable.Range(0, 48).Select(i => Cube with
        {
            Id = (uint)i + 2, X = (short)(i % 7 * 2), Y = (short)(i / 7 % 3 * 3), Z = (short)(i / 21 * 2),
            Type = i % 2 == 0 ? ConstructionBlockType.Cube : ConstructionBlockType.Long,
        })]);
        var hits = 0;
        for (var i = 0; i < 20_000; i++)
        {
            var origin = Anchor.Frame.ToWorld(new(random.NextDouble() * 4.5 - .5, random.NextDouble() * 3 - .5, random.NextDouble() * 1.75 - .5));
            // Every fourth ray follows an axis, where its bounds have no width.
            var direction = i % 4 == 0 ? Anchor.Frame.YAxis : FlightVector.Unit(new(random.NextDouble() - .5, random.NextDouble() - .5, random.NextDouble() - .5));
            var range = random.NextDouble() * 4 + .01;
            var all = scene.Raycast(origin, direction, 1_000);
            var near = scene.Raycast(origin, direction, range);
            Verify(near == (all is { } hit && hit.Distance <= range ? all : null), "a ray lost its block");
            if (near is not null) hits++;
        }
        Verify(hits > 2_000, $"only {hits} rays met a block");
    }

    private static void CrossAnchorOverlap()
    {
        var scene = Scene(Cube);
        var tiltedAnchor = new ConstructionAnchor(3, 100, Anchor.YMillimeters, 0, ConstructionAnchor.CurrentFrameVersion);
        var overlapping = (Cube with { Id = 4, AnchorId = tiltedAnchor.Id }).Box(tiltedAnchor);
        Verify(overlapping.YAxis != Cube.Box(Anchor).YAxis, "both anchors have genuinely distinct radial bases");
        Verify(scene.Intersects(overlapping), "different anchors cannot duplicate physical volume");

        var adjacent = (Cube with { X = 1 }).Box(Anchor);
        Verify(!scene.Intersects(adjacent), "shared cell face is admissible");
        var clearAnchor = tiltedAnchor with { XMillimeters = 1_000 };
        var clear = (Cube with { Id = 4, AnchorId = clearAnchor.Id }).Box(clearAnchor);
        Verify(!scene.Intersects(clear), "distinct and disjoint radial anchors remain admissible");
    }

    private static void InventoryContainerClearance()
    {
        var scene = Scene(Cube);
        var occupied = InventoryDropSite.ContainerBody(Anchor.Frame.ToWorld(new(0.125, 0, 0.125)));
        var clear = InventoryDropSite.ContainerBody(Anchor.Frame.ToWorld(new(0.60, 0, 0.125)));
        Verify(scene.Intersects(occupied) && ConstructionCollision.Intersects(Cube.Box(Anchor), occupied),
            "the existing #75 container footprint rejects either placement order");
        Verify(!scene.Intersects(clear) && !ConstructionCollision.Intersects(Cube.Box(Anchor), clear),
            "an adjacent free location remains available to the safe-drop search");
    }

    // Bound to the ee1d8d0 callback/private-SweepBox crosschecked trace. The predecessor
    // exhausted 32 iterations on box 2; constants below retain the original binary64 inputs.
    private static void CapturedShallowWallSupport()
    {
        ConstructionBox[] boxes =
        [
            new(new(4149.866217600394,55.1596185526855,35.27204588319761),new(-0.008437529328813222,-0.00011189664703555956,0.9999643971552016),new(0.9998764744957678,0.013260140567896483,0.00843827127047958),new(-0.013260612683431781,0.9999120742101579,0.0),new(0.25,0.125,0.125)),
            new(new(4150.11302264552,55.16289162658484,35.649142099948435),new(-0.008437529328813222,-0.00011189664703555956,0.9999643971552016),new(0.9998764744957678,0.013260140567896483,0.00843827127047958),new(-0.013260612683431781,0.9999120742101579,0.0),new(0.125,0.125,0.125))
        ];
        var start=new VolumeCapsule(new(4150.241679239763,55.164605370247564,35.275214927272934),new(4151.441529917364,55.18055366778027,35.28541312627054),.25);
        var end=new VolumeCapsule(new(4150.221681728469,55.16433956528867,35.27504495729042),new(4151.421532406071,55.18028786282138,35.285243156288026),.25);
        var hit=QueryBox(boxes[1],start,end);
        Verify(hit.Status==VolumeQueryStatus.Contact && double.IsFinite(hit.Fraction) && hit.Fraction is >0 and <1,
            "captured shallow wall probe must answer Contact under the unchanged 32-iteration allowance");
        var stopped=new VolumeCapsule(Add(start.A,Scale(Subtract(end.A,start.A),hit.Fraction)),
            Add(start.B,Scale(Subtract(end.B,start.B),hit.Fraction)),start.Radius);
        foreach(var actualBox in boxes)
            RequireClear(QueryBox(actualBox,stopped,stopped),"captured prefix capsule remains clear of both actual boxes");
        // Separating withdrawal is a distinct miss control, never a substitute for the captured input.
        RequireClear(QueryBox(boxes[1],start,new(Add(start.A,Scale(boxes[1].XAxis,-.01)),
            Add(start.B,Scale(boxes[1].XAxis,-.01)),start.Radius)),"captured wall withdrawal remains clear");
    }

    // Support probes of a player who slid along the edge of a placed block. Without an answer the pose never
    // changes, so the player stayed held in every direction.
    private static void ShallowEdgeSupportAnswers()
    {
        var box = new ConstructionBox(new(4145.1297866031055, 66.9580180328989, 23.59928672519225),
            new(-0.005721820472267739, -9.277210154782334E-05, 0.9999836259478554),
            new(0.9998522113498015, 0.016211342409943947, 0.005722572514148493),
            new(-0.01621160785965639, 0.9998685832501214, 1.3552527156068805E-20), new(0.125, 0.125, 0.25));
        VolumeCapsule[] probe =
        [
            new(new(4145.321229322664, 66.75293527487148, 23.970935397346594),
                new(4146.521053709985, 66.77225628649815, 23.977873559984793), .25),
            new(new(4145.301232249542, 66.75261325801102, 23.970819761302625),
                new(4146.501056636863, 66.7719342696377, 23.977757923940825), .25),
        ];
        var hit = QueryBox(box, probe[0], probe[1]);
        Verify(hit.Status == VolumeQueryStatus.Contact && hit.Fraction is > .9 and < 1, "shallow edge probe must answer Contact");
        var stopped = new VolumeCapsule(Add(probe[0].A, Scale(Subtract(probe[1].A, probe[0].A), hit.Fraction)),
            Add(probe[0].B, Scale(Subtract(probe[1].B, probe[0].B), hit.Fraction)), .25);
        RequireClear(QueryBox(box, stopped, stopped), "pose at the edge contact");
    }

    private static void DifferentEndpointWallCrossing()
    {
        var start=Capsule(-.30,.03,.125,.08);
        var end=Capsule(.70,.03,.125,.08);
        end=end with { B=Add(end.B,new(0,.05,0)) };
        RequireContact(Scene(Cube).Sweep(start,end),VolumeQueryStatus.Contact,.22,new(-1,0,0),
            "unequal endpoint motions retain the earlier lower-cap wall crossing");
    }

    private static void PlaneCertificateRefusesUncertainCoordinatesAndSkewOverlap()
    {
        var far=new PlanetVector(1e12,1e12,1e12);
        var box=new ConstructionBox(far,new(1,0,0),new(0,1,0),new(0,0,1),new(1,1,1));
        var start=new VolumeCapsule(Add(far,new(1.1001,0,0)),Add(far,new(1.1001,.25,0)),.1);
        RequireClear(QueryBox(box,start,start),"large-coordinate control must begin outside the computed box");
        var end=start with { A=Add(start.A,new(-.01,0,0)),B=Add(start.B,new(-.01,0,0)) };
        Verify(!Certifies(box,start,end,new(1,0,0)),"large-coordinate rounding uncertainty must retain the original fallback");
        // A non-orthogonal physical box extends farther in Y than a local-AABB-only argument.
        var skew=new ConstructionBox(default,new(1,.1,0),new(0,1,0),new(0,0,1),new(1,1,1));
        var overlapping=new VolumeCapsule(new(.9,1.15,0),new(.9,1.15,.25),.1);
        RequireClear(QueryBox(skew,overlapping,overlapping),"skew control must be locally clear despite its physical overlap");
        Verify(!Certifies(skew,overlapping,overlapping with { A=new(.9,1.14,0),B=new(.9,1.14,.25) },new(0,1,0)),
            "a local metric cannot certify skipping a physical skew-box overlap");
    }

    private static void PlaneBoundsRejectNonFiniteAndOverflow()
    {
        var boundType=typeof(ConstructionCollision).GetNestedType("PlaneBound",BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Missing plane bound type.");
        object Bound(string operation,params object[] values)=>boundType.GetMethod(operation,BindingFlags.Static|BindingFlags.Public)!
            .Invoke(null,values) ?? throw new InvalidOperationException("Missing bound result.");
        void Refuses(string operation,params object[] values)
        {
            try { _=Bound(operation,values); }
            catch(TargetInvocationException error) when(error.InnerException is ArithmeticException) { return; }
            throw new InvalidOperationException($"{operation} must reject nonfinite/overflow bounds.");
        }
        foreach(var value in new[]{double.PositiveInfinity,double.NegativeInfinity,double.NaN})
        {
            Refuses("Down",value);
            Refuses("Up",value);
            Refuses("Point",value);
        }
        var huge=Bound("Point",double.MaxValue);
        var negativeHuge=Bound("Point",-double.MaxValue);
        Refuses("Add",huge,huge);
        Refuses("Sub",negativeHuge,huge);
        Refuses("Mul",huge,Bound("Point",2d));
        Refuses("Up",double.MaxValue);
        Refuses("Down",-double.MaxValue);
        Verify(double.IsFinite((double)Bound("Down",double.MaxValue)) &&
            double.IsFinite((double)Bound("Up",-double.MaxValue)),"inward finite neighbours remain available");
        Verify((double)Bound("Down",0d)==-double.Epsilon && (double)Bound("Up",0d)==double.Epsilon,
            "zero bounds include the adjacent subnormal values");
        Verify((double)Bound("Down",double.Epsilon)==0 && (double)Bound("Up",-double.Epsilon)==0 &&
            (double)Bound("Up",double.Epsilon)==2*double.Epsilon &&
            (double)Bound("Down",-double.Epsilon)==-2*double.Epsilon,"subnormal boundary steps remain outward");
        var zeroError=(double)Bound("RoundError",Bound("Point",0d));
        Verify(double.IsFinite(zeroError) && zeroError>=double.Epsilon,"RN envelope retains subnormal spacing");
    }

    private static VolumeSweepResult QueryBox(ConstructionBox box,VolumeCapsule start,VolumeCapsule end) =>
        (VolumeSweepResult)(typeof(ConstructionCollision).GetMethod("SweepBox",BindingFlags.Static|BindingFlags.NonPublic)!
            .Invoke(null,[box,start,end]) ?? throw new InvalidOperationException("Missing private caster result."));

    private static bool Certifies(ConstructionBox box,VolumeCapsule start,VolumeCapsule end,PlanetVector normal)
    {
        object[] arguments=[box,start,end,normal,0d,.000001d,0d];
        return (bool)(typeof(ConstructionCollision).GetMethod("TryPlaneAdvance",BindingFlags.Static|BindingFlags.NonPublic)!
            .Invoke(null,arguments) ?? throw new InvalidOperationException("Missing plane certificate."));
    }

    private static ConstructionCollision Scene(params ConstructionBlock[] blocks) =>
        new(new ConstructionState(1, blocks[^1].Id + 1, [Anchor], [.. blocks]));

    private static VolumeCapsule Capsule(double x, double y, double z, double radius) =>
        new(Anchor.Frame.ToWorld(new(x, y, z)), Anchor.Frame.ToWorld(new(x, y + 0.25, z)), radius);

    private static VolumeCapsule ThroughFrame(VolumeCapsule capsule, PlanetLocalFrame frame) =>
        new(frame.ToPlanetDouble(frame.ToLocalDouble(capsule.A)),
            frame.ToPlanetDouble(frame.ToLocalDouble(capsule.B)), capsule.Radius);

    private static void RequireClear(VolumeSweepResult result, string because) =>
        Verify(result.Status == VolumeQueryStatus.Clear && result.Fraction == 1,
            $"{because} · expected Clear at 1, got {result.Status} at {result.Fraction:G17}");

    private static void RequireContact(VolumeSweepResult result, VolumeQueryStatus expected, double fraction,
        PlanetVector normal, string because)
    {
        Verify(result.Status == expected, $"{because} · expected {expected}, got {result.Status}");
        Near(result.Fraction, fraction, because);
        Near(result.Normal, normal, because);
    }

    private static void Near(PlanetVector observed, PlanetVector expected, string reason)
    {
        Near(observed.X, expected.X, reason);
        Near(observed.Y, expected.Y, reason);
        Near(observed.Z, expected.Z, reason);
    }

    private static void Near(double observed, double expected, string reason) =>
        Verify(Math.Abs(observed - expected) <= Epsilon, $"{reason} · expected {expected:G17}, got {observed:G17}");

    private static void Verify(bool success, string reason)
    {
        if (!success)
            throw new InvalidOperationException(reason);
    }
}
