using System.Numerics;
using Groundwork.Rendering;

namespace WorldsYetUnseen.Client;

internal enum NativeOrbitOracleVerdict { Safe, NotConservativelyRejected, Unknown }

internal readonly record struct NativeOrbitOracleResult(NativeOrbitOracleVerdict Verdict, string Reason,
    int TrianglesExamined);

// This checks actual source triangles, not the native bounds predicates. A mismatch means
// that the declared rejection is not conservatively established, not that a physical pixel
// was displayed: another opaque surface could still hide the triangle.
internal static class NativeOrbitFalseRejectionOracle
{
    private const double RelativeTolerance = 0.000008;
    private const int MaximumClippedVertices = 12;

    internal static NativeOrbitOracleResult CheckFrustum(RenderMeshInstance mesh,
        in Matrix4x4 actualWorldViewProjection)
    {
        if (!Valid(mesh) || !Finite(actualWorldViewProjection))
            return Result(NativeOrbitOracleVerdict.Unknown, "InvalidGeometryOrMatrix", 0);
        var indices = mesh.Mesh.Indices;
        var positions = mesh.Mesh.Positions;
        var uncertain = false;
        var checkedTriangles = 0;
        Span<ClipPoint> first = stackalloc ClipPoint[MaximumClippedVertices];
        Span<ClipPoint> second = stackalloc ClipPoint[MaximumClippedVertices];
        for (var index = 0; index < indices.Length; index += 3)
        {
            checkedTriangles++;
            if (!TryTransform(positions[(int)indices[index]], mesh.Translation, actualWorldViewProjection, out first[0]) ||
                !TryTransform(positions[(int)indices[index + 1]], mesh.Translation, actualWorldViewProjection, out first[1]) ||
                !TryTransform(positions[(int)indices[index + 2]], mesh.Translation, actualWorldViewProjection, out first[2]))
                return Result(NativeOrbitOracleVerdict.Unknown, "UnboundedClipTransform", checkedTriangles);
            var verdict = Clip(first, second);
            if (verdict == NativeOrbitOracleVerdict.NotConservativelyRejected)
                return Result(verdict, "TriangleIntersectsFrustum", checkedTriangles);
            uncertain |= verdict == NativeOrbitOracleVerdict.Unknown;
        }
        return Result(uncertain ? NativeOrbitOracleVerdict.Unknown : NativeOrbitOracleVerdict.Safe,
            uncertain ? "ClipBoundaryOrDegenerateTriangle" : "AllTrianglesOutsideFrustum", checkedTriangles);
    }

    internal static NativeOrbitOracleResult CheckHorizon(RenderMeshInstance mesh, Vector3 actualEye,
        double certifiedCoreRadius, double minimumNearRayDistance = 0) =>
        CheckHorizon(mesh, actualEye, Vector3.Zero, certifiedCoreRadius, minimumNearRayDistance);

    // Explicit center is useful when a fixture translates the entire coordinate system.
    // Native identity-world orbital records use the planet-centered overload above.
    internal static NativeOrbitOracleResult CheckHorizon(RenderMeshInstance mesh, Vector3 actualEye,
        Vector3 planetCenter, double certifiedCoreRadius, double minimumNearRayDistance = 0)
    {
        if (!Valid(mesh) || !Finite(actualEye) || !Finite(planetCenter) ||
            !double.IsFinite(certifiedCoreRadius) || certifiedCoreRadius <= 0 ||
            !double.IsFinite(minimumNearRayDistance) || minimumNearRayDistance < 0)
            return Result(NativeOrbitOracleVerdict.Unknown, "MissingOrInvalidCoreAuthority", 0);
        var center = Point.From(planetCenter);
        var eye = Point.From(actualEye) - center;
        var eyeDistance = Math.Sqrt(eye.LengthSquared);
        var tolerance = RelativeTolerance * Math.Max(1, Math.Max(eyeDistance, certifiedCoreRadius));
        if (eyeDistance <= certifiedCoreRadius + tolerance)
            return Result(NativeOrbitOracleVerdict.Unknown, "EyeInsideOrOnCore", 0);
        var radiusSquared = certifiedCoreRadius * certifiedCoreRadius;
        var indices = mesh.Mesh.Indices;
        var positions = mesh.Mesh.Positions;
        var uncertain = false;
        var checkedTriangles = 0;
        for (var index = 0; index < indices.Length; index += 3)
        {
            checkedTriangles++;
            var a = Point.From(positions[(int)indices[index]] + mesh.Translation) - center;
            var b = Point.From(positions[(int)indices[index + 1]] + mesh.Translation) - center;
            var c = Point.From(positions[(int)indices[index + 2]] + mesh.Translation) - center;
            if (!a.IsFinite || !b.IsFinite || !c.IsFinite)
                return Result(NativeOrbitOracleVerdict.Unknown, "InvalidTranslatedPosition", checkedTriangles);
            var va = VertexBehindCore(a, eye, radiusSquared, tolerance, minimumNearRayDistance);
            var vb = VertexBehindCore(b, eye, radiusSquared, tolerance, minimumNearRayDistance);
            var vc = VertexBehindCore(c, eye, radiusSquared, tolerance, minimumNearRayDistance);
            if (va == NativeOrbitOracleVerdict.NotConservativelyRejected ||
                vb == NativeOrbitOracleVerdict.NotConservativelyRejected ||
                vc == NativeOrbitOracleVerdict.NotConservativelyRejected)
                return Result(NativeOrbitOracleVerdict.NotConservativelyRejected,
                    "TriangleVertexNotBehindCertifiedCore", checkedTriangles);
            if (va == NativeOrbitOracleVerdict.Unknown || vb == NativeOrbitOracleVerdict.Unknown ||
                vc == NativeOrbitOracleVerdict.Unknown || !TryMinimumRadiusSquared(a, b, c, out var minimumSquared) ||
                minimumSquared <= (certifiedCoreRadius + tolerance) * (certifiedCoreRadius + tolerance))
                uncertain = true;
            // Rays inside the sphere's occlusion cone form a convex set. With all vertices
            // on its far branch and the complete triangle strictly outside the sphere, a
            // connected triangle cannot move to the near branch without crossing the sphere.
        }
        return Result(uncertain ? NativeOrbitOracleVerdict.Unknown : NativeOrbitOracleVerdict.Safe,
            uncertain ? "CoreBoundaryOrUnsupportedTriangle" : "AllTrianglesBehindCertifiedCore", checkedTriangles);
    }

    private static NativeOrbitOracleVerdict Clip(Span<ClipPoint> first, Span<ClipPoint> second)
    {
        var count = 3;
        for (var plane = 0; plane < 6; plane++)
        {
            var output = 0;
            var largest = double.NegativeInfinity;
            var tolerance = 0d;
            var previous = first[count - 1];
            var previousDistance = Distance(previous, plane);
            for (var index = 0; index < count; index++)
            {
                var current = first[index];
                var distance = Distance(current, plane);
                largest = Math.Max(largest, distance);
                tolerance = Math.Max(tolerance, ClipTolerance(current));
                var beforeInside = previousDistance >= 0;
                var inside = distance >= 0;
                if (beforeInside != inside)
                {
                    var divisor = previousDistance - distance;
                    if (!double.IsFinite(divisor) || Math.Abs(divisor) < 1e-14 *
                        Math.Max(1, Math.Abs(previousDistance) + Math.Abs(distance)))
                        return NativeOrbitOracleVerdict.Unknown;
                    if (output == second.Length) return NativeOrbitOracleVerdict.Unknown;
                    second[output++] = ClipPoint.Lerp(previous, current, previousDistance / divisor);
                }
                if (inside)
                {
                    if (output == second.Length) return NativeOrbitOracleVerdict.Unknown;
                    second[output++] = current;
                }
                previous = current;
                previousDistance = distance;
            }
            if (output == 0)
                return largest < -tolerance ? NativeOrbitOracleVerdict.Safe : NativeOrbitOracleVerdict.Unknown;
            second[..output].CopyTo(first);
            count = output;
        }
        if (count < 3) return NativeOrbitOracleVerdict.Unknown;
        var center = default(ClipPoint);
        var area = 0d;
        for (var index = 0; index < count; index++)
        {
            var a = first[index];
            var b = first[(index + 1) % count];
            if (a.W <= ClipTolerance(a) || b.W <= ClipTolerance(b))
                return NativeOrbitOracleVerdict.Unknown;
            area += a.X / a.W * (b.Y / b.W) - b.X / b.W * (a.Y / a.W);
            center += a;
        }
        if (!double.IsFinite(area) || Math.Abs(area) <= 1e-10)
            return NativeOrbitOracleVerdict.Unknown;
        center *= 1d / count;
        for (var plane = 0; plane < 6; plane++)
            if (Distance(center, plane) <= ClipTolerance(center)) return NativeOrbitOracleVerdict.Unknown;
        return NativeOrbitOracleVerdict.NotConservativelyRejected;
    }

    private static NativeOrbitOracleVerdict VertexBehindCore(Point point, Point eye, double radiusSquared,
        double tolerance, double minimumNearRayDistance)
    {
        var direction = point - eye;
        var length = Math.Sqrt(direction.LengthSquared);
        if (!double.IsFinite(length) || length <= tolerance) return NativeOrbitOracleVerdict.Unknown;
        direction *= 1 / length;
        var b = Point.Dot(eye, direction);
        var discriminant = b * b - (eye.LengthSquared - radiusSquared);
        var discriminantTolerance = tolerance * Math.Max(1, Math.Sqrt(eye.LengthSquared));
        if (discriminant < -discriminantTolerance) return NativeOrbitOracleVerdict.NotConservativelyRejected;
        if (discriminant <= discriminantTolerance) return NativeOrbitOracleVerdict.Unknown;
        var root = Math.Sqrt(discriminant);
        var enter = -b - root;
        var exit = -b + root;
        if (exit < -tolerance || length < enter - tolerance)
            return NativeOrbitOracleVerdict.NotConservativelyRejected;
        if (enter <= minimumNearRayDistance + tolerance || length <= exit + tolerance)
            return NativeOrbitOracleVerdict.Unknown;
        return NativeOrbitOracleVerdict.Safe;
    }

    private static bool TryMinimumRadiusSquared(Point a, Point b, Point c, out double result)
    {
        result = Math.Min(SegmentRadiusSquared(a, b), Math.Min(SegmentRadiusSquared(b, c), SegmentRadiusSquared(c, a)));
        var ab = b - a;
        var ac = c - a;
        var normal = Point.Cross(ab, ac);
        var squared = normal.LengthSquared;
        var scale = ab.LengthSquared * ac.LengthSquared;
        if (!double.IsFinite(squared) || scale == 0 || squared <= scale * 1e-24) return false;
        var projection = normal * (Point.Dot(normal, a) / squared);
        var q = projection - a;
        var d00 = ab.LengthSquared;
        var d01 = Point.Dot(ab, ac);
        var d11 = ac.LengthSquared;
        var d20 = Point.Dot(q, ab);
        var d21 = Point.Dot(q, ac);
        var u = (d11 * d20 - d01 * d21) / squared;
        var v = (d00 * d21 - d01 * d20) / squared;
        if (!double.IsFinite(u) || !double.IsFinite(v)) return false;
        if (u >= -1e-10 && v >= -1e-10 && u + v <= 1 + 1e-10)
            result = Math.Min(result, projection.LengthSquared);
        return double.IsFinite(result);
    }

    private static double SegmentRadiusSquared(Point a, Point b)
    {
        var direction = b - a;
        var denominator = direction.LengthSquared;
        if (denominator == 0) return a.LengthSquared;
        var t = Math.Clamp(-Point.Dot(a, direction) / denominator, 0, 1);
        return (a + direction * t).LengthSquared;
    }

    private static bool TryTransform(Vector3 local, Vector3 translation, in Matrix4x4 matrix, out ClipPoint result)
    {
        // Packing performs this addition in float before the GPU sees the position.
        var position = local + translation;
        var x = (double)position.X;
        var y = (double)position.Y;
        var z = (double)position.Z;
        result = new(x * matrix.M11 + y * matrix.M21 + z * matrix.M31 + matrix.M41,
            x * matrix.M12 + y * matrix.M22 + z * matrix.M32 + matrix.M42,
            x * matrix.M13 + y * matrix.M23 + z * matrix.M33 + matrix.M43,
            x * matrix.M14 + y * matrix.M24 + z * matrix.M34 + matrix.M44);
        // Avoid certifying values whose corresponding float clip arithmetic can overflow.
        return result.IsFinite &&
            Math.Abs(x * matrix.M11) + Math.Abs(y * matrix.M21) + Math.Abs(z * matrix.M31) + Math.Abs((double)matrix.M41) <= float.MaxValue / 16d &&
            Math.Abs(x * matrix.M12) + Math.Abs(y * matrix.M22) + Math.Abs(z * matrix.M32) + Math.Abs((double)matrix.M42) <= float.MaxValue / 16d &&
            Math.Abs(x * matrix.M13) + Math.Abs(y * matrix.M23) + Math.Abs(z * matrix.M33) + Math.Abs((double)matrix.M43) <= float.MaxValue / 16d &&
            Math.Abs(x * matrix.M14) + Math.Abs(y * matrix.M24) + Math.Abs(z * matrix.M34) + Math.Abs((double)matrix.M44) <= float.MaxValue / 16d;
    }

    private static bool Valid(RenderMeshInstance mesh) => mesh.Mesh is not null && Finite(mesh.Translation) &&
        mesh.Mesh.Positions.Length <= RenderMesh.MaximumVertexCount &&
        mesh.Mesh.Indices.Length <= RenderMesh.MaximumIndexCount && mesh.Mesh.Indices.Length % 3 == 0;

    private static bool Finite(Vector3 point) => float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z);
    private static bool Finite(in Matrix4x4 matrix) => double.IsFinite(MaximumMagnitude(matrix));
    private static double MaximumMagnitude(in Matrix4x4 m) =>
        Math.Max(Math.Max(Magnitude(m.M11, m.M12, m.M13, m.M14), Magnitude(m.M21, m.M22, m.M23, m.M24)),
            Math.Max(Magnitude(m.M31, m.M32, m.M33, m.M34), Magnitude(m.M41, m.M42, m.M43, m.M44)));
    private static double Magnitude(float a, float b, float c, float d) =>
        Math.Max(Math.Max(Math.Abs((double)a), Math.Abs((double)b)), Math.Max(Math.Abs((double)c), Math.Abs((double)d)));
    private static double Distance(ClipPoint point, int plane) => plane switch
    {
        0 => point.X + point.W, 1 => point.W - point.X, 2 => point.Y + point.W,
        3 => point.W - point.Y, 4 => point.Z, _ => point.W - point.Z,
    };
    private static double ClipTolerance(ClipPoint point) => RelativeTolerance *
        Math.Max(1, Math.Abs(point.X) + Math.Abs(point.Y) + Math.Abs(point.Z) + Math.Abs(point.W));
    private static NativeOrbitOracleResult Result(NativeOrbitOracleVerdict verdict, string reason, int count) => new(verdict, reason, count);

    private readonly record struct Point(double X, double Y, double Z)
    {
        internal double LengthSquared => Dot(this, this);
        internal bool IsFinite => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Z);
        internal static Point From(Vector3 value) => new(value.X, value.Y, value.Z);
        internal static double Dot(Point a, Point b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        internal static Point Cross(Point a, Point b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        public static Point operator +(Point a, Point b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Point operator -(Point a, Point b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Point operator -(Point a) => new(-a.X, -a.Y, -a.Z);
        public static Point operator *(Point a, double factor) => new(a.X * factor, a.Y * factor, a.Z * factor);
    }

    private readonly record struct ClipPoint(double X, double Y, double Z, double W)
    {
        internal bool IsFinite => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Z) && double.IsFinite(W);
        internal static ClipPoint Lerp(ClipPoint a, ClipPoint b, double t) => a + (b + a * -1) * t;
        public static ClipPoint operator +(ClipPoint a, ClipPoint b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z, a.W + b.W);
        public static ClipPoint operator *(ClipPoint a, double factor) => new(a.X * factor, a.Y * factor, a.Z * factor, a.W * factor);
    }
}
