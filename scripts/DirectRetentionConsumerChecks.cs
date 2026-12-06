using System.Reflection;
using Groundwork.Rendering.D3D12;

// Compiled only by Test-SkyMeasurementBuffer.ps1. This checks the actual private
// consumer decision function without constructing a renderer, window or device.
internal static class DirectRetentionConsumerChecks
{
    internal static void Verify(Type desktopSmoke)
    {
        const BindingFlags statics = BindingFlags.Static | BindingFlags.NonPublic;
        var clean = desktopSmoke.GetMethod("HasCleanDebugSettlement", statics)!
            .CreateDelegate<Func<D3D12DebugMessages?, bool, D3D12RetentionPhase?, Guid, int, int, bool>>();
        var session = Guid.Parse("73df9104-5c0c-45bc-975f-81de5ef6488a");
        var otherSession = Guid.Parse("59c23e34-72a1-4f4d-b69b-7ec52a4ed509");
        var settled = new D3D12DebugMessages(1, 0, 0, 0, 0, 0);
        var retained = settled with { RetainedSessionQueue = true, LiveChildObjects = 3 };
        bool LegacyClean(D3D12DebugMessages? report, bool handoff, int previewCount, int maximum) =>
            clean(report is null ? null : report with { RetainedSessionPreviewObjects = previewCount }, false,
                handoff ? D3D12RetentionPhase.ActiveSessionHandoff : null, handoff ? session : Guid.Empty, previewCount, maximum);
        Require(LegacyClean(settled, false, 0, 0) && LegacyClean(retained with { LiveChildObjects = 1 }, true, 0, 0) &&
            LegacyClean(retained, true, 2, 2) && LegacyClean(retained with { LiveChildObjects = 6 }, true, 5, 5),
            "Standalone shutdown or existing Lookup/Atlas inventory was rejected.");
        Require(!LegacyClean(retained, false, 2, 2) && !LegacyClean(retained with { RetainedSessionQueue = false }, true, 2, 2) &&
            !LegacyClean(retained with { LiveChildObjects = 4 }, true, 2, 2) && !LegacyClean(retained, true, 2, 0) &&
            !LegacyClean(retained with { LiveChildObjects = 4 }, true, 3, 2) && !LegacyClean(retained, true, -1, 2) &&
            !LegacyClean(retained with { LiveChildObjects = null }, true, 2, 2),
            "The separate legacy contract accepted an unclassified or out-of-range object count.");
        Require(!LegacyClean(retained with { Errors = 1 }, true, 2, 2) &&
            !LegacyClean(retained with { Corruption = 1 }, true, 2, 2) &&
            !LegacyClean(retained with { Discarded = 1 }, true, 2, 2) &&
            !LegacyClean(retained with { LiveObjectReportResult = -1 }, true, 2, 2),
            "Legacy settlement accepted invalid native diagnostics.");

        D3D12RetainedDirectObject[] baseObjects =
        [
            new(1, D3D12RetainedObjectKind.RootSignature, D3D12DirectRetentionRole.BaseRoot),
            new(2, D3D12RetainedObjectKind.GraphicsPipeline, D3D12DirectRetentionRole.BasePipeline),
            new(5, D3D12RetainedObjectKind.CommandQueue, D3D12DirectRetentionRole.SessionQueue),
        ];
        var baseSnapshot = new D3D12DirectRetentionSnapshot(session, true, D3D12DirectSkyVariants.Base,
            true, true, baseObjects, baseObjects);
        var directBase = retained with { DirectRetention = baseSnapshot, RetainedSessionPreviewObjects = 2 };
        D3D12RetainedDirectObject[] mixedObjects =
        [
            new(1, D3D12RetainedObjectKind.RootSignature, D3D12DirectRetentionRole.BaseRoot | D3D12DirectRetentionRole.SunlitRoot),
            new(2, D3D12RetainedObjectKind.GraphicsPipeline, D3D12DirectRetentionRole.BasePipeline),
            new(3, D3D12RetainedObjectKind.GraphicsPipeline, D3D12DirectRetentionRole.SunlitPipeline),
            new(5, D3D12RetainedObjectKind.CommandQueue, D3D12DirectRetentionRole.SessionQueue),
        ];
        var mixedSnapshot = new D3D12DirectRetentionSnapshot(session, true,
            D3D12DirectSkyVariants.Base | D3D12DirectSkyVariants.Sunlit, true, true, mixedObjects, mixedObjects);
        var mixed = retained with { DirectRetention = mixedSnapshot, LiveChildObjects = 4, RetainedSessionPreviewObjects = 3 };
        var endedSnapshot = new D3D12DirectRetentionSnapshot(session, false, D3D12DirectSkyVariants.None,
            true, true, Array.Empty<D3D12RetainedDirectObject>(), Array.Empty<D3D12RetainedDirectObject>());
        var ended = settled with { DirectRetention = endedSnapshot };
        bool DirectClean(D3D12DebugMessages? report, D3D12RetentionPhase phase, Guid expected) =>
            clean(report, true, phase, expected, report?.RetainedSessionPreviewObjects ?? 0, 2);
        Require(DirectClean(directBase, D3D12RetentionPhase.ActiveSessionHandoff, session) &&
            DirectClean(mixed, D3D12RetentionPhase.ActiveSessionHandoff, session) &&
            DirectClean(ended, D3D12RetentionPhase.SessionEnded, session),
            "The consumer failed to adopt Groundwork's exact role/identity contract for the known session and phase.");
        Require(!LegacyClean(mixed, true, 3, 2),
            "The old scalar limit was raised instead of using typed Direct object evidence.");
        Require(!DirectClean(directBase with { DirectRetention = null }, D3D12RetentionPhase.ActiveSessionHandoff, session) &&
            !DirectClean(directBase with { DirectRetention = baseSnapshot with { DirectOnly = false } },
                D3D12RetentionPhase.ActiveSessionHandoff, session) &&
            !DirectClean(mixed with { DirectRetention = mixedSnapshot with { Complete = false } },
                D3D12RetentionPhase.ActiveSessionHandoff, session),
            "Requested Direct fell back to scalar acceptance when typed evidence was missing, unsupported or incomplete.");
        Require(!DirectClean(mixed, D3D12RetentionPhase.ActiveSessionHandoff, otherSession) &&
            !DirectClean(mixed with { DirectRetention = mixedSnapshot with { SessionIdentity = otherSession } },
                D3D12RetentionPhase.ActiveSessionHandoff, session) &&
            !DirectClean(mixed, D3D12RetentionPhase.ActiveSessionHandoff, Guid.Empty) &&
            !DirectClean(ended, D3D12RetentionPhase.SessionEnded, otherSession) &&
            !DirectClean(ended, D3D12RetentionPhase.SessionEnded, Guid.Empty),
            "The consumer accepted an absent or unrelated expected session identity.");
        Require(!DirectClean(mixed, D3D12RetentionPhase.SessionEnded, session) &&
            !DirectClean(ended, D3D12RetentionPhase.ActiveSessionHandoff, session) &&
            !DirectClean(ended with { DirectRetention = endedSnapshot with { SessionActive = true } },
                D3D12RetentionPhase.SessionEnded, session) &&
            !DirectClean(ended with { DirectRetention = null }, D3D12RetentionPhase.SessionEnded, session) &&
            !DirectClean(mixed, (D3D12RetentionPhase)91, session),
            "The consumer confused an active handoff with completed session shutdown.");
        var changed = mixedObjects.Select((item, index) => index == 0 ? item with { Identity = 90 } : item).ToArray();
        D3D12RetainedDirectObject[] aliasedPipelines =
        [
            mixedObjects[0], mixedObjects[1], mixedObjects[2] with { Identity = mixedObjects[1].Identity }, mixedObjects[3],
        ];
        Require(!DirectClean(mixed with { DirectRetention = mixedSnapshot with { ObservedObjects = changed } },
                D3D12RetentionPhase.ActiveSessionHandoff, session) &&
            !DirectClean(mixed with { DirectRetention = mixedSnapshot with
                { ExpectedObjects = aliasedPipelines, ObservedObjects = aliasedPipelines } },
                D3D12RetentionPhase.ActiveSessionHandoff, session) &&
            !DirectClean(mixed with { LiveChildObjects = 5 }, D3D12RetentionPhase.ActiveSessionHandoff, session) &&
            !DirectClean(mixed with { RetainedSessionPreviewObjects = 4 }, D3D12RetentionPhase.ActiveSessionHandoff, session),
            "The consumer accepted changed object identity, PSO aliasing, unknown live children or mismatched accounting.");
        Require(!DirectClean(mixed with { Errors = 1 }, D3D12RetentionPhase.ActiveSessionHandoff, session) &&
            !DirectClean(mixed with { Corruption = 1 }, D3D12RetentionPhase.ActiveSessionHandoff, session) &&
            !DirectClean(mixed with { Discarded = 1 }, D3D12RetentionPhase.ActiveSessionHandoff, session) &&
            !DirectClean(mixed with { LiveObjectReportResult = null }, D3D12RetentionPhase.ActiveSessionHandoff, session) &&
            !DirectClean(mixed with { LiveChildObjects = null }, D3D12RetentionPhase.ActiveSessionHandoff, session),
            "The typed consumer path accepted invalid native report evidence.");
        Require(clean(settled, true, null, Guid.Empty, 0, 2) &&
            !clean(ended, true, null, Guid.Empty, 0, 2) &&
            !clean(ended with { DirectRetention = endedSnapshot with { SessionActive = true } }, true, null, Guid.Empty, 0, 2) &&
            !clean(mixed, true, null, Guid.Empty, 3, 2) &&
            !clean(settled with { RetainedSessionQueue = true }, true, null, Guid.Empty, 0, 2) &&
            !clean(settled, true, null, session, 0, 2),
            "Standalone shutdown borrowed active-session retention or accepted an incomplete lifecycle context.");

        var directRequested = desktopSmoke.GetMethod("DirectPreviewRequested", statics)!.CreateDelegate<Func<bool, bool>>();
        var profileLookup = Environment.GetEnvironmentVariable("GROUNDWORK_SKY_LOOKUP_PROTOTYPE");
        var profileAtlas = Environment.GetEnvironmentVariable("GROUNDWORK_SKY_SCATTERING_ATLAS");
        try
        {
            Environment.SetEnvironmentVariable("GROUNDWORK_SKY_LOOKUP_PROTOTYPE", null);
            Environment.SetEnvironmentVariable("GROUNDWORK_SKY_SCATTERING_ATLAS", null);
            Require(directRequested(true) && !directRequested(false), "Direct request did not follow explicit preview configuration.");
            Environment.SetEnvironmentVariable("GROUNDWORK_SKY_LOOKUP_PROTOTYPE", "1");
            Require(!directRequested(true), "Lookup request borrowed the Direct retention contract.");
            Environment.SetEnvironmentVariable("GROUNDWORK_SKY_LOOKUP_PROTOTYPE", null);
            Environment.SetEnvironmentVariable("GROUNDWORK_SKY_SCATTERING_ATLAS", "1");
            Require(!directRequested(true), "Atlas request borrowed the Direct retention contract.");
        }
        finally
        {
            Environment.SetEnvironmentVariable("GROUNDWORK_SKY_LOOKUP_PROTOTYPE", profileLookup);
            Environment.SetEnvironmentVariable("GROUNDWORK_SKY_SCATTERING_ATLAS", profileAtlas);
        }
        var readPreviewObjects = desktopSmoke.GetMethod("ReadRetainedPreviewObjects", statics)!
            .CreateDelegate<Func<D3D12DebugMessages, int>>();
        Require(readPreviewObjects(settled) == 0, "A new debug report did not start with zero classified objects.");
        Console.WriteLine("PASSED: typed Direct settlement binds exact object identities to the known session and lifecycle; separate legacy gates remain unchanged.");
    }

    private static void Require(bool value, string message)
    {
        if (!value)
            throw new InvalidOperationException(message);
    }
}
