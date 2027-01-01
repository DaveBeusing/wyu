using Groundwork.Voxels;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

/// <summary>Finds out how much sky a player below the ground sees. An open pit keeps the light of the day, a cave does not.
/// It looks along one direction per tick through the published terrain, so dug and filled ground counts.</summary>
internal sealed class CaveSky
{
    // Metres below the ground between which the sky decides.
    internal const double Start = 1.5;
    internal const double End = 16;
    // Straight up and eight directions around it. The middle counts twice.
    internal const int Directions = 9;
    // Half of the sky is enough for full daylight, so the wall beside the player does not darken a pit.
    private const float BrightShare = 0.5f;
    // The light follows within three quarters of a second, like the sound of a cave.
    private const float Step = 1 / 45f;
    private const double Sine = 0.5;
    private static readonly double Cosine = Math.Sqrt(1 - Sine * Sine);
    // The ray ends this far above the ground, so a rim or a small hill beside the pit still counts.
    private const double Above = 2;

    private readonly bool[] _open = new bool[Directions];
    private int _next, _known;

    /// <summary>0 under closed rock and 1 below an open sky.</summary>
    internal float Openness { get; private set; }

    /// <param name="depth">Depth of the eye below the uncarved ground in metres.</param>
    /// <param name="blocked">Whether something other than terrain, such as a built roof, blocks the ray.</param>
    internal void Update(VolumeStreamingLease terrain, PlanetVector eye, double depth, Func<PlanetVector, PlanetVector, double, bool>? blocked = null)
    {
        if (depth <= Start || depth >= End)
        {
            // Near the surface the depth alone decides. Far below no opening is wide enough.
            (_known, _next) = (0, 0);
            Openness = Math.Clamp(Openness + (depth <= Start ? Step : -Step), 0, 1);
            return;
        }
        var up = Unit(eye);
        var side = Unit(Cross(up, Math.Abs(up.Z) < 0.9 ? new(0, 0, 1) : new(1, 0, 0)));
        // Direction 0 is straight up. The others alternate between opposite sides.
        var turn = (_next - 1) * 5 % 8 * Math.PI / 4;
        var direction = _next == 0 ? up : Add(Scale(up, Cosine),
            Scale(Add(Scale(side, Math.Cos(turn)), Scale(Cross(up, side), Math.Sin(turn))), Sine));
        var range = (depth + Above) / (_next == 0 ? 1 : Cosine);
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[32];
        var status = terrain.Raycast(eye, Add(eye, Scale(direction, range)), hits, CaveTerrain.Queries).Status;
        // Ground that is not loaded or not decided counts as closed.
        _open[_next] = status == VolumeQueryStatus.Clear && blocked?.Invoke(eye, direction, range) != true;
        _next = (_next + 1) % Directions;
        _known = Math.Min(_known + 1, Directions);
        // The first round only collects, so the light does not flicker with half of the answers.
        if (_known < Directions)
            return;
        var share = _open[0] ? 2 : 0;
        for (var index = 1; index < Directions; index++)
            share += _open[index] ? 1 : 0;
        var target = Math.Min(1, share / (Directions + 1f) / BrightShare);
        Openness += Math.Clamp(target - Openness, -Step, Step);
    }

    /// <summary>The depth that decides about the light. Under an open sky the light of the surface reaches down.</summary>
    internal double LightDepth(double depth) =>
        depth <= Start ? depth : Start + (depth - Start) * (1 - Openness);

    private static PlanetVector Cross(PlanetVector a, PlanetVector b) =>
        new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
}
