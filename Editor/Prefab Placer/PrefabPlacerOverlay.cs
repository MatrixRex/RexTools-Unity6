using System;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEngine;
using UnityEngine.UIElements;

namespace RexTools.PrefabPlacer.Editor
{
    /// <summary>
    /// Scene View overlay holding the Prefab Placer settings as a minimal vertical icon toolbar.
    /// Details live in tooltips.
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

        private const string ActiveClass = "rex-placer-btn--active";
        private const string ValuesOpenClass = "rex-placer-values--open";

        private static readonly SnapMode[] SnapModes = (SnapMode[])Enum.GetValues(typeof(SnapMode));

        private Button enabledBtn, snapBtn, anchorBtn, grabModeBtn, keepRotationBtn, randomRotateBtn, worldYBtn, valuesBtn, helpBtn;
        private VisualElement valuesPanel;
        private FloatField offsetField;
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
            enabledBtn = SetupButton(root, "enabled-btn", () => PrefabPlacerSettings.Enabled = !PrefabPlacerSettings.Enabled);
            snapBtn = SetupButton(root, "snap-btn", () =>
            {
                int next = (Array.IndexOf(SnapModes, PrefabPlacerSettings.SnapMode) + 1) % SnapModes.Length;
                PrefabPlacerSettings.SnapMode = SnapModes[next];
            });
            anchorBtn = SetupButton(root, "anchor-btn", () =>
                PrefabPlacerSettings.Anchor = PrefabPlacerSettings.Anchor == PlacementAnchor.Pivot ? PlacementAnchor.BoundsBottom : PlacementAnchor.Pivot);
            grabModeBtn = SetupButton(root, "grab-mode-btn", () =>
                PrefabPlacerSettings.GrabMode = PrefabPlacerSettings.GrabMode == GrabMode.Cursor ? GrabMode.Offset : GrabMode.Cursor);
            keepRotationBtn = SetupButton(root, "keep-rotation-btn", () => PrefabPlacerSettings.GrabKeepRotation = !PrefabPlacerSettings.GrabKeepRotation);
            randomRotateBtn = SetupButton(root, "random-rotate-btn", () => PrefabPlacerSettings.RandomRotate = !PrefabPlacerSettings.RandomRotate);
            worldYBtn = SetupButton(root, "world-y-btn", () => PrefabPlacerSettings.RotateWorldY = !PrefabPlacerSettings.RotateWorldY);

            valuesPanel = root.Q("values-panel");
            valuesBtn = SetupButton(root, "values-btn", () =>
            {
                valuesPanel?.ToggleInClassList(ValuesOpenClass);
                Refresh();
            });
            if (valuesBtn != null) valuesBtn.text = "Val";
            if (valuesBtn != null) valuesBtn.tooltip = "Values: show / hide Surface Offset, Rotate Step and Scale Step.";

            helpBtn = SetupButton(root, "help-btn", null);
            if (helpBtn != null) helpBtn.text = "?";
            if (helpBtn != null)
            {
                helpBtn.tooltip =
                    "Keys\n" +
                    "Hold Ctrl: preview selected prefab (Project or Scene)\n" +
                    "Ctrl + LMB: place  |  Ctrl + RMB: delete hovered prefab\n" +
                    "G / R / S: grab, rotate, scale selection\n" +
                    "X / Y / Z: constrain axis  |  Ctrl: step  |  Shift (grab): Y plane\n" +
                    "LMB / Enter: confirm  |  RMB / Esc: cancel";
            }

            offsetField = root.Q<FloatField>("offset-field");
            offsetField?.RegisterValueChangedCallback(e => PrefabPlacerSettings.SurfaceOffset = e.newValue);

            rotateStepField = root.Q<FloatField>("rotate-step-field");
            rotateStepField?.RegisterValueChangedCallback(e => PrefabPlacerSettings.RotateStep = e.newValue);

            scaleStepField = root.Q<FloatField>("scale-step-field");
            scaleStepField?.RegisterValueChangedCallback(e => PrefabPlacerSettings.ScaleStep = e.newValue);
        }

        private static Button SetupButton(VisualElement root, string name, Action onClick)
        {
            var button = root.Q<Button>(name);
            if (button != null && onClick != null) button.clicked += onClick;
            return button;
        }

        private static void Apply(Button button, bool active, string text, string tooltip)
        {
            if (button == null) return;
            button.text = text;
            button.tooltip = tooltip;
            button.EnableInClassList(ActiveClass, active);
        }

        private static readonly string[] SnapLabels = { "0:Off", "1:Nrm", "2:Up", "3:YPl", "4:Spn" };

        private static string OptionLine(bool current, int number, string text)
        {
            return (current ? "> " : "   ") + number + ". " + text + "\n";
        }

        private void Refresh()
        {
            Apply(enabledBtn, PrefabPlacerSettings.Enabled, "On",
                "Enabled: Ctrl place mode and the G / R / S transform keys in the Scene View. When off, Unity's default shortcuts and clicks apply.");

            var snap = PrefabPlacerSettings.SnapMode;
            Apply(snapBtn, snap != SnapMode.Off, SnapLabels[(int)snap],
                "Snap Mode (click to cycle)\n" +
                OptionLine(snap == SnapMode.Off, 0, "Off: ignore surfaces (move on a plane).") +
                OptionLine(snap == SnapMode.SurfaceNormal, 1, "Surface Normal: sit on the surface and tilt to its normal.") +
                OptionLine(snap == SnapMode.Upright, 2, "Upright: sit on the surface and stay upright.") +
                OptionLine(snap == SnapMode.YPlane, 3, "Y Plane: no surface snapping, grab slides on the horizontal plane at the object's previous Y.") +
                OptionLine(snap == SnapMode.Span, 4, "Span: rest both ends of the object's long axis on the surface and tilt along it (logs, planks, fences over uneven ground).") +
                "Hold Shift while grabbing to use Y Plane from any mode.");

            bool bounds = PrefabPlacerSettings.Anchor == PlacementAnchor.BoundsBottom;
            Apply(anchorBtn, bounds, bounds ? "2:Btm" : "1:Piv",
                "Anchor (click to toggle)\n" +
                OptionLine(!bounds, 1, "Pivot: the object's pivot touches the surface.") +
                OptionLine(bounds, 2, "Bounds Bottom: the bottom of the mesh bounds touches the surface.").TrimEnd('\n'));

            bool offsetGrab = PrefabPlacerSettings.GrabMode == GrabMode.Offset;
            Apply(grabModeBtn, offsetGrab, offsetGrab ? "2:Ofs" : "1:Cur",
                "Grab Mode (click to toggle)\n" +
                OptionLine(!offsetGrab, 1, "Cursor: the object snaps to the surface under the cursor.") +
                OptionLine(offsetGrab, 2, "Offset: the object keeps its offset from the cursor and snaps to the surface under its own screen position.").TrimEnd('\n'));

            Apply(keepRotationBtn, PrefabPlacerSettings.GrabKeepRotation, "Keep",
                "Keep Rotation: Grab (G) keeps the object's existing rotation and applies surface alignment on top of it, instead of re-aligning (resetting) its up axis.");

            Apply(randomRotateBtn, PrefabPlacerSettings.RandomRotate, "Rnd",
                "Random Rotate: give each grabbed (G) and placed (Ctrl + LMB) object a random spin, in multiples of Rotate Step. Spins around world up when World Y is on, otherwise around the object's own up axis.");

            Apply(worldYBtn, PrefabPlacerSettings.RotateWorldY, "WY",
                "World Y: off = Rotate (R) spins around the view axis; on = it spins around the world up (Y) axis. X / Y / Z still override.");

            valuesBtn?.EnableInClassList(ActiveClass, valuesPanel != null && valuesPanel.ClassListContains(ValuesOpenClass));

            offsetField?.SetValueWithoutNotify(PrefabPlacerSettings.SurfaceOffset);
            rotateStepField?.SetValueWithoutNotify(PrefabPlacerSettings.RotateStep);
            scaleStepField?.SetValueWithoutNotify(PrefabPlacerSettings.ScaleStep);
        }

        internal static T LoadAsset<T>(params string[] paths) where T : UnityEngine.Object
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
