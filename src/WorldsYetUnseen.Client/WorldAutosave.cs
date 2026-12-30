using System.Diagnostics;
using Groundwork.Persistence;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

/// <param name="Elapsed">Time on the I/O worker, not on the game loop.</param>
internal readonly record struct AutosaveResult(VolumeSlotStatus Status, VolumeCheckpoint? Checkpoint, Exception? Error, TimeSpan Elapsed)
{
    internal bool Saved => Status is VolumeSlotStatus.Committed or VolumeSlotStatus.AlreadyCommitted;
}

/// <summary>
/// Writes the autosaves of one session into a slot of their own. All file work runs on a worker, one operation
/// at a time. The slot is listed only after its first commit; the autosaves it replaces are removed after that.
/// </summary>
internal sealed class WorldAutosave(VolumeWorldSlot world, Func<TimeSpan> clock) : IAsyncDisposable
{
    private readonly AutosaveSchedule _schedule = new(clock());
    // Owned by the running operation, and by the game loop between operations.
    private VolumeWorldSlot? _target;
    private bool _listed;
    private bool _settling;
    private Task<AutosaveResult?>? _work;

    internal bool IsDue(bool quiet) => _work is null && world.CanAutosave && _schedule.IsDue(clock(), quiet);
    internal void Restart() => _schedule.Saved(clock());
    internal void Postpone() => _schedule.Postpone(clock(), AutosaveSchedule.BusyDelay);

    /// <summary>
    /// True when a capture can be written at once. Otherwise reserves the slot or settles an uncertain write first,
    /// so that a capture never keeps old terrain in memory while files are opened.
    /// </summary>
    internal bool TryPrepare(CancellationToken token)
    {
        if (_work is not null)
            return false;
        if (_target is { HasPendingWrite: false })
            return true;
        _settling = _target is not null;
        _work = _target is { } target ? Run(() => target.Execute(token)) : Run(Reserve);
        return false;
    }

    /// <summary>Takes ownership of the capture.</summary>
    internal void Write(VolumeCheckpointCut cut, ulong environmentTick, CancellationToken token)
    {
        if (_work is not null || _target is not { } target)
        {
            cut.Dispose();
            throw new InvalidOperationException("An autosave needs a prepared slot.");
        }
        _settling = false;
        _work = Run(() => target.Save(cut, environmentTick, token));
    }

    /// <summary>Returns the outcome of a finished write or failure once. Never waits.</summary>
    internal async ValueTask<AutosaveResult?> TakeResultAsync()
    {
        if (_work is not { IsCompleted: true } work)
            return null;
        _work = null;
        if (await work.ConfigureAwait(false) is not { } result)
            return null;
        // A settled retry holds the state of the failed attempt. The current state follows at once.
        if (result.Saved && _settling)
            _schedule.Postpone(clock(), TimeSpan.Zero);
        else if (result.Saved)
            _schedule.Saved(clock());
        else
            _schedule.Postpone(clock(), AutosaveSchedule.RetryDelay);
        return result;
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_work is { } work)
                await work.ConfigureAwait(false);
        }
        finally
        {
            Drop();
        }
    }

    private VolumeSlotResult? Reserve()
    {
        _target = world.ReserveAutosave();
        return _target.OpenWriter();
    }

    private Task<AutosaveResult?> Run(Func<VolumeSlotResult?> operation) => Task.Run<AutosaveResult?>(() =>
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            if (operation() is not { } result)
                return null;
            if (result.Status is VolumeSlotStatus.Committed or VolumeSlotStatus.AlreadyCommitted)
            {
                if (!_listed)
                {
                    world.ListAutosave(_target!);
                    _listed = true;
                }
            }
            else if (_target is { HasPendingWrite: false } && result.Status is not (VolumeSlotStatus.Canceled or VolumeSlotStatus.Busy))
                Drop();
            return new(result.Status, result.Checkpoint, result.Error, Stopwatch.GetElapsedTime(started));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            // A new slot replaces this one. The previous autosave stays listed until the new slot commits.
            Drop();
            return new(VolumeSlotStatus.StorageError, null, error, Stopwatch.GetElapsedTime(started));
        }
    });

    private void Drop()
    {
        // The next slot of this session continues from the state that this one committed last.
        if (_listed && _target?.Checkpoint is { } last)
            world.ReplaceAutosaves([last.Operation]);
        _target?.Dispose();
        if (!_listed)
            _target?.RemoveUnused();
        _target = null;
        _listed = false;
    }
}
