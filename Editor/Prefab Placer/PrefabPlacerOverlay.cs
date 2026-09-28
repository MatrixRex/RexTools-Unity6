using UnityEditor;
using UnityEditor.Overlays;
using UnityEngine;
using UnityEngine.UIElements;

namespace RexTools.PrefabPlacer.Editor
{
    /// <summary>
    /// Scene View overlay holding the Prefab Placer settings.
    /// </summary>
    [Overlay(typeof(SceneView), OverlayId, "Prefab Placer")]
    public class PrefabPlacerOverlay : Overlay
    {
        public const string OverlayId = "rextools-prefab-placer";

        internal static readonly string[] StyleSheetPaths =
        {
            "Packages/com.matrixrex.rextools/Editor/Prefab Placer/PrefabPlacerOverlay.uss",
            "Assets/Editor/Prefab Placer/PrefabPlacerOverlay.uss"
        };

        private static readonly string[] CommonStyleSheetPaths =
        {
            "Packages/com.matrixrex.rextools/Editor/RexToolsStyles.uss",
            "Assets/Editor/RexToolsStyles.uss"
        };

        private static readonly string[] UxmlPaths =
        {
            "Packages/com.matrixrex.rextools/Editor/Prefab Placer/PrefabPlacerOverlay.uxml",
            "Assets/Editor/Prefab Placer/PrefabPlacerOverlay.uxml"
        };

        private Toggle enabledToggle;
        private EnumField snapField;
        private EnumField anchorField;
        private FloatField offsetField;
        private EnumField grabModeField;
        private Toggle grabKeepRotationToggle;
        private Toggle grabRandomRotateToggle;
        private Toggle rotateWorldYToggle;
        private FloatField rotateStepField;
        private FloatField scaleStepField;

        [MenuItem("Tools/Rex Tools/Prefab Placer", false, 160)]
        public static void ShowOverlay()
        {
            PrefabPlacerSettings.Enabled = true;

            SceneView view = SceneView.lastActiveSceneView;
            if (view == null) view = EditorWindow.GetWindow<SceneView>();

            if (view.TryGetOverlay(OverlayId, out Overlay overlay))
            {
                overlay.displayed = true;
                overlay.collapsed = false;
            }
            view.Focus();
        }

        public override VisualElement CreatePanelContent()
        {
            var root = new VisualElement();
            root.AddToClassList("rex-placer-overlay");

            var common = LoadAsset<StyleSheet>(CommonStyleSheetPaths);
            if (common != null) root.styleSheets.Add(common);
            var sheet = LoadAsset<StyleSheet>(StyleSheetPaths);
            if (sheet != null) root.styleSheets.Add(sheet);

            var uxml = LoadAsset<VisualTreeAsset>(UxmlPaths);
            if (uxml == null)
            {
                root.Add(new Label("Failed to load PrefabPlacerOverlay.uxml layout.") { style = { color = Color.red } });
                return root;
            }
            uxml.CloneTree(root);

            BindUI(root);

            root.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                PrefabPlacerSettings.Changed -= Refresh;
                PrefabPlacerSettings.Changed += Refresh;
                Refresh();
            });
            root.RegisterCallback<DetachFromPanelEvent>(_ => PrefabPlacerSettings.Changed -= Refresh);

            return root;
        }

        private void BindUI(VisualElement root)
        {
            enabledToggle = root.Q<Toggle>("enabled-toggle");
            enabledToggle?.RegisterValueChangedCallback(e => PrefabPlacerSettings.Enabled = e.newValue);

            snapField = root.Q<EnumField>("snap-field");
            if (snapField != null)
            {
                snapField.Init(PrefabPlacerSettings.SnapMode);
                snapField.RegisterValueChangedCallback(e => PrefabPlacerSettings.SnapMode = (SnapMode)e.newValue);
            }

            anchorField = root.Q<EnumField>("anchor-field");
            if (anchorField != null)
            {
                anchorField.Init(PrefabPlacerSettings.Anchor);
                anchorField.RegisterValueChangedCallback(e => PrefabPlacerSettings.Anchor = (PlacementAnchor)e.newValue);
            }

            offsetField = root.Q<FloatField>("offset-field");
            offsetField?.RegisterValueChangedCallback(e => PrefabPlacerSettings.SurfaceOffset = e.newValue);

            grabModeField = root.Q<EnumField>("grab-mode-field");
            if (grabModeField != null)
            {
                grabModeField.Init(PrefabPlacerSettings.GrabMode);
                grabModeField.RegisterValueChangedCallback(e => PrefabPlacerSettings.GrabMode = (GrabMode)e.newValue);
            }

            grabKeepRotationToggle = root.Q<Toggle>("grab-keep-rotation-toggle");
            grabKeepRotationToggle?.RegisterValueChangedCallback(e => PrefabPlacerSettings.GrabKeepRotation = e.newValue);

            grabRandomRotateToggle = root.Q<Toggle>("grab-random-rotate-toggle");
            grabRandomRotateToggle?.RegisterValueChangedCallback(e => PrefabPlacerSettings.RandomRotate = e.newValue);

            rotateWorldYToggle = root.Q<Toggle>("rotate-world-y-toggle");
            rotateWorldYToggle?.RegisterValueChangedCallback(e => PrefabPlacerSettings.RotateWorldY = e.newValue);

            rotateStepField = root.Q<FloatField>("rotate-step-field");
            rotateStepField?.RegisterValueChangedCallback(e => PrefabPlacerSettings.RotateStep = e.newValue);

            scaleStepField = root.Q<FloatField>("scale-step-field");
            scaleStepField?.RegisterValueChangedCallback(e => PrefabPlacerSettings.ScaleStep = e.newValue);
        }

        private void Refresh()
        {
            enabledToggle?.SetValueWithoutNotify(PrefabPlacerSettings.Enabled);
            snapField?.SetValueWithoutNotify(PrefabPlacerSettings.SnapMode);
            anchorField?.SetValueWithoutNotify(PrefabPlacerSettings.Anchor);
            offsetField?.SetValueWithoutNotify(PrefabPlacerSettings.SurfaceOffset);
            grabModeField?.SetValueWithoutNotify(PrefabPlacerSettings.GrabMode);
            grabKeepRotationToggle?.SetValueWithoutNotify(PrefabPlacerSettings.GrabKeepRotation);
            grabRandomRotateToggle?.SetValueWithoutNotify(PrefabPlacerSettings.RandomRotate);
            rotateWorldYToggle?.SetValueWithoutNotify(PrefabPlacerSettings.RotateWorldY);
            rotateStepField?.SetValueWithoutNotify(PrefabPlacerSettings.RotateStep);
            scaleStepField?.SetValueWithoutNotify(PrefabPlacerSettings.ScaleStep);
        }

        internal static T LoadAsset<T>(params string[] paths) where T : Object
        {
            foreach (var path in paths)
            {
                var asset = AssetDatabase.LoadAssetAtPath<T>(path);
                if (asset != null) return asset;
            }
            return null;
        }
    }
}
