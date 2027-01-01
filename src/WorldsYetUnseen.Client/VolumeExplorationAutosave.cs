using System.Diagnostics;
using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private WorldAutosave? _autosave;
    private bool _autosaveFailing;
    private string? _autosaveStatus;

    private WorldAutosave? StartAutosave(bool scripted)
    {
        if (scripted || slot is not { CanAutosave: true } world)
            return null;
        var started = Stopwatch.GetTimestamp();
        return _autosave = new(world, () => Stopwatch.GetElapsedTime(started));
    }

    /// <summary>
    /// Runs between two ordinary ticks on the ground. The game loop only takes the committed state;
    /// encoding and writing happen on a worker.
    /// </summary>
    private async Task UpdateAutosaveAsync(VolumeStreamingCoordinator terrain, bool quiet, CancellationToken token)
    {
        if (_autosave is not { } autosave)
            return;
        if (await ReportAutosaveAsync().ConfigureAwait(false))
            return;
        if (!AudioSettings.Autosave || !autosave.IsDue(quiet) || terrain.Statistics is { Stopped: true } or { MovementHeld: true } ||
            !autosave.TryPrepare(token))
            return;
        var started = Stopwatch.GetTimestamp();
        if (await CaptureCheckpointAsync(terrain, token).ConfigureAwait(false) is { } cut)
        {
            autosave.Write(cut, _environmentTick, token);
            diagnostics?.Write("autosave-capture", FormattableString.Invariant(
                $"tick={_tick} quiet={quiet} loopMs={Stopwatch.GetElapsedTime(started).TotalMilliseconds:F3}"));
        }
        else
            autosave.Postpone();
    }

    /// <summary>Reports a finished autosave once. Returns whether there was one.</summary>
    private async ValueTask<bool> ReportAutosaveAsync()
    {
        if (_autosave is not { } autosave || await autosave.TakeResultAsync().ConfigureAwait(false) is not { } result ||
            result.Status == VolumeSlotStatus.Canceled)
            return false;
        diagnostics?.Write(result.Saved ? "autosave" : "autosave-held", FormattableString.Invariant(
            $"status={result.Status} generation={result.Checkpoint?.Generation ?? 0} workerMs={result.Elapsed.TotalMilliseconds:F1}"));
        if (result.Error is { } error)
            diagnostics?.Write("autosave-error", $"{error.GetType().Name} 0x{error.HResult:X8} {error.Message}");
        if (result.Saved)
        {
            _autosaveStatus = $"Autosaved {SaveTime.Format(DateTimeOffset.UtcNow)}";
            if (_autosaveFailing)
                Notice("Autosave works again.", HudTopic.Autosave);
        }
        else
        {
            _autosaveStatus = "Autosave is failing. Select Save to keep your progress.";
            // Retries stay quiet. The session menu keeps showing the state.
            if (!_autosaveFailing)
                Notice($"Autosave failed. Your earlier saves were kept.\nCheck storage access and free space, or press {Keys.Name(GameKey.Save)} to save.", HudTopic.Autosave, HudSeverity.Error);
        }
        _autosaveFailing = !result.Saved;
        return true;
    }

    /// <summary>Takes the committed world between two ticks, or null while terrain work blocks it.</summary>
    private async Task<VolumeCheckpointCut?> CaptureCheckpointAsync(VolumeStreamingCoordinator terrain, CancellationToken token)
    {
        var begin = await BeginAsync(token).ConfigureAwait(false);
        using var reservation = terrain.TryReserveCheckpoint(begin.Tick);
        Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        return reservation?.TryTake();
    }
}
