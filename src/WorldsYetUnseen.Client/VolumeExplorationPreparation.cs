using System.Reflection;
using Groundwork.Rendering.D3D12;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // Proofs, flights and dialogs that the first steps of a world never reach. They would double the work.
    private static readonly string[] NotFirstSteps = ["Run", "Verify", "Measure", "Fly", "Relocate", "HandleTestMenu",
        "HandleSessionMenu", "RenderSpectate", "SetSpectate", "Inspect", "Export"];

    /// <summary>Compiles the walking loop and the render thread while the player still chooses a world or the terrain loads.</summary>
    internal static Task PrepareFirstStepsAsync(CancellationToken token) =>
        CodePreparation.StartAsync(FirstSteps, SkipsFirstSteps, token);

    private const BindingFlags Own = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static |
        BindingFlags.Public | BindingFlags.NonPublic;

    // In the order of their first use. The start of the renderer leads to its thread, which nothing in the loop calls.
    // The planned step runs in the first frame and would come late in the calls of the loop.
    private static IEnumerable<MethodBase> FirstSteps() =>
    [
        typeof(D3D12Renderer).GetMethod(nameof(D3D12Renderer.StartAsync), [typeof(CancellationToken)])!,
        typeof(VolumeExploration).GetMethod(nameof(PlanWalkingStep), Own)!,
        typeof(ReferenceWalking).GetMethod(nameof(ReferenceWalking.TryPrepareExactStep), Own)!,
        typeof(VolumeExploration).GetMethod(nameof(ExploreAsync), Own)!
    ];

    private static bool SkipsFirstSteps(MethodBase method) => method.DeclaringType == typeof(VolumeExploration) &&
        Array.Exists(NotFirstSteps, prefix => method.Name.StartsWith(prefix, StringComparison.Ordinal));

    internal static string VerifyFirstStepsPreparation()
    {
        var found = CodePreparation.FindMethods(FirstSteps(), SkipsFirstSteps);
        foreach (var name in new[] { nameof(PlanWalkingStep), nameof(PrepareWalkTerrain), nameof(LoadAsync), nameof(Camera) })
            Check(found.Exists(method => method.DeclaringType == typeof(VolumeExploration) && method.Name == name), $"The preparation misses {name}.");
        Check(found.Exists(static method => method.DeclaringType!.Assembly == typeof(Groundwork.Voxels.VolumeStreamingCoordinator).Assembly),
            "The preparation does not reach the engine.");
        Check(found.Exists(static method => method.DeclaringType!.Name == "ID3D12GraphicsCommandList" && method.Name == "DrawIndexedInstanced"),
            "The preparation does not reach the render thread.");
        Check(found.FindIndex(static method => method.Name == nameof(PlanWalkingStep)) < found.FindIndex(static method => method.Name == nameof(ExploreAsync)),
            "The preparation compiles the loop before the first step.");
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
