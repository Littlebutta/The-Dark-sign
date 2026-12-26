using System.Numerics;
using DarkSign.Porter.Enemies;
using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// The nodes the pieces of a DS3 effect model hang on (a ghost knight's limbs, the shards of a burst), as Elden Ring's
/// own effect models have them (221 of them read, 2026-12-26). A piece that isn't skinned names its node in every
/// vertex (NormalW) and stands in that node's space; Elden Ring marks each such node Mesh | Bone (283 of 283), and one
/// without the mark is left out of the model's pose, so its pieces draw at the root (see
/// <see cref="ChrModel.SetNodeFlags"/>). DS3 marks nothing, and its exporter wrote nodes the model doesn't hold (127,
/// a Maya node number), which DS3 ignores and Elden Ring reads past its table for
/// (<see cref="MapModelPort.MakeStatic"/>).
/// </summary>
internal static class EffectModelNodes
{
    /// <summary>Every mesh and vertex on a node the model holds, named directly (Elden Ring's meshes have no bone list).
    /// Returns how many vertices named none.</summary>
    public static int Settle(FLVER2 flver)
    {
        if (flver.Nodes.Count == 0)
            flver.Nodes.Add(new FLVER.Node { Name = "root", ParentIndex = -1, FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = -1 });
        bool Holds(int node) => node >= 0 && node < flver.Nodes.Count;
        MapModelPort.DecodeHalfNodes(flver);
        int strays = 0;
        foreach (var mesh in flver.Meshes)
        {
            if (!Holds(mesh.NodeIndex))
                mesh.NodeIndex = 0;
            if (mesh.UseBoneWeights)
                continue;
            foreach (var v in mesh.Vertices)
            {
                int named = v.NormalWs.Count > 0 ? v.NormalWs[0] : mesh.NodeIndex;
                int node = named >= 0 && named < mesh.BoneIndices.Count ? mesh.BoneIndices[named] : named;
                if (!Holds(node))
                {
                    node = mesh.NodeIndex;
                    strays++;
                }
                if (v.NormalWs.Count == 0)
                    v.NormalWs.Add(node);
                else
                    v.NormalWs[0] = node;
            }
            mesh.BoneIndices = [];
        }
        ChrPort.GlobalBoneIndices(flver);
        return strays;
    }

    /// <summary>Each node's role as Elden Ring marks it, and the meshes' and the model's boxes with every piece where its
    /// node puts it. For a settled model (<see cref="Settle"/>).</summary>
    public static void Mark(FLVER2 flver)
    {
        var flags = new FLVER.Node.NodeFlags[flver.Nodes.Count];
        void Add(int node, FLVER.Node.NodeFlags flag)
        {
            if (node >= 0 && node < flags.Length)
                flags[node] |= flag;
        }
        var world = MapModelPort.WorldTransforms(flver);
        var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var mesh in flver.Meshes.Where(m => m.Vertices.Count > 0))
        {
            Add(mesh.NodeIndex, FLVER.Node.NodeFlags.Mesh);
            var (min, max) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
            foreach (var v in mesh.Vertices)
            {
                var place = v.Position;
                if (!mesh.UseBoneWeights)
                {
                    Add(v.NormalWs[0], FLVER.Node.NodeFlags.Mesh | FLVER.Node.NodeFlags.Bone);
                    place = Vector3.Transform(place, world[v.NormalWs[0]]);
                }
                else
                    for (int i = 0; i < 4; i++)
                        if (v.BoneWeights[i] > 0)
                            Add(v.BoneIndices[i], FLVER.Node.NodeFlags.Bone);
                (min, max) = (Vector3.Min(min, place), Vector3.Max(max, place));
            }
            // Elden Ring's form: half the size, the rotation, the centre (MapModelPort.SetBoundingBox).
            mesh.BoundingBox = new FLVER2.Mesh.BoundingBoxes { Min = (max - min) / 2, Max = Vector3.Zero, Unk = (max + min) / 2 };
            (low, high) = (Vector3.Min(low, min), Vector3.Max(high, max));
        }
        if (low.X <= high.X)
            (flver.Header.BoundingBoxMin, flver.Header.BoundingBoxMax) = (low, high);
        foreach (var dummy in flver.Dummies)
        {
            Add(dummy.ParentBoneIndex, FLVER.Node.NodeFlags.DummyOwner);
            Add(dummy.AttachBoneIndex, FLVER.Node.NodeFlags.DummyOwner);
        }
        // A node that only carries used ones is a bone; what nothing uses is off.
        for (int i = 0; i < flags.Length; i++)
            if (flags[i] != 0)
                for (int p = flver.Nodes[i].ParentIndex, steps = 0; p >= 0 && p < flags.Length && steps < flags.Length; p = flver.Nodes[p].ParentIndex, steps++)
                    if (flags[p] == 0)
                        flags[p] = FLVER.Node.NodeFlags.Bone;
        for (int i = 0; i < flags.Length; i++)
            flver.Nodes[i].Flags = flags[i] == 0 ? FLVER.Node.NodeFlags.Disabled : flags[i];
    }
}
