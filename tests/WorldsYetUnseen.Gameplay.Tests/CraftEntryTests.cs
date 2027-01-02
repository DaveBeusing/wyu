using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

internal static class CraftEntryTests
{
    internal static void GlowFollowsLostOrbit()
    {
        const double radius = 4096, gravity = 9.81;
        var place = new PlanetVector(0, radius + 160, 0);
        EntryGlow Glow(double speed, double climb, double push, double lift) =>
            CraftEntry.Glow(place, new(speed, climb, 0), new(push, lift, 0), radius, gravity);

        Check(Glow(200, 0, 0, 0) == default, "A coasting craft glows");
        Check(Glow(200, 0, 9, 0) == default, "A craft glows while it gains speed");
        Check(Glow(0, -12, 0, 20) == default && Glow(0, 12, 0, -9) == default, "A slow climb or descent glows");
        Check(Glow(0, 0, 0, 0) == default, "A resting craft glows");
        var last = default(EntryGlow);
        for (var brake = 1; brake <= 12; brake++)
        {
            var glow = Glow(150, 0, -brake, 5);
            Check(glow.Strength > last.Strength && glow.Strength <= 1 || last.Strength == 1, "Harder braking glows less");
            Check(glow.TemperatureKelvin >= last.TemperatureKelvin && glow.TemperatureKelvin is > 1000 and <= 2100, "A stronger glow is cooler");
            Check(glow == Glow(-150, 0, brake, 5), "The glow depends on the direction of the orbit");
            last = glow;
        }
        Check(Glow(200, 0, -1000, 0).Strength == 1, "The glow has no limit");
        Reject(() => Glow(double.NaN, 0, 0, 0));
        Reject(() => Glow(0, 0, double.PositiveInfinity, 0));
        Reject(() => CraftEntry.Glow(default, default, default, radius, gravity));
        Reject(() => CraftEntry.Glow(place, default, default, 0, gravity));
        Reject(() => CraftEntry.Glow(place, default, default, radius, double.NaN));
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (ArgumentOutOfRangeException) { return; }
        throw new InvalidOperationException("An invalid value was accepted.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
