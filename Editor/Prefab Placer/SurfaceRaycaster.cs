using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace RexTools.PrefabPlacer.Editor
{
    internal struct SurfaceHit
    {
        public Vector3 Point;
        public Vector3 Normal;
        public GameObject GameObject;
    }

    /// <summary>
    /// Collider-less surface hit testing for the Scene View. Uses GPU picking to find the renderer
    /// under the cursor, then intersects the ray with its mesh via Unity's internal IntersectRayMesh.
    /// Must be called from a Scene View GUI callback.
    /// </summary>
    internal static class SurfaceRaycaster
    {
        private delegate bool IntersectRayMeshDelegate(Ray ray, Mesh mesh, Matrix4x4 matrix, out RaycastHit hit);

        private static IntersectRayMeshDelegate intersectRayMesh;
        private static bool resolved;
        private static Mesh bakedMesh;

        private static IntersectRayMeshDelegate IntersectRayMesh
        {
            get
            {
                if (resolved) return intersectRayMesh;
                resolved = true;
                try
                {
                    MethodInfo method = typeof(HandleUtility).GetMethod(
                        "IntersectRayMesh",
                        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                        null,
                        new[] { typeof(Ray), typeof(Mesh), typeof(Matrix4x4), typeof(RaycastHit).MakeByRefType() },
                        null);

                    if (method != null)
                    {
                        intersectRayMesh = (IntersectRayMeshDelegate)Delegate.CreateDelegate(typeof(IntersectRayMeshDelegate), method);
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[RexTools] Prefab Placer: IntersectRayMesh unavailable, falling back to colliders/bounds. {ex.Message}");
                }
                return intersectRayMesh;
            }
        }

        /// <summary>Returns the GameObject rendered under the GUI point, ignoring the given objects.</summary>
        public static GameObject Pick(Vector2 guiPoint, GameObject[] ignore)
        {
            return HandleUtility.PickGameObject(guiPoint, false, ignore ?? Array.Empty<GameObject>());
        }

        public static bool TryHit(Vector2 guiPoint, GameObject[] ignore, out SurfaceHit hit)
        {
            hit = default;
            Ray ray = HandleUtility.GUIPointToWorldRay(guiPoint);
            GameObject picked = Pick(guiPoint, ignore);

            if (picked != null)
            {
                hit.GameObject = picked;
                if (TryHitObject(picked, ray, true, out hit.Point, out hit.Normal)) return true;
            }

            // Collider-only geometry that isn't rendered (or no renderer found at all).
            if (TryPhysicsRaycast(ray, ignore, out RaycastHit physicsHit))
            {
                hit.Point = physicsHit.point;
                hit.Normal = physicsHit.normal;
                if (hit.GameObject == null) hit.GameObject = physicsHit.collider.gameObject;
                return true;
            }

            return false;
        }

        /// <summary>Intersects an arbitrary world ray with one object's mesh, terrain or collider (no bounds fallback).</summary>
        public static bool TryHitRay(GameObject target, Ray ray, out Vector3 point)
        {
            return TryHitObject(target, ray, false, out point, out _);
        }

        private static bool TryHitObject(GameObject picked, Ray ray, bool allowBoundsFallback, out Vector3 point, out Vector3 normal)
        {
            point = default;
            normal = Vector3.up;

            var terrain = picked.GetComponent<Terrain>();
            if (terrain != null) return RaycastTerrain(terrain, ray, out point, out normal);

            var renderer = picked.GetComponent<Renderer>();
            Mesh mesh = renderer != null ? PlacementMath.GetMesh(renderer) : null;
            Matrix4x4 matrix = picked.transform.localToWorldMatrix;

            if (renderer is SkinnedMeshRenderer skinned && mesh != null)
            {
                // Hit test against the current pose rather than the bind pose.
                if (bakedMesh == null) bakedMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                skinned.BakeMesh(bakedMesh, true);
                mesh = bakedMesh;
                matrix = Matrix4x4.TRS(picked.transform.position, picked.transform.rotation, Vector3.one);
            }

            var intersect = IntersectRayMesh;
            if (mesh != null && intersect != null && intersect(ray, mesh, matrix, out RaycastHit meshHit))
            {
                point = meshHit.point;
                normal = meshHit.normal.sqrMagnitude > 0f ? meshHit.normal.normalized : Vector3.up;
                return true;
            }

            var collider = picked.GetComponent<Collider>();
            if (collider != null && collider.Raycast(ray, out RaycastHit colliderHit, float.MaxValue))
            {
                point = colliderHit.point;
                normal = colliderHit.normal;
                return true;
            }

            if (allowBoundsFallback && renderer != null && renderer.bounds.IntersectRay(ray, out float distance))
            {
                point = ray.GetPoint(distance);
                normal = Vector3.up;
                return true;
            }

            return false;
        }

        private static bool RaycastTerrain(Terrain terrain, Ray ray, out Vector3 point, out Vector3 normal)
        {
            point = default;
            normal = Vector3.up;

            var terrainCollider = terrain.GetComponent<TerrainCollider>();
            if (terrainCollider != null && terrainCollider.enabled && terrainCollider.Raycast(ray, out RaycastHit hit, float.MaxValue))
            {
                point = hit.point;
                normal = hit.normal;
                return true;
            }

            // No collider: march along the ray against the heightmap.
            TerrainData data = terrain.terrainData;
            if (data == null) return false;

            Vector3 origin = terrain.transform.position;
            var worldBounds = new Bounds(origin + data.bounds.center, data.bounds.size);
            if (!worldBounds.IntersectRay(ray, out float enter)) return false;

            float maxDistance = enter + worldBounds.size.magnitude;
            float step = Mathf.Max(0.05f, Mathf.Max(data.size.x, data.size.z) / 1024f);
            float previous = enter;

            for (float d = enter; d <= maxDistance; d += step)
            {
                Vector3 p = ray.GetPoint(d);
                if (p.y > terrain.SampleHeight(p) + origin.y)
                {
                    previous = d;
                    continue;
                }

                float lo = previous, hi = d;
                for (int i = 0; i < 16; i++)
                {
                    float mid = (lo + hi) * 0.5f;
                    Vector3 m = ray.GetPoint(mid);
                    if (m.y > terrain.SampleHeight(m) + origin.y) lo = mid;
                    else hi = mid;
                }

                point = ray.GetPoint(hi);
                point.y = terrain.SampleHeight(point) + origin.y;
                Vector3 local = point - origin;
                normal = data.GetInterpolatedNormal(local.x / data.size.x, local.z / data.size.z);
                return true;
            }

            return false;
        }

        internal static bool TryPhysicsRaycast(Ray ray, GameObject[] ignore, out RaycastHit best)
        {
            best = default;
            RaycastHit[] hits = Physics.RaycastAll(ray, float.MaxValue, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (hits.Length == 0) return false;

            HashSet<GameObject> ignored = ignore != null && ignore.Length > 0 ? new HashSet<GameObject>(ignore) : null;
            float bestDistance = float.MaxValue;
            bool found = false;

            foreach (var h in hits)
            {
                if (ignored != null && ignored.Contains(h.collider.gameObject)) continue;
                if (h.distance < bestDistance)
                {
                    bestDistance = h.distance;
                    best = h;
                    found = true;
                }
            }

            return found;
        }
    }
}
