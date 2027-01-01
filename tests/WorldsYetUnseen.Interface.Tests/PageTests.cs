using static WorldsYetUnseen.Interface.Tests.Program;

namespace WorldsYetUnseen.Interface.Tests;

internal static class PageTests
{
    internal static void ScaleFollowsDisplayWindowAndPlayer()
    {
        (int Width, int Height, float Display, float Player, float Scale)[] cases =
        [
            (960, 540, 1, 1, 1), (960, 540, 1, 2, 1), (1920, 1080, 1, 1, 1), (1920, 1080, 1, 2, 2), (1920, 1080, 1.5f, 1, 1.5f),
            (3840, 2160, 1, 1, 2), (3840, 2160, 1.5f, 1, 2), (3840, 2160, 2.5f, 1, 2.5f), (3840, 2160, 1, 2, 4),
            (5120, 2160, 1, 1, 2), (5120, 2160, 1, 2, 4), (1280, 720, 1, 1.5f, 4 / 3f), (1920, 1080, 1, 9, 2), (1920, 1080, 1, 0, 1),
            // A tall window is limited by its width, and a tiny one gets smaller text instead of less room.
            (1000, 4000, 1, 2, 1000 / 960f), (480, 270, 1, 1, 0.5f),
        ];
        foreach (var (width, height, display, player, scale) in cases)
        {
            var page = InterfacePage.Fit(width, height, display, player);
            var name = $"{width} x {height}, {display}, {player}: {page}";
            Check(MathF.Abs(page.Scale - scale) < 1e-4f, name);
            Check(page.Width >= InterfacePage.MinimumWidth - 0.01f && page.Height >= InterfacePage.MinimumHeight - 0.01f, name);
            Check(MathF.Abs(page.Width * page.Scale - width) < 0.01f && MathF.Abs(page.Height * page.Scale - height) < 0.01f, name);
        }
    }

    internal static void CompactLayoutAppliesBelowItsLimit()
    {
        Check(!InterfacePage.Fit(1280, 720).IsCompact, "1280 x 720 is wide");
        Check(InterfacePage.Fit(1279, 720).IsCompact && InterfacePage.Fit(1280, 719).IsCompact, "Less is compact");
        Check(InterfacePage.Fit(1920, 1080, 1, 2).IsCompact, "Double size leaves a compact page");
        Check(InterfacePage.Fit(1920, 1080).Content == new Box(48, 48, 1872, 1032), "Wide margin");
        Check(InterfacePage.Fit(960, 540).Content == new Box(24, 24, 936, 516), "Compact margin");
    }

    internal static void InvalidWindowsAreRefused()
    {
        Refused<ArgumentOutOfRangeException>(() => InterfacePage.Fit(0, 540), "No width");
        Refused<ArgumentOutOfRangeException>(() => InterfacePage.Fit(960, 0), "No height");
        Refused<ArgumentOutOfRangeException>(() => InterfacePage.Fit(960, 540, 0), "No display scale");
        Refused<ArgumentOutOfRangeException>(() => InterfacePage.Fit(960, 540, float.NaN), "Unknown display scale");
    }
}
