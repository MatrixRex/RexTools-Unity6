using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace RexTools.PrefabPlacer.Editor
{
    internal struct SpanPose
    {
        public Vector3 Position;
        public Quaternion Rotation;
        /// <summary>Local axis pointing up once the object is laid flat along its long axis.</summary>
        public Vector3 LocalUp;
        /// <summary>Surface point under the bounds center, on the line the object rests on.</summary>
        public Vector3 Contact;
        /// <summary>Ends of the object's bottom line (where it lies, not where the surface is).</summary>
        public Vector3 EndA;
        public Vector3 EndB;
        /// <summary>Surface points the object rests on (the same point when it balances on a single peak).</summary>
        public Vector3 SupportA;
        public Vector3 SupportB;
        /// <summary>Probe results along the long axis; a miss is stored at the reference height.</summary>
        public Vector3[] Samples;
        public bool[] SampleHits;
    }

    /// <summary>
    /// Span snap: rests a long object on the surface along its long axis instead of on its pivot.
    /// The long axis is the longest axis of the object-space bounds (scaled), whatever its direction: the object is laid
    /// down along it with the smallest rotation and the surface is probed with vertical rays at points along it.
    /// Like a rigid rod under gravity, it rests on the upper convex hull of that height profile, on the hull segment
    /// below its center of mass (bounds center), so it bridges dips, rests on ridges and overhangs cliff edges
    /// instead of sinking into them. The bottom of the bounds touches the surface; roll stays level.
    /// Must be called from a Scene View GUI callback (uses GPU picking to find candidate surfaces).
    /// </summary>
    internal static class SpanPlacement
    {
        /// <summary>Probes along the long axis (odd, so one sits under the center of mass).</summary>
        private const int SampleCount = 11;
        /// <summary>The second pass re-probes the tilted footprint, which is shorter on slopes.</summary>
        private const int Passes = 2;

        private static readonly List<GameObject> candidates = new List<GameObject>(4);
        private static readonly List<int> hull = new List<int>(SampleCount);
        private static readonly float[] sampleS = new float[SampleCount];
        private static readonly float[] sampleY = new float[SampleCount];

        /// <param name="point">Surface point under the pivot; also the reference height for the probes.</param>
        /// <param name="surface">Object under the cursor, if known. Probed in addition to the objects seen at each end.</param>
        public static bool TryResolve(Vector3 point, GameObject surface, Quaternion baseRotation,
            Vector3 worldScale, Bounds localBounds, GameObject[] ignore, out SpanPose pose)
        {
            pose = default;
            if (!TryGetLongAxis(worldScale, localBounds, out int axis)) return false;

            Quaternion level = LayFlat(baseRotation, axis);
            Vector3 localUp = PlacementMath.GetLocalUpAxis(level);
            GetSpan(axis, localUp, localBounds, out Vector3 baseLocal, out Vector3 halfLocal);

            // Scaled offsets in the object's frame: mid = bottom center of the bounds, half = from mid to end A.
            Vector3 mid = Vector3.Scale(worldScale, baseLocal);
            Vector3 half = Vector3.Scale(worldScale, halfLocal);
            float halfLength = half.magnitude;
            float reach = Mathf.Max(halfLength * 2f, 0.5f);

            Vector3 flat = level * half / halfLength;
            Vector3 center = point + level * mid;
            center.y = point.y;

            candidates.Clear();
            AddCandidate(surface != null ? surface : SurfaceRaycaster.Pick(HandleUtility.WorldToGUIPoint(point), ignore));
            AddCandidate(SurfaceRaycaster.Pick(HandleUtility.WorldToGUIPoint(center + flat * halfLength), ignore));
            AddCandidate(SurfaceRaycaster.Pick(HandleUtility.WorldToGUIPoint(center - flat * halfLength), ignore));

            pose.Samples = new Vector3[SampleCount];
            pose.SampleHits = new bool[SampleCount];

            float slope = 0f;
            float centerY = point.y;
            float supportA = 0f, supportB = 0f;
            for (int pass = 0; pass < Passes; pass++)
            {
                // Horizontal half-footprint of the (tilted) object.
                float footprint = halfLength / Mathf.Sqrt(1f + slope * slope);
                if (!SampleProfile(center, flat, footprint, centerY, reach, ignore, pose.Samples, pose.SampleHits)) return false;
                RestOnProfile(out slope, out centerY, out supportA, out supportB);
            }

            Vector3 along = (flat + Vector3.up * slope).normalized;
            Quaternion rotation = Quaternion.FromToRotation(flat, along) * level;

            pose.Contact = new Vector3(center.x, centerY, center.z);
            pose.EndA = pose.Contact + along * halfLength;
            pose.EndB = pose.Contact - along * halfLength;
            pose.SupportA = SupportPoint(center, flat, supportA, centerY, slope);
            pose.SupportB = SupportPoint(center, flat, supportB, centerY, slope);
            pose.LocalUp = localUp;
            pose.Rotation = rotation;
            pose.Position = pose.Contact - rotation * mid + rotation * localUp * PrefabPlacerSettings.SurfaceOffset;
            return true;
        }

        /// <summary>
        /// Probes <see cref="SampleCount"/> points from -footprint to +footprint along <paramref name="flat"/>.
        /// Fills the hit profile (s along the axis, surface height) used by <see cref="RestOnProfile"/>.
        /// </summary>
        private static bool SampleProfile(Vector3 center, Vector3 flat, float footprint, float referenceY, float reach,
            GameObject[] ignore, Vector3[] samples, bool[] hits)
        {
            hull.Clear();
            int count = 0;
            for (int i = 0; i < SampleCount; i++)
            {
                float s = Mathf.Lerp(-footprint, footprint, i / (float)(SampleCount - 1));
                hits[i] = Probe(center + flat * s, referenceY, reach, ignore, out samples[i]);
                if (!hits[i]) continue;

                sampleS[count] = s;
                sampleY[count] = samples[i].y;
                count++;
            }
            if (count == 0) return false;

            // Upper convex hull (monotone chain; samples are already sorted by s).
            for (int i = 0; i < count; i++)
            {
                while (hull.Count >= 2 && Cross(hull[hull.Count - 2], hull[hull.Count - 1], i) >= 0f)
                {
                    hull.RemoveAt(hull.Count - 1);
                }
                hull.Add(i);
            }
            return true;
        }

        /// <summary>
        /// The line the object rests on: the hull segment under the center of mass (s = 0). Balanced on a hull vertex,
        /// it takes the slope closest to level that both neighbouring segments allow. Past the last hit (overhanging),
        /// it extends the outermost segment.
        /// </summary>
        private static void RestOnProfile(out float slope, out float centerY, out float supportA, out float supportB)
        {
            if (hull.Count == 1)
            {
                slope = 0f;
                supportA = supportB = sampleS[hull[0]];
                centerY = sampleY[hull[0]];
                return;
            }

            const float epsilon = 1e-4f;
            int segment = hull.Count - 2;
            for (int k = 0; k < hull.Count - 1; k++)
            {
                if (sampleS[hull[k + 1]] >= 0f)
                {
                    segment = k;
                    break;
                }
            }

            int a = hull[segment];
            int b = hull[segment + 1];
            slope = SegmentSlope(a, b);
            supportA = sampleS[a];
            supportB = sampleS[b];
            int anchor = a;

            // Center of mass right over a vertex: any slope between the two adjacent segments is stable.
            int vertex = Mathf.Abs(sampleS[b]) < epsilon ? segment + 1 : Mathf.Abs(sampleS[a]) < epsilon ? segment : -1;
            if (vertex > 0 && vertex < hull.Count - 1)
            {
                float left = SegmentSlope(hull[vertex - 1], hull[vertex]);
                float right = SegmentSlope(hull[vertex], hull[vertex + 1]);
                slope = Mathf.Clamp(0f, right, left);
                anchor = hull[vertex];
                supportA = supportB = sampleS[anchor];
                if (slope >= left - epsilon) supportA = sampleS[hull[vertex - 1]];
                if (slope <= right + epsilon) supportB = sampleS[hull[vertex + 1]];
            }

            centerY = sampleY[anchor] - slope * sampleS[anchor];
        }

        private static float SegmentSlope(int a, int b)
        {
            float ds = sampleS[b] - sampleS[a];
            return ds > 1e-6f ? (sampleY[b] - sampleY[a]) / ds : 0f;
        }

        private static float Cross(int o, int a, int b)
        {
            return (sampleS[a] - sampleS[o]) * (sampleY[b] - sampleY[o]) - (sampleY[a] - sampleY[o]) * (sampleS[b] - sampleS[o]);
        }

        private static Vector3 SupportPoint(Vector3 center, Vector3 flat, float s, float centerY, float slope)
        {
            Vector3 p = center + flat * s;
            p.y = centerY + slope * s;
            return p;
        }

        /// <summary>Longest axis (0 = X, 1 = Y, 2 = Z) of the object-space bounds, after scale.</summary>
        private static bool TryGetLongAxis(Vector3 worldScale, Bounds bounds, out int axis)
        {
            axis = 0;
            float best = 0f;
            for (int i = 0; i < 3; i++)
            {
                float length = bounds.extents[i] * Mathf.Abs(worldScale[i]);
                if (length > best)
                {
                    best = length;
                    axis = i;
                }
            }
            return best > 1e-4f;
        }

        /// <summary>
        /// Smallest rotation that lays the long axis horizontal (keeping its heading), then rolls around it so the
        /// local axis closest to world up points straight up. A standing object tips over towards its next axis.
        /// </summary>
        private static Quaternion LayFlat(Quaternion rotation, int axis)
        {
            Vector3 along = rotation * AxisVector(axis);
            Vector3 flat = Vector3.ProjectOnPlane(along, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.ProjectOnPlane(rotation * AxisVector((axis + 1) % 3), Vector3.up);
            if (flat.sqrMagnitude < 1e-8f) flat = Vector3.forward;

            rotation = Quaternion.FromToRotation(along, flat.normalized) * rotation;
            return PlacementMath.Align(rotation, PlacementMath.GetLocalUpAxis(rotation), Vector3.up);
        }

        /// <summary>
        /// <paramref name="baseLocal"/> is the bottom center of the bounds, <paramref name="halfLocal"/> runs from it to
        /// one end of the long axis. Span always rests on the bounds bottom (ignoring Anchor), so the object's thickness
        /// sits above the surface whatever its pivot (a center pivot would otherwise sink it halfway).
        /// </summary>
        private static void GetSpan(int axis, Vector3 localUp, Bounds bounds, out Vector3 baseLocal, out Vector3 halfLocal)
        {
            int up = localUp.x != 0f ? 0 : localUp.y != 0f ? 1 : 2;
            halfLocal = Vector3.zero;
            halfLocal[axis] = bounds.extents[axis];
            baseLocal = bounds.center;
            baseLocal[up] = bounds.center[up] - localUp[up] * bounds.extents[up];
        }

        private static Vector3 AxisVector(int axis)
        {
            return axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward;
        }

        private static void AddCandidate(GameObject go)
        {
            if (go != null && !candidates.Contains(go)) candidates.Add(go);
        }

        /// <summary>
        /// Casts down at the point's horizontal position from <paramref name="reach"/> above the reference height,
        /// accepting hits up to <paramref name="reach"/> below it. A miss leaves the point at the reference height.
        /// </summary>
        private static bool Probe(Vector3 at, float referenceY, float reach, GameObject[] ignore, out Vector3 contact)
        {
            contact = new Vector3(at.x, referenceY, at.z);
            var ray = new Ray(new Vector3(at.x, referenceY + reach, at.z), Vector3.down);
            float maxDistance = reach * 2f;
            float best = float.MaxValue;

            foreach (var candidate in candidates)
            {
                if (candidate == null || !SurfaceRaycaster.TryHitRay(candidate, ray, out Vector3 p)) continue;
                float distance = ray.origin.y - p.y;
                if (distance >= 0f && distance <= maxDistance && distance < best)
                {
                    best = distance;
                    contact = p;
                }
            }

            if (SurfaceRaycaster.TryPhysicsRaycast(ray, ignore, out RaycastHit hit) && hit.distance <= maxDistance && hit.distance < best)
            {
                best = hit.distance;
                contact = hit.point;
            }

            return best < float.MaxValue;
        }
    }
}
