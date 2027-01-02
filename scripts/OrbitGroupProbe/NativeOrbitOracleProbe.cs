using System.Numerics;
using Groundwork.Rendering;
using WorldsYetUnseen.Client;

// Standalone portable arithmetic cases. These do not assert native capture authenticity,
// current-world authority, displayed pixels, GPU visibility or installed qualification.
internal static class NativeOrbitOracleProbe
{
    internal static void VerifyReviewedTerrainTransform()
    {
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.CapturedReviewedTerrainRenderer,
            NativeOrbitVertexTransformProfile.ReviewedTerrain25);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.CapturedFrameTerrainRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.CapturedNativeReadinessRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.CapturedPrefixTerrainRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.CapturedOrdinaryTerrainRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.CapturedOpticalSuccessorOrdinaryRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.CapturedAudioRecoveryOrdinaryRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.ReviewedMeshObservationOrdinaryRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.ReviewedMaterialReadbackOrdinaryRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.ReviewedCloudLayerOrdinaryRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.ReviewedNaturalCloudOrdinaryRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.ReviewedDistributedCloudOrdinaryRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.ReviewedCorrectedCloudOrdinaryRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.ReviewedSharedBudgetCloudOrdinaryRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.ReviewedCloudEdgeOrdinaryRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.ReviewedDeclaredSkyOrdinaryRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.ReviewedFarCloudDetailOrdinaryRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.ReviewedForegroundPropOrdinaryRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.ReviewedPropFadeOrdinaryRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.ReviewedRainOrdinaryRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.ReviewedFlightPipelineOrdinaryRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.ReviewedGroundSnowOrdinaryRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.ReviewedTerrainBuildOrdinaryRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.ReviewedSteadyImageOrdinaryRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.ReviewedPropModelOrdinaryRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.ReviewedInterfacePassOrdinaryRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
        VerifyRestrictedRenderer(NativeOrbitFalseRejectionOracle.ReviewedWetGroundOrdinaryRenderer,
            NativeOrbitVertexTransformProfile.ReviewedFrameTerrain);
    }

    private static void VerifyRestrictedRenderer(string reviewedRenderer, NativeOrbitVertexTransformProfile expectedProfile)
    {
        var profile = NativeOrbitFalseRejectionOracle.CapturedVertexTransformProfile(reviewedRenderer);
        Check(!NativeOrbitFalseRejectionOracle.SupportsCapturedVertexTransform(reviewedRenderer),
            "Restricted renderers must never receive blanket legacy version eligibility");
        Check(profile == expectedProfile && Allowed(false, false, false),
            "Exact reviewed terrain profile requires the explicit ordinary path");
        foreach (var unsupported in new[]
        {
            reviewedRenderer[..11], reviewedRenderer.ToUpperInvariant(),
            reviewedRenderer + " ",
            reviewedRenderer + "-dirty",
            reviewedRenderer[..^1] + (reviewedRenderer[^1] == '8' ? "9" : "8"),
            "0.1.0-dev.50696072816.1", "0.1.0-dev.50745919371.1",
        })
            Check(NativeOrbitFalseRejectionOracle.CapturedVertexTransformProfile(unsupported) == NativeOrbitVertexTransformProfile.Unsupported,
                "Reviewed identity must be ordinal/exact, not a package or future revision");
        foreach (bool? denied in new bool?[] { true, null })
            Check(!Allowed(denied, false, false) && !Allowed(false, denied, false) && !Allowed(false, false, denied),
                "Each restricted flag must be explicitly false");
        Check(!NativeOrbitFalseRejectionOracle.SupportsCapturedVertexTransformPath(profile, false, false, false, false),
            "Fused rendering is unsupported");
        foreach (var renderer in new[] { NativeOrbitFalseRejectionOracle.CapturedVertexTransformRenderer,
            NativeOrbitFalseRejectionOracle.CapturedVertexTransformSuccessorRenderer })
        {
            var legacy = NativeOrbitFalseRejectionOracle.CapturedVertexTransformProfile(renderer);
            Check(legacy == NativeOrbitVertexTransformProfile.Legacy &&
                NativeOrbitFalseRejectionOracle.SupportsCapturedVertexTransformPath(legacy, true, null, true, true) &&
                !NativeOrbitFalseRejectionOracle.SupportsCapturedVertexTransformPath(legacy, false, false, false, false),
                "Historical path-flag/fused semantics must remain unchanged");
        }
        Check(!NativeOrbitFalseRejectionOracle.SupportsCapturedVertexTransformPath((NativeOrbitVertexTransformProfile)255, false, false, false, true),
            "Unknown profile cannot grant transform eligibility");
        var mesh = new RenderMeshInstance(RenderMesh.Create(
            [new(-1.00001f,-.2f,.4f), new(-1.00001f,.2f,.4f), new(-1.00001f,0,.6f)], [0,1,2]), Vector3.Zero);
        var original = NativeOrbitFalseRejectionOracle.CheckFrustum(mesh, Matrix4x4.Identity);
        long budget = 1;
        Check(original.Verdict == NativeOrbitOracleVerdict.Unknown &&
            NativeOrbitFalseRejectionOracle.ResolveFrustumUnknown(mesh, Matrix4x4.Identity, original, false, default, 0, 0,
                Allowed(false, false, false), ref budget).Verdict == NativeOrbitOracleVerdict.Safe && budget == 0,
            "Reviewed path permits only the unchanged fully charged enclosure");
        budget = 0;
        Check(NativeOrbitFalseRejectionOracle.ResolveFrustumUnknown(mesh, Matrix4x4.Identity, original, false, default, 0, 0,
            true, ref budget).Verdict == NativeOrbitOracleVerdict.Unknown && budget == 0, "No alternative work beyond budget");
        var positive = new NativeOrbitOracleResult(NativeOrbitOracleVerdict.NotConservativelyRejected, "PositiveWitness", 1);
        budget = 1;
        Check(NativeOrbitFalseRejectionOracle.ResolveFrustumUnknown(mesh, Matrix4x4.Identity, positive, false, default, 0, 0,
            true, ref budget) == positive && budget == 1, "A positive mismatch cannot be replaced");
        Check(NativeOrbitFalseRejectionOracle.CheckFrustumFloat32CommonPlanes(new(mesh.Mesh, Vector3.UnitY), Matrix4x4.Identity).Verdict ==
            NativeOrbitOracleVerdict.Unknown, "Translated packing remains unsupported");
        var subnormal = Matrix4x4.Identity; subnormal.M12 = float.Epsilon;
        var overflow = Matrix4x4.Identity; overflow.M11 = float.MaxValue;
        foreach (var matrix in new[] { subnormal, overflow })
            Check(NativeOrbitFalseRejectionOracle.CheckFrustumFloat32CommonPlanes(mesh, matrix).Verdict == NativeOrbitOracleVerdict.Unknown,
                "Subnormal input and overflowing arithmetic remain unsupported");
        Console.WriteLine("PASS: reviewed terrain transform identity/path/arithmetic controls; portable only.");

        bool Allowed(bool? textured, bool? shadowed, bool? material) =>
            NativeOrbitFalseRejectionOracle.SupportsCapturedVertexTransformPath(profile, textured, shadowed, material, true);
        static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }

    internal static void Verify()
    {
        var cases = 0;
        var identity = Matrix4x4.Identity;
        Check(Frustum(Triangle(new(-.5f, -.5f, .5f), new(.5f, -.5f, .5f), new(0, .5f, .5f))) ==
            NativeOrbitOracleVerdict.NotConservativelyRejected, "visible triangle cannot be rejected");
        Check(Frustum(Triangle(new(2, -.5f, .5f), new(3, -.5f, .5f), new(2, .5f, .5f))) ==
            NativeOrbitOracleVerdict.Safe, "entire triangle outside right plane");
        Check(Frustum(Triangle(new(-2, 0, .5f), new(2, -2, .5f), new(2, 2, .5f))) ==
            NativeOrbitOracleVerdict.NotConservativelyRejected, "crossing triangle with every vertex outside");
        Check(Frustum(Triangle(new(-.5f, -.5f, -1), new(.5f, -.5f, -1), new(0, .5f, -1))) ==
            NativeOrbitOracleVerdict.Safe, "whole triangle behind near clip");
        Check(Frustum(Triangle(new(-.5f, -.5f, 2), new(.5f, -.5f, 2), new(0, .5f, 2))) ==
            NativeOrbitOracleVerdict.Safe, "whole triangle beyond far clip");
        Check(Frustum(Triangle(new(0, .5f, -1), new(-.5f, -.5f, .5f), new(.5f, -.5f, .5f))) ==
            NativeOrbitOracleVerdict.NotConservativelyRejected, "triangle crossing near clip remains visible");
        foreach (var depth in new[] { 0f, 1f })
            Check(Frustum(Triangle(new(-.5f, -.5f, depth), new(.5f, -.5f, depth), new(0, .5f, depth))) ==
                NativeOrbitOracleVerdict.Unknown, "clip-plane boundary is not zero-error evidence");
        Check(Frustum(Triangle(new(0, 0, .5f), new(.1f, 0, .5f), new(.2f, 0, .5f))) ==
            NativeOrbitOracleVerdict.Unknown, "degenerate triangle not silently qualified");
        var invalid = identity;
        invalid.M11 = float.NaN;
        Check(NativeOrbitFalseRejectionOracle.CheckFrustum(Back(), invalid).Verdict ==
            NativeOrbitOracleVerdict.Unknown, "nonfinite actual matrix");
        var invalidTranslationRejected = false;
        try { _ = new RenderMeshInstance(Back().Mesh, new(float.PositiveInfinity, 0, 0)); }
        catch (ArgumentException) { invalidTranslationRejected = true; }
        Check(invalidTranslationRejected, "public geometry boundary rejects nonfinite translation");
        var overflowing = Matrix4x4.Identity;
        overflowing.M11 = 1e20f;
        overflowing.M21 = -1e20f;
        Check(NativeOrbitFalseRejectionOracle.CheckFrustum(Triangle(new(1e20f, 1e20f, 2),
            new(1e20f, 1e20f, 3), new(1e20f, 1e20f, 4)), overflowing).Verdict ==
            NativeOrbitOracleVerdict.Unknown, "cancelled double result cannot certify overflowing GPU arithmetic");

        var perspective = Matrix4x4.CreatePerspectiveFieldOfView(1, 1, .1f, 100);
        Check(NativeOrbitFalseRejectionOracle.CheckFrustum(Triangle(new(-.1f, -.1f, -1),
            new(.1f, -.1f, -1), new(0, .1f, -1)), perspective).Verdict ==
            NativeOrbitOracleVerdict.NotConservativelyRejected, "actual perspective visible triangle");
        Check(NativeOrbitFalseRejectionOracle.CheckFrustum(Triangle(new(-.1f, -.1f, 1),
            new(.1f, -.1f, 1), new(0, .1f, 1)), perspective).Verdict ==
            NativeOrbitOracleVerdict.Safe, "actual perspective triangle behind camera");

        var eye = new Vector3(0, 0, 10);
        Check(Horizon(Back(), eye, 3) == NativeOrbitOracleVerdict.Safe, "far triangle behind full certified core");
        Check(Horizon(Triangle(new(-.2f, -.2f, 5), new(.2f, -.2f, 5), new(0, .2f, 5)), eye, 3) ==
            NativeOrbitOracleVerdict.NotConservativelyRejected, "near-side visible triangle");
        Check(Horizon(Triangle(new(5, -.2f, 0), new(5, .2f, 0), new(5.2f, 0, 0)), eye, 3) ==
            NativeOrbitOracleVerdict.NotConservativelyRejected, "triangle rays miss core");
        Check(Horizon(Back(), eye, 0) == NativeOrbitOracleVerdict.Unknown, "destroyed core has no authority");
        Check(Horizon(Back(), eye, -1) == NativeOrbitOracleVerdict.Unknown, "negative radius has no authority");
        // Normal-cone back-facing rejection (Groundwork #212).
        Check(BackFacing(Triangle(new(-.2f, -.2f, 5), new(.2f, -.2f, 5), new(0, .2f, 5)), eye) ==
            NativeOrbitOracleVerdict.NotConservativelyRejected, "triangle facing the eye cannot be back-face rejected");
        Check(BackFacing(Triangle(new(-.2f, -.2f, 5), new(0, .2f, 5), new(.2f, -.2f, 5)), eye) ==
            NativeOrbitOracleVerdict.Safe, "reversed winding faces away from the eye");
        Check(BackFacing(Triangle(new(0, -.2f, 4), new(0, .2f, 4), new(0, 0, 6)), eye) ==
            NativeOrbitOracleVerdict.Unknown, "edge-on triangle is not zero-error evidence");
        Check(BackFacing(Triangle(new(0, 0, 5), new(.1f, 0, 5), new(.2f, 0, 5)), eye) ==
            NativeOrbitOracleVerdict.Safe, "degenerate triangle covers no pixels");
        Check(BackFacing(Triangle(new(-.2f, -.2f, 5), new(0, .2f, 5), new(.2f, -.2f, 5)), new(float.NaN, 0, 10)) ==
            NativeOrbitOracleVerdict.Unknown, "nonfinite eye");
        Check(Horizon(Back(), eye, double.NaN) == NativeOrbitOracleVerdict.Unknown, "NaN radius has no authority");
        Check(Horizon(Back(), eye, .01) == NativeOrbitOracleVerdict.NotConservativelyRejected,
            "cave or removal shrink invalidates former occlusion");
        Check(Horizon(Back(), eye, 1) == NativeOrbitOracleVerdict.Safe, "smaller but sufficient core remains useful");
        Check(Horizon(Back(), new(0, 0, 2), 3) == NativeOrbitOracleVerdict.Unknown, "eye inside core");
        Check(Horizon(Back(), new(0, 0, 3), 3) == NativeOrbitOracleVerdict.Unknown, "eye on core boundary");
        Check(NativeOrbitFalseRejectionOracle.CheckHorizon(Back(), eye, 3, 8).Verdict ==
            NativeOrbitOracleVerdict.Unknown, "near clip enters guaranteed occluder");
        Check(NativeOrbitFalseRejectionOracle.CheckHorizon(Back(), eye, 3, -1).Verdict ==
            NativeOrbitOracleVerdict.Unknown, "invalid near clip input");
        Check(Horizon(Triangle(new(3, 0, 1), new(2.9f, .05f, .9f), new(2.9f, -.05f, .9f)),
            new(0, 0, 5), 3) == NativeOrbitOracleVerdict.Unknown, "tangent ray stays unknown");
        Check(Horizon(Triangle(new(2, 0, -2.5f), new(-1, 1.732f, -2.5f), new(-1, -1.732f, -2.5f)), eye, 3) ==
            NativeOrbitOracleVerdict.Unknown, "vertex-only far rays cannot qualify a triangle crossing the core");
        Check(Horizon(Triangle(new(0, 0, -5), new(.1f, 0, -5), new(.2f, 0, -5)), eye, 3) ==
            NativeOrbitOracleVerdict.Unknown, "horizon degenerate triangle");
        Check(Horizon(Back(), new(0, 0, -10), 3) == NativeOrbitOracleVerdict.NotConservativelyRejected,
            "camera cut exposes formerly hidden triangle");

        var shift = new Vector3(8192, -4096, 128);
        var visible = Triangle(new(-.5f, -.5f, .5f), new(.5f, -.5f, .5f), new(0, .5f, .5f));
        Check(NativeOrbitFalseRejectionOracle.CheckFrustum(new(visible.Mesh, shift), Matrix4x4.CreateTranslation(-shift)).Verdict ==
            NativeOrbitOracleVerdict.NotConservativelyRejected, "translated position and actual rebased WVP");
        Check(NativeOrbitFalseRejectionOracle.CheckHorizon(new(Back().Mesh, shift), eye + shift, shift, 3).Verdict ==
            NativeOrbitOracleVerdict.Safe, "explicit translated planet center preserves core geometry");
        Check(Horizon(new(Back().Mesh, shift), eye + shift, 3) != NativeOrbitOracleVerdict.Safe,
            "fixed origin must not silently follow translated geometry");

        foreach (var axis in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ })
        {
            var right = Vector3.Cross(axis, Math.Abs(axis.Y) < .5f ? Vector3.UnitY : Vector3.UnitX);
            var up = Vector3.Cross(axis, right);
            var center = -axis * 5;
            var patch = Triangle(center - right * .2f - up * .2f, center + right * .2f - up * .2f, center + up * .2f);
            Check(Horizon(patch, axis * 10, 3) == NativeOrbitOracleVerdict.Safe, "rotation-independent ray and triangle proof");
        }
        Check(NativeOrbitFalseRejectionOracle.SupportsCapturedVertexTransform(NativeOrbitFalseRejectionOracle.CapturedVertexTransformRenderer),
            "exact independently checked renderer contract is supported");
        Check(!NativeOrbitFalseRejectionOracle.SupportsCapturedVertexTransform(null),
            "missing renderer does not inherit shader proof support");
        Check(!NativeOrbitFalseRejectionOracle.SupportsCapturedVertexTransform(NativeOrbitFalseRejectionOracle.CapturedVertexTransformRenderer + " "),
            "renderer contract identity is exact without normalization");
        Check(!NativeOrbitFalseRejectionOracle.SupportsCapturedVertexTransform("0.1.0+unsupported-renderer"),
            "a new renderer requires a new shader proof review");
        var successor = NativeOrbitFalseRejectionOracle.CapturedVertexTransformSuccessorRenderer;
        Check(NativeOrbitFalseRejectionOracle.SupportsCapturedVertexTransform(successor),
            "exact source-equivalent successor renderer contract is supported");
        foreach (var unsupported in new[]
        {
            "0.1.0+4580", successor.ToUpperInvariant(), successor + " ", successor + "-dirty",
            successor[..^1] + "4", "0.1.0-dev.48168695620.1",
        })
            Check(!NativeOrbitFalseRejectionOracle.SupportsCapturedVertexTransform(unsupported),
                "malformed, case-changed, suffixed, future or package-only identity cannot inherit successor proof support");
        var closeOutside = Triangle(new(-1.00001f, -.2f, .4f), new(-1.00001f, .2f, .4f), new(-1.00001f, 0, .6f));
        Check(Frustum(closeOutside) == NativeOrbitOracleVerdict.Unknown &&
            NativeOrbitFalseRejectionOracle.CheckFrustumFloat32CommonPlanes(closeOutside, identity).Verdict == NativeOrbitOracleVerdict.Safe,
            "common-plane enclosure proves a strict margin without reducing heuristic tolerance");
        var boundary = Triangle(new(-1, -.2f, .4f), new(-1, .2f, .4f), new(-1, 0, .6f));
        Check(NativeOrbitFalseRejectionOracle.CheckFrustumFloat32CommonPlanes(boundary, identity).Verdict == NativeOrbitOracleVerdict.Unknown,
            "actual FP32 clip boundary stays unknown");
        var withinRounding = Triangle(new(MathF.BitDecrement(-1), -.2f, .4f), new(MathF.BitDecrement(-1), .2f, .4f), new(MathF.BitDecrement(-1), 0, .6f));
        Check(NativeOrbitFalseRejectionOracle.CheckFrustumFloat32CommonPlanes(withinRounding, identity).Verdict == NativeOrbitOracleVerdict.Unknown,
            "one-ULP boundary margin is not a robust exclusion");
        Check(NativeOrbitFalseRejectionOracle.CheckFrustumFloat32CommonPlanes(
            Triangle(new(-2, 0, .5f), new(2, -2, .5f), new(2, 2, .5f)), identity).Verdict == NativeOrbitOracleVerdict.Unknown,
            "no common-plane certificate for a crossing triangle");
        Check(NativeOrbitFalseRejectionOracle.CheckFrustumFloat32CommonPlanes(new(closeOutside.Mesh, Vector3.UnitX), identity).Verdict ==
            NativeOrbitOracleVerdict.Unknown, "translated packing is unsupported by the new enclosure");
        var subnormal = identity; subnormal.M12 = float.Epsilon;
        Check(NativeOrbitFalseRejectionOracle.CheckFrustumFloat32CommonPlanes(closeOutside, subnormal).Verdict ==
            NativeOrbitOracleVerdict.Unknown, "subnormal matrix input is unsupported");
        Check(NativeOrbitFalseRejectionOracle.CheckFrustumFloat32CommonPlanes(
            Triangle(new(-2, float.Epsilon, .5f), new(-2, .1f, .5f), new(-2, .2f, .6f)), identity).Verdict ==
            NativeOrbitOracleVerdict.Unknown, "subnormal position input is unsupported");
        var flush = Matrix4x4.Identity; flush.M11 = 1.1754943508222875E-38f; flush.M44 = 0;
        Check(NativeOrbitFalseRejectionOracle.CheckFrustumFloat32CommonPlanes(
            Triangle(new(-.01f, 0, 0), new(-.02f, .1f, 0), new(-.03f, 0, .1f)), flush).Verdict ==
            NativeOrbitOracleVerdict.Unknown, "underflow products include FTZ output uncertainty");
        Check(NativeOrbitFalseRejectionOracle.CheckFrustumFloat32CommonPlanes(
            Triangle(new(1e20f, 1e20f, 2), new(1e20f, 1e20f, 3), new(1e20f, 1e20f, 4)), overflowing).Verdict ==
            NativeOrbitOracleVerdict.Unknown, "interval cannot certify cancelling overflowing arithmetic");
        var cancellation = identity; cancellation.M11 = 1e10f; cancellation.M21 = -1e10f;
        Check(NativeOrbitFalseRejectionOracle.CheckFrustumFloat32CommonPlanes(
            Triangle(new(1,1,.4f), new(1,1,.5f), new(1,1,.6f)), cancellation).Verdict ==
            NativeOrbitOracleVerdict.Unknown, "cancellation error depends on absolute products, not final sum");
        var unknown = new NativeOrbitOracleResult(NativeOrbitOracleVerdict.Unknown, "SyntheticUnknown", 1);
        long alternativeBudget = 1;
        var alternative = NativeOrbitFalseRejectionOracle.ResolveFrustumUnknown(Back(), identity, unknown, true, eye, 3, 0, false, ref alternativeBudget);
        Check(alternative.Verdict == NativeOrbitOracleVerdict.Safe && alternative.Reason == "FrustumUnknownCertifiedCoreAlternative" && alternativeBudget == 0,
            "independent core Safe is a separately labelled alternative and fully charged");
        alternativeBudget = 0;
        Check(NativeOrbitFalseRejectionOracle.ResolveFrustumUnknown(Back(), identity, unknown, true, eye, 3, 0, false, ref alternativeBudget).Verdict ==
            NativeOrbitOracleVerdict.Unknown, "no core alternative beyond its work budget");
        alternativeBudget = 1;
        Check(NativeOrbitFalseRejectionOracle.ResolveFrustumUnknown(Back(), identity, unknown, false, eye, 3, 0, false, ref alternativeBudget).Verdict ==
            NativeOrbitOracleVerdict.Unknown && alternativeBudget == 1, "absent authority cannot create a core certificate");
        alternativeBudget = 1;
        Check(NativeOrbitFalseRejectionOracle.ResolveFrustumUnknown(Back(), identity, unknown, true, eye, .01, 0, false, ref alternativeBudget).Verdict ==
            NativeOrbitOracleVerdict.Unknown && alternativeBudget == 0, "alternative core miss never turns frustum unknown into mismatch");
        alternativeBudget = 1;
        var positive = new NativeOrbitOracleResult(NativeOrbitOracleVerdict.NotConservativelyRejected, "PositiveWitness", 1);
        Check(NativeOrbitFalseRejectionOracle.ResolveFrustumUnknown(Back(), identity, positive, true, eye, 3, 0, true, ref alternativeBudget) == positive && alternativeBudget == 1,
            "positive original mismatch is never overwritten by an alternative");
        alternativeBudget = 1;
        Check(NativeOrbitFalseRejectionOracle.ResolveFrustumUnknown(closeOutside, identity, unknown, false, default, 0, 0, true, ref alternativeBudget).Verdict ==
            NativeOrbitOracleVerdict.Safe && alternativeBudget == 0, "common-plane work is also fully charged");
        alternativeBudget = 1;
        Check(NativeOrbitFalseRejectionOracle.ResolveFrustumUnknown(closeOutside, identity, unknown, true, eye, .01, 0, true, ref alternativeBudget).Verdict ==
            NativeOrbitOracleVerdict.Unknown && alternativeBudget == 0, "separate core and enclosure passes each need their complete work charge");

        var empty = new RenderMeshInstance(RenderMesh.Create([], []), Vector3.Zero);
        Check(Frustum(empty) == NativeOrbitOracleVerdict.Safe && Horizon(empty, eye, 3) == NativeOrbitOracleVerdict.Safe,
            "empty geometry has no rejected triangle");
        Check(NativeOrbitFalseRejectionOracle.CheckFrustum(default, identity).Verdict == NativeOrbitOracleVerdict.Unknown,
            "missing geometry does not become an empty valid capture");
        Console.WriteLine($"PASS: {cases} independent native Orbit rejection-oracle cases; portable arithmetic only.");

        NativeOrbitOracleVerdict Frustum(RenderMeshInstance mesh) => NativeOrbitFalseRejectionOracle.CheckFrustum(mesh, identity).Verdict;
        static NativeOrbitOracleVerdict Horizon(RenderMeshInstance mesh, Vector3 position, double radius) =>
            NativeOrbitFalseRejectionOracle.CheckHorizon(mesh, position, radius).Verdict;
        void Check(bool success, string reason)
        {
            cases++;
            if (!success) throw new InvalidOperationException("Native Orbit oracle: " + reason);
        }
    }

    private static NativeOrbitOracleVerdict BackFacing(RenderMeshInstance mesh, Vector3 eye) =>
        NativeOrbitFalseRejectionOracle.CheckBackFacing(mesh, eye).Verdict;
    private static RenderMeshInstance Back() => Triangle(new(-.2f, -.2f, -5), new(.2f, -.2f, -5), new(0, .2f, -5));
    private static RenderMeshInstance Triangle(Vector3 a, Vector3 b, Vector3 c) =>
        new(RenderMesh.Create([a, b, c], [0, 1, 2]), Vector3.Zero);
}
