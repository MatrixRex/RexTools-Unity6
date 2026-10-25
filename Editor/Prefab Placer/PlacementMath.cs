using System.Collections.Generic;
using UnityEngine;

namespace RexTools.PrefabPlacer.Editor
{
    /// <summary>
    /// Shared pose, bounds and hierarchy helpers for placement preview, placing and modal transforms.
    /// </summary>
    internal static class PlacementMath
    {
        private static readonly Vector3[] SignedAxes =
        {
            Vector3.up, Vector3.down, Vector3.right, Vector3.left, Vector3.forward, Vector3.back
        };

        /// <summary>
        /// The local axis (±X/±Y/±Z) that points closest to world up for a reference rotation.
        /// Using the prefab's authored rotation as reference keeps models whose visual up isn't +Y
        /// (e.g. FBX roots rotated -90° on X) from being tipped over when aligned.
        /// </summary>
        public static Vector3 GetLocalUpAxis(Quaternion referenceRotation)
        {
            Vector3 best = Vector3.up;
            float bestDot = float.MinValue;
            foreach (var axis in SignedAxes)
            {
                float dot = Vector3.Dot(referenceRotation * axis, Vector3.up);
                if (dot > bestDot)
                {
                    bestDot = dot;
                    best = axis;
                }
            }
            return best;
        }

        /// <summary>Minimal rotation that turns the object's local up axis onto <paramref name="up"/>, keeping its heading.</summary>
        public static Quaternion Align(Quaternion rotation, Vector3 localUp, Vector3 up)
        {
            return Quaternion.FromToRotation(rotation * localUp, up) * rotation;
        }

        public static Quaternion ResolveRotation(Quaternion baseRotation, Vector3 localUp, SnapMode mode, Vector3 surfaceNormal)
        {
            switch (mode)
            {
                case SnapMode.SurfaceNormal: return Align(baseRotation, localUp, surfaceNormal);
                case SnapMode.Upright:
                case SnapMode.Span: return Align(baseRotation, localUp, Vector3.up);
                default: return baseRotation;
            }
        }

        /// <summary>Random angle in whole multiples of Rotate Step (0..360).</summary>
        public static float RandomSpinAngle()
        {
            int slots = Mathf.Max(1, Mathf.RoundToInt(360f / PrefabPlacerSettings.RotateStep));
            return Random.Range(0, slots) * (360f / slots);
        }

        /// <summary>
        /// Spins a rotation following the rotate options: around world up when World Y is on,
        /// otherwise around the object's own up axis.
        /// </summary>
        public static Quaternion ApplySpin(Quaternion rotation, Vector3 localUp, float angle)
        {
            return PrefabPlacerSettings.RotateWorldY
                ? Quaternion.AngleAxis(angle, Vector3.up) * rotation
                : rotation * Quaternion.AngleAxis(angle, localUp);
        }

        /// <summary>
        /// Keeps the existing rotation and layers the surface alignment on top of it:
        /// Surface Normal tilts world-up onto the normal (so an object rotated on flat ground keeps that
        /// rotation relative to the slope); Upright and Off leave the rotation untouched.
        /// </summary>
        public static Quaternion ResolveRotationRetained(Quaternion baseRotation, SnapMode mode, Vector3 surfaceNormal)
        {
            return mode == SnapMode.SurfaceNormal
                ? Quaternion.FromToRotation(Vector3.up, surfaceNormal) * baseRotation
                : baseRotation;
        }

        /// <summary>
        /// Converts a surface point into a pivot position, applying the anchor (pivot / bounds bottom)
        /// and the surface offset along the object's up axis.
        /// </summary>
        public static Vector3 ResolvePosition(Vector3 point, Quaternion rotation, Vector3 localUp, Vector3 worldScale, Bounds localBounds)
        {
            Vector3 position = point;

            if (PrefabPlacerSettings.Anchor == PlacementAnchor.BoundsBottom && localBounds.size != Vector3.zero)
            {
                Vector3 bottom = localBounds.center - Vector3.Scale(localUp, localBounds.extents);
                position -= rotation * Vector3.Scale(worldScale, bottom);
            }

            return position + rotation * localUp * PrefabPlacerSettings.SurfaceOffset;
        }

        /// <summary>Mesh-based bounds in the root's unscaled local space. Works for prefab assets and scene objects.</summary>
        public static Bounds GetLocalBounds(GameObject root)
        {
            var bounds = new Bounds();
            bool hasBounds = false;
            if (root == null) return bounds;

            var hiddenLods = CollectHiddenLodRenderers(root);
            Matrix4x4 rootInverse = root.transform.worldToLocalMatrix;

            foreach (var renderer in root.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || hiddenLods.Contains(renderer)) continue;

                Mesh mesh = GetMesh(renderer);
                if (mesh == null) continue;

                Matrix4x4 local = rootInverse * renderer.transform.localToWorldMatrix;
                Bounds meshBounds = mesh.bounds;
                Vector3 min = meshBounds.min;
                Vector3 max = meshBounds.max;

                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3(
                        (i & 1) == 0 ? min.x : max.x,
                        (i & 2) == 0 ? min.y : max.y,
                        (i & 4) == 0 ? min.z : max.z);
                    Vector3 p = local.MultiplyPoint3x4(corner);

                    if (!hasBounds)
                    {
                        bounds = new Bounds(p, Vector3.zero);
                        hasBounds = true;
                    }
                    else
                    {
                        bounds.Encapsulate(p);
                    }
                }
            }

            return bounds;
        }

        /// <summary>World-space renderer bounds of a scene object and its children.</summary>
        public static bool TryGetWorldBounds(GameObject root, out Bounds bounds)
        {
            bounds = new Bounds();
            bool hasBounds = false;
            if (root == null) return false;

            foreach (var renderer in root.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled) continue;
                if (!hasBounds)
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            return hasBounds;
        }

        public static Mesh GetMesh(Renderer renderer)
        {
            if (renderer is SkinnedMeshRenderer skinned) return skinned.sharedMesh;
            if (renderer is MeshRenderer)
            {
                var filter = renderer.GetComponent<MeshFilter>();
                return filter != null ? filter.sharedMesh : null;
            }
            return null;
        }

        /// <summary>Renderers belonging to LOD levels other than LOD0, so previews and bounds don't stack every LOD.</summary>
        public static HashSet<Renderer> CollectHiddenLodRenderers(GameObject root)
        {
            var hidden = new HashSet<Renderer>();
            foreach (var group in root.GetComponentsInChildren<LODGroup>())
            {
                LOD[] lods = group.GetLODs();
                for (int i = 1; i < lods.Length; i++)
                {
                    foreach (var r in lods[i].renderers)
                    {
                        if (r != null) hidden.Add(r);
                    }
                }
                if (lods.Length > 0)
                {
                    foreach (var r in lods[0].renderers)
                    {
                        if (r != null) hidden.Remove(r);
                    }
                }
            }
            return hidden;
        }

        /// <summary>Returns every GameObject in the given hierarchies (roots and all descendants).</summary>
        public static GameObject[] ExpandHierarchy(IEnumerable<Transform> roots)
        {
            var result = new List<GameObject>();
            foreach (var root in roots)
            {
                if (root == null) continue;
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    result.Add(t.gameObject);
                }
            }
            return result.ToArray();
        }
    }
}
