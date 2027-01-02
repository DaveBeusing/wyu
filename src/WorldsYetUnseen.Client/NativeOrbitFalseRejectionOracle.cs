using System.Numerics;
using Groundwork.Rendering;

namespace WorldsYetUnseen.Client;

internal enum NativeOrbitVertexTransformProfile : byte { Unsupported, Legacy, ReviewedTerrain25, ReviewedFrameTerrain = 3 }

internal enum NativeOrbitOracleVerdict { Safe, NotConservativelyRejected, Unknown }

internal readonly record struct NativeOrbitOracleResult(NativeOrbitOracleVerdict Verdict, string Reason,
    int TrianglesExamined);

// This checks actual source triangles, not the native bounds predicates. A mismatch means
// that the declared rejection is not conservatively established, not that a physical pixel
// was displayed: another opaque surface could still hide the triangle.
internal static class NativeOrbitFalseRejectionOracle
{
    // These exact renderer revisions were checked against Cube.hlsl VSMain, raw
    // root constants and zero-translation packing. The successor source contract
    // is recorded in docs/qualification/native-orbit-renderer-4580-2026-12-10.md.
    // The restricted 25 successor is documented in native-orbit-renderer-25f93-2026-12-21.md.
    // Any other revision needs renewed review; a version label is not authenticity.
    internal const string CapturedVertexTransformRenderer = "0.1.0+c037e10cc7813e9d309573dee4fb0dea8788df93";
    internal const string CapturedVertexTransformSuccessorRenderer = "0.1.0+4580b3dc700a95f2574326a352e9c7f3cd17a8b3";
    internal static bool SupportsCapturedVertexTransform(string? rendererInformationalVersion) =>
        string.Equals(rendererInformationalVersion, CapturedVertexTransformRenderer, StringComparison.Ordinal) ||
        string.Equals(rendererInformationalVersion, CapturedVertexTransformSuccessorRenderer, StringComparison.Ordinal);

    internal const string CapturedReviewedTerrainRenderer = "0.1.0+25f93b594fd95331d38c835a6e975836ef2c82f7";
    internal const string CapturedFrameTerrainRenderer = "0.1.0+3a61e59846fa55a598e09c95e4ba4ac0e96b61cb";
    internal const string CapturedNativeReadinessRenderer = "0.1.0+35ef5e8f90dc97e04108117b0225d25844d73c58";
    // Exact ordinary-path successors only. SceneColor/optical composition still
    // fails the independent native capture completeness guard; see the a1e1116 contract.
    internal const string CapturedPrefixTerrainRenderer = "0.1.0+d74aae08c4d83840aebc87bc1b9578eb8ac0948c";
    internal const string CapturedOrdinaryTerrainRenderer = "0.1.0+dd17b9083ed68344b7880bbf9bd2d6c45ddd6ba5";
    internal const string CapturedOpticalSuccessorOrdinaryRenderer = "0.1.0+708714d041c0b5c329ce566767fe7de76edc6b1d";
    internal const string CapturedAudioRecoveryOrdinaryRenderer = "0.1.0+1b49504c41f6d3b96fc114c391ae811e51e35786";
    // Selected-source review only; cumulative mesh diagnostics do not change this ordinary transform.
    internal const string ReviewedMeshObservationOrdinaryRenderer = "0.1.0+89a05754f981a53978ad503581f185a28d6a855d";
    // Exact successor: the opt-in material readback leaves the ordinary vertex path unchanged.
    internal const string ReviewedMaterialReadbackOrdinaryRenderer = "0.1.0+9371ff52f463b1552508ae802f8cef86044af89b";
    // Exact successor: layered and reduced clouds add sky pixel shaders only; the ordinary vertex path is unchanged.
    internal const string ReviewedCloudLayerOrdinaryRenderer = "0.1.0+91e13e9cbac2fef8962d209f4d1bf0cf0c5f8019";
    // Exact successor: clouds, sky step skipping, and foreground prop admission; the ordinary vertex path is unchanged.
    internal const string ReviewedNaturalCloudOrdinaryRenderer = "0.1.0+2389193bbc98de824a7c5f14a10689707fe74b9f";
    // Exact successor: distributed cloud layers and unchanged prop cells; the ordinary vertex path is unchanged.
    internal const string ReviewedDistributedCloudOrdinaryRenderer = "0.1.0+4105926b8a80ecbed5ed6482068f42327ece22ba";
    // Exact successor: corrected cloud layers and packed prop selection by default; the ordinary vertex path is unchanged.
    internal const string ReviewedCorrectedCloudOrdinaryRenderer = "0.1.0+9447ca831f3436fc1e2498694da67621b1de879c";
    // Exact successor: shared cloud step budget and an opt-in distant sheet; the ordinary vertex path is unchanged.
    internal const string ReviewedSharedBudgetCloudOrdinaryRenderer = "0.1.0+d3fa75713da55fd993f8f135f0cdc1807a9563a9";
    // Exact successor: cloud edges and shadowed pixel shading changed; the ordinary vertex path is unchanged.
    internal const string ReviewedCloudEdgeOrdinaryRenderer = "0.1.0+f015be68173d7958a733dcd5112c52956f0a4bf6";
    // Exact successor: sky, distant terrain and shadowed pixel shading changed; the ordinary vertex path is unchanged.
    internal const string ReviewedDeclaredSkyOrdinaryRenderer = "0.1.0+03048a562dc97e4bf9de8125e251bf679d410893";
    // Exact successor: only sky pixel shading changed; the terrain shaders are unchanged.
    internal const string ReviewedFarCloudDetailOrdinaryRenderer = "0.1.0+69943b7129c9d6c04965031c9a1897290e499305";
    // Exact successor: cloud and prop passes changed; the terrain shaders and draws are unchanged.
    internal const string ReviewedForegroundPropOrdinaryRenderer = "0.1.0+ae59ebea5839e0156029128ab76f5da78dd68a62";
    // Exact successor: cloud, prop and output passes changed; orbital terrain draws the same bytes.
    internal const string ReviewedPropFadeOrdinaryRenderer = "0.1.0+955a0f03bc775fc79b7ab62d34c8093ac472bbf0";
    // Exact successor: rain and cloud passes changed; orbital terrain draws the same bytes.
    internal const string ReviewedRainOrdinaryRenderer = "0.1.0+feb324cbf07e3303d0ee9ef270f5a69b774c9ef3";
    // Exact successor: one cloud pipeline is prepared earlier; orbital terrain draws the same bytes.
    internal const string ReviewedFlightPipelineOrdinaryRenderer = "0.1.0+7fc6c52c383a3a638c4d0917c3ac7467442c98ae";
    // Exact successor: water, snow, prop and grain passes are separate; orbital terrain draws the same bytes.
    internal const string ReviewedGroundSnowOrdinaryRenderer = "0.1.0+1b8e5d280ef539e640aa29643f022ab0851e7ccf";
    // Exact successor: only water pixels and frame checks changed; orbital terrain draws the same bytes.
    internal const string ReviewedTerrainBuildOrdinaryRenderer = "0.1.0+376242bc3114511d55a70f1328cbb999f780d5b3";
    // Exact successor: water, clouds, shadows, props and a held image changed; orbital terrain draws the same bytes.
    internal const string ReviewedSteadyImageOrdinaryRenderer = "0.1.0+fb2bfa4db6ef3bbc569c4da7c52f4edd84835920";
    // Up to 64 prop models and a faster shadow caster table; see docs/qualification/native-orbit-renderer-3b08-2027-01-01.md.
    internal const string ReviewedPropModelOrdinaryRenderer = "0.1.0+3b08b3b483dea206667b654fb1532f34736ecfaf";
    // User interface pass, sea waves, cloud shadows and a lamp; see docs/qualification/native-orbit-renderer-bb60-2027-01-01.md.
    internal const string ReviewedInterfacePassOrdinaryRenderer = "0.1.0+bb609e714191dace99af72eba3d483c0829b8076";
    // Wet ground, ambient occlusion and light on plants; see docs/qualification/native-orbit-renderer-022b-2027-01-02.md.
    internal const string ReviewedWetGroundOrdinaryRenderer = "0.1.0+022b0388134b62b75c75cdfb2508cd762f25a5ee";

    // Classify once from the actual assembly identity (or the provenance-bound inventory).
    // Legacy eligibility is deliberately unchanged; the reviewed successor is path-restricted.
    internal static NativeOrbitVertexTransformProfile CapturedVertexTransformProfile(string? renderer) =>
        SupportsCapturedVertexTransform(renderer) ? NativeOrbitVertexTransformProfile.Legacy :
        string.Equals(renderer, CapturedReviewedTerrainRenderer, StringComparison.Ordinal) ?
            NativeOrbitVertexTransformProfile.ReviewedTerrain25 :
        string.Equals(renderer, CapturedFrameTerrainRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, CapturedNativeReadinessRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, CapturedPrefixTerrainRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, CapturedOrdinaryTerrainRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, CapturedOpticalSuccessorOrdinaryRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, CapturedAudioRecoveryOrdinaryRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, ReviewedMeshObservationOrdinaryRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, ReviewedMaterialReadbackOrdinaryRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, ReviewedCloudLayerOrdinaryRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, ReviewedDistributedCloudOrdinaryRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, ReviewedCorrectedCloudOrdinaryRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, ReviewedSharedBudgetCloudOrdinaryRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, ReviewedCloudEdgeOrdinaryRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, ReviewedDeclaredSkyOrdinaryRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, ReviewedFarCloudDetailOrdinaryRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, ReviewedForegroundPropOrdinaryRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, ReviewedPropFadeOrdinaryRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, ReviewedRainOrdinaryRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, ReviewedFlightPipelineOrdinaryRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, ReviewedGroundSnowOrdinaryRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, ReviewedTerrainBuildOrdinaryRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, ReviewedSteadyImageOrdinaryRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, ReviewedPropModelOrdinaryRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, ReviewedInterfacePassOrdinaryRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, ReviewedWetGroundOrdinaryRenderer, StringComparison.Ordinal) ||
        string.Equals(renderer, ReviewedNaturalCloudOrdinaryRenderer, StringComparison.Ordinal) ?
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain : NativeOrbitVertexTransformProfile.Unsupported;

    internal static bool SupportsCapturedVertexTransformPath(NativeOrbitVertexTransformProfile profile,
        bool? textured, bool? shadowed, bool? material, bool nonfused) =>
        nonfused && (profile == NativeOrbitVertexTransformProfile.Legacy ||
            (profile == NativeOrbitVertexTransformProfile.ReviewedTerrain25 ||
             profile == NativeOrbitVertexTransformProfile.ReviewedFrameTerrain) &&
            textured == false && shadowed == false && material == false);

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

    // Alternative proofs never relabel the actual native rejection. In particular a
    // failed core alternative is not evidence that the original frustum rejection failed.
    // Normal-cone rejection (Groundwork #212): with an admitted closed outward opaque shell and the eye outside it,
    // a triangle whose winding normal faces away from the eye lies behind a front-facing part of the shell.
    // Every source triangle must face away by more than the tolerance; degenerate triangles cover no pixels.
    internal static NativeOrbitOracleResult CheckBackFacing(RenderMeshInstance mesh, Vector3 actualEye)
    {
        if (!Valid(mesh) || !Finite(actualEye))
            return Result(NativeOrbitOracleVerdict.Unknown, "MissingOrInvalidEye", 0);
        var eye = Point.From(actualEye);
        var indices = mesh.Mesh.Indices;
        var positions = mesh.Mesh.Positions;
        var uncertain = false;
        var checkedTriangles = 0;
        for (var index = 0; index < indices.Length; index += 3)
        {
            checkedTriangles++;
            var a = Point.From(positions[(int)indices[index]] + mesh.Translation);
            var b = Point.From(positions[(int)indices[index + 1]] + mesh.Translation);
            var c = Point.From(positions[(int)indices[index + 2]] + mesh.Translation);
            if (!a.IsFinite || !b.IsFinite || !c.IsFinite)
                return Result(NativeOrbitOracleVerdict.Unknown, "InvalidTranslatedPosition", checkedTriangles);
            var normal = Point.Cross(b - a, c - a);
            var normalLength = Math.Sqrt(normal.LengthSquared);
            if (normalLength == 0) continue;
            // The plane distance is the same for all three vertices in exact arithmetic; take the most front-facing one.
            var facing = Math.Max(Point.Dot(normal, eye - a), Math.Max(Point.Dot(normal, eye - b), Point.Dot(normal, eye - c)));
            var reach = Math.Max(Math.Sqrt((eye - a).LengthSquared), Math.Max(Math.Sqrt((eye - b).LengthSquared), Math.Sqrt((eye - c).LengthSquared)));
            var tolerance = RelativeTolerance * normalLength * Math.Max(1, reach);
            if (facing > tolerance)
                return Result(NativeOrbitOracleVerdict.NotConservativelyRejected, "TriangleFacesEye", checkedTriangles);
            uncertain |= facing >= -tolerance;
        }
        return uncertain ? Result(NativeOrbitOracleVerdict.Unknown, "TriangleNearlyEdgeOn", checkedTriangles) :
            Result(NativeOrbitOracleVerdict.Safe, "AllTrianglesBackFacing", checkedTriangles);
    }

    internal static NativeOrbitOracleResult ResolveFrustumUnknown(RenderMeshInstance mesh,
        in Matrix4x4 capturedMatrix, NativeOrbitOracleResult original, bool currentCoreAuthority,
        Vector3 actualEye, double actualCoreRadius, double actualNearRay,
        bool supportsCapturedFloat32Transform, ref long remainingTriangles)
    {
        if (original.Verdict != NativeOrbitOracleVerdict.Unknown || !Valid(mesh)) return original;
        var work = mesh.Mesh.Indices.Length / 3;
        var examined = original.TrianglesExamined;
        if (currentCoreAuthority)
        {
            if (work > remainingTriangles) return Result(NativeOrbitOracleVerdict.Unknown, "AlternativeProofWorkBudgetExhausted", examined);
            remainingTriangles -= work;
            var core = CheckHorizon(mesh, actualEye, actualCoreRadius, actualNearRay);
            examined += core.TrianglesExamined;
            if (core.Verdict == NativeOrbitOracleVerdict.Safe)
                return Result(NativeOrbitOracleVerdict.Safe, "FrustumUnknownCertifiedCoreAlternative", examined);
        }
        if (supportsCapturedFloat32Transform)
        {
            if (work > remainingTriangles) return Result(NativeOrbitOracleVerdict.Unknown, "AlternativeProofWorkBudgetExhausted", examined);
            remainingTriangles -= work;
            var enclosed = CheckFrustumFloat32CommonPlanes(mesh, capturedMatrix);
            examined += enclosed.TrianglesExamined;
            if (enclosed.Verdict == NativeOrbitOracleVerdict.Safe)
                return Result(NativeOrbitOracleVerdict.Safe, enclosed.Reason, examined);
        }
        return Result(NativeOrbitOracleVerdict.Unknown, original.Reason, examined);
    }

    // Cube.hlsl VSMain is a row-vector dot4 with the exact captured/uploaded matrix.
    // The caller must establish that shader path. Translated packing, other vertex
    // programs and fused geometry are deliberately unsupported by this additional proof.
    internal static NativeOrbitOracleResult CheckFrustumFloat32CommonPlanes(RenderMeshInstance mesh,
        in Matrix4x4 matrix)
    {
        if (!Valid(mesh) || mesh.Translation != Vector3.Zero || !NormalMatrix(matrix))
            return Result(NativeOrbitOracleVerdict.Unknown, "UnsupportedFloat32Transform", 0);
        var examined = 0;
        var positions = mesh.Mesh.Positions;
        var indices = mesh.Mesh.Indices;
        for (var index = 0; index < indices.Length; index += 3)
        {
            examined++;
            if (!TryEnclose(positions[(int)indices[index]], matrix, out var a) ||
                !TryEnclose(positions[(int)indices[index + 1]], matrix, out var b) ||
                !TryEnclose(positions[(int)indices[index + 2]], matrix, out var c))
                return Result(NativeOrbitOracleVerdict.Unknown, "UnsupportedFloat32Arithmetic", examined);
            var outside = false;
            for (var plane = 0; plane < 6; plane++)
                if (PlaneUpper(a, plane) < 0 && PlaneUpper(b, plane) < 0 && PlaneUpper(c, plane) < 0)
                { outside = true; break; }
            if (!outside) return Result(NativeOrbitOracleVerdict.Unknown, "Float32CommonPlaneNotProven", examined);
        }
        return Result(NativeOrbitOracleVerdict.Safe, "AllTrianglesOutsideFloat32CommonPlanes", examined);
    }

    private const float MinimumNormal = 1.1754943508222875E-38f;
    private static bool NormalInput(float value) => float.IsFinite(value) && (value == 0 || MathF.Abs(value) >= MinimumNormal);
    private static bool NormalMatrix(in Matrix4x4 m) =>
        NormalInput(m.M11) && NormalInput(m.M12) && NormalInput(m.M13) && NormalInput(m.M14) &&
        NormalInput(m.M21) && NormalInput(m.M22) && NormalInput(m.M23) && NormalInput(m.M24) &&
        NormalInput(m.M31) && NormalInput(m.M32) && NormalInput(m.M33) && NormalInput(m.M34) &&
        NormalInput(m.M41) && NormalInput(m.M42) && NormalInput(m.M43) && NormalInput(m.M44);

    private readonly record struct Enclosure(double Lower, double Upper);
    private readonly record struct ClipEnclosure(Enclosure X, Enclosure Y, Enclosure Z, Enclosure W);
    private static bool TryEnclose(Vector3 p, in Matrix4x4 m, out ClipEnclosure result)
    {
        result = default;
        if (!NormalInput(p.X) || !NormalInput(p.Y) || !NormalInput(p.Z)) return false;
        if (!DotEnclosure(p, m.M11, m.M21, m.M31, m.M41, out var x) ||
            !DotEnclosure(p, m.M12, m.M22, m.M32, m.M42, out var y) ||
            !DotEnclosure(p, m.M13, m.M23, m.M33, m.M43, out var z) ||
            !DotEnclosure(p, m.M14, m.M24, m.M34, m.M44, out var w)) return false;
        result = new(x, y, z, w);
        return true;
    }

    private static bool DotEnclosure(Vector3 p, float a, float b, float c, float d, out Enclosure result)
    {
        Span<double> products = stackalloc double[] { (double)p.X * a, (double)p.Y * b, (double)p.Z * c, d };
        double lower = 0, upper = 0, magnitude = 0;
        foreach (var product in products)
        {
            lower = Math.BitDecrement(lower + Math.BitDecrement(product));
            upper = Math.BitIncrement(upper + Math.BitIncrement(product));
            magnitude = Math.BitIncrement(magnitude + Math.Abs(product));
        }
        // D3D fused operations permit the worst serial expansion, with 1 ULP per
        // primitive. epsilon=2^-22 bounds that error even across a binade boundary.
        // For four products/three sums, (1+epsilon)^7-1 < 8*epsilon = 2^-19.
        // Each FTZ contributes at most minNormal; 7 propagated terms < 8*minNormal.
        // The absolute-product bound covers every serial order and rules out any
        // intermediate overflow. Double operations are rounded outwards explicitly.
        // https://learn.microsoft.com/windows/win32/direct3d11/floating-point-rules
        var error = Math.BitIncrement(Math.BitIncrement(magnitude * (1.0 / 524288)) + 8.0 * MinimumNormal);
        result = new(Math.BitDecrement(lower - error), Math.BitIncrement(upper + error));
        return double.IsFinite(error) && Math.BitIncrement(magnitude + error) < float.MaxValue / 16d;
    }

    private static double PlaneUpper(ClipEnclosure p, int plane) => plane switch
    {
        0 => Math.BitIncrement(p.X.Upper + p.W.Upper),
        1 => Math.BitIncrement(p.W.Upper - p.X.Lower),
        2 => Math.BitIncrement(p.Y.Upper + p.W.Upper),
        3 => Math.BitIncrement(p.W.Upper - p.Y.Lower),
        4 => p.Z.Upper,
        _ => Math.BitIncrement(p.W.Upper - p.Z.Lower),
    };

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
