using System.Text;

namespace WorldsYetUnseen.Client.Tests;

internal static class FullScreenTests
{
    private const nint Framed = 0x14cf0000; // Visible, with title bar and borders.
    private static readonly WindowArea First = new(0, 0, 1920, 1080);
    private static readonly WindowArea Second = new(1920, -200, 4480, 1240);

    internal static void EnteringAndLeavingKeepsTheWindow()
    {
        foreach (var maximized in new[] { false, true })
        {
            var window = new FakeWindow(maximized);
            var screen = new FullScreenSwitch(window);
            Check(!screen.Active && screen.Border is null && screen.TryLeave(), "A new window must have its frame.");
            Check(screen.TryEnter() && screen.Active && window.Outer == First && window.Style == 0x14000000 && screen.Border == (16, 39),
                $"Full screen does not cover the monitor without a frame: {window}");
            Check(screen.TryEnter() && window.Outer == First, "Entering twice must change nothing.");
            Check(screen.TryLeave() && !screen.Active && window.Outer == FakeWindow.Normal && window.Style == Framed,
                $"The window did not come back: {window}");
        }
    }

    internal static void EveryRefusedStepRestoresTheWindow()
    {
        foreach (var maximized in new[] { false, true })
        {
            var refused = 0;
            for (var step = 0; ; step++)
            {
                var window = new FakeWindow(maximized) { RefusedCall = step };
                var before = window.ToString();
                var screen = new FullScreenSwitch(window);
                if (screen.TryEnter())
                    break;
                refused++;
                Check(!screen.Active && window.ToString() == before, $"Refused step {step} left {window} instead of {before}.");
            }
            Check(refused == (maximized ? 7 : 6), $"{refused} steps were refused.");
        }

        // Windows can also accept a move and place the window differently.
        var partial = new FakeWindow { CoverLimit = 1000 };
        Check(!new FullScreenSwitch(partial).TryEnter() && partial.Outer == FakeWindow.Normal && partial.Style == Framed,
            $"A partly covered monitor counts as full screen: {partial}");
    }

    internal static void RefusedLeavingStaysInFullScreen()
    {
        for (var step = 0; step < 3; step++)
        {
            var window = new FakeWindow();
            var screen = new FullScreenSwitch(window);
            Check(screen.TryEnter(), "Full screen was refused.");
            window.RefuseAfter(step);
            Check(!screen.TryLeave() && screen.Active && window.Outer == First && window.Style == 0x14000000,
                $"Refused step {step} left {window}.");
            Check(screen.TryLeave() && window.Outer == FakeWindow.Normal && window.Style == Framed, "The next attempt must succeed.");
        }
    }

    internal static void FullScreenFollowsItsMonitor()
    {
        var window = new FakeWindow();
        var screen = new FullScreenSwitch(window);
        window.Monitor = Second;
        screen.Follow();
        Check(window.Outer == FakeWindow.Normal, "A window with a frame must stay.");
        window.Monitor = First;
        Check(screen.TryEnter(), "Full screen was refused.");
        window.Monitor = Second;
        window.Outer = new(1920, 0, 3200, 720);
        screen.Follow();
        Check(window.Outer == Second, $"The window does not cover its new monitor: {window}");

        // A window that cannot cover the monitor is not moved again and again.
        window.Monitor = First;
        window.CoverLimit = 1000;
        for (var i = 0; i < 5; i++)
            screen.Follow();
        Check(window.Covers == 4, $"The window was moved {window.Covers} times instead of 4.");
        window.Minimized = true;
        window.CoverLimit = int.MaxValue;
        screen.Follow();
        Check(window.Covers == 4 && !screen.TryLeave() && screen.Active, "A minimized window must stay as it is.");
    }

    internal static void ChoiceSurvivesARestart()
    {
        const string old = "{\"version\":1,\"sizeIndex\":2,\"sensitivity\":100,\"invertVertical\":false";
        Check(Read(old + "}") == (new AlphaSettings(2, 100, false), null), "Old settings must open a window.");
        foreach (var value in new[] { "1", "null", "\"true\"" })
            Check(Read(old + ",\"fullScreen\":" + value + "}").Notice is not null, $"The value {value} was accepted.");
        var directory = Path.Combine(Path.GetTempPath(), $"wyu-full-screen-{Guid.NewGuid():N}");
        try
        {
            var chosen = AlphaSettings.Defaults with { SizeIndex = 1, FullScreen = true };
            new AlphaSettingsStore(directory).Publish(chosen);
            Check(new AlphaSettingsStore(directory).Load() == (chosen, null) && chosen.Window == new WindowLayout((1280, 720), true),
                "Full screen or its window size was lost.");
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }

        static (AlphaSettings Value, string? Notice) Read(string text)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
            return AlphaSettingsStore.LoadFrom(stream);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    /// <summary>A window that refuses one chosen call. Calls that only restore are never refused twice.</summary>
    private sealed class FakeWindow(bool maximized = false) : IWindowFrame
    {
        internal static readonly WindowArea Normal = new(100, 100, 1076, 679);
        private int _calls;
        internal int RefusedCall { get; init; } = -1;
        private int _refused = -1;
        internal int CoverLimit { get; set; } = int.MaxValue;
        internal int Covers { get; private set; }
        internal bool Minimized { get; set; }
        internal WindowArea Monitor { get; set; } = First;
        internal WindowArea Outer { get; set; } = maximized ? new(-8, -8, 1928, 1048) : Normal;
        internal nint Style { get; private set; } = maximized ? Framed | FullScreenSwitch.MaximizedStyle : Framed;

        internal void RefuseAfter(int calls) => _refused = _calls + calls;

        public bool TryRead(out WindowState state)
        {
            state = new(Style, Outer, (Style & FullScreenSwitch.FrameStyle) == 0 ? (0, 0) : (16, 39), Monitor);
            return !Minimized && Accept();
        }

        public bool TryKeepPlace() => Accept();

        public bool TryRestorePlace(bool toMaximized)
        {
            if (!Accept())
                return false;
            var maximize = toMaximized && maximized;
            Outer = maximize ? new(-8, -8, 1928, 1048) : Normal;
            Style = maximize ? Style | FullScreenSwitch.MaximizedStyle : Style & ~FullScreenSwitch.MaximizedStyle;
            return true;
        }

        public bool TrySetStyle(nint style)
        {
            if (!Accept())
                return false;
            Style = style;
            return true;
        }

        public bool TryCover(WindowArea area)
        {
            Covers++;
            if (!Accept())
                return false;
            Outer = area with { Right = area.Left + Math.Min(area.Width, CoverLimit) };
            return true;
        }

        private bool Accept() => _calls++ is var call && call != RefusedCall && call != _refused;

        public override string ToString() => $"{Outer}, style 0x{Style:x}";
    }
}
