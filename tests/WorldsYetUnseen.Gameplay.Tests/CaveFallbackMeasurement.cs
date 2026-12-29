using Groundwork.Voxels;
using System.Diagnostics;
using System.Globalization;
using WorldsYetUnseen.Client;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>Step cost on the fixed walks of <see cref="ConnectedPlanetTests"/>. It reports times and never judges them.</summary>
internal sealed class CaveFallbackMeasurement
{
    private const double TickMilliseconds = 1000.0 / 60;
    private const int WorkSampleEvery = 60;
    private static readonly int LargestAllowance = CaveTerrain.Queries.TriangleTests;
    private readonly List<double> _ordinary = [], _exhausted = [], _exact = [];
    private readonly List<double> _ordinaryWork = [], _exactWork = [];
    private int _iterationLimited, _longestRun, _run;

    internal void Step(VolumeStreamingCoordinator terrain, PlanetWalkState state, double forward, double right, bool exhausted)
    {
        var production = Time(() => CaveTerrain.TryPlanMovement(terrain, state, forward, right, out _));
        _run = exhausted ? _run + 1 : 0;
        _longestRun = Math.Max(_longestRun, _run);
        if (!exhausted)
        {
            _ordinary.Add(production);
            if (_ordinary.Count % WorkSampleEvery == 0)
                _ordinaryWork.Add(Work(VolumeWalkingPolicy.None));
            return;
        }
        _exhausted.Add(production);
        _exact.Add(Time(() => terrain.TryPlanMovement(state, forward, right, VolumeWalkingPolicy.ExactSlide, out _, CaveTerrain.Queries)));
        if (_exhausted.Count % WorkSampleEvery == 1)
            _exactWork.Add(Work(VolumeWalkingPolicy.ExactSlide));
        // With twice the triangle allowance the same step still fails only if the iteration limit stopped it.
        if (terrain.TryPlanMovement(state, forward, right, VolumeWalkingPolicy.None, out _,
            new(2 * LargestAllowance, CaveTerrain.Queries.Iterations)) is null)
            _iterationLimited++;

        // The smallest allowance that still answers equals the triangle tests that the step is charged.
        int Work(VolumeWalkingPolicy policy)
        {
            int low = 1, high = LargestAllowance;
            while (low < high)
            {
                var middle = low + (high - low) / 2;
                if (terrain.TryPlanMovement(state, forward, right, policy, out _, new(middle, CaveTerrain.Queries.Iterations)) is null)
                    low = middle + 1;
                else
                    high = middle;
            }
            return low;
        }
    }

    internal void EndWalk() => _run = 0;

    internal void Write()
    {
        Row("ordinary step", _ordinary, "ms");
        Row("exhausted step, both passes", _exhausted, "ms");
        Row("exact pass alone", _exact, "ms");
        Row("ordinary step", _ordinaryWork, "triangle tests");
        Row("exact pass", _exactWork, "triangle tests");
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"CAVE STEP COST exhausted={_exhausted.Count}/{_exhausted.Count + _ordinary.Count} longest run={_longestRun} stopped by iterations={_iterationLimited} over one 60 Hz tick: ordinary={_ordinary.Count(Late)} exhausted={_exhausted.Count(Late)}"));
        static bool Late(double value) => value > TickMilliseconds;
    }

    private static void Row(string name, List<double> values, string unit)
    {
        if (values.Count == 0)
            return;
        values.Sort();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"CAVE STEP COST {name} n={values.Count} p50={At(.5):0.###} p95={At(.95):0.###} p99={At(.99):0.###} max={values[^1]:0.###} {unit}"));
        double At(double share) => values[(int)Math.Ceiling(share * values.Count) - 1];
    }

    private static double Time(Action action)
    {
        var started = Stopwatch.GetTimestamp();
        action();
        return Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }
}
