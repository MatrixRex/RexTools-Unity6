using System;
using RexTools.Editor.Core;

namespace RexTools.PrefabPlacer.Editor
{
    public enum SnapMode
    {
        Off,
        SurfaceNormal,
        Upright,
        /// <summary>No surface snapping: move on the horizontal plane at the object's previous Y. Hold Shift while grabbing to use it from any mode.</summary>
        YPlane,
        /// <summary>Rest the two ends of the object's long axis (from its object-space bounds) on the surface, pitching it along slopes and steps.</summary>
        Span
    }

    public enum GrabMode
    {
        /// <summary>The object snaps to the surface under the cursor.</summary>
        Cursor,
        /// <summary>The object keeps its screen offset from the cursor; the surface is sampled at that offset.</summary>
        Offset
    }

    public enum PlacementAnchor
    {
        Pivot,
        BoundsBottom
    }

    /// <summary>
    /// Persistent per-project settings for the Prefab Placer, stored through RexProjectPrefs.
    /// </summary>
    public static class PrefabPlacerSettings
    {
        private const string Tool = "PrefabPlacer";

        public static event Action Changed;

        private static bool loaded;
        private static bool enabled;
        private static SnapMode snapMode = SnapMode.Upright;
        private static PlacementAnchor anchor = PlacementAnchor.Pivot;
        private static float surfaceOffset;
        private static float rotateStep = 15f;
        private static float scaleStep = 0.1f;
        private static bool rotateWorldY;
        private static GrabMode grabMode = GrabMode.Cursor;
        private static bool grabKeepRotation;
        private static bool grabRandomRotate;

        private static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;

            enabled = RexProjectPrefs.GetBool(Tool, "Enabled", false);
            snapMode = (SnapMode)RexProjectPrefs.GetInt(Tool, "SnapMode", (int)SnapMode.Upright);
            anchor = (PlacementAnchor)RexProjectPrefs.GetInt(Tool, "Anchor", (int)PlacementAnchor.Pivot);
            surfaceOffset = RexProjectPrefs.GetFloat(Tool, "SurfaceOffset", 0f);
            rotateStep = RexProjectPrefs.GetFloat(Tool, "RotateStep", 15f);
            scaleStep = RexProjectPrefs.GetFloat(Tool, "ScaleStep", 0.1f);
            rotateWorldY = RexProjectPrefs.GetBool(Tool, "RotateWorldY", false);
            grabMode = (GrabMode)RexProjectPrefs.GetInt(Tool, "GrabMode", (int)GrabMode.Cursor);
            grabKeepRotation = RexProjectPrefs.GetBool(Tool, "GrabKeepRotation", false);
            grabRandomRotate = RexProjectPrefs.GetBool(Tool, "GrabRandomRotate", false);
        }

        public static bool Enabled
        {
            get { EnsureLoaded(); return enabled; }
            set
            {
                EnsureLoaded();
                if (enabled == value) return;
                enabled = value;
                RexProjectPrefs.SetBool(Tool, "Enabled", value);
                Changed?.Invoke();
            }
        }

        public static SnapMode SnapMode
        {
            get { EnsureLoaded(); return snapMode; }
            set
            {
                EnsureLoaded();
                if (snapMode == value) return;
                snapMode = value;
                RexProjectPrefs.SetInt(Tool, "SnapMode", (int)value);
                Changed?.Invoke();
            }
        }

        public static PlacementAnchor Anchor
        {
            get { EnsureLoaded(); return anchor; }
            set
            {
                EnsureLoaded();
                if (anchor == value) return;
                anchor = value;
                RexProjectPrefs.SetInt(Tool, "Anchor", (int)value);
                Changed?.Invoke();
            }
        }

        public static float SurfaceOffset
        {
            get { EnsureLoaded(); return surfaceOffset; }
            set
            {
                EnsureLoaded();
                if (Math.Abs(surfaceOffset - value) < 1e-6f) return;
                surfaceOffset = value;
                RexProjectPrefs.SetFloat(Tool, "SurfaceOffset", value);
                Changed?.Invoke();
            }
        }

        public static float RotateStep
        {
            get { EnsureLoaded(); return rotateStep; }
            set
            {
                EnsureLoaded();
                value = Math.Max(0.01f, value);
                if (Math.Abs(rotateStep - value) < 1e-6f) return;
                rotateStep = value;
                RexProjectPrefs.SetFloat(Tool, "RotateStep", value);
                Changed?.Invoke();
            }
        }

        public static float ScaleStep
        {
            get { EnsureLoaded(); return scaleStep; }
            set
            {
                EnsureLoaded();
                value = Math.Max(0.001f, value);
                if (Math.Abs(scaleStep - value) < 1e-6f) return;
                scaleStep = value;
                RexProjectPrefs.SetFloat(Tool, "ScaleStep", value);
                Changed?.Invoke();
            }
        }

        public static GrabMode GrabMode
        {
            get { EnsureLoaded(); return grabMode; }
            set
            {
                EnsureLoaded();
                if (grabMode == value) return;
                grabMode = value;
                RexProjectPrefs.SetInt(Tool, "GrabMode", (int)value);
                Changed?.Invoke();
            }
        }

        /// <summary>
        /// When on, Grab (G) keeps the object's existing rotation: surface alignment is applied on top of it
        /// instead of re-aligning the object's up axis (which would reset any tilt).
        /// </summary>
        public static bool GrabKeepRotation
        {
            get { EnsureLoaded(); return grabKeepRotation; }
            set
            {
                EnsureLoaded();
                if (grabKeepRotation == value) return;
                grabKeepRotation = value;
                RexProjectPrefs.SetBool(Tool, "GrabKeepRotation", value);
                Changed?.Invoke();
            }
        }

        /// <summary>
        /// When on, each Grab (G) and each placement gives the object a random spin, using the rotate options:
        /// around world up when <see cref="RotateWorldY"/> is on, otherwise around the object's own up axis,
        /// in multiples of <see cref="RotateStep"/>.
        /// </summary>
        public static bool RandomRotate
        {
            get { EnsureLoaded(); return grabRandomRotate; }
            set
            {
                EnsureLoaded();
                if (grabRandomRotate == value) return;
                grabRandomRotate = value;
                RexProjectPrefs.SetBool(Tool, "GrabRandomRotate", value);
                Changed?.Invoke();
            }
        }

        /// <summary>When on, Rotate (R) spins around the world up axis by default instead of the view axis.</summary>
        public static bool RotateWorldY
        {
            get { EnsureLoaded(); return rotateWorldY; }
            set
            {
                EnsureLoaded();
                if (rotateWorldY == value) return;
                rotateWorldY = value;
                RexProjectPrefs.SetBool(Tool, "RotateWorldY", value);
                Changed?.Invoke();
            }
        }
    }
}
