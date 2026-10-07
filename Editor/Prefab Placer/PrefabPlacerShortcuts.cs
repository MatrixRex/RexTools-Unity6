using UnityEditor;
using UnityEditor.ShortcutManagement;
using UnityEngine;

namespace RexTools.PrefabPlacer.Editor
{
    /// <summary>Active when the Prefab Placer is enabled, a Scene View is focused and scene objects are selected.</summary>
    internal class PrefabPlacerIdleContext : IShortcutContext
    {
        public bool active => PrefabPlacer.CanStartModal();
    }

    /// <summary>Active when the Prefab Placer is enabled and a Scene View is focused.</summary>
    internal class PrefabPlacerSceneContext : IShortcutContext
    {
        public bool active => PrefabPlacerSettings.Enabled && !PrefabPlacer.IsModalActive && UnityEditor.EditorWindow.focusedWindow is SceneView;
    }

    /// <summary>Active while a G / R / S operation is running (axis keys).</summary>
    internal class PrefabPlacerModalContext : IShortcutContext
    {
        public bool active => PrefabPlacer.IsModalActive;
    }

    /// <summary>
    /// Blender-style shortcuts. Custom contexts take priority over Unity's global bindings (e.g. R = Scale tool),
    /// but only while the tool is enabled. All keys can be rebound in Edit > Shortcuts > Rex Tools.
    /// </summary>
    [InitializeOnLoad]
    internal static class PrefabPlacerShortcuts
    {
        private static readonly PrefabPlacerIdleContext IdleContext = new PrefabPlacerIdleContext();
        private static readonly PrefabPlacerModalContext ModalContext = new PrefabPlacerModalContext();
        private static readonly PrefabPlacerSceneContext SceneContext = new PrefabPlacerSceneContext();

        static PrefabPlacerShortcuts()
        {
            ShortcutManager.RegisterContext(IdleContext);
            ShortcutManager.RegisterContext(ModalContext);
            ShortcutManager.RegisterContext(SceneContext);
            AssemblyReloadEvents.beforeAssemblyReload += () =>
            {
                ShortcutManager.UnregisterContext(IdleContext);
                ShortcutManager.UnregisterContext(ModalContext);
                ShortcutManager.UnregisterContext(SceneContext);
            };
        }

        [Shortcut("Rex Tools/Prefab Placer/Grab", typeof(PrefabPlacerIdleContext), KeyCode.G)]
        private static void Grab() => PrefabPlacer.BeginModal(ModalOp.Grab);

        [Shortcut("Rex Tools/Prefab Placer/Rotate", typeof(PrefabPlacerIdleContext), KeyCode.R)]
        private static void Rotate() => PrefabPlacer.BeginModal(ModalOp.Rotate);

        [Shortcut("Rex Tools/Prefab Placer/Scale", typeof(PrefabPlacerIdleContext), KeyCode.S)]
        private static void Scale() => PrefabPlacer.BeginModal(ModalOp.Scale);

        [Shortcut("Rex Tools/Prefab Placer/Constrain X", typeof(PrefabPlacerModalContext), KeyCode.X)]
        private static void AxisX() => PrefabPlacer.ToggleModalAxis(ModalAxis.X);

        [Shortcut("Rex Tools/Prefab Placer/Constrain Y", typeof(PrefabPlacerModalContext), KeyCode.Y)]
        private static void AxisY() => PrefabPlacer.ToggleModalAxis(ModalAxis.Y);

        [Shortcut("Rex Tools/Prefab Placer/Constrain Z", typeof(PrefabPlacerModalContext), KeyCode.Z)]
        private static void AxisZ() => PrefabPlacer.ToggleModalAxis(ModalAxis.Z);

        [Shortcut("Rex Tools/Prefab Placer/Cycle Snap Mode", typeof(PrefabPlacerSceneContext), KeyCode.C)]
        private static void CycleSnap() => PrefabPlacer.CycleSnapMode();

        [Shortcut("Rex Tools/Prefab Placer/Toggle Enabled")]
        private static void ToggleEnabled() => PrefabPlacerSettings.Enabled = !PrefabPlacerSettings.Enabled;
    }
}
