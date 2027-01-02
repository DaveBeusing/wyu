using System.Numerics;
using System.Runtime.InteropServices;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

/// <summary>How one vertex of a near model moves in the wind. All places are in the space of the model.</summary>
/// <param name="BranchRoot">Where the branch leaves the trunk. Equal for the whole branch.</param>
/// <param name="BranchDirection">Unit vector along the branch. Equal for the whole branch.</param>
/// <param name="BranchFlexibility">1 bends most. Equal for the whole branch. 0 is a part of the trunk.</param>
/// <param name="LeafRoot">Where the leaf is attached. The place of the vertex itself stands for no leaf.</param>
internal readonly record struct SwayVertex(Vector3 BranchRoot, Vector3 BranchDirection, float BranchFlexibility, Vector3 LeafRoot);

/// <summary>Largest turns in radians in a storm: of the top of the trunk, of a flexible branch and of a leaf.</summary>
internal readonly record struct SwayBend(float Trunk, float Branch, float Leaf);

// Each corner knows the branch and the leaf it belongs to. All corners of a connected part have the same values, or the part would tear.
internal static partial class ReferenceFoliage
{
    // A spruce yields little and its boughs have no single leaves. The thin trunk of a palm yields most.
    private static readonly SwayBend SpruceBend = new(0.10f, 0.24f, 0), BroadleafBend = new(0.08f, 0.20f, 0.45f),
        AcaciaBend = new(0.05f, 0.16f, 0.45f), PalmBend = new(0.16f, 0.34f, 0.30f);

    /// <summary>A branch from its root on the trunk to its tip. A flexibility of 0 is the trunk.</summary>
    internal readonly record struct SwayBranch(Vector3 Root, Vector3 Direction, float Flexibility)
    {
        internal static SwayBranch Between(Vector3 root, Vector3 tip, float flexibility) =>
            new(root, Vector3.Normalize(tip - root), MathF.Min(1, flexibility));

        /// <summary>A limb that bends more the farther it reaches out from the trunk.</summary>
        internal static SwayBranch Reaching(Vector3 root, Vector3 tip, float reach) =>
            Between(root, tip, 0.3f + 0.7f * MathF.Sqrt(tip.X * tip.X + tip.Z * tip.Z) / reach);
    }

    /// <summary>The trees and how each vertex of their near models moves. The far models stand still.</summary>
    /// <param name="spruce">The spruce of this world.</param>
    /// <param name="textured">Whether it is the one with bark and needle maps.</param>
    internal static (D3D12PropAsset Asset, SwayVertex[] Vertices, SwayBend Bend)[] SwayingTrees(D3D12PropAsset spruce, bool textured) =>
    [
        (spruce, Sway(spruce.Near, Spruce(0, textured)), SpruceBend),
        (Undergrowth[3], Sway(Undergrowth[3].Near, BroadleafCorners(0)), BroadleafBend),
        (WarmTrees[0], Sway(WarmTrees[0].Near, AcaciaCorners(0)), AcaciaBend),
        (WarmTrees[1], Sway(WarmTrees[1].Near, PalmCorners(0)), PalmBend),
    ];

    /// <summary>The values of the corners in the order of the vertices of the mesh that was made from them.</summary>
    private static SwayVertex[] Sway(RenderMesh mesh, List<Corner> corners)
    {
        if (mesh.Indices.Length != corners.Count)
            throw new InvalidDataException("A tree was not made from these corners.");
        var vertices = new SwayVertex[mesh.Positions.Length];
        var known = new bool[vertices.Length];
        for (var index = 0; index < corners.Count; index++)
        {
            var corner = corners[index];
            var vertex = (int)mesh.Indices[index];
            // Branches that start at the same place share it. No branch moves its own root, so it belongs to the trunk.
            var sway = corner.Position == corner.Branch.Root ? new(default, default, 0, corner.Position)
                : new SwayVertex(corner.Branch.Root, corner.Branch.Direction, corner.Branch.Flexibility, corner.LeafRoot ?? corner.Position);
            if (mesh.Positions[vertex] != corner.Position || known[vertex] && vertices[vertex] != sway)
                throw new InvalidDataException("Two parts of a tree that move apart share a vertex.");
            (vertices[vertex], known[vertex]) = (sway, true);
        }
        return vertices;
    }

    // Hangs all corners from the given one on a branch.
    private static void Hang(List<Corner> corners, int first, SwayBranch branch)
    {
        foreach (ref var corner in CollectionsMarshal.AsSpan(corners)[first..])
            corner = corner with { Branch = branch };
    }

    // The same for triangles that are single leaves. Each turns about the middle between its first two corners, where its stalk is.
    private static void HangLeaves(List<Corner> corners, int first, SwayBranch branch)
    {
        var leaves = CollectionsMarshal.AsSpan(corners)[first..];
        for (var leaf = 0; leaf < leaves.Length; leaf += 3)
        {
            var stalk = (leaves[leaf].Position + leaves[leaf + 1].Position) / 2;
            foreach (ref var corner in leaves.Slice(leaf, 3))
                corner = corner with { Branch = branch, LeafRoot = stalk };
        }
    }
}
