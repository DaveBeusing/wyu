using WorldsYetUnseen.Gameplay;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

/// <summary>Reads the state of the body for the display. All limits come from the rules of the game.</summary>
internal static class HudSurvival
{
    /// <param name="underWater">Whether the eyes are below the surface.</param>
    /// <param name="air">Felt air in degrees Celsius, or null before the first second.</param>
    /// <param name="water">The same for the water that the player stands in, or null.</param>
    internal static HudVitals Read(SurvivalState state, BreathState breath, bool underWater, double? air, double? water)
    {
        var harm = !state.IsExhausted ? HudHarm.None : state.Warmth < 0 ? HudHarm.Cold : HudHarm.Heat;
        if (breath.IsEmpty && underWater)
            harm |= HudHarm.NoAir;
        // A started point of health counts as a whole one, so 0 always means death.
        var health = new HudVital((state.Health + 99) / 100, state.Health == SurvivalState.FullHealth ? HudLevel.Normal :
            harm != HudHarm.None || state.IsDead ? HudLevel.Danger : HudLevel.Notable);
        var warmth = new HudVital(state.Warmth / 100, state.IsExhausted ? HudLevel.Danger : state.IsWarned ? HudLevel.Warning :
            Math.Abs((int)state.Warmth) >= 100 ? HudLevel.Notable : HudLevel.Normal);
        var seconds = new HudVital((BreathState.Capacity - breath.Used + SurvivalState.StepsPerSecond - 1) / SurvivalState.StepsPerSecond,
            breath.IsEmpty ? HudLevel.Danger : breath.IsWarned && underWater ? HudLevel.Warning :
            breath.Used > 0 ? HudLevel.Notable : HudLevel.Normal);
        return new(health, warmth, seconds, harm, (water ?? air) is { } felt ? (int)Math.Round(felt) : null, water is not null,
            BreathState.Capacity / SurvivalState.StepsPerSecond);
    }
}
