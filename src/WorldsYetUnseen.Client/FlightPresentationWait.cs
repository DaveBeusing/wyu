namespace WorldsYetUnseen.Client;

internal enum RendererReadinessWaitPhase { Requested, NotificationResumed, HealthTickResumed }

// Renderer-owned presentation/preparation notification, reusing the original health tick;
// the original 8ms tick remains responsible for health, minimize and active-budget checks.
internal static class FlightPresentationWait
{
    internal static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(8);
    internal static readonly TimeSpan ActiveBudget = TimeSpan.FromSeconds(30);

    // Capture the requested sequence once for both the notification and fresh predicate.
    // Notification is only a wake; WaitAsync still owns health, budget and losing tasks.
    internal static Task WaitForSequenceAsync(ulong sequence, Func<ulong, CancellationToken, Task> presentation,
        Func<ulong, bool> ready, Action requireHealthy, Func<bool> minimized, bool pauseWhileMinimized,
        CancellationToken token, TimeProvider? clock = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        Action<RendererReadinessWaitPhase>? observeWait = null, Func<bool>? timeoutReady = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(ready);
        ArgumentNullException.ThrowIfNull(minimized);
        return WaitAsync(cancellation => presentation(sequence, cancellation), () => ready(sequence),
            requireHealthy, () => pauseWhileMinimized && minimized(), token, clock, delay, observeWait, timeoutReady);
    }

    internal static async Task WaitAsync(Func<CancellationToken, Task> presentation,
        Func<bool> ready, Action requireHealthy, Func<bool> minimized, CancellationToken token,
        TimeProvider? clock = null, Func<TimeSpan, CancellationToken, Task>? delay = null,
        Action<RendererReadinessWaitPhase>? observeWait = null, Func<bool>? timeoutReady = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(ready);
        ArgumentNullException.ThrowIfNull(requireHealthy);
        ArgumentNullException.ThrowIfNull(minimized);
        // Preserve the original readiness-first fast path, including an already reached sequence.
        if (ready()) return;
        requireHealthy();
        clock ??= TimeProvider.System;
        delay ??= Task.Delay;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        Task? notification = null, tick = null;
        Exception? primary = null;
        try
        {
            // Exactly one sequence-specific waiter, retained across every fallback tick.
            notification = presentation(stop.Token);
            var notificationPending = true;
            var remaining = ActiveBudget;
            while (true)
            {
                var started = clock.GetTimestamp();
                var paused = minimized();
                tick = delay(TickInterval, stop.Token);
                observeWait?.Invoke(RendererReadinessWaitPhase.Requested);
                if (notificationPending && await Task.WhenAny(notification, tick).ConfigureAwait(false) == notification)
                {
                    await notification.ConfigureAwait(false); // Observe stop/fault/cancellation, not success by notification alone.
                    observeWait?.Invoke(RendererReadinessWaitPhase.NotificationResumed);
                    notificationPending = false;
                    if (ready()) return;
                    requireHealthy();
                    // A completed notification with a false predicate is not a new waiter or a spin.
                    // Consume this same tick, then retain only the original bounded fallback.
                    observeWait?.Invoke(RendererReadinessWaitPhase.Requested);
                }
                await tick.ConfigureAwait(false);
                observeWait?.Invoke(RendererReadinessWaitPhase.HealthTickResumed);
                if (!paused) remaining -= clock.GetElapsedTime(started);
                if (remaining <= TimeSpan.Zero && !(timeoutReady ?? ready)())
                    throw new TimeoutException("Timed out waiting for terrain presentation or GPU preparation.");
                if (ready()) return;
                requireHealthy();
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            var canceled = new OperationCanceledException(token);
            primary = canceled;
            throw canceled;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            Exception? cleanup = null;
            try { stop.Cancel(); } catch (Exception error) { cleanup = error; }
            // Both production wait operations honor this token. Settle the one waiter and
            // current tick before disposing their cancellation source; no losing wait survives.
            await Settle(notification).ConfigureAwait(false);
            await Settle(tick).ConfigureAwait(false);
            if (cleanup is not null)
            {
                if (primary is null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cleanup).Throw();
                else
                {
                    try { primary.Data["FlightPresentationWaitCleanup"] = cleanup; }
                    catch (Exception) { /* Preserve the original route failure. */ }
                }
            }

            async Task Settle(Task? pending)
            {
                if (pending is null) return;
                try { await pending.ConfigureAwait(false); }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
                catch (Exception error) { if (!ReferenceEquals(error, primary)) cleanup ??= error; }
            }
        }
    }
}
