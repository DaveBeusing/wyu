using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Groundwork.Rendering;

internal static class NativeOrbitCaptureVerifierProbe
{
    private static readonly JsonSerializerOptions Json = WorldsYetUnseen.Client.NativeOrbitFrameJson.CreateOptions();
    private static void VerifyRainIsNotAdmitted()
    {
        var scene = new RenderScene(Matrix4x4.Identity, Vector4.One, Matrix4x4.Identity, 1, .1f, 100)
        {
            Rain = new RenderRain(1, Vector3.UnitX, Vector3.UnitZ, Vector3.Zero, 0, Vector3.One, new RenderRainGround(0, 0, new float[RenderRainGround.Columns])),
        };
        try
        {
            JsonSerializer.SerializeToUtf8Bytes(new RenderFrame(1, Vector4.One, scene), Json);
        }
        catch (NotSupportedException)
        {
            return;
        }
        throw new InvalidOperationException("A frame with rain must not enter the capture.");
    }

    private static void VerifyWaterIsNotAdmitted()
    {
        var water = new RenderWater(8192, new(0, 8193, 0), 0, .1f, new(.1f), new(.1f), Vector3.One, Vector3.One);
        var frame = new RenderFrame(1, Vector4.One,
            new RenderScene(Matrix4x4.Identity, Vector4.One, Matrix4x4.Identity, 1, .1f, 100) { Water = water });
        try
        {
            JsonSerializer.SerializeToUtf8Bytes(frame, Json);
        }
        catch (NotSupportedException error) when (error.Message.StartsWith("The native orbit capture does not admit water.", StringComparison.Ordinal))
        {
            try
            {
                JsonSerializer.Deserialize<RenderWater>("{}", Json);
            }
            catch (NotSupportedException rejected) when (rejected.Message.StartsWith("The native orbit capture does not read water.", StringComparison.Ordinal))
            {
                return;
            }
            throw new InvalidOperationException("Water must not enter the offline capture reader.");
        }
        throw new InvalidOperationException("A frame with water must not enter the capture.");
    }

    internal static void VerifyReasons()
    {
        VerifyRainIsNotAdmitted();
        VerifyWaterIsNotAdmitted();
        VerifyReviewedTerrainTransform();
        var root = Path.Combine(Path.GetTempPath(), "wyu-native-orbit-reasons-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var valid = Fixture.Create(root, "valid");
            var safe = Same(valid);
            Check(safe.UnknownOracleGroups == 0 && safe.Details.Count == 0, "Safe groups must not become unknown reason rows");
            var budget = Same(valid, budget: 0);
            Check(budget.Verification.OracleUnknownFrames == 1 && budget.Verification.OracleMismatchCount is null &&
                budget.UnknownOracleGroups == 0 && budget.FrameReasonCounts.Single().Reason == "Oracle work budget exhausted",
                "Unreplayed budget-exhausted frame must stay unknown without invented group results");
            var mismatch = Same(Fixture.Create(root, "visible", visible: true));
            Check(mismatch.Verification.ObservedOracleMismatches == 1 && mismatch.Verification.Integrity == "CHANGES REQUIRED",
                "Reason reporting must preserve the positive mismatch failure");
            var clip = Fixture.Create(root, "clip", twoGroups: true,
                sourcePositions: [new(-1,-.2f,.4f),new(-1,.2f,.4f),new(-1,0,.6f)]);
            clip.Native["WorldViewProjection"] = JsonSerializer.SerializeToNode(Matrix4x4.Identity, Json); clip.Flush();
            var capped = Same(clip, details: 1);
            Check(capped.UnknownOracleGroups == 2 && capped.GroupReasonCounts.Single().Reason == "ClipBoundaryOrDegenerateTriangle" &&
                capped.GroupReasonCounts.Single().Count == 2 && capped.Details.Count == 1 && capped.DetailsTruncated == 1 &&
                capped.Details[0].Group == 0 && capped.Details[0].Decision == "Frustum", "Group reason count/cap/identity mismatch");
            var noDetails = Same(clip, details: 0);
            Check(noDetails.Details.Count == 0 && noDetails.DetailsTruncated == 2 && noDetails.UnknownOracleGroups == 2,
                "Zero detail cap must preserve complete counts");
            var core = Fixture.Create(root, "core", sourcePositions: [new(-.2f,0,-5),new(0,0,-5),new(.2f,0,-5)]);
            SetHorizonProof(core, 1, 1); core.Flush();
            var coreTrace = Same(core);
            Check(coreTrace.GroupReasonCounts.Single().Reason == "CoreBoundaryOrUnsupportedTriangle" &&
                coreTrace.GroupReasonCounts.Single().Decision == "Horizon", "Existing core uncertainty must remain distinct from clip uncertainty");
            foreach (var cap in new[] { -1, 65 })
            {
                var rejected = false;
                try { NativeOrbitCaptureVerifier.VerifyReasons(valid.Root, cap); } catch (ArgumentOutOfRangeException) { rejected = true; }
                Check(rejected, "Unbounded reason detail cap admitted");
            }
            Console.WriteLine("PASS: native reason report parity, clip/core distinction, cap/accounting, budget and positive-mismatch controls; no capture or qualification.");
        }
        finally { Directory.Delete(root, recursive: true); }

        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        static NativeOrbitCaptureVerifier.ReasonsReport Same(Fixture fixture, int details = 64, long budget = 500_000_000)
        {
            var legacy = NativeOrbitCaptureVerifier.Verify(fixture.Root, budget);
            var traced = NativeOrbitCaptureVerifier.VerifyReasons(fixture.Root, details, budget);
            Check(JsonSerializer.Serialize(legacy) == JsonSerializer.Serialize(traced.Verification), "Trace changed the exact legacy report");
            Check(traced.GroupReasonCounts.Sum(p => p.Count) == traced.UnknownOracleGroups &&
                traced.Details.Count + traced.DetailsTruncated == traced.UnknownOracleGroups,
                "Reason accounting lost or duplicated groups");
            return traced;
        }
    }

    private static void VerifyReviewedTerrainTransform()
    {
        NativeOrbitOracleProbe.VerifyReviewedTerrainTransform();
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.CapturedReviewedTerrainRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.CapturedFrameTerrainRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.CapturedNativeReadinessRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.CapturedPrefixTerrainRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.CapturedOrdinaryTerrainRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.CapturedOpticalSuccessorOrdinaryRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.CapturedAudioRecoveryOrdinaryRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.ReviewedMeshObservationOrdinaryRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.ReviewedMaterialReadbackOrdinaryRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.ReviewedCloudLayerOrdinaryRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.ReviewedNaturalCloudOrdinaryRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.ReviewedDistributedCloudOrdinaryRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.ReviewedCorrectedCloudOrdinaryRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.ReviewedSharedBudgetCloudOrdinaryRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.ReviewedCloudEdgeOrdinaryRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.ReviewedDeclaredSkyOrdinaryRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.ReviewedFarCloudDetailOrdinaryRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.ReviewedForegroundPropOrdinaryRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.ReviewedPropFadeOrdinaryRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.ReviewedRainOrdinaryRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.ReviewedFlightPipelineOrdinaryRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.ReviewedGroundSnowOrdinaryRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.ReviewedTerrainBuildOrdinaryRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.ReviewedSteadyImageOrdinaryRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.ReviewedPropModelOrdinaryRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.ReviewedInterfacePassOrdinaryRenderer);
        VerifyRestrictedRenderer(WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.ReviewedWetGroundOrdinaryRenderer);
    }

    private static void VerifyRestrictedRenderer(string reviewedRenderer)
    {
        var root = Path.Combine(Path.GetTempPath(), "wyu-reviewed-terrain-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var fixture = Fixture.Create(root, "enclosure", sourcePositions:
                [new(-1.00001f,-.2f,.4f), new(-1.00001f,.2f,.4f), new(-1.00001f,0,.6f)]);
            Reset();
            var supported = NativeOrbitCaptureVerifier.Verify(fixture.Root);
            Check(supported.OracleKnownFrames == 1 && supported.AlternativeFloat32Groups == 1 &&
                supported.AlternativeCoreGroups == 0 && supported.OracleMismatchCount == 0 && supported.Qualification == "BLOCKED" &&
                supported.RuntimeImplementation226 == "NO-GO", "Restricted synthetic enclosure grants no qualification");
            foreach (var flag in new[] { "TexturedDrawPath", "ShadowedDrawPath", "MaterialPipelineBound" })
            {
                foreach (var invalid in new JsonNode?[] { JsonValue.Create(true), null, JsonValue.Create("false"), JsonValue.Create(0), new JsonObject() })
                {
                    Reset(); fixture.Native[flag] = invalid?.DeepClone(); fixture.Flush(); Unknown();
                }
                Reset(); fixture.Native.Remove(flag); fixture.Flush(); Unknown();
            }
            foreach (var fused in new JsonNode?[] { JsonValue.Create(0), JsonValue.Create("null"), new JsonObject() })
            {
                Reset(); fixture.Native["FusedTerrainStyle"] = fused?.DeepClone(); fixture.Flush(); Unknown();
            }
            Reset(); fixture.Native.Remove("FusedTerrainStyle"); fixture.Flush(); Unknown();
            foreach (var renderer in new[]
            {
                reviewedRenderer[..11], reviewedRenderer.ToUpperInvariant(),
                reviewedRenderer + "-dirty",
                reviewedRenderer + " ",
                reviewedRenderer[..^1] + (reviewedRenderer[^1] == '8' ? "9" : "8"),
                "0.1.0-dev.50696072816.1", "0.1.0-dev.50745919371.1",
            })
            {
                Reset(); fixture.Manifest["renderer"] = renderer; fixture.Flush(); Unknown();
            }
            foreach (var legacy in new[] { WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.CapturedVertexTransformRenderer,
                WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.CapturedVertexTransformSuccessorRenderer })
            {
                Reset(); fixture.Manifest["renderer"] = legacy;
                fixture.Native["TexturedDrawPath"] = true; fixture.Native["ShadowedDrawPath"] = "legacy-malformed";
                fixture.Native.Remove("MaterialPipelineBound"); fixture.Flush();
                Check(NativeOrbitCaptureVerifier.Verify(fixture.Root).AlternativeFloat32Groups == 1,
                    "Historical profiles must not acquire successor-only flag requirements");
            }
            Reset();
            foreach (var budget in new long[] { 0, 1 })
            {
                var exhausted = NativeOrbitCaptureVerifier.Verify(fixture.Root, budget);
                Check(exhausted.OracleUnknownFrames == 1 && exhausted.OracleMismatchCount is null && exhausted.AlternativeFloat32Groups == 0,
                    "Original and alternative work exhaustion preserves nullable mismatch total");
            }
            var translated = Fixture.Create(root, "translated", sourcePositions:
                [new(-1.00001f,-.2f,.4f), new(-1.00001f,.2f,.4f), new(-1.00001f,0,.6f)], sourceTranslation: Vector3.UnitY);
            SetPath(translated); translated.Native["WorldViewProjection"] = JsonSerializer.SerializeToNode(Matrix4x4.Identity, Json); translated.Flush();
            var translatedReport = NativeOrbitCaptureVerifier.Verify(translated.Root);
            Check(translatedReport.OracleUnknownFrames == 1 && translatedReport.AlternativeFloat32Groups == 0 && translatedReport.OracleMismatchCount is null,
                "Exact restricted identity cannot bypass translated-geometry rejection");
            var visible = Fixture.Create(root, "visible", visible: true); SetPath(visible); visible.Flush();
            var mismatch = NativeOrbitCaptureVerifier.Verify(visible.Root);
            Check(mismatch.ObservedOracleMismatches == 1 && mismatch.Integrity == "CHANGES REQUIRED",
                "Restricted identity preserves positive mismatch failure");
            Console.WriteLine("PASS: reviewed terrain verifier flags, exact identity, legacy parity, translation, budget and mismatch controls.");

            void Reset()
            {
                SetPath(fixture); fixture.Native["WorldViewProjection"] = JsonSerializer.SerializeToNode(Matrix4x4.Identity, Json); fixture.Flush();
            }
            void Unknown()
            {
                var report = NativeOrbitCaptureVerifier.Verify(fixture.Root);
                Check(report.OracleUnknownFrames == 1 && report.AlternativeFloat32Groups == 0 && report.OracleMismatchCount is null &&
                    report.ObservedOracleMismatches == 0, "Unsupported successor path must stay Unknown, not zero-error evidence");
            }
        }
        finally { Directory.Delete(root, recursive: true); }

        void SetPath(Fixture fixture)
        {
            fixture.Manifest["renderer"] = reviewedRenderer;
            fixture.Native["TexturedDrawPath"] = false; fixture.Native["ShadowedDrawPath"] = false;
            fixture.Native["MaterialPipelineBound"] = false; fixture.Native["FusedTerrainStyle"] = null;
        }
        static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }

    internal static void Verify()
    {
        VerifyReasons();
        var root = Path.Combine(Path.GetTempPath(), "wyu-native-orbit-verifier-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var cases = 0;
        try
        {
            var valid = Fixture.Create(root, "valid");
            var result = NativeOrbitCaptureVerifier.Verify(valid.Root);
            Check(result.Integrity == "VERIFIED" && result.OracleKnownFrames == 1 && result.OracleMismatchCount == 0 &&
                result.UniquePresentCandidates == 1 && result.VerifiedPresentCalls == 1 && result.SuccessfulPresentCalls == 1 && result.MissingCpuFrames == 1 && result.MissingGpuFrames == 1 &&
                result.Qualification == "BLOCKED" && result.RuntimeImplementation226 == "NO-GO" && result.PhysicalDisplay == "UNAVAILABLE",
                "Bound synthetic arithmetic never grants qualification");
            var budget = NativeOrbitCaptureVerifier.Verify(valid.Root, maximumReplayTriangles: 0);
            Check(budget.OracleUnknownFrames == 1 && budget.OracleMismatchCount is null && budget.Qualification == "BLOCKED",
                "Bounded oracle work exhaustion never becomes zero mismatches");
            var visible = Fixture.Create(root, "visible", visible: true);
            var mismatch = NativeOrbitCaptureVerifier.Verify(visible.Root);
            Check(mismatch.Integrity == "CHANGES REQUIRED" && mismatch.OracleMismatchCount == 1 && mismatch.Qualification == "BLOCKED",
                "Independent replay detects deliberately rejected visible triangle");
            Accepted("missing-present", value => value.Rows.RemoveAt(1), value => value.MissingPresentFrames == 1 && value.UniquePresentCandidates == 0);
            Accepted("ambiguous-present", value => { var copy = value.Rows[1].DeepClone().AsObject(); copy["present"]!["CallOrdinal"] = 2UL; value.Rows.Add(copy); }, value => value.AmbiguousPresentFrames == 1 && value.UniquePresentCandidates == 0);
            Accepted("no-lifetime-binding", value => value.Native.Remove("SwapChainLifetime"), value => value.UniquePresentCandidates == 1 && value.VerifiedPresentCalls == 0 && value.PresentEndpoint == "UNAVAILABLE");
            Accepted("different-lifetime", value => value.Native["SwapChainLifetime"] = 2L, value => value.MissingPresentFrames == 1 && value.VerifiedPresentCalls == 0);
            Accepted("unavailable-render-link", value => { value.Rows[1]["present"]!["RenderOwnerLifetime"] = 0L; value.Rows[1]["present"]!["RenderFrameSequence"] = 0UL; value.Rows[1]["present"]!["RenderQueueFence"] = 0UL; }, value => value.VerifiedPresentCalls == 0 && value.PresentEndpoint == "UNAVAILABLE");
            Accepted("wrong-render-fence", value => { value.Rows[1]["present"]!["QueueFence"] = 1UL; value.Rows[1]["present"]!["RenderQueueFence"] = 2UL; }, value => value.VerifiedPresentCalls == 0);
            Accepted("interleaved-queue-work", value => value.Rows[1]["present"]!["QueueFence"] = 1000UL, value => value.VerifiedPresentCalls == 1);
            Accepted("wrong-render-sequence", value => value.Rows[1]["present"]!["RenderFrameSequence"] = 2UL, value => value.VerifiedPresentCalls == 0);
            Accepted("wrong-render-owner", value => value.Rows[1]["present"]!["RenderOwnerLifetime"] = 2L, value => value.VerifiedPresentCalls == 0);
            Accepted("failed-present", value => value.Rows[1]["present"]!["HResult"] = -1, value => value.VerifiedPresentCalls == 1 && value.SuccessfulPresentCalls == 0);
            Accepted("missing-timings", value => { value.Rows[0].Remove("cpuHostFrameNs"); value.Rows[0].Remove("gpuFrameNs"); }, value => value.MissingCpuFrames == 1 && value.MissingGpuFrames == 1);
            Accepted("unknown-not-zero", value => { value.Native["Complete"] = false; value.Native["FrustumRejected"]!["Low"] = 0UL; value.Native["Unknown"]!["Low"] = 1UL; }, value => value.OracleUnknownFrames == 1 && value.OracleMismatchCount is null);
            Accepted("contradictory-masks", value => value.Native["TerrainSubmitted"]!["Low"] = 1UL, value => value.OracleUnknownFrames == 1 && value.OracleMismatchCount is null);
            Accepted("no-native", value => { value.Rows.RemoveAt(0); value.Manifest["nativeRecords"] = 0UL; }, value => value.Integrity == "INCOMPLETE" && value.NativeFrames == 0 && value.OracleMismatchCount is null);
            Accepted("partial-damage", value => value.Native["PartialDamage"] = true, value => value.OracleUnknownFrames == 1 && value.OracleMismatchCount is null);
            Accepted("disabled-frustum", value => value.Native["FrustumEnabled"] = false, value => value.OracleUnknownFrames == 1 && value.OracleMismatchCount is null);
            var retained = Fixture.Create(root, "retained"); AddRetained(retained); retained.Flush();
            var retainedReport = NativeOrbitCaptureVerifier.Verify(retained.Root);
            Check(retainedReport.OracleKnownFrames == 2 && retainedReport.OracleMismatchCount == 0 && retainedReport.VerifiedPresentCalls == 2, "Retained-color lineage replay");
            var missingLineage = Fixture.Create(root, "missing-lineage"); AddRetained(missingLineage);
            missingLineage.Rows[1]["native"]!["ColorSourceFence"] = 999UL; missingLineage.Flush();
            var missingLineageReport = NativeOrbitCaptureVerifier.Verify(missingLineage.Root);
            Check(missingLineageReport.OracleKnownFrames == 1 && missingLineageReport.OracleUnknownFrames == 1 && missingLineageReport.OracleMismatchCount is null, "Missing lineage never becomes aggregate zero");
            var retainedMismatch = Fixture.Create(root, "retained-mismatch", visible: true); AddRetained(retainedMismatch); retainedMismatch.Flush();
            var retainedMismatchReport = NativeOrbitCaptureVerifier.Verify(retainedMismatch.Root);
            Check(retainedMismatchReport.ObservedOracleMismatches == 2 && retainedMismatchReport.Integrity == "CHANGES REQUIRED", "Retained observed mismatch remains failing");
            var partialMismatch = Fixture.Create(root, "partial-mismatch", visible: true, twoGroups: true);
            partialMismatch.Native["FrustumRejected"]!["Low"] = 1UL; partialMismatch.Native["Unknown"]!["Low"] = 2UL; partialMismatch.Flush();
            var partialMismatchReport = NativeOrbitCaptureVerifier.Verify(partialMismatch.Root);
            Check(partialMismatchReport.OracleUnknownFrames == 1 && partialMismatchReport.ObservedOracleMismatches == 1 &&
                partialMismatchReport.OracleMismatchCount is null && partialMismatchReport.Integrity == "CHANGES REQUIRED", "Known bad rejection fails even when another group is unknown");
            var smallerNative = Fixture.Create(root, "smaller-native-radius", sourcePositions:
                [new(2, 0, -1), new(2.1f, .1f, -1), new(2, .1f, -1.1f)]);
            SetHorizonProof(smallerNative, declaredRadius: 2, nativeRadius: 1);
            smallerNative.Flush();
            var smallerNativeReport = NativeOrbitCaptureVerifier.Verify(smallerNative.Root);
            Check(smallerNativeReport.ObservedOracleMismatches == 1 && smallerNativeReport.Integrity == "CHANGES REQUIRED",
                "Replay uses smaller actual native radius rather than larger context radius");
            var coreAlternative = Fixture.Create(root, "core-alternative", sourcePositions:
                [new(-.2f,-.2f,-5),new(.2f,-.2f,-5),new(0,.2f,-5)]);
            SetHorizonProof(coreAlternative, declaredRadius: 1, nativeRadius: 1);
            coreAlternative.Native["FrustumRejected"]!["Low"] = 1UL;
            coreAlternative.Native["HorizonRejected"]!["Low"] = 0UL;
            var narrow = Matrix4x4.Identity;
            narrow.M11 = 0; narrow.M22 = 0; narrow.M33 = 0; narrow.M41 = -1.000001f; narrow.M43 = .5f;
            coreAlternative.Native["WorldViewProjection"] = JsonSerializer.SerializeToNode(narrow, Json);
            coreAlternative.Flush();
            var coreAlternativeReport = NativeOrbitCaptureVerifier.Verify(coreAlternative.Root);
            Check(coreAlternativeReport.OracleKnownFrames == 1 && coreAlternativeReport.AlternativeCoreGroups == 1 &&
                coreAlternativeReport.AlternativeFloat32Groups == 0 && coreAlternativeReport.ObservedOracleMismatches == 0,
                "Strict captured context can provide a labelled independent core alternative");
            var coreBudget = NativeOrbitCaptureVerifier.Verify(coreAlternative.Root, maximumReplayTriangles: 1);
            Check(coreBudget.OracleUnknownFrames == 1 && coreBudget.OracleMismatchCount is null,
                "Extra full core triangle pass needs its own remaining budget");
            coreAlternative.Sidecar["authoritativeAtSubmit"] = false;
            RebindContext(coreAlternative); coreAlternative.Flush();
            Check(NativeOrbitCaptureVerifier.Verify(coreAlternative.Root).OracleUnknownFrames == 1,
                "Absent current-world authority cannot establish the core alternative");
            coreAlternative.Sidecar["authoritativeAtSubmit"] = true;
            coreAlternative.Sidecar["currentAtSubmit"]!["TerrainRevision"] = 2UL;
            RebindContext(coreAlternative); coreAlternative.Flush();
            MustReject(coreAlternative.Root, "stale-core-alternative-publication");
            var enclosure = Fixture.Create(root, "enclosure", sourcePositions:
                [new(-1.00001f,-.2f,.4f),new(-1.00001f,.2f,.4f),new(-1.00001f,0,.6f)]);
            enclosure.Manifest["renderer"] = WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.CapturedVertexTransformRenderer;
            enclosure.Native["WorldViewProjection"] = JsonSerializer.SerializeToNode(Matrix4x4.Identity, Json);
            enclosure.Native["FusedTerrainStyle"] = null; enclosure.Flush();
            var enclosureReport = NativeOrbitCaptureVerifier.Verify(enclosure.Root);
            Check(enclosureReport.OracleKnownFrames == 1 && enclosureReport.AlternativeCoreGroups == 0 && enclosureReport.AlternativeFloat32Groups == 1,
                "Known nonfused shader path can establish the separately reported FP32 common-plane proof");
            var successor = WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.CapturedVertexTransformSuccessorRenderer;
            enclosure.Manifest["renderer"] = successor; enclosure.Flush();
            var successorReport = NativeOrbitCaptureVerifier.Verify(enclosure.Root);
            Check(successorReport.OracleKnownFrames == 1 && successorReport.AlternativeCoreGroups == 0 &&
                successorReport.AlternativeFloat32Groups == 1 && successorReport.Qualification == "BLOCKED",
                "Exact source-equivalent successor permits only the known nonfused FP32 certificate");
            foreach (var unsupported in new[]
            {
                "0.1.0+4580", successor.ToUpperInvariant(), successor + " ", successor + "-dirty",
                successor[..^1] + "4", "0.1.0-dev.48168695620.1",
            })
            {
                enclosure.Manifest["renderer"] = unsupported; enclosure.Flush();
                var unsupportedReport = NativeOrbitCaptureVerifier.Verify(enclosure.Root);
                Check(unsupportedReport.OracleUnknownFrames == 1 && unsupportedReport.AlternativeFloat32Groups == 0 &&
                    unsupportedReport.OracleMismatchCount is null && unsupportedReport.ObservedOracleMismatches == 0,
                    "Unsupported successor identity stays unknown rather than becoming zero-error evidence");
            }
            enclosure.Manifest["renderer"] = "0.1.0+unsupported-renderer"; enclosure.Flush();
            Check(NativeOrbitCaptureVerifier.Verify(enclosure.Root).OracleUnknownFrames == 1,
                "A different renderer cannot inherit the checked vertex-transform proof");
            enclosure.Manifest.Remove("renderer"); enclosure.Flush();
            Check(NativeOrbitCaptureVerifier.Verify(enclosure.Root).OracleUnknownFrames == 1,
                "A missing renderer declaration cannot establish the checked vertex-transform proof");
            foreach (var supported in new[] { WorldsYetUnseen.Client.NativeOrbitFalseRejectionOracle.CapturedVertexTransformRenderer, successor })
            {
                enclosure.Manifest["renderer"] = supported;
                enclosure.Native["FusedTerrainStyle"] = 0; enclosure.Flush();
                Check(NativeOrbitCaptureVerifier.Verify(enclosure.Root).OracleUnknownFrames == 1,
                    "Neither supported renderer can use the nonfused enclosure for a fused path");
            }
            var translated = Fixture.Create(root, "successor-translated-enclosure", sourcePositions:
                [new(-1.00001f,-.2f,.4f),new(-1.00001f,.2f,.4f),new(-1.00001f,0,.6f)], sourceTranslation: Vector3.UnitY);
            translated.Manifest["renderer"] = successor;
            translated.Native["WorldViewProjection"] = JsonSerializer.SerializeToNode(Matrix4x4.Identity, Json);
            translated.Native["FusedTerrainStyle"] = null; translated.Flush();
            var translatedReport = NativeOrbitCaptureVerifier.Verify(translated.Root);
            Check(translatedReport.OracleUnknownFrames == 1 && translatedReport.AlternativeFloat32Groups == 0 &&
                translatedReport.OracleMismatchCount is null,
                "Supported successor cannot bypass the zero-group-translation enclosure restriction");

            Rejected("qualification-go", value => value.Manifest["qualification"] = "PASSED");
            Rejected("runtime-go", value => value.Manifest["runtimeImplementation226"] = "GO");
            foreach (var name in new[] { "hostStorageLoss", "nativeDropped", "nativePresentDropped", "attachmentFailures", "missingAcceptedRecords" })
                Rejected("loss-" + name, value => value.Manifest[name] = 1UL);
            Rejected("missing-present-loss", value => value.Manifest.Remove("nativePresentDropped"));
            Rejected("context-tamper", value => value.Sidecar["mode"] = "Baseline");
            Rejected("frame-tamper", value => value.Native["Frame"]!["Sequence"] = 2UL);
            Rejected("expected-hash-tamper", value => value.Rows[0]["expectedPublicFrameSha256"] = new string('F', 64));
            Rejected("binding-tamper", value => value.Native["Frame"]!["OrbitalCaptureBinding"] = new string('E', 64));
            Rejected("triangle-binding-tamper", value => value.Native["TrianglePositionsSha256"] = new string('D', 64));
            Rejected("absent-mask-group", value => value.Native["HorizonRejected"]!["High"] = 1UL);
            Rejected("duplicate-native-fence", value => { value.Rows.Insert(1, value.Rows[0].DeepClone().AsObject()); value.Manifest["nativeRecords"] = 2UL; });
            Rejected("duplicate-present", value => value.Rows.Add(value.Rows[1].DeepClone().AsObject()));
            Rejected("missing-native-sequence", value => value.Native.Remove("Sequence"));
            Rejected("unknown-schema", value => value.Rows[0]["schema"] = "wyu.native-orbit-frame.v99");
            Rejected("invalid-dimension", value => value.Native["Width"] = 0);
            Rejected("invalid-clock", value => value.Native["SubmittedQpc"] = 1L);
            Rejected("invented-display", value => value.Rows[0]["physicalDisplayNs"] = 1L);
            Rejected("negative-duration", value => value.Rows[0]["cpuHostFrameNs"] = -1L);
            Rejected("page-traversal", value => value.Manifest["pages"]![0]!["name"] = "../outside.jsonl");
            Rejected("duplicate-page", value => value.Manifest["pages"]!.AsArray().Add(value.Manifest["pages"]![0]!.DeepClone()));
            Rejected("page-digest", value => value.Manifest["pages"]![0]!["sha256"] = new string('C', 64));
            RawRejected("invalid-utf8", bytes => { bytes[0] = 255; return bytes; });
            RawRejected("missing-newline", bytes => bytes[..^1]);
            RawRejected("duplicate-json-property", bytes => Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bytes).Replace("\"OwnerLifetime\":1", "\"OwnerLifetime\":1,\"OwnerLifetime\":2", StringComparison.Ordinal)));
            GeometryRejected("truncated-geometry", bytes => bytes[..^1]);
            GeometryRejected("trailing-geometry", bytes => [.. bytes, 0]);
            GeometryRejected("invalid-magic", bytes => { bytes[0] = (byte)'X'; return bytes; });
            GeometryRejected("too-many-groups", bytes => { BitConverter.GetBytes(98).CopyTo(bytes, 12); return bytes; });
            GeometryRejected("nonfinite-position", bytes => { BitConverter.GetBytes(float.NaN).CopyTo(bytes, 36); return bytes; });
            GeometryRejected("invalid-index", bytes => { BitConverter.GetBytes(3U).CopyTo(bytes, bytes.Length - 4); return bytes; });
            Console.WriteLine($"PASS: {cases} synthetic native-capture integrity/oracle replay cases; no capture authenticity or qualification inferred.");
        }
        finally
        {
            var parent = Path.GetDirectoryName(Path.GetFullPath(root));
            if (string.Equals(parent, Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                Directory.Delete(root, recursive: true);
        }

        void Check(bool success, string message) { cases++; if (!success) throw new InvalidOperationException(message); }
        void Accepted(string name, Action<Fixture> mutate, Func<NativeOrbitCaptureVerifier.Report, bool> predicate)
        {
            var fixture = Fixture.Create(root, name); mutate(fixture); fixture.Flush();
            var report = NativeOrbitCaptureVerifier.Verify(fixture.Root);
            Check(predicate(report) && report.Qualification == "BLOCKED" && report.RuntimeImplementation226 == "NO-GO", name);
        }
        void Rejected(string name, Action<Fixture> mutate)
        {
            var fixture = Fixture.Create(root, name); mutate(fixture); fixture.Flush(); MustReject(fixture.Root, name);
        }
        void RawRejected(string name, Func<byte[], byte[]> mutate)
        {
            var fixture = Fixture.Create(root, name); fixture.Flush();
            var path = Path.Combine(fixture.Root, "native-orbit-0000.jsonl");
            var bytes = mutate(File.ReadAllBytes(path)); File.WriteAllBytes(path, bytes); fixture.RefreshPage(bytes);
            fixture.WriteManifest(); MustReject(fixture.Root, name);
        }
        void GeometryRejected(string name, Func<byte[], byte[]> mutate)
        {
            var fixture = Fixture.Create(root, name); var bytes = mutate(File.ReadAllBytes(fixture.GeometryPath));
            File.WriteAllBytes(fixture.GeometryPath, bytes); fixture.Geometry["bytes"] = bytes.Length; fixture.Geometry["sha256"] = Hash(bytes);
            fixture.Flush(); MustReject(fixture.Root, name);
        }
        void MustReject(string path, string name)
        {
            try { NativeOrbitCaptureVerifier.Verify(path); }
            catch (Exception exception) when (exception is InvalidDataException or JsonException or KeyNotFoundException or DecoderFallbackException or ArgumentException or EndOfStreamException)
            { cases++; return; }
            throw new InvalidOperationException("Unsafe synthetic capture accepted: " + name);
        }
    }

    private static void SetHorizonProof(Fixture fixture, double declaredRadius, double nativeRadius)
    {
        var sidecar = fixture.Sidecar;
        var source = JsonSerializer.SerializeToNode(new { View = new { RendererEpoch = 1UL }, TerrainRevision = 1UL, Generation = 1UL }, Json)!;
        sidecar["mode"] = "Horizon";
        sidecar["authoritativeAtSubmit"] = true;
        sidecar["source"] = source.DeepClone(); sidecar["currentAtSubmit"] = source.DeepClone();
        sidecar["destinationEpoch"] = 2UL; sidecar["renderedInnerRadius"] = declaredRadius; sidecar["renderedOuterRadius"] = 4d;
        sidecar["core"] = new JsonObject { ["Descriptor"] = sidecar["descriptor"]!.DeepClone(),
            ["Terrain"] = source.DeepClone(), ["RadiusMeters"] = declaredRadius };
        var native = fixture.Native;
        native["HorizonInnerRadius"] = nativeRadius; native["HorizonAdmitted"] = true; native["HorizonEvaluated"] = true;
        native["HorizonAvailable"] = true; native["FrustumRejected"]!["Low"] = 0UL; native["HorizonRejected"]!["Low"] = 1UL;
        var view = Matrix4x4.CreateLookAt(new(0, 0, 3), Vector3.Zero, Vector3.UnitY);
        native["Frame"]!["Scene"]!["View"] = JsonSerializer.SerializeToNode(view, Json);
        native["WorldViewProjection"] = JsonSerializer.SerializeToNode(view * Matrix4x4.CreatePerspectiveFieldOfView(1, 1, .1f, 100), Json);
        RebindContext(fixture);
    }

    private static void RebindContext(Fixture fixture)
    {
        var contextSha = Hash(JsonSerializer.SerializeToUtf8Bytes(fixture.Sidecar, Json));
        fixture.Contexts["contexts"]![0]!["sha256"] = contextSha;
        var frame = fixture.Native["Frame"]!.AsObject(); frame["OrbitalCaptureBinding"] = null;
        var inputSha = Hash(JsonSerializer.SerializeToUtf8Bytes(frame, Json));
        frame["OrbitalCaptureBinding"] = Hash(JsonSerializer.SerializeToUtf8Bytes(new { contextSha256 = contextSha,
            Sequence = fixture.Native["Sequence"]!.GetValue<ulong>(), publicFrameSha256 = inputSha }, Json));
        fixture.Rows[0]["contextSha256"] = contextSha; fixture.Rows[0]["expectedPublicFrameSha256"] = inputSha;
    }

    private static void AddRetained(Fixture fixture)
    {
        var row = fixture.Rows[0].DeepClone().AsObject(); var native = row["native"]!.AsObject(); var frame = native["Frame"]!.AsObject();
        frame["Sequence"] = 2UL; frame["OrbitalCaptureBinding"] = null;
        var inputSha = Hash(JsonSerializer.SerializeToUtf8Bytes(frame, Json));
        var contextSha = row["contextSha256"]!.GetValue<string>();
        frame["OrbitalCaptureBinding"] = Hash(JsonSerializer.SerializeToUtf8Bytes(new { contextSha256 = contextSha, Sequence = 2UL, publicFrameSha256 = inputSha }, Json));
        row["expectedPublicFrameSha256"] = inputSha;
        native["Sequence"] = 2UL; native["QueueFence"] = 2UL; native["RecordingStartedQpc"] = 200L; native["SubmittedQpc"] = 210L;
        native["Complete"] = false; native["MatrixAvailable"] = false; native["PreservedColor"] = true;
        native["ColorLineageAvailable"] = true; native["ColorSourceSequence"] = 1UL; native["ColorSourceFence"] = 1UL;
        native["FrustumRejected"]!["Low"] = 0UL; native["Unknown"]!["Low"] = 1UL;
        var present = fixture.Rows[1].DeepClone().AsObject();
        present["present"]!["CallOrdinal"] = 2UL; present["present"]!["QueueFence"] = 100UL;
        present["present"]!["RenderOwnerLifetime"] = 1L; present["present"]!["RenderFrameSequence"] = 2UL; present["present"]!["RenderQueueFence"] = 2UL;
        present["present"]!["BeforeQpc"] = 220L; present["present"]!["AfterQpc"] = 230L;
        fixture.Rows.Insert(1, row); fixture.Rows.Add(present); fixture.Manifest["nativeRecords"] = 2UL;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    internal sealed class Fixture
    {
        internal required string Root { get; init; }
        internal required string GeometryPath { get; init; }
        internal required JsonObject Manifest { get; init; }
        internal required JsonObject Contexts { get; init; }
        internal required List<JsonObject> Rows { get; init; }
        internal JsonObject Native => Rows[0]["native"]!.AsObject();
        internal JsonObject Sidecar => Contexts["contexts"]![0]!["sidecar"]!.AsObject();
        internal JsonObject Geometry => Contexts["geometries"]![0]!.AsObject();
        internal static Fixture Create(string root, string name, bool visible = false, bool twoGroups = false, Vector3[]? sourcePositions = null, Vector3? sourceTranslation = null)
        {
            var directory = Path.Combine(root, name); Directory.CreateDirectory(directory);
            Vector3[] positions = sourcePositions ?? (visible ? [new(0,0,-.5f),new(.1f,0,-.5f),new(0,.1f,-.5f)] :
                [new(3,0,-.5f),new(4,0,-.5f),new(3,1,-.5f)]);
            uint[] indices = [0,1,2];
            var mesh = new RenderMeshInstance(RenderMesh.Create(positions, indices), sourceTranslation ?? Vector3.Zero);
            var meshes = twoGroups ? new[] { mesh, mesh } : new[] { mesh };
            var digest = OrbitalCaptureIdentity.ComputeTrianglePositionsSha256(meshes);
            var geometryName = "geometry-" + digest + ".bin"; var geometryPath = Path.Combine(directory, geometryName);
            using (var stream = File.Create(geometryPath))
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write("WYUORBITGEO1"u8); writer.Write(meshes.Length);
                foreach (var item in meshes)
                {
                    writer.Write(item.Translation.X); writer.Write(item.Translation.Y); writer.Write(item.Translation.Z);
                    writer.Write(positions.Length); writer.Write(indices.Length);
                    foreach (var position in positions) { writer.Write(position.X); writer.Write(position.Y); writer.Write(position.Z); }
                    foreach (var index in indices) writer.Write(index);
                }
            }
            var geometryBytes = File.ReadAllBytes(geometryPath);
            var sidecar = JsonSerializer.SerializeToNode(new { schema = "wyu.orbit-proof-context.v1", mode = "Grouped",
                profile = "OpaqueVertexTerrain", trianglePositionsSha256 = digest, authoritativeAtSubmit = false,
                descriptor = new { WorldId = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff") }, source = (object?)null,
                currentAtSubmit = (object?)null, destinationEpoch = 1UL, core = (object?)null, renderedInnerRadius = 0d, renderedOuterRadius = 4d }, Json)!.AsObject();
            var contextHash = Hash(JsonSerializer.SerializeToUtf8Bytes(sidecar, Json));
            var frame = JsonSerializer.SerializeToNode(new RenderFrame(1, Vector4.One,
                new RenderScene(Matrix4x4.Identity, Vector4.One, Matrix4x4.Identity, 1, .1f, 100)), Json)!.AsObject();
            frame["OrbitalCaptureBinding"] = null;
            var inputHash = Hash(JsonSerializer.SerializeToUtf8Bytes(frame, Json));
            frame["OrbitalCaptureBinding"] = Hash(JsonSerializer.SerializeToUtf8Bytes(new { contextSha256 = contextHash, Sequence = 1UL, publicFrameSha256 = inputHash }, Json));
            var native = JsonSerializer.SerializeToNode(new { OwnerLifetime = 1L, Sequence = 1UL, QueueFence = 1UL,
                SwapChainLifetime = 1L, ProcessId = 10, NativeThreadId = 20U, RecordingStartedQpc = 100L, SubmittedQpc = 110L, Width = 64, Height = 64,
                Frame = frame, TrianglePositionsSha256 = digest, GroupCount = meshes.Length, MarkerIndex = -1,
                Complete = true, BindingValid = true, FrustumEnabled = true, MatrixAvailable = true, PartialDamage = false, PreservedColor = false,
                ColorLineageAvailable = false, ColorSourceSequence = 0UL, ColorSourceFence = 0UL,
                HorizonAdmitted = false, HorizonEvaluated = false, HorizonInnerRadius = (double?)null,
                WorldViewProjection = Matrix4x4.CreatePerspectiveFieldOfView(1, 1, .1f, 100),
                FrustumRejected = new { Low = twoGroups ? 3UL : 1UL, High = 0UL }, HorizonRejected = new { Low = 0UL, High = 0UL },
                DamageRejected = new { Low = 0UL, High = 0UL }, TerrainSubmitted = new { Low = 0UL, High = 0UL }, Unknown = new { Low = 0UL, High = 0UL },
                SubmittedTerrainTriangles = 0UL, TerrainColorDrawCalls = 0UL }, Json)!.AsObject();
            var rows = new List<JsonObject>
            {
                JsonSerializer.SerializeToNode(new { schema = "wyu.native-orbit-frame.v1", native,
                    contextSha256 = contextHash, expectedPublicFrameSha256 = inputHash, cpuHostFrameNs = (long?)null, gpuFrameNs = (long?)null }, Json)!.AsObject(),
                JsonSerializer.SerializeToNode(new { schema = "groundwork.native-present.v1", present = new {
                    SwapChainLifetime = 1L, CallOrdinal = 1UL, ProcessId = 10, NativeThreadId = 20U, QueueFence = 99UL,
                    RenderOwnerLifetime = 1L, RenderFrameSequence = 1UL, RenderQueueFence = 1UL,
                    WindowHandle = 100UL, SwapChainAddress = 200UL, SyncInterval = 1U, Flags = 0U, BeforeQpc = 120L, AfterQpc = 130L, HResult = 0 } }, Json)!.AsObject(),
            };
            var contexts = JsonSerializer.SerializeToNode(new { schema = "wyu.orbit-proof-contexts.v1",
                contexts = new[] { new { sha256 = contextHash, sidecar } }, geometries = new[] { new {
                    trianglePositionsSha256 = digest, name = geometryName, bytes = geometryBytes.Length, sha256 = Hash(geometryBytes) } } }, Json)!.AsObject();
            var manifest = JsonSerializer.SerializeToNode(new { schema = "wyu.native-orbit-inventory.v1", qualification = "BLOCKED",
                runtimeImplementation226 = "NO-GO", nativeRecords = 1UL, hostStorageLoss = 0UL, nativeDropped = 0UL, nativePresentDropped = 0UL,
                attachmentFailures = 0UL, missingAcceptedRecords = 0UL, qpcFrequency = 10_000_000UL, pages = Array.Empty<object>() }, Json)!.AsObject();
            var result = new Fixture { Root = directory, GeometryPath = geometryPath, Contexts = contexts, Manifest = manifest, Rows = rows };
            result.Flush(); return result;
        }
        internal void Flush()
        {
            var bytes = Encoding.UTF8.GetBytes(string.Join('\n', Rows.Select(row => JsonSerializer.Serialize(row, Json))) + "\n");
            File.WriteAllBytes(Path.Combine(Root, "native-orbit-0000.jsonl"), bytes);
            if (Manifest["pages"]!.AsArray().Count == 0) RefreshPage(bytes);
            else if (Manifest["pages"]!.AsArray().Count == 1 && Manifest["pages"]![0]!["name"]!.GetValue<string>() == "native-orbit-0000.jsonl" &&
                Manifest["pages"]![0]!["sha256"]!.GetValue<string>() != new string('C', 64)) RefreshPage(bytes);
            File.WriteAllBytes(Path.Combine(Root, "contexts.json"), JsonSerializer.SerializeToUtf8Bytes(Contexts, Json));
            WriteManifest();
        }
        internal void RefreshPage(byte[] bytes) => Manifest["pages"] = JsonSerializer.SerializeToNode(new[] { new {
            name = "native-orbit-0000.jsonl", bytes = bytes.Length, rows = Rows.Count, sha256 = Hash(bytes) } }, Json);
        internal void WriteManifest() => File.WriteAllBytes(Path.Combine(Root, "manifest.json"), JsonSerializer.SerializeToUtf8Bytes(Manifest, Json));
    }
}
