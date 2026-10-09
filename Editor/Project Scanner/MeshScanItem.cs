using System;
using System.Collections.Generic;

namespace RexTools.ProjectScanner.Editor
{
    public enum MeshAssetKind
    {
        Model,
        Prefab
    }

    /// <summary>
    /// A single mesh found inside a scanned object (one MeshFilter or SkinnedMeshRenderer).
    /// </summary>
    [Serializable]
    public class MeshScanEntry
    {
        public string ObjectName { get; set; }
        public string MeshName { get; set; }
        public int VertexCount { get; set; }
        public long TriangleCount { get; set; }
    }

    /// <summary>
    /// Object-level scan result: one model or prefab with the combined counts of all of its meshes.
    /// </summary>
    [Serializable]
    public class MeshScanItem
    {
        public string AssetPath { get; set; }
        public string FileName { get; set; }
        public MeshAssetKind Kind { get; set; }
        public List<MeshScanEntry> Meshes { get; set; } = new List<MeshScanEntry>();
        public long VertexCount { get; set; }
        public long TriangleCount { get; set; }

        public int MeshCount => Meshes.Count;

        public bool IsOverLimit(long maxVertices) => VertexCount > maxVertices;
    }
}
