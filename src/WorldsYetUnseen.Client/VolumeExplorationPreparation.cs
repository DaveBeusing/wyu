using System.Reflection;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // Proofs, flights and dialogs that the first steps of a world never reach. They would double the work.
    private static readonly string[] NotFirstSteps = ["Run", "Verify", "Measure", "Fly", "Relocate", "HandleTestMenu",
        "HandleSessionMenu", "RenderSpectate", "SetSpectate", "Inspect", "Export"];

    /// <summary>Compiles the walking loop while the player still chooses a world or the terrain loads.</summary>
    internal static Task PrepareFirstStepsAsync(CancellationToken token) =>
        CodePreparation.StartAsync(FirstSteps, SkipsFirstSteps, token);

    /// <summary>Builds what every planet shares, mainly the plant models, while the player still chooses a world.</summary>
    internal static Task PrepareWorldAsync() => !CodePreparation.Enabled ? Task.CompletedTask : Task.Run(static () =>
    {
        var started = BiomeMeasurements.Start();
        try
        {
            // The climate world has every plant. The instance is dropped: only the shared models and tables stay.
            _ = new ReferenceProps(new ReferencePlanet(Guid.NewGuid(), 0, ReferenceWorld.SummitSea), distant: true, plants: true);
            ProceduralGlobe.Prepare();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // Preparation is optional. Opening a world reports a real failure.
        }
        BiomeMeasurements.Write("prepare-world", started);
    });

    // The planned step sits deep in the call tree, so it starts next to the loop.
    private static IEnumerable<MethodBase> FirstSteps() => typeof(VolumeExploration)
        .GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic)
        .Where(static method => method.Name is nameof(ExploreAsync) or nameof(PlanWalkingStep));

    private static bool SkipsFirstSteps(MethodBase method) => method.DeclaringType == typeof(VolumeExploration) &&
        Array.Exists(NotFirstSteps, prefix => method.Name.StartsWith(prefix, StringComparison.Ordinal));

    internal static string VerifyWorldPreparation()
    {
        PrepareWorldAsync().GetAwaiter().GetResult();
        var planet = new ReferencePlanet(Guid.NewGuid(), 42, ReferenceWorld.SummitSea);
        var before = GC.GetAllocatedBytesForCurrentThread();
        ProceduralGlobe.Prepare();
        _ = new ReferenceProps(planet, distant: true, plants: true);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated < 64 * 1024, $"Opening a world built shared models again ({allocated} bytes).");
        return $"PASS: a prepared world allocates {allocated} bytes for its models. No renderer.";
    }

    internal static string VerifyFirstStepsPreparation()
    {
        var found = CodePreparation.FindMethods(FirstSteps(), SkipsFirstSteps);
        foreach (var name in new[] { nameof(PlanWalkingStep), nameof(PrepareWalkTerrain), nameof(LoadAsync), nameof(Camera) })
            Check(found.Exists(method => method.DeclaringType == typeof(VolumeExploration) && method.Name == name), $"The preparation misses {name}.");
        Check(found.Exists(static method => method.DeclaringType!.Assembly == typeof(Groundwork.Voxels.VolumeStreamingCoordinator).Assembly),
            "The preparation does not reach the engine.");
        Check(!found.Exists(static method => method.DeclaringType == typeof(VolumeExploration) && method.Name == nameof(FlyAsync)),
            "The preparation includes flights.");
        Check(CodePreparation.Prepare(found, CancellationToken.None) == found.Count, "The preparation stopped early.");
        var compiled = System.Runtime.JitInfo.GetCompiledMethodCount(currentThread: true);
        CodePreparation.Prepare(found, CancellationToken.None);
        var again = System.Runtime.JitInfo.GetCompiledMethodCount(currentThread: true) - compiled;
        Check(again <= found.Count / 100, $"{again} of {found.Count} prepared methods compiled again.");
        return $"PASS: {found.Count} methods of the first steps were compiled ahead of their first call. No renderer.";
    }
}
