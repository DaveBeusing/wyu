namespace WorldsYetUnseen.Client;

// Deterministic managed controls against the actual Fly helper. No renderer/device/window is created.
internal static class FlightPresentationWaitProof
{
    internal static async Task VerifyAsync()
    {
        var cases = 0;
        await Run("already-ready", async () =>
        {
            var m = new Model { Ready = true }; using var cancel = new CancellationTokenSource(); cancel.Cancel();
            await m.Start(token: cancel.Token); Require(m.Waiters == 0 && m.TickCount == 0, "Readiness-first path allocated waits.");
        });
        await Run("presentation-before-tick", async () =>
        {
            var m = new Model(); var wait = m.Start(); var tick = await m.AtTick(1);
            m.Present(ready: true); await wait;
            Require(tick.Source.Task.IsCanceled && m.TickCount == 1, "Presentation waited for the pending fallback tick."); m.Settled();
        });
        await Run("tick-before-presentation", async () =>
        {
            var m = new Model(); var wait = m.Start(); m.Complete(await m.AtTick(1), 8);
            _ = await m.AtTick(2); Require(!wait.IsCompleted && m.Waiters == 1, "Tick created another waiter or admitted stale readiness.");
            m.Present(ready: true); await wait; m.Settled();
        });
        await Run("stale-notification-is-not-readiness", async () =>
        {
            var m = new Model(); var wait = m.Start(); var first = await m.AtTick(1); m.Present(ready: false);
            m.Complete(first, 8); var second = await m.AtTick(2);
            Require(!wait.IsCompleted && m.Waiters == 1 && m.TickCount == 2, "Completed notification spun, restarted or certified stale sequence.");
            m.Ready = true; m.Complete(second, 8); await wait; m.Settled();
        });
        await Run("caller-cancellation", async () =>
        {
            var m = new Model(); using var cancel = new CancellationTokenSource(); var wait = m.Start(token: cancel.Token);
            _ = await m.AtTick(1); cancel.Cancel(); var error = await Failure<OperationCanceledException>(wait);
            Require(error.CancellationToken == cancel.Token, "Original caller cancellation token changed."); m.Settled();
        });
        await Run("already-canceled-not-ready", async () =>
        {
            var m = new Model(); using var cancel = new CancellationTokenSource(); cancel.Cancel();
            _ = await Failure<OperationCanceledException>(m.Start(token: cancel.Token)); m.Settled();
        });
        await Run("notification-fault", async () =>
        {
            var m = new Model(); var wait = m.Start(); _ = await m.AtTick(1); var expected = new InvalidOperationException("notification");
            m.Notification.TrySetException(expected); Require(ReferenceEquals(expected, await Failure<InvalidOperationException>(wait)), "Notification failure replaced."); m.Settled();
        });
        await Run("health-stop-fault", async () =>
        {
            var m = new Model(); var wait = m.Start(); var tick = await m.AtTick(1); var expected = new InvalidOperationException("renderer stopped");
            m.HealthFailure = expected; m.Complete(tick, 8);
            Require(ReferenceEquals(expected, await Failure<InvalidOperationException>(wait)), "Health failure replaced."); m.Settled();
        });
        await Run("tick-fault", async () =>
        {
            var m = new Model(); var wait = m.Start(); var tick = await m.AtTick(1); var expected = new InvalidOperationException("tick");
            tick.Source.TrySetException(expected); Require(ReferenceEquals(expected, await Failure<InvalidOperationException>(wait)), "Tick failure replaced."); m.Settled();
        });
        await Run("active-timeout", async () =>
        {
            var m = new Model(); var wait = m.Start(); m.Complete(await m.AtTick(1), 30_001);
            _ = await Failure<TimeoutException>(wait); m.Settled();
        });
        await Run("timeout-boundary-fresh-readiness", async () =>
        {
            var m = new Model(); var wait = m.Start(); var tick = await m.AtTick(1); m.Ready = true;
            m.Complete(tick, 30_001); await wait; m.Settled();
        });
        await Run("minimized-budget-and-resume", async () =>
        {
            var m = new Model { Minimized = true }; var wait = m.Start(); m.Complete(await m.AtTick(1), 60_000);
            var second = await m.AtTick(2); Require(!wait.IsCompleted, "Minimized interval spent the active timeout budget.");
            m.Minimized = false; m.Complete(second, 8); // This tick was sampled while minimized, matching the original wait.
            m.Complete(await m.AtTick(3), 29_000); _ = await m.AtTick(4);
            Require(!wait.IsCompleted, "Resume lost the remaining active budget."); m.Complete(await m.AtTick(4), 1_001);
            _ = await Failure<TimeoutException>(wait); m.Settled();
        });
        await Run("initial-predicate-fault", async () =>
        {
            var expected = new InvalidOperationException("predicate"); var m = new Model { PredicateFailure = expected };
            Require(ReferenceEquals(expected, await Failure<InvalidOperationException>(m.Start())), "Predicate failure replaced.");
            Require(m.Waiters == 0 && m.TickCount == 0, "Predicate failure leaked waits.");
        });
        await Run("minimize-read-fault-settles-waiter", async () =>
        {
            var expected = new InvalidOperationException("window read"); var m = new Model { MinimizeFailure = expected };
            Require(ReferenceEquals(expected, await Failure<InvalidOperationException>(m.Start())), "Window failure replaced."); m.Settled();
        });
        await Run("notification-trace-resumes-before-health-tick", async () =>
        {
            var m = new Model(); List<RendererReadinessWaitPhase> phases = [];
            var wait = m.Start(observe: phases.Add); var tick = await m.AtTick(1);
            m.Present(ready: true); await wait;
            Require(phases.SequenceEqual([RendererReadinessWaitPhase.Requested, RendererReadinessWaitPhase.NotificationResumed]) &&
                tick.Source.Task.IsCanceled, "Notification telemetry mislabeled a health tick or waited for it.");
            m.Settled();
        });
        await Run("health-tick-trace-then-notification", async () =>
        {
            var m = new Model(); List<RendererReadinessWaitPhase> phases = [];
            var wait = m.Start(observe: phases.Add); m.Complete(await m.AtTick(1), 8);
            _ = await m.AtTick(2); m.Present(ready: true); await wait;
            Require(phases.SequenceEqual([RendererReadinessWaitPhase.Requested, RendererReadinessWaitPhase.HealthTickResumed,
                RendererReadinessWaitPhase.Requested, RendererReadinessWaitPhase.NotificationResumed]), "Health and notification wakes were conflated.");
            m.Settled();
        });
        await Run("timeout-check-can-revalidate-readiness", async () =>
        {
            var m = new Model(); var checks = 0;
            var wait = m.Start(timeoutReady: () => { checks++; m.Ready = true; return true; });
            m.Complete(await m.AtTick(1), 30_001); await wait;
            Require(checks == 1, "Timeout predicate boundary changed."); m.Settled();
        });
        await Run("wait-observer-fault-settles-owned-tasks", async () =>
        {
            var m = new Model(); var expected = new InvalidOperationException("wait observer");
            var error = await Failure<InvalidOperationException>(m.Start(observe: _ => throw expected));
            Require(ReferenceEquals(error, expected), "Wait observer error replaced."); m.Settled();
        });
        await Run("sequence-captured-for-notification-and-fresh-checks", async () =>
        {
            var m = new Model(); ulong requested = 42;
            var wait = m.Start(sequence: requested); _ = await m.AtTick(1);
            requested = 99;
            Require(m.NotificationSequence == 42 && m.PredicateSequence == 42 && requested == 99,
                "Notification or initial predicate used a different target.");
            m.Present(ready: false); m.Complete(await m.AtTick(1), 8);
            _ = await m.AtTick(2);
            Require(!wait.IsCompleted && m.PredicateSequence == 42, "Stale acknowledgement changed or certified the target.");
            m.Ready = true; m.Complete(await m.AtTick(2), 8); await wait; m.Settled();
        });
        await Run("other-renderer-presentation-cannot-complete-bound-wait", async () =>
        {
            var bound = new Model(); var other = new Model();
            var wait = bound.Start(); var tick = await bound.AtTick(1);
            other.Present(ready: true); bound.Complete(tick, 8);
            _ = await bound.AtTick(2);
            Require(!wait.IsCompleted && bound.NotificationSequence == 42, "Another renderer's acknowledgement completed the wait.");
            bound.Present(ready: true); await wait; bound.Settled();
        });
        await Run("nonpausing-mask-policy-keeps-active-deadline-while-minimized", async () =>
        {
            var m = new Model { Minimized = true };
            var wait = m.Start(pauseWhileMinimized: false); m.Complete(await m.AtTick(1), 30_001);
            _ = await Failure<TimeoutException>(wait);
            Require(m.MinimizeReads == 0, "Nonpausing policy unnecessarily sampled minimization."); m.Settled();
        });
        Console.WriteLine($"PASSED: {cases} renderer event-assisted wait controls; managed source correctness only, no timing/allocation/GPU/interactive/R09 qualification.");

        async Task Run(string name, Func<Task> control)
        {
            try { await control().WaitAsync(TimeSpan.FromSeconds(5)); cases++; }
            catch (Exception error) { throw new InvalidOperationException("Flight wait control failed: " + name, error); }
        }
    }
    private static async Task<T> Failure<T>(Task task) where T : Exception
    {
        try { await task; } catch (T error) { return error; }
        throw new InvalidOperationException("Expected failure " + typeof(T).Name);
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private sealed class Clock : TimeProvider
    {
        private long _stamp = 1;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref _stamp);
        internal void Advance(int milliseconds) => Interlocked.Add(ref _stamp, milliseconds * TimeSpan.TicksPerMillisecond);
    }
    private sealed class Tick
    {
        internal readonly TaskCompletionSource Source = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
    private sealed class Model
    {
        private readonly Lock _gate = new();
        private readonly Clock _clock = new();
        private readonly List<Tick> _ticks = [];
        private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Notification = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal volatile bool Ready, Minimized;
        internal Exception? PredicateFailure, HealthFailure, MinimizeFailure;
        internal int Waiters;
        internal ulong NotificationSequence, PredicateSequence;
        internal int MinimizeReads;
        private int _liveWaiters, _liveTicks;
        internal int TickCount { get { lock (_gate) return _ticks.Count; } }
        internal Task Start(Action<RendererReadinessWaitPhase>? observe = null,
            Func<bool>? timeoutReady = null, CancellationToken token = default,
            ulong sequence = 42, bool pauseWhileMinimized = true) => FlightPresentationWait.WaitForSequenceAsync(sequence,
            (expected, cancellation) => { NotificationSequence = expected; return Presentation(cancellation); },
            expected => { PredicateSequence = expected; if (PredicateFailure is { } error) throw error; return Ready; },
            () => { if (HealthFailure is { } error) throw error; },
            () => { MinimizeReads++; if (MinimizeFailure is { } error) throw error; return Minimized; },
            pauseWhileMinimized, token, _clock, Delay, observe, timeoutReady);
        private async Task Presentation(CancellationToken token)
        {
            Interlocked.Increment(ref Waiters); Interlocked.Increment(ref _liveWaiters);
            using var registration = token.Register(() => Notification.TrySetCanceled(token));
            try { await Notification.Task.ConfigureAwait(false); }
            finally { Interlocked.Decrement(ref _liveWaiters); }
        }
        private Task Delay(TimeSpan interval, CancellationToken token)
        {
            Require(interval == TimeSpan.FromMilliseconds(8), "Fallback request changed from 8ms.");
            Tick tick; TaskCompletionSource changed;
            lock (_gate)
            {
                Require(_ticks.Count < 8, "Unbounded tick creation or busy spin."); tick = new(); _ticks.Add(tick);
                changed = _changed; _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            }
            var task = AwaitTick(); changed.TrySetResult(); return task;
            async Task AwaitTick()
            {
                Interlocked.Increment(ref _liveTicks);
                using var registration = token.Register(() => tick.Source.TrySetCanceled(token));
                try { await tick.Source.Task.ConfigureAwait(false); }
                finally { Interlocked.Decrement(ref _liveTicks); }
            }
        }
        internal async Task<Tick> AtTick(int number)
        {
            while (true)
            {
                Task changed;
                lock (_gate) { if (_ticks.Count >= number) return _ticks[number - 1]; changed = _changed.Task; }
                await changed.ConfigureAwait(false);
            }
        }
        internal void Present(bool ready) { Ready = ready; Notification.TrySetResult(); }
        internal void Complete(Tick tick, int elapsedMilliseconds) { _clock.Advance(elapsedMilliseconds); tick.Source.TrySetResult(); }
        internal void Settled() => Require(Waiters == 1 && Volatile.Read(ref _liveWaiters) == 0 && Volatile.Read(ref _liveTicks) == 0,
            "Sequence waiter or fallback tick survived helper completion, or waiter accumulated per tick.");
    }
}
