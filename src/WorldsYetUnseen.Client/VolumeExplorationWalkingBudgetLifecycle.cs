using System.Text;
using System.Text.Json;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private WalkingBudgetLifecycle walkingBudgetLifecycle;
    private bool walkingBudgetSummaryAttempted;
    private bool WalkingBudgetLifecycleEnabled => freeTestWorld && volumeAurora?.FreeTestWorld == true;

    // The host calls Dispose. Keep the existing audio stop/retry owner even when
    // diagnostics fail, and retain the original stop exception through this finally.
    private void DisposeWithWalkingBudgetSummary(Action stopAudio, TextWriter? output = null)
    {
        try { stopAudio(); }
        finally { WriteWalkingBudgetSummary(output); }
    }

    private void WriteWalkingBudgetSummary(TextWriter? output)
    {
        if (!WalkingBudgetLifecycleEnabled || walkingBudgetSummaryAttempted) return;
        walkingBudgetSummaryAttempted = true;
        try
        {
            var value = walkingBudgetLifecycle;
            string line = WalkingBudgetLifecycle.Prefix + JsonSerializer.Serialize(new
            {
                value.Calls, value.Clear, value.Contact, value.InitialOverlap, value.CoverageUnavailable,
                value.BudgetExceeded, value.Invalid, value.Other, value.LastStatus,
                Claimed = walkingBudgetReceiptAttempted, value.FirstResultCode, value.FirstResultHResult,
                AppliedCertifiedWalking = volumeAurora?.PreviewCertifiedWalking == true,
                Policy = (int)(volumeAurora?.WalkingPolicy ?? VolumeWalkingPolicy.None)
            });
            if (Encoding.UTF8.GetByteCount(line) + 2 <= WalkingBudgetLifecycle.MaximumLineBytes)
                (output ?? Console.Error).WriteLine(line);
        }
        catch (Exception) { /* Observability cannot replace an audio cleanup failure. */ }
    }
}

internal struct WalkingBudgetLifecycle
{
    internal const string Prefix = "WYU_WALKING_BUDGET_LIFECYCLE_V1 ";
    internal const int MaximumLineBytes = 1024;
    internal long Calls, Clear, Contact, InitialOverlap, CoverageUnavailable, BudgetExceeded, Invalid, Other;
    internal int LastStatus, FirstResultCode, FirstResultHResult;

    internal void Observe(VolumeQueryStatus status)
    {
        Increment(ref Calls); LastStatus = (int)status;
        switch (status)
        {
            case VolumeQueryStatus.Clear: Increment(ref Clear); break;
            case VolumeQueryStatus.Contact: Increment(ref Contact); break;
            case VolumeQueryStatus.InitialOverlap: Increment(ref InitialOverlap); break;
            case VolumeQueryStatus.CoverageUnavailable: Increment(ref CoverageUnavailable); break;
            case VolumeQueryStatus.BudgetExceeded: Increment(ref BudgetExceeded); break;
            case VolumeQueryStatus.Invalid: Increment(ref Invalid); break;
            default: Increment(ref Other); break;
        }
    }

    internal void Record(WalkingBudgetCaptureResult result)
    {
        if (FirstResultCode != 0 || result.Code == 0) return;
        FirstResultCode = result.Code; FirstResultHResult = result.HResult;
    }

    private static void Increment(ref long value) { if (value != long.MaxValue) value++; }
}
