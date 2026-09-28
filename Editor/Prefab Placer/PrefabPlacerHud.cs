using UnityEditor;
using UnityEngine.UIElements;

namespace RexTools.PrefabPlacer.Editor
{
    /// <summary>
    /// Status pill shown at the bottom of the Scene View while placing or transforming (UI Toolkit).
    /// </summary>
    internal static class PrefabPlacerHud
    {
        private const string HudName = "rex-prefab-placer-hud";

        public static void Set(SceneView view, string text)
        {
            if (view == null) return;

            VisualElement root = view.rootVisualElement;
            VisualElement hud = root.Q<VisualElement>(HudName);

            if (string.IsNullOrEmpty(text))
            {
                if (hud != null) hud.style.display = DisplayStyle.None;
                return;
            }

            if (hud == null)
            {
                hud = new VisualElement { name = HudName, pickingMode = PickingMode.Ignore };
                hud.AddToClassList("rex-placer-hud");

                var sheet = PrefabPlacerOverlay.LoadAsset<StyleSheet>(PrefabPlacerOverlay.StyleSheetPaths);
                if (sheet != null) hud.styleSheets.Add(sheet);

                var label = new Label { pickingMode = PickingMode.Ignore };
                label.AddToClassList("rex-placer-hud__label");
                hud.Add(label);
                root.Add(hud);
            }

            hud.style.display = DisplayStyle.Flex;
            var hudLabel = hud.Q<Label>();
            if (hudLabel.text != text) hudLabel.text = text;
        }
    }
}
