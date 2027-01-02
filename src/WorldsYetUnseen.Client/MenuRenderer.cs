using Groundwork.Core;
using Groundwork.Platform.Windows;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

/// <summary>Draws the interface over an empty picture before a world exists. It has its own runtime and graphics device, and
/// both end before the renderer of the world takes the window.</summary>
internal sealed class MenuRenderer(WindowsHostModule window, GameInterface drawn, RuntimeTimingLimits timing, ResourceQuota quota) : IAsyncDisposable
{
    // The ink of the menus, so the panel, the loading page and the empty picture are one surface.
    private static readonly System.Numerics.Vector4 Background = new(0x0E / 255f, 0x14 / 255f, 0x16 / 255f, 1);
    private readonly ProcessResourceBudget _budget = new(new ProcessResourceLimits(1, quota));
    private RuntimeSafetyAuthority? _runtime;
    private D3D12Renderer? _renderer;
    private ulong _sequence;

    /// <summary>True after the graphics device or its cleanup failed.</summary>
    internal bool HasFailed { get; private set; }

    internal async Task StartAsync(CancellationToken token)
    {
        using var reservation = _budget.TryReserveRuntime(quota) ?? throw new InvalidOperationException("The menu has no graphics runtime.");
        var clock = TimeProvider.System;
        _runtime = RuntimeSafetyAuthority.Create(clock, timing, reservation);
        _renderer = new(window, _runtime.RuntimeOwnership);
        drawn.Attach(_renderer);
        await _renderer.InitializeAsync(new(clock, timing, _runtime.Reporter, _runtime.StopControl), token).ConfigureAwait(false);
        await _renderer.StartAsync(token).ConfigureAwait(false);
    }

    /// <summary>Draws the present interface. A newer picture replaces one that still waits.</summary>
    internal void Draw()
    {
        var renderer = _renderer!;
        _ = VolumeExploration.RequireHealthyRenderer(renderer.Read());
        _ = renderer.TrySubmit(new RenderFrame(++_sequence, Background));
    }

    /// <summary>Draws and waits until the picture is in the window, but not for a window that cannot show it.</summary>
    internal async Task DrawLastAsync(CancellationToken token)
    {
        Draw();
        for (var wait = 0; wait < 50 && _renderer!.Read().LastPresentedSequence < _sequence; wait++)
            await Task.Delay(4, token).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (_runtime is not { } runtime)
            return;
        drawn.Detach();
        var renderer = _renderer;
        (_runtime, _renderer) = (null, null);
        var deadline = runtime.StopControl.RequestStop(HostStopReason.ExternalCancellation);
        if (renderer is not null)
        {
            try { await renderer.DisposeAsync().ConfigureAwait(false); }
            finally { HasFailed = renderer.Read() is not { FirstFault: null, FirstCleanupFault: null }; }
        }
        var settlement = runtime.SettleStop();
        while (settlement == ShutdownSettlement.Pending && deadline.GetRemainingForSettlement(TimeProvider.System) > TimeSpan.Zero)
        {
            await Task.Delay(2).ConfigureAwait(false);
            settlement = runtime.SettleStop();
        }
        if (settlement != ShutdownSettlement.Released)
            throw new InvalidOperationException("The renderer of the menu did not release the window.");
    }
}
