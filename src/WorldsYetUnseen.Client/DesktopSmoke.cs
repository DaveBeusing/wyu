using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static partial class DesktopSmoke
{
    internal static string WindowTitle { get; } = $"Worlds Yet Unseen D3D12 Smoke ({Environment.ProcessId})";

    internal static void SetMinimized(bool minimized)
    {
        using var process = Process.GetCurrentProcess();
        var handle = process.MainWindowHandle;
        if (handle == 0 || !string.Equals(process.MainWindowTitle, WindowTitle, StringComparison.Ordinal) ||
            !ShowWindowAsync(handle, minimized ? 6 : 9))
            throw new InvalidOperationException("Could not change the WYU smoke window state.");
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindowAsync(nint window, int command);

    internal static void RequestNativeClose(in RendererSnapshot presented, string scene)
    {
        using var process = Process.GetCurrentProcess();
        if (!string.Equals(process.MainWindowTitle, WindowTitle, StringComparison.Ordinal) || !process.CloseMainWindow())
            throw new InvalidOperationException("Could not send native close to the WYU smoke window.");

        Console.WriteLine($"D3D12 presented {scene} frame {presented.LastPresentedSequence} at " +
            $"{presented.AppliedWidth}x{presented.AppliedHeight}; native close requested.");
    }

    internal static void VerifyShutdown(D3D12Renderer renderer, bool requireDebugLayer, bool requireNvidia = false,
        bool useWarp = false, Guid? expectedSessionIdentity = null)
    {
        using var process = Process.GetCurrentProcess();
        if (process.MainWindowHandle != IntPtr.Zero)
            throw new InvalidOperationException("The WYU smoke process still owns a main window.");
        VerifyAdapterSettlement(renderer, requireDebugLayer, requireNvidia, useWarp,
            retentionPhase: expectedSessionIdentity.HasValue ? D3D12RetentionPhase.SessionEnded : null,
            expectedSessionIdentity: expectedSessionIdentity.GetValueOrDefault());
        Console.WriteLine("D3D12 renderer stopped; native window closed; Core resources released.");
    }

    internal static void VerifyAdapterSettlement(D3D12Renderer renderer, bool requireDebugLayer, bool requireNvidia,
        bool useWarp, D3D12RetentionPhase? retentionPhase = null, Guid expectedSessionIdentity = default)
    {
        var diagnostics = renderer.ReadDiagnostics();
        if (diagnostics.Adapter is not { } adapter || adapter.IsSoftware != useWarp || diagnostics.DeviceRemoval is not null)
            throw new InvalidOperationException("The D3D12 smoke did not settle the requested adapter.");
        if (requireNvidia && adapter.VendorId != 0x10DE)
            throw new InvalidOperationException("The planet route requires an NVIDIA hardware adapter.");

        Console.WriteLine($"D3D12 adapter: {adapter.Description} ({adapter.VendorId:X4}:{adapter.DeviceId:X4}), " +
            $"driver {adapter.DriverVersion ?? "unavailable"}; software={adapter.IsSoftware}.");
        Console.WriteLine($"D3D12 debug layer={diagnostics.DebugLayerEnabled}; DRED={diagnostics.DredEnabled}.");
        if (requireDebugLayer && (!diagnostics.DebugLayerEnabled || !diagnostics.DredEnabled))
            throw new InvalidOperationException("The selected smoke requires an active D3D12 debug layer and DRED.");

        if (diagnostics.DebugLayerEnabled)
        {
            var report = diagnostics.DebugMessages;
            var preview = ReferenceDaylight.PreviewEnabled;
            var retainedPreviewObjects = preview && report is not null ? ReadRetainedPreviewObjects(report) : 0;
            Console.WriteLine($"D3D12 live-object report: warnings={report?.Warnings}, errors={report?.Errors}, " +
                $"corruption={report?.Corruption}, discarded={report?.Discarded}, " +
                $"HRESULT=0x{report?.LiveObjectReportResult:X8}, live child objects={report?.LiveChildObjects}, " +
                $"retained session queue={report?.RetainedSessionQueue}" +
                (preview ? $"; retained preview objects={retainedPreviewObjects}." : "."));
            var maximumPreviewObjects = preview ? PreviewObjectLimit() : 0;
            var directRequested = DirectPreviewRequested(preview);
            Console.WriteLine($"D3D12 retention contract: requested={(directRequested ? "Direct" : "Legacy")}; " +
                $"phase={retentionPhase?.ToString() ?? "Standalone"}; session={expectedSessionIdentity:D}.");
            if (!HasCleanDebugSettlement(report, directRequested, retentionPhase, expectedSessionIdentity,
                retainedPreviewObjects, maximumPreviewObjects))
                throw new InvalidOperationException("The active D3D12 debug layer did not report clean device settlement.");
            if (directRequested && retentionPhase.HasValue &&
                Environment.GetEnvironmentVariable("WYU_R09_LATENCY") == "1")
            {
                // Successful typed validation bounds both inventories to actual
                // Direct roles. Emit only after the actual consumer check succeeds.
                Console.WriteLine("WYU R09 RETENTION v1 " + JsonSerializer.Serialize(new
                {
                    phase = retentionPhase.Value.ToString(),
                    knownSessionIdentity = expectedSessionIdentity,
                    valid = true,
                    nativeChildCount = report!.LiveChildObjects,
                    previewCount = report.RetainedSessionPreviewObjects,
                    queue = report.RetainedSessionQueue,
                    report.DirectRetention,
                }));
            }
        }
    }

    // Lookup and Atlas keep their existing separate limits. Direct session
    // retention uses Groundwork's exact role/identity contract, never this limit.
    private static int PreviewObjectLimit() =>
        Environment.GetEnvironmentVariable("GROUNDWORK_SKY_LOOKUP_PROTOTYPE") == "1"
            ? Environment.GetEnvironmentVariable("GROUNDWORK_SKY_LOOKUP_REUSE_RESOURCES") == "1" ? 5 : 3
            : 2;

    internal static bool HasPreviewObjectDiagnostics => PreviewObjectCountProperty() is not null;

    private static PropertyInfo? PreviewObjectCountProperty()
    {
        var property = typeof(D3D12DebugMessages).GetProperty("RetainedSessionPreviewObjects",
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        return property is { GetMethod.IsPublic: true } && property.PropertyType == typeof(int) ? property : null;
    }

    private static int ReadRetainedPreviewObjects(D3D12DebugMessages report)
    {
        if (PreviewObjectCountProperty()?.GetValue(report) is not int count)
            throw new InvalidOperationException("The paired Groundwork Preview renderer did not report classified retained session objects.");
        return count;
    }

    private static bool DirectPreviewRequested(bool preview) => preview &&
        Environment.GetEnvironmentVariable("GROUNDWORK_SKY_LOOKUP_PROTOTYPE") != "1" &&
        Environment.GetEnvironmentVariable("GROUNDWORK_SKY_SCATTERING_ATLAS") != "1";

    private static bool HasCleanDebugSettlement(D3D12DebugMessages? report, bool directRequested,
        D3D12RetentionPhase? phase, Guid expectedSessionIdentity, int retainedPreviewObjects, int maximumPreviewObjects)
    {
        if (phase.HasValue)
        {
            if (expectedSessionIdentity == Guid.Empty ||
                phase is not (D3D12RetentionPhase.ActiveSessionHandoff or D3D12RetentionPhase.SessionEnded))
                return false;
            if (directRequested)
                return D3D12DirectRetentionValidation.IsValid(report, phase.Value, expectedSessionIdentity);
        }
        else if (expectedSessionIdentity != Guid.Empty)
            return false;
        else if (directRequested && report?.DirectRetention is { SessionIdentity: var reportedSession } &&
            reportedSession != Guid.Empty)
            return false;

        // Non-session shutdown has no retained-object allowance. Lookup/Atlas
        // handoffs retain their existing contract, without borrowing Direct roles.
        if (report is not { Errors: 0, Corruption: 0, Discarded: 0, LiveObjectReportResult: 0 })
            return false;
        var activeHandoff = phase == D3D12RetentionPhase.ActiveSessionHandoff;
        if (!activeHandoff && (report.RetainedSessionQueue || report.RetainedSessionPreviewObjects != 0))
            return false;
        var expectedQueue = activeHandoff && report.RetainedSessionQueue ? 1 : 0;
        var previewLimit = expectedQueue == 1 ? maximumPreviewObjects : 0;
        return retainedPreviewObjects >= 0 && retainedPreviewObjects <= previewLimit &&
            report.LiveChildObjects == expectedQueue + retainedPreviewObjects;
    }
}
