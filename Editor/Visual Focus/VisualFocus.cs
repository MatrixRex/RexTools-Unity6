using System.Collections.Generic;
using RexTools.Editor.Core;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.ShortcutManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace RexTools.VisualFocus.Editor
{
    /// <summary>Persistent per-project settings for Visual Focus.</summary>
    internal static class VisualFocusSettings
    {
        private const string Tool = "VisualFocus";

        public const float MinFill = 0.1f;
        public const float MaxFill = 1f;
        public const float DefaultFill = 0.7f;

        public static bool Enabled
        {
            get => RexProjectPrefs.GetBool(Tool, "Enabled", true);
            set => RexProjectPrefs.SetBool(Tool, "Enabled", value);
        }

        /// <summary>Fraction of the Scene View the framed visuals cover along their limiting axis.</summary>
        public static float Fill
        {
            get => Mathf.Clamp(RexProjectPrefs.GetFloat(Tool, "Fill", DefaultFill), MinFill, MaxFill);
            set => RexProjectPrefs.SetFloat(Tool, "Fill", Mathf.Clamp(value, MinFill, MaxFill));
        }
    }

    /// <summary>
    /// Frames the Scene View on what the selection actually renders (the whole hierarchy under it), instead of
    /// Unity's default Frame Selected. UI is ignored. Falls back to the default when nothing visible is found.
    /// </summary>
    internal static class VisualFocus
    {
        private const float MinExtent = 0.01f;

        private static readonly List<Vector3> Points = new List<Vector3>();

        public static void FrameSelection(SceneView view)
        {
            if (view == null) return;

            // Sub-object editing (splines, ProBuilder, ...) has its own framing: leave it to Unity.
            if (ToolManager.activeContextType != typeof(GameObjectToolContext) || !TryFrame(view))
                view.FrameSelected();
        }

        private static bool TryFrame(SceneView view)
        {
            Camera camera = view.camera;
            if (camera == null || view.size <= 0f) return false;

            CollectPoints();
            if (Points.Count == 0) return false;

            var bounds = new Bounds(Points[0], Vector3.zero);
            foreach (Vector3 point in Points) bounds.Encapsulate(point);

            // The view rotation is kept; the visuals are measured in camera space around their center.
            Vector3 center = bounds.center;
            Quaternion toCamera = Quaternion.Inverse(view.rotation);
            float fill = VisualFocusSettings.Fill;
            float aspect = Mathf.Max(camera.aspect, 0.01f);
            float size;

            if (view.orthographic)
            {
                float halfHeight = MinExtent;
                foreach (Vector3 point in Points)
                {
                    Vector3 p = toCamera * (point - center);
                    halfHeight = Mathf.Max(halfHeight, Mathf.Abs(p.y) / fill, Mathf.Abs(p.x) / (aspect * fill));
                }

                float orthoPerSize = camera.orthographic ? camera.orthographicSize / view.size : 1f;
                size = halfHeight / Mathf.Max(orthoPerSize, 0.0001f);
            }
            else
            {
                float tanY = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * fill;
                float tanX = tanY * aspect;

                // Smallest pivot distance at which every point (including its own depth) stays inside the fill area.
                float distance = MinExtent;
                foreach (Vector3 point in Points)
                {
                    Vector3 p = toCamera * (point - center);
                    distance = Mathf.Max(distance, Mathf.Abs(p.x) / tanX - p.z, Mathf.Abs(p.y) / tanY - p.z);
                }

                float distancePerSize = view.cameraDistance / view.size;
                size = distance / Mathf.Max(distancePerSize, 0.0001f);
            }

            view.LookAt(center, view.rotation, size, view.orthographic, false);
            return true;
        }

        /// <summary>World-space corners of everything visible under the selected scene objects.</summary>
        private static void CollectPoints()
        {
            Points.Clear();

            foreach (GameObject root in Selection.gameObjects)
            {
                if (root == null || EditorUtility.IsPersistent(root)) continue;

                foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(false))
                {
                    if (renderer.enabled && !renderer.forceRenderingOff && IsShown(renderer))
                        AddRenderer(renderer);
                }

                foreach (Terrain terrain in root.GetComponentsInChildren<Terrain>(false))
                {
                    if (terrain.enabled && terrain.terrainData != null && IsShown(terrain))
                    {
                        Bounds local = terrain.terrainData.bounds;
                        AddCorners(local, Matrix4x4.Translate(terrain.transform.position));
                    }
                }
            }
        }

        private static bool IsShown(Component component)
        {
            GameObject go = component.gameObject;
            return (Tools.visibleLayers & (1 << go.layer)) != 0
                && !SceneVisibilityManager.instance.IsHidden(go)
                && go.GetComponentInParent<Canvas>() == null; // UI is ignored
        }

        private static void AddRenderer(Renderer renderer)
        {
            // Local bounds corners give a tighter fit than the world AABB for rotated objects.
            switch (renderer)
            {
                case MeshRenderer _ when renderer.TryGetComponent(out MeshFilter filter):
                    if (filter.sharedMesh != null && filter.sharedMesh.vertexCount > 0)
                        AddCorners(filter.sharedMesh.bounds, renderer.localToWorldMatrix);
                    break;
                case SkinnedMeshRenderer skinned:
                    if (skinned.sharedMesh != null)
                    {
                        Transform space = skinned.rootBone != null ? skinned.rootBone : skinned.transform;
                        AddCorners(skinned.localBounds, space.localToWorldMatrix);
                    }
                    break;
                case SpriteRenderer sprite:
                    if (sprite.sprite != null)
                        AddCorners(sprite.localBounds, sprite.localToWorldMatrix);
                    break;
                default:
                    // Particles, lines, trails, tilemaps, ...: an idle one has empty bounds, which must not count.
                    Bounds world = renderer.bounds;
                    if (world.size != Vector3.zero)
                        AddCorners(world, Matrix4x4.identity);
                    break;
            }
        }

        private static void AddCorners(Bounds bounds, Matrix4x4 matrix)
        {
            Vector3 min = bounds.min;
            Vector3 max = bounds.max;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3(
                    (i & 1) == 0 ? min.x : max.x,
                    (i & 2) == 0 ? min.y : max.y,
                    (i & 4) == 0 ? min.z : max.z);
                Points.Add(matrix.MultiplyPoint3x4(corner));
            }
        }
    }

    /// <summary>Active when Visual Focus is enabled and a Scene View or Hierarchy window is focused.</summary>
    internal class VisualFocusContext : IShortcutContext
    {
        public bool active
        {
            get
            {
                EditorWindow window = EditorWindow.focusedWindow;
                if (window == null) return false;
                bool supported = window is SceneView || window.GetType().Name.EndsWith("HierarchyWindow");
                return supported && VisualFocusSettings.Enabled;
            }
        }
    }

    /// <summary>
    /// Takes over F through a custom shortcut context, which wins over Unity's global Frame Selected binding.
    /// Rebindable in Edit > Shortcuts > Rex Tools.
    /// </summary>
    [InitializeOnLoad]
    internal static class VisualFocusShortcuts
    {
        private static readonly VisualFocusContext Context = new VisualFocusContext();

        static VisualFocusShortcuts()
        {
            ShortcutManager.RegisterContext(Context);
            AssemblyReloadEvents.beforeAssemblyReload += () => ShortcutManager.UnregisterContext(Context);
        }

        [Shortcut("Rex Tools/Visual Focus/Frame Visuals", typeof(VisualFocusContext), KeyCode.F)]
        private static void Frame()
        {
            SceneView view = EditorWindow.focusedWindow as SceneView;
            VisualFocus.FrameSelection(view != null ? view : SceneView.lastActiveSceneView);
        }
    }

    /// <summary>Preferences > Rex Tools > Visual Focus.</summary>
    internal static class VisualFocusPreferences
    {
        private const string SettingsPath = "Preferences/Rex Tools/Visual Focus";
        private const string StylePath = "Packages/com.matrixrex.rextools/Editor/RexToolsStyles.uss";

        [MenuItem("Tools/Rex Tools/Visual Focus", false, 165)]
        private static void Open() => SettingsService.OpenUserPreferences(SettingsPath);

        [SettingsProvider]
        private static SettingsProvider Create()
        {
            return new SettingsProvider(SettingsPath, SettingsScope.User)
            {
                activateHandler = (_, root) => BuildUI(root),
                keywords = new HashSet<string> { "rex", "focus", "frame", "zoom", "fill" }
            };
        }

        private static void BuildUI(VisualElement root)
        {
            var style = AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
            if (style != null) root.styleSheets.Add(style);

            var content = new VisualElement();
            content.AddToClassList("rex-root-padding");
            root.Add(content);

            content.Add(new RexHeader("Visual Focus"));

            var box = new VisualElement();
            box.AddToClassList("rex-box");
            content.Add(box);

            var enabled = new Toggle("Enabled")
            {
                value = VisualFocusSettings.Enabled,
                tooltip = "Replace Unity's Frame Selected (F) in the Scene View and Hierarchy."
            };
            enabled.AddToClassList("rex-form-toggle");
            enabled.RegisterValueChangedCallback(e => VisualFocusSettings.Enabled = e.newValue);
            box.Add(enabled);

            var fill = new Slider("Fill", VisualFocusSettings.MinFill, VisualFocusSettings.MaxFill)
            {
                value = VisualFocusSettings.Fill,
                showInputField = true,
                tooltip = "How much of the Scene View the framed visuals cover. 0.7 = 70%."
            };
            fill.AddToClassList("rex-form-field");
            fill.RegisterValueChangedCallback(e => VisualFocusSettings.Fill = e.newValue);
            box.Add(fill);

            var reset = new Button(() =>
            {
                fill.value = VisualFocusSettings.DefaultFill;
            })
            {
                text = "Reset Fill"
            };
            box.Add(reset);
        }
    }
}
