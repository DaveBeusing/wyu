namespace WorldsYetUnseen.Interface.Tests;

/// <summary>What every view must keep. The tests of the game pages use it too.</summary>
internal static partial class ViewTests
{
    /// <summary>Wider than both fonts of the design, so a text that fits here also fits in the game.</summary>
    internal sealed class WideMeasure : ITextMeasure
    {
        public TextSize Measure(string text, in TextStyle style, float maximumWidth = float.PositiveInfinity)
        {
            var character = style.Size * (style.Font == TextFont.Condensed ? 0.5f : 0.6f);
            var across = Math.Max(1, (int)Math.Min(maximumWidth / character, 1_000_000));
            int lines = 0, longest = 0;
            foreach (var line in text.Split('\n'))
            {
                lines += Math.Max(1, (line.Length + across - 1) / across);
                longest = Math.Max(longest, Math.Min(line.Length, across));
            }
            if (style.MaximumLines > 0)
                lines = Math.Min(lines, style.MaximumLines);
            return new(longest * character, lines * style.Size * 1.2f);
        }
    }

    /// <summary>Draws the view in windows from the smallest to the widest one.</summary>
    internal static void Fits(string name, Func<InterfacePage, IInterfaceView> show)
    {
        foreach (var (width, height) in new[] { (960, 540), (1920, 1080), (3840, 2160), (5120, 2160) })
        foreach (var player in new[] { 1f, 2f })
        {
            var page = InterfacePage.Fit(width, height, 1, player);
            var window = new Box(0, 0, page.Width, page.Height);
            var view = show(page);
            Require(view.Marks.Length > 0 && (view.Mirror.Length > 0 || name == "hud healthy"), $"{name} is empty");
            foreach (ref readonly var mark in view.Marks)
            {
                var place = $"{name} at {width} x {height}, {player}: {mark}";
                Require(window.Contains(mark.Box), $"Outside of the window: {place}");
                Require(mark.Clip is not { } clip || mark.Kind != MarkKind.Text || clip.Contains(mark.Box), $"Cut off: {place}");
                Require(mark.Kind != MarkKind.Text || mark.Style.Size >= Metrics.SmallestText && mark.Style.Size * page.Scale >= Metrics.SmallestText, $"Too small: {place}");
            }
        }

        static void Require(bool value, string message)
        {
            if (!value)
                throw new InvalidOperationException(message);
        }
    }
}
