using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace RexTools.ProjectScanner.Editor
{
    public enum MeshScanSource
    {
        Models,
        Prefabs,
        ModelsAndPrefabs
    }

    public class MeshScanOptions
    {
        public bool Recursive = true;
        public MeshScanSource Source = MeshScanSource.Models;
        public bool Lod0Only = true;
        public bool IncludeInactive = true;
    }

    /// <summary>
    /// Scans folders for model and prefab assets and totals the vertex / triangle counts
    /// of every mesh in each asset's hierarchy, reporting one result per object.
    /// </summary>
    public static class MeshScanCore
    {
        /// <summary>
        /// Scans a folder and returns one item per model/prefab that contains at least one mesh.
        /// The progress callback returns true to cancel the scan.
        /// </summary>
        public static List<MeshScanItem> ScanFolder(
            string folderPath,
            MeshScanOptions options,
            Func<string, float, bool> progressCallback = null)
        {
            var results = new List<MeshScanItem>();

            string assetFolder = ToAssetPath(folderPath);
            if (string.IsNullOrEmpty(assetFolder) || !AssetDatabase.IsValidFolder(assetFolder))
                return results;

            var paths = new List<string>();
            if (options.Source != MeshScanSource.Prefabs)
                paths.AddRange(FindPaths("t:Model", assetFolder).Where(p => !IsPrefabPath(p)));
            if (options.Source != MeshScanSource.Models)
                paths.AddRange(FindPaths("t:Prefab", assetFolder).Where(IsPrefabPath));

            paths = paths
                .Distinct()
                .Where(p => options.Recursive || IsDirectChild(p, assetFolder))
                .ToList();

            int total = paths.Count;
            for (int i = 0; i < total; i++)
            {
                string path = paths[i];
                string fileName = Path.GetFileName(path);

                if (progressCallback != null &&
                    progressCallback($"Analyzing {fileName} ({i + 1}/{total})...", (float)i / Mathf.Max(1, total)))
                {
                    break;
                }

                var item = AnalyzeAsset(path, options);
                if (item != null && item.MeshCount > 0)
                    results.Add(item);
            }

            EditorUtility.UnloadUnusedAssetsImmediate();
            return results;
        }

        /// <summary>
        /// Loads the asset's root GameObject and sums the vertex / triangle counts of every
        /// MeshFilter and SkinnedMeshRenderer in its hierarchy. Shared meshes count once per use.
        /// </summary>
        public static MeshScanItem AnalyzeAsset(string assetPath, MeshScanOptions options)
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (root == null)
                return null;

            var item = new MeshScanItem
            {
                AssetPath = assetPath,
                FileName = Path.GetFileName(assetPath),
                Kind = IsPrefabPath(assetPath) ? MeshAssetKind.Prefab : MeshAssetKind.Model
            };

            var excluded = options.Lod0Only ? CollectHigherLodRenderers(root) : new HashSet<Renderer>();

            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(options.IncludeInactive))
            {
                var renderer = filter.GetComponent<Renderer>();
                if (renderer != null && excluded.Contains(renderer))
                    continue;
                AddMesh(item, filter.gameObject.name, filter.sharedMesh);
            }

            foreach (var skinned in root.GetComponentsInChildren<SkinnedMeshRenderer>(options.IncludeInactive))
            {
                if (excluded.Contains(skinned))
                    continue;
                AddMesh(item, skinned.gameObject.name, skinned.sharedMesh);
            }

            item.Meshes.Sort((a, b) => b.VertexCount.CompareTo(a.VertexCount));
            return item;
        }

        public static long CountTriangles(Mesh mesh)
        {
            long tris = 0;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                switch (mesh.GetTopology(s))
                {
                    case MeshTopology.Triangles:
                        tris += mesh.GetIndexCount(s) / 3;
                        break;
                    case MeshTopology.Quads:
                        tris += mesh.GetIndexCount(s) / 4 * 2;
                        break;
                }
            }
            return tris;
        }

        /// <summary>
        /// Converts an absolute or project-relative folder path into an AssetDatabase path ("Assets/..." or "Packages/...").
        /// </summary>
        public static string ToAssetPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            path = path.Replace('\\', '/').TrimEnd('/');

            string projectDir = Directory.GetCurrentDirectory().Replace('\\', '/');
            if (!projectDir.EndsWith("/")) projectDir += "/";

            if (path.StartsWith(projectDir, StringComparison.OrdinalIgnoreCase))
                path = path.Substring(projectDir.Length);

            return path;
        }

        private static void AddMesh(MeshScanItem item, string objectName, Mesh mesh)
        {
            if (mesh == null)
                return;

            var entry = new MeshScanEntry
            {
                ObjectName = objectName,
                MeshName = mesh.name,
                VertexCount = mesh.vertexCount,
                TriangleCount = CountTriangles(mesh)
            };

            item.Meshes.Add(entry);
            item.VertexCount += entry.VertexCount;
            item.TriangleCount += entry.TriangleCount;
        }

        private static HashSet<Renderer> CollectHigherLodRenderers(GameObject root)
        {
            var excluded = new HashSet<Renderer>();
            foreach (var group in root.GetComponentsInChildren<LODGroup>(true))
            {
                var lods = group.GetLODs();
                if (lods.Length == 0)
                    continue;

                var lod0 = new HashSet<Renderer>(lods[0].renderers.Where(r => r != null));
                for (int l = 1; l < lods.Length; l++)
                {
                    foreach (var r in lods[l].renderers)
                    {
                        // A renderer shared with LOD0 still renders at full detail.
                        if (r != null && !lod0.Contains(r))
                            excluded.Add(r);
                    }
                }
            }
            return excluded;
        }

        private static IEnumerable<string> FindPaths(string filter, string folder)
        {
            return AssetDatabase.FindAssets(filter, new[] { folder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => !string.IsNullOrEmpty(p));
        }

        private static bool IsPrefabPath(string path)
        {
            return path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsDirectChild(string assetPath, string folder)
        {
            string dir = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            return string.Equals(dir, folder, StringComparison.OrdinalIgnoreCase);
        }
    }
}
