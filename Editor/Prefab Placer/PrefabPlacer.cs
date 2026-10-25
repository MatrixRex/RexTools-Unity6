using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RexTools.PrefabPlacer.Editor
{
    /// <summary>
    /// Scene View controller for the Prefab Placer.
    /// - Hold Ctrl: preview the selected prefab (Project or Scene) at the cursor. LMB places, RMB deletes the hovered prefab instance.
    /// - G / R / S: Blender-style modal Grab / Rotate / Scale of the selected scene objects.
    /// Input is captured in <see cref="SceneView.beforeSceneGui"/> so it runs before Unity's selection and camera tools.
    /// </summary>
    [InitializeOnLoad]
    public static class PrefabPlacer
    {
        private class PlacementSource
        {
            public GameObject Asset;
            public GameObject SceneInstance;
            public Quaternion Rotation;
            public Vector3 LocalUp;
            public Vector3 Scale;
            public Vector3 WorldScale;
            public Transform Parent;
            public Scene Scene;

            public bool FromScene => SceneInstance != null;
        }

        private const string RefreshCommand = "RexPrefabPlacerRefresh";
        private static readonly int PlaceHash = "RexPrefabPlacerPlace".GetHashCode();
        private static readonly int ModalHash = "RexPrefabPlacerModal".GetHashCode();
        private static readonly Color PreviewColor = new Color(0.4f, 0.8f, 1f, 0.9f);
        private static readonly Color DeleteColor = new Color(1f, 0.3f, 0.3f, 1f);

        private static readonly ModalTransform modal = new ModalTransform();
        private static readonly PlacementPreview preview = new PlacementPreview();
        private static readonly PlacementSource source = new PlacementSource();

        private static SceneView activeView;
        private static SceneView pendingModalView;
        private static Vector2 lastMouse;
        private static bool lastControl;
        private static bool lastShift;

        private static bool swallowLeftUp;
        private static bool swallowRightUp;
        private static bool swallowContextClick;
        private static bool refreshQueued;

        private static bool placeActive;
        private static bool placeDirty = true;
        private static bool modalDirty;
        private static bool hasPose;
        private static Vector3 posePosition;
        private static Quaternion poseRotation = Quaternion.identity;
        private static Vector3 poseSurfacePoint;
        private static Vector3 poseUp = Vector3.up;
        private static bool hasSpan;
        private static SpanPose span;
        private static GameObject hoveredInstance;
        private static float? lastPlacedHeight;
        /// <summary>Random spin for the next placement (Random Rotate); rolled when place mode starts and after each placement.</summary>
        private static float placeSpinAngle;

        internal static bool IsModalActive => modal.IsActive;

        static PrefabPlacer()
        {
            SceneView.beforeSceneGui += OnBeforeSceneGui;
            SceneView.duringSceneGui += OnDuringSceneGui;
            Selection.selectionChanged += OnSelectionChanged;
            Undo.undoRedoPerformed += OnUndoRedo;
            EditorApplication.modifierKeysChanged += OnModifierKeysChanged;
            EditorApplication.projectChanged += preview.Invalidate;
            AssemblyReloadEvents.beforeAssemblyReload += () => modal.Cancel();
            PrefabPlacerSettings.Changed += OnSettingsChanged;
        }

        // ---------------- Public entry points (shortcuts / overlay) ----------------

        internal static bool CanStartModal()
        {
            return PrefabPlacerSettings.Enabled
                && !modal.IsActive
                && EditorWindow.focusedWindow is SceneView
                && ModalTransform.GetEditableSceneSelection().Length > 0;
        }

        internal static void BeginModal(ModalOp op)
        {
            if (!CanStartModal()) return;
            pendingModalView = EditorWindow.focusedWindow as SceneView;
            modal.Request(op);
            pendingModalView.Repaint();
        }

        internal static void CycleSnapMode()
        {
            int count = System.Enum.GetValues(typeof(SnapMode)).Length;
            SnapMode next = (SnapMode)(((int)PrefabPlacerSettings.SnapMode + 1) % count);
            PrefabPlacerSettings.SnapMode = next;

            if (EditorWindow.focusedWindow is SceneView view)
            {
                view.ShowNotification(new GUIContent($"Snap Mode: {next}"), 1.0);
                view.Repaint();
            }
        }

        internal static void ToggleModalAxis(ModalAxis axis)
        {
            if (!modal.IsActive) return;
            modal.ToggleAxis(axis);
            modalDirty = true;
            modal.View?.Repaint();
        }

        // ---------------- Event hooks ----------------

        private static void OnSettingsChanged()
        {
            if (!PrefabPlacerSettings.Enabled)
            {
                modal.Cancel();
                modal.Abort();
                placeActive = false;
            }
            placeDirty = true;
            SceneView.RepaintAll();
        }

        private static void OnSelectionChanged()
        {
            if (modal.IsActive) modal.Cancel();
            placeDirty = true;
            SceneView.RepaintAll();
        }

        private static void OnUndoRedo()
        {
            modal.Abort();
            placeDirty = true;
        }

        private static void OnModifierKeysChanged()
        {
            placeDirty = true;
            modalDirty = true;
            SceneView.RepaintAll();
        }

        private static void OnBeforeSceneGui(SceneView view)
        {
            if (!PrefabPlacerSettings.Enabled) return;

            Event e = Event.current;

            // Our own refresh command carries no modifiers or mouse data; it is handled in duringSceneGui only.
            if (e.type == EventType.ExecuteCommand && e.commandName == RefreshCommand) return;

            if (!view.wantsMouseMove) view.wantsMouseMove = true;
            lastControl = e.control;
            lastShift = e.shift;

            if (e.isMouse)
            {
                lastMouse = e.mousePosition;
                activeView = view;
            }

            if (ConsumeSwallowedEvent(e)) return;

            if (modal.HasPending && view == pendingModalView)
            {
                pendingModalView = null;
                if (modal.TryBegin(view, lastMouse))
                {
                    modalDirty = true;
                    placeActive = false;
                    view.Repaint();
                }
            }

            if (modal.IsActive)
            {
                if (view == modal.View) HandleModalInput(view, e);
                return;
            }

            HandlePlaceInput(view, e);
        }

        private static void OnDuringSceneGui(SceneView view)
        {
            if (!PrefabPlacerSettings.Enabled)
            {
                PrefabPlacerHud.Set(view, null);
                return;
            }

            Event e = Event.current;
            bool repaint = e.type == EventType.Repaint;

            // Hit testing (GPU picking) renders, so it may only run:
            //  - here in duringSceneGui, after the camera has drawn (in beforeSceneGui it asserts 'device.IsInsideFrame()'), and
            //  - on non-paint events. Layout/Repaint are inside the window's paint cycle, where picking causes
            //    "GUI Window tried to begin rendering while something else had not finished rendering".
            // Updates without mouse movement (Ctrl press, G/R/S start, axis keys) go through a queued refresh command.
            bool modalNeedsUpdate = modal.IsActive && view == modal.View && modalDirty;
            bool placeNeedsUpdate = !modal.IsActive && placeActive && view == activeView && placeDirty;

            if (modalNeedsUpdate || placeNeedsUpdate)
            {
                bool isRefresh = e.type == EventType.ExecuteCommand && e.commandName == RefreshCommand;
                bool canPick = isRefresh
                    || e.type == EventType.MouseMove
                    || e.type == EventType.MouseDrag
                    || e.type == EventType.KeyDown
                    || e.type == EventType.KeyUp;

                if (canPick)
                {
                    if (modalNeedsUpdate)
                    {
                        modalDirty = false;
                        modal.Update(lastMouse, lastControl, lastShift);
                    }
                    else
                    {
                        placeDirty = false;
                        UpdatePlacePose();
                    }
                    if (isRefresh) e.Use();
                    view.Repaint();
                }
                else if (e.type == EventType.Layout)
                {
                    QueueRefresh(view);
                }
            }
            else if (e.type == EventType.ExecuteCommand && e.commandName == RefreshCommand)
            {
                e.Use();
            }

            string hudText = null;

            if (modal.IsActive && view == modal.View)
            {
                if (repaint) modal.DrawHandles();
                hudText = modal.GetHudText();
            }
            else if (placeActive && view == activeView && source.Asset != null)
            {
                if (repaint) DrawPlaceHandles();
                hudText = GetPlaceHudText();
            }

            PrefabPlacerHud.Set(view, hudText);
        }

        /// <summary>
        /// Sends a refresh command to the Scene View outside of any paint cycle, so the pose / modal
        /// can be re-evaluated (with picking) when nothing moved the mouse.
        /// </summary>
        private static void QueueRefresh(SceneView view)
        {
            if (refreshQueued || view == null) return;
            refreshQueued = true;
            EditorApplication.delayCall += () =>
            {
                refreshQueued = false;
                if (view != null) view.SendEvent(EditorGUIUtility.CommandEvent(RefreshCommand));
            };
        }

        /// <summary>Eats the mouse-up / context-click that follow a mouse-down we consumed, so no selection or context menu fires.</summary>
        private static bool ConsumeSwallowedEvent(Event e)
        {
            switch (e.type)
            {
                case EventType.MouseDown:
                    swallowContextClick = false;
                    break;

                case EventType.MouseDrag:
                    if ((e.button == 0 && swallowLeftUp) || (e.button == 1 && swallowRightUp))
                    {
                        placeDirty = true;
                        modalDirty = true;
                        e.Use();
                        return true;
                    }
                    break;

                case EventType.MouseUp:
                    if (e.button == 0 && swallowLeftUp)
                    {
                        swallowLeftUp = false;
                        e.Use();
                        return true;
                    }
                    if (e.button == 1 && swallowRightUp)
                    {
                        swallowRightUp = false;
                        e.Use();
                        return true;
                    }
                    break;

                case EventType.ContextClick:
                    if (swallowContextClick)
                    {
                        swallowContextClick = false;
                        e.Use();
                        return true;
                    }
                    break;
            }
            return false;
        }

        // ---------------- Modal (G / R / S) ----------------

        /// <summary>Consumes modal input. Transform updates are deferred to duringSceneGui (see OnDuringSceneGui).</summary>
        private static void HandleModalInput(SceneView view, Event e)
        {
            int id = GUIUtility.GetControlID(ModalHash, FocusType.Passive);

            switch (e.type)
            {
                case EventType.Layout:
                    HandleUtility.AddDefaultControl(id);
                    break;

                case EventType.MouseMove:
                case EventType.MouseDrag:
                    modalDirty = true;
                    break;

                case EventType.MouseDown:
                    if (e.button == 0)
                    {
                        modal.Confirm();
                        swallowLeftUp = true;
                        e.Use();
                    }
                    else if (e.button == 1)
                    {
                        modal.Cancel();
                        swallowRightUp = true;
                        swallowContextClick = true;
                        e.Use();
                    }
                    view.Repaint();
                    break;

                case EventType.KeyDown:
                    switch (e.keyCode)
                    {
                        case KeyCode.Escape:
                            modal.Cancel();
                            e.Use();
                            break;
                        case KeyCode.Return:
                        case KeyCode.KeypadEnter:
                            modal.Confirm();
                            e.Use();
                            break;
                        case KeyCode.X:
                        case KeyCode.Y:
                        case KeyCode.Z:
                            if (e.control || e.alt || e.command) break;
                            modal.ToggleAxis(e.keyCode == KeyCode.X ? ModalAxis.X : e.keyCode == KeyCode.Y ? ModalAxis.Y : ModalAxis.Z);
                            modalDirty = true;
                            e.Use();
                            break;
                    }
                    view.Repaint();
                    break;

                case EventType.ContextClick:
                    e.Use();
                    break;
            }
        }

        // ---------------- Place mode (hold Ctrl) ----------------

        /// <summary>
        /// Consumes place-mode input: LMB places, RMB deletes the hovered prefab instance.
        /// Pose / hover are computed in duringSceneGui; clicks act on the last computed state.
        /// </summary>
        private static void HandlePlaceInput(SceneView view, Event e)
        {
            bool wantPlace = e.control && !e.alt && TryResolveSource();
            if (wantPlace != placeActive)
            {
                placeActive = wantPlace;
                placeDirty = true;
                if (placeActive) placeSpinAngle = PlacementMath.RandomSpinAngle();
                hoveredInstance = null;
                SceneView.RepaintAll();
            }

            if (!placeActive) return;
            if (activeView != null && view != activeView) return;

            int id = GUIUtility.GetControlID(PlaceHash, FocusType.Passive);

            switch (e.type)
            {
                case EventType.Layout:
                    HandleUtility.AddDefaultControl(id);
                    break;

                case EventType.Repaint:
                    // DrawMesh is queued before the camera renders, so the preview shows in this same frame.
                    if (hasPose)
                    {
                        preview.Draw(Matrix4x4.TRS(posePosition, poseRotation, source.WorldScale), view.camera);
                    }
                    break;

                case EventType.MouseMove:
                case EventType.MouseDrag:
                    placeDirty = true;
                    break;

                case EventType.MouseDown:
                    if (e.button == 0)
                    {
                        PlaceAtPose();
                        swallowLeftUp = true;
                        e.Use();
                    }
                    else if (e.button == 1)
                    {
                        DeleteHovered();
                        swallowRightUp = true;
                        swallowContextClick = true;
                        e.Use();
                    }
                    view.Repaint();
                    break;

                case EventType.ContextClick:
                    e.Use();
                    break;
            }
        }

        /// <summary>
        /// Resolves what to place from the current selection:
        /// a prefab asset in the Project (keeps the prefab's own rotation/scale) or a prefab instance
        /// in the scene (keeps that instance's current rotation/scale and parent).
        /// </summary>
        private static bool TryResolveSource()
        {
            GameObject selected = Selection.activeGameObject;
            if (selected == null) return false;

            if (EditorUtility.IsPersistent(selected))
            {
                GameObject root = selected.transform.root.gameObject;
                PrefabAssetType type = PrefabUtility.GetPrefabAssetType(root);
                if (type == PrefabAssetType.NotAPrefab || type == PrefabAssetType.MissingAsset) return false;

                source.Asset = root;
                source.SceneInstance = null;
                source.Rotation = root.transform.localRotation;
                source.LocalUp = PlacementMath.GetLocalUpAxis(source.Rotation);
                source.Scale = root.transform.localScale;
                source.WorldScale = source.Scale;
                source.Parent = null;
                source.Scene = default;
                return true;
            }

            GameObject instance = PrefabUtility.GetOutermostPrefabInstanceRoot(selected);
            if (instance == null) return false;

            GameObject asset = PrefabUtility.GetCorrespondingObjectFromSource(instance);
            if (asset == null) return false;

            Transform t = instance.transform;
            source.Asset = asset;
            source.SceneInstance = instance;
            source.Rotation = t.rotation;
            source.LocalUp = PlacementMath.GetLocalUpAxis(asset.transform.localRotation);
            source.Scale = t.localScale;
            source.WorldScale = t.lossyScale;
            source.Parent = t.parent;
            source.Scene = instance.scene;
            return true;
        }

        private static void UpdatePlacePose()
        {
            hasPose = false;
            hasSpan = false;
            hoveredInstance = null;
            if (source.Asset == null) return;

            preview.Build(source.Asset);

            SnapMode mode = PrefabPlacerSettings.SnapMode;
            Ray ray = HandleUtility.GUIPointToWorldRay(lastMouse);
            GameObject picked;
            Vector3 point;
            Vector3 normal = Vector3.up;
            bool hit;
            bool onSurface = false;

            if (mode == SnapMode.Off || mode == SnapMode.YPlane)
            {
                picked = SurfaceRaycaster.Pick(lastMouse, null);
                hit = RaycastPlacementPlane(ray, out point);
            }
            else
            {
                hit = SurfaceRaycaster.TryHit(lastMouse, null, out SurfaceHit surfaceHit);
                picked = surfaceHit.GameObject;
                point = surfaceHit.Point;
                onSurface = hit;
                if (hit) normal = surfaceHit.Normal;
                else hit = RaycastPlacementPlane(ray, out point);
            }

            if (picked != null)
            {
                GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(picked);
                if (root != null && root != source.SceneInstance && !IsPrefabStageRoot(root))
                {
                    hoveredInstance = root;
                }
            }

            if (!hit) return;

            Quaternion baseRotation = PrefabPlacerSettings.RandomRotate
                ? PlacementMath.ApplySpin(source.Rotation, source.LocalUp, placeSpinAngle)
                : source.Rotation;

            if (mode == SnapMode.Span && onSurface
                && SpanPlacement.TryResolve(point, picked, baseRotation, source.WorldScale, preview.LocalBounds, null, out span))
            {
                hasSpan = true;
                poseRotation = span.Rotation;
                posePosition = span.Position;
                poseSurfacePoint = span.Contact;
                poseUp = poseRotation * span.LocalUp;
                hasPose = true;
                return;
            }

            poseRotation = PlacementMath.ResolveRotation(baseRotation, source.LocalUp, mode, normal);
            posePosition = PlacementMath.ResolvePosition(point, poseRotation, source.LocalUp, source.WorldScale, preview.LocalBounds);
            poseSurfacePoint = point;
            poseUp = poseRotation * source.LocalUp;
            hasPose = true;
        }

        /// <summary>Horizontal plane used when snapping is off or nothing is under the cursor.</summary>
        private static bool RaycastPlacementPlane(Ray ray, out Vector3 point)
        {
            float height = lastPlacedHeight
                ?? (source.SceneInstance != null ? source.SceneInstance.transform.position.y : 0f);

            var plane = new Plane(Vector3.up, new Vector3(0f, height, 0f));
            if (plane.Raycast(ray, out float distance))
            {
                point = ray.GetPoint(distance);
                return true;
            }

            point = default;
            return false;
        }

        private static void PlaceAtPose()
        {
            if (!hasPose || source.Asset == null) return;

            Transform parent = source.Parent;
            PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null)
            {
                if (stage.assetPath == AssetDatabase.GetAssetPath(source.Asset))
                {
                    Debug.LogWarning($"[RexTools] Prefab Placer: cannot place '{source.Asset.name}' inside its own Prefab Mode.");
                    return;
                }
                if (parent == null) parent = stage.prefabContentsRoot.transform;
            }

            Undo.IncrementCurrentGroup();

            GameObject instance;
            if (parent != null)
            {
                instance = PrefabUtility.InstantiatePrefab(source.Asset, parent) as GameObject;
            }
            else
            {
                Scene scene = source.Scene.IsValid() ? source.Scene : SceneManager.GetActiveScene();
                instance = PrefabUtility.InstantiatePrefab(source.Asset, scene) as GameObject;
            }

            if (instance == null) return;

            instance.transform.SetPositionAndRotation(posePosition, poseRotation);
            instance.transform.localScale = source.Scale;
            Undo.RegisterCreatedObjectUndo(instance, $"Place {source.Asset.name}");

            // The placed instance becomes the selection, so it is also the next placement source
            // (following placements keep its rotation / scale / parent).
            Selection.activeGameObject = instance;

            lastPlacedHeight = poseSurfacePoint.y;
            placeSpinAngle = PlacementMath.RandomSpinAngle();
            placeDirty = true;
        }

        private static void DeleteHovered()
        {
            if (hoveredInstance == null) return;

            string name = hoveredInstance.name;
            Undo.IncrementCurrentGroup();
            Undo.DestroyObjectImmediate(hoveredInstance);
            Undo.SetCurrentGroupName($"Delete {name}");

            hoveredInstance = null;
            placeDirty = true;
        }

        private static bool IsPrefabStageRoot(GameObject go)
        {
            PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();
            return stage != null && stage.prefabContentsRoot == go;
        }

        private static void DrawPlaceHandles()
        {
            if (hasPose)
            {
                Bounds bounds = preview.LocalBounds;
                if (bounds.size != Vector3.zero)
                {
                    Matrix4x4 matrix = Matrix4x4.TRS(posePosition, poseRotation, source.WorldScale);
                    using (new Handles.DrawingScope(PreviewColor, matrix))
                    {
                        Handles.DrawWireCube(bounds.center, bounds.size);
                    }
                }

                using (new Handles.DrawingScope(PreviewColor))
                {
                    float size = HandleUtility.GetHandleSize(poseSurfacePoint) * 0.2f;
                    Handles.DrawWireDisc(poseSurfacePoint, poseUp, size);
                    Handles.DrawLine(poseSurfacePoint, poseSurfacePoint + poseUp * size * 2f);
                }

                if (hasSpan) DrawSpan(span, PreviewColor);
            }

            if (hoveredInstance != null && PlacementMath.TryGetWorldBounds(hoveredInstance, out Bounds hoverBounds))
            {
                using (new Handles.DrawingScope(DeleteColor))
                {
                    Handles.DrawWireCube(hoverBounds.center, hoverBounds.size);
                }
            }
        }

        /// <summary>
        /// Span overlay: the object's bottom line, a disc at each support point it rests on, and a dot per probe
        /// (red where a probe found no surface).
        /// </summary>
        internal static void DrawSpan(SpanPose pose, Color color)
        {
            using (new Handles.DrawingScope(color))
            {
                Handles.DrawDottedLine(pose.EndA, pose.EndB, 3f);
                Handles.DrawWireDisc(pose.SupportA, Vector3.up, HandleUtility.GetHandleSize(pose.SupportA) * 0.1f);
                if (pose.SupportB != pose.SupportA)
                {
                    Handles.DrawWireDisc(pose.SupportB, Vector3.up, HandleUtility.GetHandleSize(pose.SupportB) * 0.1f);
                }
            }

            if (pose.Samples == null) return;
            for (int i = 0; i < pose.Samples.Length; i++)
            {
                Vector3 p = pose.Samples[i];
                using (new Handles.DrawingScope(pose.SampleHits[i] ? color : DeleteColor))
                {
                    Handles.DrawSolidDisc(p, Vector3.up, HandleUtility.GetHandleSize(p) * 0.025f);
                }
            }
        }

        private static string GetPlaceHudText()
        {
            string origin = source.FromScene ? "scene" : "project";
            string delete = hoveredInstance != null ? $"RMB delete '{hoveredInstance.name}'" : "RMB delete";
            string random = PrefabPlacerSettings.RandomRotate ? $"   ·   Random {placeSpinAngle:0.#}°" : "";
            return $"PLACE  {source.Asset.name} ({origin})   ·   Snap: {PrefabPlacerSettings.SnapMode}{random}   ·   LMB place   ·   {delete}";
        }
    }
}
