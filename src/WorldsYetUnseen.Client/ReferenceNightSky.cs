using System.Numerics;
using Groundwork.Rendering;

namespace WorldsYetUnseen.Client;

/// <summary>Earth-reference J2000 presentation for the fictional planet, not target-system astrometry.</summary>
internal static class ReferenceNightSky
{
    internal const string ProfileId = "wyu.reference-night-sky.v1";
    internal static readonly bool Enabled;

    static ReferenceNightSky() => Enabled = Environment.GetEnvironmentVariable("WYU_NIGHT_SKY") == "1";

    internal static RenderCelestialSky Create(ulong tick, double fraction)
    {
        if (!double.IsFinite(fraction) || fraction is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(fraction));
        // Same 36,000-tick presentation day as the reference sun. Modulo before conversion
        // preserves the phase at large ticks. No renderer frame or random seed drives it.
        var phase = (float)((((tick % 36_000) + fraction) % 36_000) * (Math.Tau / 36_000));
        var tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 23f * (MathF.PI / 180));
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -phase);
        return new(Quaternion.Normalize(tilt * rotation), 1f, 1f);
    }
}
