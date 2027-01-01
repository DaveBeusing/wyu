using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed class ConstructionCollision
{
    private const double Tolerance = 0.0000001;
    private const int SweepIterations = 32;
    private readonly Entry[] _entries;

    /// <param name="others">Parts of other buildings, such as old outposts, with numbers that no block has.</param>
    internal ConstructionCollision(ConstructionState state, IEnumerable<(uint Id, ConstructionBox Box)>? others = null)
    {
        Query = Sweep;
        var boxes = state.BuildBoxes();
        var entries = new List<Entry>(boxes.Length);
        for (var i = 0; i < boxes.Length; i++)
            entries.Add(new(state.Blocks[i].Id, boxes[i], Bounds(boxes[i])));
        foreach (var (id, box) in others ?? [])
            entries.Add(new(id, box, Bounds(box)));
        _entries = [.. entries];
    }

    internal Func<VolumeCapsule, VolumeCapsule, VolumeSweepResult> Query { get; }

    internal static VolumeCapsule Body(PlanetWalkState player)
    {
        var up = Unit(player.Position);
        var radius = PlanetSurfaceWalker.BodyRadius;
        return new(Add(player.Position, Scale(up, radius)),
            Add(player.Position, Scale(up, PlanetSurfaceWalker.BodyHeight - radius)), radius);
    }

    internal static bool Intersects(ConstructionBox box, VolumeCapsule player) =>
        Distance(box, player.A, player.B, out _) < player.Radius - Tolerance;

    internal bool Intersects(VolumeCapsule body) =>
        Sweep(body, body).Status == VolumeQueryStatus.InitialOverlap;

    internal bool Intersects(ConstructionBox box)
    {
        var bounds = Bounds(box);
        foreach (var entry in _entries)
            if (Intersects(entry.Bounds, bounds) && box.Intersects(entry.Box))
                return true;
        return false;
    }

    internal VolumeSweepResult Sweep(VolumeCapsule start, VolumeCapsule end)
    {
        var travel = Union(Union(Point(start.A), Point(start.B)), Union(Point(end.A), Point(end.B)));
        var extent = new PlanetVector(start.Radius, start.Radius, start.Radius);
        travel = (Subtract(travel.Low, extent), Add(travel.High, extent));
        var first = Result(VolumeQueryStatus.Clear, 1);
        foreach (var entry in _entries)
        {
            if (!Intersects(travel, entry.Bounds))
                continue;
            var result = SweepBox(entry.Box, start, end);
            if (result.Status is not (VolumeQueryStatus.Clear or VolumeQueryStatus.Contact))
                return result;
            if (result.Status == VolumeQueryStatus.Contact &&
                (first.Status == VolumeQueryStatus.Clear || result.Fraction < first.Fraction))
                first = result;
        }
        return first;
    }

    /// <summary>Whether no block covers the straight line, apart from the two blocks at its ends.</summary>
    internal bool IsFree(PlanetVector start, PlanetVector end, uint first, uint second)
    {
        foreach (var entry in _entries)
        {
            if (entry.Id == first || entry.Id == second)
                continue;
            var box = entry.Box;
            var a = Local(box, start);
            var way = Subtract(end, start);
            var d = new PlanetVector(Dot(way, box.XAxis), Dot(way, box.YAxis), Dot(way, box.ZAxis));
            var (t, limit, normal) = (0d, 1d, default(PlanetVector));
            // A line along the face of a block is free.
            const double face = 0.001;
            if (Slab(a.X, d.X, box.HalfExtent.X - face, box.XAxis, ref t, ref limit, ref normal) &&
                Slab(a.Y, d.Y, box.HalfExtent.Y - face, box.YAxis, ref t, ref limit, ref normal) &&
                Slab(a.Z, d.Z, box.HalfExtent.Z - face, box.ZAxis, ref t, ref limit, ref normal))
                return false;
        }
        return true;
    }

    internal Hit? Raycast(PlanetVector origin, PlanetVector direction, double range)
    {
        Hit? nearest = null;
        // The bounds only skip blocks that the ray cannot touch. The margin covers their rounding.
        var margin = new PlanetVector(1e-6, 1e-6, 1e-6);
        var path = Union(Point(origin), Point(Add(origin, Scale(direction, range))));
        path = (Subtract(path.Low, margin), Add(path.High, margin));
        foreach (var entry in _entries)
        {
            if (!Intersects(path, entry.Bounds))
                continue;
            var box = entry.Box;
            var a = Local(box, origin);
            var d = new PlanetVector(Dot(direction, box.XAxis), Dot(direction, box.YAxis), Dot(direction, box.ZAxis));
            var t = 0d;
            var end = range;
            var normal = default(PlanetVector);
            if (!Slab(a.X, d.X, box.HalfExtent.X, box.XAxis, ref t, ref end, ref normal) ||
                !Slab(a.Y, d.Y, box.HalfExtent.Y, box.YAxis, ref t, ref end, ref normal) ||
                !Slab(a.Z, d.Z, box.HalfExtent.Z, box.ZAxis, ref t, ref end, ref normal) ||
                t <= 0 || nearest is { } prior && prior.Distance <= t)
                continue;
            nearest = new(entry.Id, t, Add(origin, Scale(direction, t)), normal);
        }
        return nearest;
    }

    internal static VolumeQueryStatus ProbeTerrain(VolumeStreamingLease terrain, ConstructionBox box)
    {
        var sphere = new VolumeCapsule(box.Center, box.Center, Length(box.HalfExtent));
        var probe = terrain.Sweep(sphere, default);
        if (probe.Status is not (VolumeQueryStatus.Contact or VolumeQueryStatus.InitialOverlap))
            return probe.Status;

        // A small sphere inside the box also catches a block wholly enclosed by solid terrain.
        var centre = terrain.Sweep(sphere with { Radius = 0.001 }, default);
        if (centre.Status != VolumeQueryStatus.Clear)
            return centre.Status;

        var bounds = Bounds(box);
        var depth = 0;
        foreach (var mesh in terrain.Meshes)
        {
            var step = mesh.Descriptor.CellSizeMeters;
            var origin = new PlanetVector(mesh.Origin.X * step, mesh.Origin.Y * step, mesh.Origin.Z * step);
            var margin = new PlanetVector(2 * step, 2 * step, 2 * step);
            var size = new PlanetVector(64 * step, 64 * step, 64 * step);
            if (!Intersects(bounds, (Subtract(origin, margin), Add(Add(origin, size), margin))))
                continue;
            foreach (var triangle in mesh.Triangles)
            {
                if (++depth > VolumeQueryLimits.Default.TriangleTests)
                    return VolumeQueryStatus.BudgetExceeded;
                var a = Local(box, Vertex(triangle.A));
                var b = Local(box, Vertex(triangle.B));
                var c = Local(box, Vertex(triangle.C));
                if (TriangleOverlaps(a, b, c, box.HalfExtent))
                    return VolumeQueryStatus.Contact;
            }

            PlanetVector Vertex(VolumeVertex v) => Add(origin,
                new(v.Position.X * step, v.Position.Y * step, v.Position.Z * step));
        }
        return VolumeQueryStatus.Clear;
    }

    internal static ConstructionBox TerrainEditBox(LatticeCoordinate center, double metres)
    {
        // The 3x3x3 brush's vertices can affect the cells incident to its outer vertices.
        var half = 2 * metres;
        return new(new(center.X * metres, center.Y * metres, center.Z * metres),
            new(1, 0, 0), new(0, 1, 0), new(0, 0, 1), new(half, half, half));
    }

    internal static VolumeSweepResult SweepBox(ConstructionBox box, VolumeCapsule start, VolumeCapsule end)
    {
        if (OutsideFace(box.XAxis, box.HalfExtent.X) || OutsideFace(box.YAxis, box.HalfExtent.Y) ||
            OutsideFace(box.ZAxis, box.HalfExtent.Z))
            return Result(VolumeQueryStatus.Clear, 1);
        var da = Subtract(end.A, start.A);
        var db = Subtract(end.B, start.B);
        var speed = Math.Max(Length(da), Length(db));
        var time = 0d;
        for (var iteration = 0; iteration < SweepIterations; iteration++)
        {
            var distance = Distance(box, Add(start.A, Scale(da, time)), Add(start.B, Scale(db, time)), out var normal);
            var separation = distance - start.Radius;
            if (time == 0 && separation < -Tolerance)
                return Result(VolumeQueryStatus.InitialOverlap, 0, normal);
            if (speed <= Tolerance || Length(normal) == 0)
                return Result(VolumeQueryStatus.Clear, 1);

            // A plane separating the box from both end capsules separates their whole linear sweep.
            var boxSupport = box.HalfExtent.X * Math.Abs(Dot(box.XAxis, normal)) +
                box.HalfExtent.Y * Math.Abs(Dot(box.YAxis, normal)) + box.HalfExtent.Z * Math.Abs(Dot(box.ZAxis, normal));
            var endSeparation = Math.Min(Dot(Subtract(end.A, box.Center), normal), Dot(Subtract(end.B, box.Center), normal)) - boxSupport;
            if (endSeparation >= start.Radius - Tolerance && separation >= -Tolerance)
                return Result(VolumeQueryStatus.Clear, 1);
            if (separation <= Tolerance)
                return Result(VolumeQueryStatus.Contact, time, normal);
            var nextTime = time + (separation - Tolerance / 2) / speed;
            if (iteration > 0 && TryPlaneAdvance(box, start, end, normal, time, nextTime, out var certifiedTime))
                nextTime = certifiedTime;
            time = nextTime;
            if (time > 1)
                return Result(VolumeQueryStatus.Clear, 1);
        }
        return Result(VolumeQueryStatus.BudgetExceeded, 0);

        bool OutsideFace(PlanetVector axis, double extent)
        {
            var a = Dot(Subtract(start.A, box.Center), axis);
            var b = Dot(Subtract(start.B, box.Center), axis);
            var c = Dot(Subtract(end.A, box.Center), axis);
            var d = Dot(Subtract(end.B, box.Center), axis);
            var margin = extent + start.Radius - Tolerance;
            return Math.Min(Math.Min(a, b), Math.Min(c, d)) >= margin ||
                Math.Max(Math.Max(a, b), Math.Max(c, d)) <= -margin;
        }
    }

    // Independent geometric skip proof. Every step after the first may use it: at a shallow angle past an edge
    // the ordinary step shrinks with the separation and would not arrive in time. No computed Distance value is evidence here.
    // Interval operations enclose real arithmetic at EVERY operation; any overflow/uncertainty refuses.
    // RN error <= one largest spacing in the bounded result range, including subnormal operations.
    // True endpoint velocity is E-S; WorldError also encloses the rounded stored delta, multiply and add.
    // LocalError encloses Subtract then the three multiplies/two adds of FlightVector.Dot uniformly
    // for the WHOLE [0,1] path. No assumption about orthogonality or feature/Distance branch identity.
    private static bool TryPlaneAdvance(ConstructionBox box, VolumeCapsule start, VolumeCapsule end,
        PlanetVector direction, double time, double ordinaryTime, out double nextTime)
    {
        nextTime = ordinaryTime;
        try
        {
            if (!(start.Radius > 0) || start.Radius != end.Radius ||
                box.HalfExtent.X < 0 || box.HalfExtent.Y < 0 || box.HalfExtent.Z < 0) return false;
            var nl = new PlanetVector(Dot(box.XAxis,direction),Dot(box.YAxis,direction),Dot(box.ZAxis,direction));
            var n = PlaneVector.Point(nl);
            var nw = PlaneVector.Add(PlaneVector.Scale(PlaneVector.Point(box.XAxis),PlaneBound.Point(nl.X)),
                PlaneVector.Add(PlaneVector.Scale(PlaneVector.Point(box.YAxis),PlaneBound.Point(nl.Y)),
                    PlaneVector.Scale(PlaneVector.Point(box.ZAxis),PlaneBound.Point(nl.Z))));
            var norm = Math.Max(n.NormUpper(),nw.NormUpper());
            if (!(norm > 0)) return false;
            var localSupport = PlaneBound.Add(PlaneBound.Mul(PlaneBound.Point(box.HalfExtent.X),PlaneBound.Abs(n.X)),
                PlaneBound.Add(PlaneBound.Mul(PlaneBound.Point(box.HalfExtent.Y),PlaneBound.Abs(n.Y)),
                    PlaneBound.Mul(PlaneBound.Point(box.HalfExtent.Z),PlaneBound.Abs(n.Z))));
            var physicalSupport = PlaneBound.Add(PlaneBound.Mul(PlaneBound.Point(box.HalfExtent.X),PlaneBound.Abs(PlaneVector.Point(box.XAxis).Dot(nw))),
                PlaneBound.Add(PlaneBound.Mul(PlaneBound.Point(box.HalfExtent.Y),PlaneBound.Abs(PlaneVector.Point(box.YAxis).Dot(nw))),
                    PlaneBound.Mul(PlaneBound.Point(box.HalfExtent.Z),PlaneBound.Abs(PlaneVector.Point(box.ZAxis).Dot(nw)))));
            var support = Math.Max(localSupport.Hi,physicalSupport.Hi);
            var a = Endpoint(start.A,end.A); var b = Endpoint(start.B,end.B);
            var radius = PlaneBound.Mul(PlaneBound.Point(start.Radius),PlaneBound.Point(norm));
            var gap = PlaneBound.Sub(PlaneBound.Sub(new(Math.Min(a.Gap.Lo,b.Gap.Lo),Math.Min(a.Gap.Hi,b.Gap.Hi)),
                PlaneBound.Point(support)),radius);
            var closing = Math.Max(0,Math.Max(-a.Velocity.Lo,-b.Velocity.Lo));
            var target = PlaneBound.Mul(PlaneBound.Mul(PlaneBound.Point(Tolerance),PlaneBound.Point(.5)),PlaneBound.Point(norm));
            var numerator = PlaneBound.Sub(gap,target);
            if (!(numerator.Lo > 0) || !(closing > 0)) return false;
            var advance = PlaneBound.Down(numerator.Lo/closing);
            // Downward addition and clamping cannot extend the certified prefix.
            var candidate = Math.Min(1,PlaneBound.Down(time+advance));
            if (!(candidate > time) || !(candidate > ordinaryTime)) return false;
            nextTime = candidate;
            return true;

            (PlaneBound Gap,PlaneBound Velocity) Endpoint(PlanetVector from,PlanetVector to)
            {
                var velocity = PlaneVector.Sub(PlaneVector.Point(to),PlaneVector.Point(from));
                var worldError = new PlanetVector(WorldError(from.X,to.X),WorldError(from.Y,to.Y),WorldError(from.Z,to.Z));
                var localError = new PlanetVector(LocalError(box.XAxis),LocalError(box.YAxis),LocalError(box.ZAxis));
                var physicalError = nw.AbsDotUpper(worldError);
                var computedLocalError = n.AbsDotUpper(localError);
                var error = Math.Max(physicalError,computedLocalError);
                var projection = PlaneBound.Add(PlaneVector.Sub(PlaneVector.Point(from),PlaneVector.Point(box.Center)).Dot(nw),
                    PlaneBound.Mul(velocity.Dot(nw),PlaneBound.Point(time)));
                return (PlaneBound.Sub(projection,PlaneBound.Point(error)),velocity.Dot(nw));

                double LocalError(PlanetVector axis)
                {
                    var range = PlaneVector.Add(PlaneVector.Point(from),PlaneVector.Scale(velocity,new(0,1)));
                    var relative = PlaneVector.Sub(range,PlaneVector.Point(box.Center));
                    var ex = PlaneBound.Add(PlaneBound.Point(worldError.X),PlaneBound.Point(PlaneBound.RoundError(Expand(relative.X,worldError.X)))).Hi;
                    var ey = PlaneBound.Add(PlaneBound.Point(worldError.Y),PlaneBound.Point(PlaneBound.RoundError(Expand(relative.Y,worldError.Y)))).Hi;
                    var ez = PlaneBound.Add(PlaneBound.Point(worldError.Z),PlaneBound.Point(PlaneBound.RoundError(Expand(relative.Z,worldError.Z)))).Hi;
                    var x = PlaneBound.Mul(Expand(relative.X,ex),PlaneBound.Point(axis.X));
                    var y = PlaneBound.Mul(Expand(relative.Y,ey),PlaneBound.Point(axis.Y));
                    var z = PlaneBound.Mul(Expand(relative.Z,ez),PlaneBound.Point(axis.Z));
                    var rx = PlaneBound.RoundError(x);var ry = PlaneBound.RoundError(y);var rz = PlaneBound.RoundError(z);
                    // Sum-of-absolute-terms bounds ANY two-add association and fused subsets,
                    // without relying on a compiler/JIT promise about multiply-add contraction.
                    var sumAbs = PlaneBound.Add(PlaneBound.Add(PlaneBound.Abs(Expand(x,rx)),PlaneBound.Abs(Expand(y,ry))),
                        PlaneBound.Abs(Expand(z,rz))).Hi;
                    var rxy = PlaneBound.RoundError(new(0,sumAbs));
                    var rxyz = PlaneBound.RoundError(new(0,PlaneBound.Add(PlaneBound.Point(sumAbs),PlaneBound.Point(rxy)).Hi));
                    var inputError = PlaneVector.Point(axis).AbsDotUpper(new(ex,ey,ez));
                    return PlaneBound.Add(PlaneBound.Point(inputError),PlaneBound.Add(PlaneBound.Point(rx),
                        PlaneBound.Add(PlaneBound.Point(ry),PlaneBound.Add(PlaneBound.Point(rz),
                            PlaneBound.Add(PlaneBound.Point(rxy),PlaneBound.Point(rxyz)))))).Hi;
                }
            }
        }
        catch (ArithmeticException) { return false; }

        static PlaneBound Expand(PlaneBound value,double error) => PlaneBound.Add(value,new(-error,error));
        static double WorldError(double from,double to)
        {
            var delta = to-from;
            var trueDelta = PlaneBound.Sub(PlaneBound.Point(to),PlaneBound.Point(from));
            var deltaError = PlaneBound.Abs(PlaneBound.Sub(trueDelta,PlaneBound.Point(delta))).Hi;
            var product = PlaneBound.Mul(PlaneBound.Point(delta),new(0,1));
            var productError = PlaneBound.RoundError(product);
            var sum = PlaneBound.Add(PlaneBound.Point(from),Expand(product,productError));
            return PlaneBound.Add(PlaneBound.Point(deltaError),PlaneBound.Add(PlaneBound.Point(productError),
                PlaneBound.Point(PlaneBound.RoundError(sum)))).Hi;
        }
    }

    private readonly record struct PlaneVector(PlaneBound X,PlaneBound Y,PlaneBound Z)
    {
        public static PlaneVector Point(PlanetVector p)=>new(PlaneBound.Point(p.X),PlaneBound.Point(p.Y),PlaneBound.Point(p.Z));
        public static PlaneVector Add(PlaneVector a,PlaneVector b)=>new(PlaneBound.Add(a.X,b.X),PlaneBound.Add(a.Y,b.Y),PlaneBound.Add(a.Z,b.Z));
        public static PlaneVector Sub(PlaneVector a,PlaneVector b)=>new(PlaneBound.Sub(a.X,b.X),PlaneBound.Sub(a.Y,b.Y),PlaneBound.Sub(a.Z,b.Z));
        public static PlaneVector Scale(PlaneVector a,PlaneBound b)=>new(PlaneBound.Mul(a.X,b),PlaneBound.Mul(a.Y,b),PlaneBound.Mul(a.Z,b));
        public PlaneBound Dot(PlaneVector b)=>PlaneBound.Add(PlaneBound.Add(PlaneBound.Mul(X,b.X),PlaneBound.Mul(Y,b.Y)),PlaneBound.Mul(Z,b.Z));
        public double AbsDotUpper(PlanetVector e)=>PlaneBound.Add(PlaneBound.Add(PlaneBound.Mul(PlaneBound.Abs(X),PlaneBound.Point(e.X)),
            PlaneBound.Mul(PlaneBound.Abs(Y),PlaneBound.Point(e.Y))),PlaneBound.Mul(PlaneBound.Abs(Z),PlaneBound.Point(e.Z))).Hi;
        public double NormUpper()=>PlaneBound.Up(Math.Sqrt(Math.Max(0,PlaneBound.Add(PlaneBound.Add(PlaneBound.Mul(X,X),PlaneBound.Mul(Y,Y)),PlaneBound.Mul(Z,Z)).Hi)));
    }

    private readonly record struct PlaneBound
    {
        public double Lo { get; }
        public double Hi { get; }
        public PlaneBound(double lo,double hi)
        {
            if(!double.IsFinite(lo)||!double.IsFinite(hi)||lo>hi)throw new ArithmeticException("Unproved plane interval.");
            Lo=lo;Hi=hi;
        }
        public static PlaneBound Point(double x)=>new(x,x);
        public static double Down(double x)=>Checked(Math.BitDecrement(Checked(x)));
        public static double Up(double x)=>Checked(Math.BitIncrement(Checked(x)));
        private static double Checked(double x)=>double.IsFinite(x)?x:throw new ArithmeticException("Unbounded plane operation.");
        public static PlaneBound Add(PlaneBound a,PlaneBound b)=>new(Down(a.Lo+b.Lo),Up(a.Hi+b.Hi));
        public static PlaneBound Sub(PlaneBound a,PlaneBound b)=>new(Down(a.Lo-b.Hi),Up(a.Hi-b.Lo));
        public static PlaneBound Mul(PlaneBound a,PlaneBound b)
        {
            var x=a.Lo*b.Lo;var y=a.Lo*b.Hi;var z=a.Hi*b.Lo;var w=a.Hi*b.Hi;
            return new(Down(Math.Min(Math.Min(x,y),Math.Min(z,w))),Up(Math.Max(Math.Max(x,y),Math.Max(z,w))));
        }
        public static PlaneBound Abs(PlaneBound a)=>new(a.Lo<=0&&a.Hi>=0?0:Math.Min(Math.Abs(a.Lo),Math.Abs(a.Hi)),Math.Max(Math.Abs(a.Lo),Math.Abs(a.Hi)));
        public static double RoundError(PlaneBound a)
        {
            var max=Abs(a).Hi;
            return Up(Up(max)-max);
        }
    }

    // Squared segment-to-AABB distance is quadratic between the six box-plane crossings.
    private static double Distance(ConstructionBox box, PlanetVector start, PlanetVector end, out PlanetVector normal)
    {
        var a = Local(box, start);
        var d = Subtract(Local(box, end), a);
        var half = box.HalfExtent;
        Span<double> breaks = stackalloc double[8];
        breaks[0] = 0;
        breaks[1] = 1;
        var n = 2;
        Crossings(a.X, d.X, half.X, breaks, ref n);
        Crossings(a.Y, d.Y, half.Y, breaks, ref n);
        Crossings(a.Z, d.Z, half.Z, breaks, ref n);
        breaks[..n].Sort();
        var closest = default(PlanetVector);
        var best = double.PositiveInfinity;
        for (var i = 1; i < n; i++)
        {
            var lo = breaks[i - 1];
            var hi = breaks[i];
            var mid = (lo + hi) / 2;
            double numerator = 0, denominator = 0;
            Quadratic(a.X, d.X, half.X, mid, ref numerator, ref denominator);
            Quadratic(a.Y, d.Y, half.Y, mid, ref numerator, ref denominator);
            Quadratic(a.Z, d.Z, half.Z, mid, ref numerator, ref denominator);
            var t = denominator > 0 ? Math.Clamp(-numerator / denominator, lo, hi) : mid;
            var p = Add(a, Scale(d, t));
            var q = new PlanetVector(Math.Clamp(p.X, -half.X, half.X), Math.Clamp(p.Y, -half.Y, half.Y),
                Math.Clamp(p.Z, -half.Z, half.Z));
            var diff = Subtract(p, q);
            var dsq = Dot(diff, diff);
            if (dsq >= best)
                continue;
            best = dsq;
            closest = diff;
        }
        var distance = Math.Sqrt(best);
        normal = distance <= Tolerance ? default : Scale(Add(Scale(box.XAxis, closest.X),
            Add(Scale(box.YAxis, closest.Y), Scale(box.ZAxis, closest.Z))), 1 / distance);
        return distance;
    }

    private static void Crossings(double a, double d, double half, Span<double> cuts, ref int n)
    {
        if (d == 0)
            return;
        var t = (-half - a) / d;
        if (t is > 0 and < 1) cuts[n++] = t;
        t = (half - a) / d;
        if (t is > 0 and < 1) cuts[n++] = t;
    }

    private static void Quadratic(double a, double d, double half, double mid, ref double linear, ref double quadratic)
    {
        var p = a + d * mid;
        if (Math.Abs(p) <= half)
            return;
        linear += d * (a - Math.CopySign(half, p));
        quadratic += d * d;
    }

    private static bool TriangleOverlaps(PlanetVector a, PlanetVector b, PlanetVector c, PlanetVector half)
    {
        half = Subtract(half, new(Tolerance, Tolerance, Tolerance));
        var ab = Subtract(b, a);
        var bc = Subtract(c, b);
        var ca = Subtract(a, c);
        return Overlaps(new(1, 0, 0)) && Overlaps(new(0, 1, 0)) && Overlaps(new(0, 0, 1)) &&
            Overlaps(Cross(ab, bc)) && Edge(ab) && Edge(bc) && Edge(ca);

        bool Edge(PlanetVector edge) => Overlaps(new(0, -edge.Z, edge.Y)) &&
            Overlaps(new(edge.Z, 0, -edge.X)) && Overlaps(new(-edge.Y, edge.X, 0));

        bool Overlaps(PlanetVector axis)
        {
            if (Dot(axis, axis) < Tolerance * Tolerance)
                return true;
            var p = Dot(axis, a);
            var q = Dot(axis, b);
            var r = Dot(axis, c);
            var radius = Math.Abs(axis.X) * half.X + Math.Abs(axis.Y) * half.Y + Math.Abs(axis.Z) * half.Z;
            return Math.Min(p, Math.Min(q, r)) < radius && Math.Max(p, Math.Max(q, r)) > -radius;
        }
    }

    private static PlanetVector Cross(PlanetVector a, PlanetVector b) => new(a.Y * b.Z - a.Z * b.Y,
        a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    private static bool Slab(double origin, double direction, double half, PlanetVector axis,
        ref double start, ref double end, ref PlanetVector normal)
    {
        if (Math.Abs(direction) <= Tolerance)
            return Math.Abs(origin) <= half;
        var a = (-half - origin) / direction;
        var b = (half - origin) / direction;
        var entry = Math.Min(a, b);
        if (entry > start)
        {
            start = entry;
            normal = Scale(axis, a <= b ? -1 : 1);
        }
        end = Math.Min(end, Math.Max(a, b));
        return start <= end;
    }

    private static PlanetVector Local(ConstructionBox box, PlanetVector point)
    {
        var delta = Subtract(point, box.Center);
        return new(Dot(delta, box.XAxis), Dot(delta, box.YAxis), Dot(delta, box.ZAxis));
    }

    private static (PlanetVector Low, PlanetVector High) Bounds(ConstructionBox box)
    {
        static PlanetVector Abs(PlanetVector p) => new(Math.Abs(p.X), Math.Abs(p.Y), Math.Abs(p.Z));
        var r = Add(Scale(Abs(box.XAxis), box.HalfExtent.X), Add(Scale(Abs(box.YAxis), box.HalfExtent.Y),
            Scale(Abs(box.ZAxis), box.HalfExtent.Z)));
        return (Subtract(box.Center, r), Add(box.Center, r));
    }

    private static (PlanetVector Low, PlanetVector High) Point(PlanetVector p) => (p, p);

    private static (PlanetVector Low, PlanetVector High) Union((PlanetVector Low, PlanetVector High) a,
        (PlanetVector Low, PlanetVector High) b) =>
        (new(Math.Min(a.Low.X, b.Low.X), Math.Min(a.Low.Y, b.Low.Y), Math.Min(a.Low.Z, b.Low.Z)),
            new(Math.Max(a.High.X, b.High.X), Math.Max(a.High.Y, b.High.Y), Math.Max(a.High.Z, b.High.Z)));

    private static bool Intersects((PlanetVector Low, PlanetVector High) a, (PlanetVector Low, PlanetVector High) b) =>
        a.Low.X <= b.High.X && a.High.X >= b.Low.X && a.Low.Y <= b.High.Y && a.High.Y >= b.Low.Y &&
        a.Low.Z <= b.High.Z && a.High.Z >= b.Low.Z;

    private static VolumeSweepResult Result(VolumeQueryStatus status, double fraction, PlanetVector normal = default) =>
        new(status, fraction, normal, default, 0);

    internal readonly record struct Hit(uint BlockId, double Distance, PlanetVector Point, PlanetVector Normal);
    private readonly record struct Entry(uint Id, ConstructionBox Box, (PlanetVector Low, PlanetVector High) Bounds);
}
