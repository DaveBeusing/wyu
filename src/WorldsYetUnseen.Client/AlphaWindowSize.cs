using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace WorldsYetUnseen.Client;

internal static partial class AlphaWindowSize
{
    private const uint KeepOrderAndActivation = 0x0014;
    private const uint NearestMonitor = 2;

    /// <summary>Checks a size from the settings, in units of the display scale.</summary>
    internal static bool Fits((int Width, int Height) size) =>
        TryFindWindow(out var window) && TryMeasure(window, WindowDpi.Of(window).Pixels(size), out _, out _, out _);

    /// <summary>Applies a size from the settings, so a window looks equally large at every display scale.</summary>
    internal static bool TryApply((int Width, int Height) size) =>
        TryFindWindow(out var window) && TryApply(window, WindowDpi.Of(window).Pixels(size));

    /// <summary>Applies an exact client size in pixels, for measurements.</summary>
    internal static bool TryApplyPixels((int Width, int Height) size) =>
        TryFindWindow(out var window) && TryApply(window, size);

    private static bool TryApply(nint window, (int Width, int Height) size)
    {
        if (!TryMeasure(window, size, out var outer, out var work, out var requested))
            return false;

        var x = Math.Clamp(outer.Left, work.Left, work.Right - requested.Width);
        var y = Math.Clamp(outer.Top, work.Top, work.Bottom - requested.Height);
        if (!SetWindowPos(window, 0, x, y, requested.Width, requested.Height, KeepOrderAndActivation))
            return false;

        if (GetClientRect(window, out var client) && client.Width == size.Width && client.Height == size.Height)
            return true;

        SetWindowPos(window, 0, outer.Left, outer.Top, outer.Width, outer.Height, KeepOrderAndActivation);
        return false;
    }

    // Explicit native-reference capture only; ordinary user/probe sizing retains TryApply and TryApplyPixels semantics.
    internal static unsafe bool TryApplyReference((int Width, int Height) size)
    {
        using var process = Process.GetCurrentProcess();
        var window = process.MainWindowHandle;
        Rect original = default, client = default;
        ReferencePlacement selected = default;
        if (window == 0 || IsZoomed(window) || IsIconic(window) || !GetWindowRect(window, out original) ||
            !GetClientRect(window, out client))
        {
            WriteReferenceSizing("unavailable-window", size, selected, original, client, null);
            return false;
        }
        var width = (long)size.Width + original.Width - client.Width;
        var height = (long)size.Height + original.Height - client.Height;
        if (size.Width <= 0 || size.Height <= 0 || width is <= 0 or > int.MaxValue || height is <= 0 or > int.MaxValue)
        {
            WriteReferenceSizing("invalid-extent", size, selected, original, client, null);
            return false;
        }
        var monitors = new ReferenceMonitors();
        var handle = GCHandle.Alloc(monitors);
        bool enumerated;
        try { enumerated = EnumDisplayMonitors(0, 0, &CollectReferenceMonitor, GCHandle.ToIntPtr(handle)); }
        finally { handle.Free(); }
        if (!enumerated || monitors.Failed || !TrySelectReferencePlacement(CollectionsMarshal.AsSpan(monitors.Areas),
            MonitorFromWindow(window, NearestMonitor), ((int)width, (int)height), (original.Left, original.Top), out selected))
        {
            foreach (var area in monitors.Areas)
                WriteReferenceSizing("candidate-workarea", size, new(area, original.Left, original.Top), original, client, null);
            WriteReferenceSizing("no-fitting-workarea", size, selected, original, client, null);
            return false;
        }
        var applied = SetWindowPos(window, 0, selected.X, selected.Y, (int)width, (int)height, KeepOrderAndActivation);
        // On a monitor with another scale the host takes the size that Windows suggests during the move, and the
        // frame has another width. Set the size once more with the frame that the window has there.
        if (applied && GetWindowRect(window, out var moved) && GetClientRect(window, out client) &&
            (client.Width != size.Width || client.Height != size.Height))
        {
            var outerWidth = size.Width + moved.Width - client.Width;
            var outerHeight = size.Height + moved.Height - client.Height;
            applied = SetWindowPos(window, 0,
                Math.Max(selected.Area.Left, Math.Min(selected.X, selected.Area.Right - outerWidth)),
                Math.Max(selected.Area.Top, Math.Min(selected.Y, selected.Area.Bottom - outerHeight)),
                outerWidth, outerHeight, KeepOrderAndActivation);
        }
        Rect actualOuter = default;
        var actualInfo = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        var actualMonitor = MonitorFromWindow(window, NearestMonitor);
        // Verify the actual client AND complete outer window. Moving across monitors may change metrics.
        var exact = applied && GetClientRect(window, out client) && GetWindowRect(window, out actualOuter) &&
            actualMonitor == selected.Area.Monitor && GetMonitorInfo(actualMonitor, ref actualInfo) &&
            client.Width == size.Width && client.Height == size.Height &&
            actualOuter.Left >= actualInfo.Work.Left && actualOuter.Top >= actualInfo.Work.Top &&
            actualOuter.Right <= actualInfo.Work.Right && actualOuter.Bottom <= actualInfo.Work.Bottom;
        if (exact)
        {
            WriteReferenceSizing("applied", size, selected, actualOuter, client, null);
            return true;
        }
        // The second call restores the size after a move back across a scale change.
        var rollback = SetWindowPos(window, 0, original.Left, original.Top, original.Width, original.Height, KeepOrderAndActivation) &&
            SetWindowPos(window, 0, original.Left, original.Top, original.Width, original.Height, KeepOrderAndActivation) &&
            GetWindowRect(window, out var restored) && restored.Left == original.Left && restored.Top == original.Top &&
            restored.Right == original.Right && restored.Bottom == original.Bottom;
        WriteReferenceSizing("rejected-actual-extent", size, selected, actualOuter, client, rollback);
        return false;
    }

    private readonly record struct ReferenceArea(nint Monitor, int Left, int Top, int Right, int Bottom);
    private readonly record struct ReferencePlacement(ReferenceArea Area, int X, int Y);
    private sealed class ReferenceMonitors
    {
        internal List<ReferenceArea> Areas { get; } = [];
        internal bool Failed { get; set; }
    }

    private static bool TrySelectReferencePlacement(ReadOnlySpan<ReferenceArea> areas, nint preferred,
        (int Width, int Height) size, (int X, int Y) original, out ReferencePlacement selected)
    {
        selected = default;
        if (size.Width <= 0 || size.Height <= 0)
            return false;
        // Prefer the existing monitor; otherwise choose the first fitting enumerated work area.
        for (var pass = 0; pass < 2; pass++)
        {
            foreach (var area in areas)
            {
                if ((area.Monitor == preferred) != (pass == 0) || area.Monitor == 0 ||
                    (long)area.Right - area.Left < size.Width || (long)area.Bottom - area.Top < size.Height)
                    continue;
                selected = new(area, (int)Math.Clamp((long)original.X, area.Left, (long)area.Right - size.Width),
                    (int)Math.Clamp((long)original.Y, area.Top, (long)area.Bottom - size.Height));
                return true;
            }
        }
        return false;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int CollectReferenceMonitor(nint monitor, nint dc, nint rect, nint data)
    {
        var state = (ReferenceMonitors)GCHandle.FromIntPtr(data).Target!;
        try
        {
            var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
            if (state.Areas.Count >= 32 || !GetMonitorInfo(monitor, ref info))
            {
                state.Failed = true;
                return 0;
            }
            state.Areas.Add(new(monitor, info.Work.Left, info.Work.Top, info.Work.Right, info.Work.Bottom));
            return 1;
        }
        catch (Exception)
        {
            state.Failed = true;
            return 0;
        }
    }

    private static void WriteReferenceSizing(string status, (int Width, int Height) size,
        ReferencePlacement selected, Rect outer, Rect client, bool? rollback)
    {
        try
        {
            Console.WriteLine(FormattableString.Invariant(
                $"WYU ORBIT REFERENCE_EXTENT result={status} requestedClient={size.Width}x{size.Height} selectedMonitor=0x{selected.Area.Monitor:X} work={selected.Area.Left},{selected.Area.Top},{selected.Area.Right},{selected.Area.Bottom} actualOuter={outer.Left},{outer.Top},{outer.Right},{outer.Bottom} actualClient={client.Width}x{client.Height} rollback={rollback}"));
        }
        catch (Exception) { /* A diagnostic write must not alter window-placement success or failure. */ }
    }

    internal static int RunReferenceSelectionProof()
    {
        ReferenceArea[] areas = [new(1, 0, 0, 1536, 912), new(2, -569, -1440, 1991, -48), new(3, 3840, 569, 6400, 1961)];
        RequireSelection(TrySelectReferencePlacement(areas, 1, (1936, 1119), (50, 50), out var fit) &&
            fit.Area.Monitor == 2 && fit.X == 50 && fit.Y == -1167, "fitting secondary with negative coordinates");
        RequireSelection(TrySelectReferencePlacement(areas, 3, (1936, 1119), (50, 50), out fit) &&
            fit.Area.Monitor == 3 && fit.X == 3840 && fit.Y == 569, "prefer current fitting monitor");
        RequireSelection(TrySelectReferencePlacement(areas, 1, (1536, 912), (int.MaxValue, int.MinValue), out fit) &&
            fit.Area.Monitor == 1 && fit.X == 0 && fit.Y == 0, "exact fit and placement clamp");
        RequireSelection(!TrySelectReferencePlacement(areas, 1, (3000, 2000), (0, 0), out _) &&
            !TrySelectReferencePlacement([], 1, (10, 10), (0, 0), out _) &&
            !TrySelectReferencePlacement(areas, 1, (0, 1080), (0, 0), out _), "unavailable and invalid extent");
        RequireSelection(!TrySelectReferencePlacement([new(0, 0, 0, 3000, 2000), new(4, 10, 10, -10, -10)],
            1, (10, 10), (0, 0), out _), "invalid monitor/workarea");
        Console.WriteLine("Reference monitor selection contract PASSED (synthetic; no actual sizing claim).");
        return 0;
    }

    private static void RequireSelection(bool condition, string label)
    {
        if (!condition)
            throw new InvalidOperationException("Reference monitor selection failed: " + label);
    }

    private static bool TryFindWindow(out nint window)
    {
        using var process = Process.GetCurrentProcess();
        window = process.MainWindowHandle;
        return window != 0;
    }

    private static bool TryMeasure(nint window, (int Width, int Height) size, out Rect outer, out Rect work,
        out (int Width, int Height) requested)
    {
        outer = work = default;
        requested = default;
        if (IsZoomed(window) || IsIconic(window) || !GetWindowRect(window, out outer) ||
            !GetClientRect(window, out var client))
            return false;

        var monitor = MonitorFromWindow(window, NearestMonitor);
        var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info))
            return false;

        work = info.Work;
        // A full screen window has no frame now, but gets it back for the size.
        var border = AlphaWindow.HiddenBorder ?? (outer.Width - client.Width, outer.Height - client.Height);
        requested = (size.Width + border.Width, size.Height + border.Height);
        return requested.Width <= work.Width && requested.Height <= work.Height;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        internal int Left, Top, Right, Bottom;
        internal readonly int Width => Right - Left;
        internal readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        internal uint Size;
        internal Rect Monitor, Work;
        internal uint Flags;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint window, out Rect rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetClientRect(nint window, out Rect rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsZoomed(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint window);

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromWindow(nint window, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool EnumDisplayMonitors(nint dc, nint clip,
        delegate* unmanaged[Stdcall]<nint, nint, nint, nint, int> callback, nint data);
}
