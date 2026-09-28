using System.Collections.Generic;
using UnityEngine;

namespace RexTools.PrefabPlacer.Editor
{
    /// <summary>
    /// Draws a prefab's meshes at an arbitrary pose without instantiating anything in the scene.
    /// </summary>
    internal class PlacementPreview
    {
        private struct Part
        {
            public Mesh Mesh;
            public Material[] Materials;
            public Matrix4x4 Local;
            public int Layer;
        }

        private readonly List<Part> parts = new List<Part>();
        private GameObject builtFor;

        public Bounds LocalBounds { get; private set; }

        public void Build(GameObject prefabRoot)
        {
            if (prefabRoot == builtFor && prefabRoot != null) return;

            parts.Clear();
            builtFor = prefabRoot;
            LocalBounds = new Bounds();
            if (prefabRoot == null) return;

            var hiddenLods = PlacementMath.CollectHiddenLodRenderers(prefabRoot);
            Matrix4x4 rootInverse = prefabRoot.transform.worldToLocalMatrix;

            foreach (var renderer in prefabRoot.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || hiddenLods.Contains(renderer)) continue;

                Mesh mesh = PlacementMath.GetMesh(renderer);
                if (mesh == null) continue;

                parts.Add(new Part
                {
                    Mesh = mesh,
                    Materials = renderer.sharedMaterials,
                    Local = rootInverse * renderer.transform.localToWorldMatrix,
                    Layer = renderer.gameObject.layer
                });
            }

            LocalBounds = PlacementMath.GetLocalBounds(prefabRoot);
        }

        public void Invalidate()
        {
            builtFor = null;
        }

        /// <summary>Queues the preview meshes for the given camera. Call before the Scene View camera renders.</summary>
        public void Draw(Matrix4x4 rootMatrix, Camera camera)
        {
            foreach (var part in parts)
            {
                if (part.Mesh == null || part.Materials == null || part.Materials.Length == 0) continue;

                Matrix4x4 matrix = rootMatrix * part.Local;
                for (int sub = 0; sub < part.Mesh.subMeshCount; sub++)
                {
                    Material material = part.Materials[Mathf.Min(sub, part.Materials.Length - 1)];
                    if (material == null) continue;
                    Graphics.DrawMesh(part.Mesh, matrix, material, part.Layer, camera, sub);
                }
            }
        }
    }
}
