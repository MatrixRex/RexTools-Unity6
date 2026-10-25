using System.Linq;
using UnityEditor;
using UnityEngine;

namespace RexTools.PrefabPlacer.Editor
{
    internal enum ModalOp
    {
        None,
        Grab,
        Rotate,
        Scale
    }

    internal enum ModalAxis
    {
        None,
        X,
        Y,
        Z
    }

    /// <summary>
    /// Blender-style modal Grab / Rotate / Scale. The selection follows the mouse without a button held
    /// until confirmed (LMB / Enter) or cancelled (RMB / Esc).
    /// </summary>
    internal class ModalTransform
    {
        public ModalOp Op { get; private set; }
        public ModalOp PendingOp { get; private set; }
        public ModalAxis Axis { get; private set; }
        public SceneView View { get; private set; }
        public string ValueText { get; private set; } = string.Empty;
        public bool YPlaneActive { get; private set; }

        public bool IsActive => Op != ModalOp.None;
        public bool HasPending => PendingOp != ModalOp.None;

        private Transform[] targets;
        private Vector3[] startPos;
        private Quaternion[] startRot;
        /// <summary>Rotation grab works from: the start rotation, plus a random spin when Random Rotate is on.</summary>
        private Quaternion[] grabRot;
        private Vector3[] startScale;
        private Bounds[] localBounds;
        private Vector3[] localUps;
        private GameObject[] ignore;
        private int primary;

        private Vector3 pivot;
        private Vector2 startMouse;
        private Vector2 grabScreenOffset;
        private Vector2 prevMouse;
        private Vector2 currentMouse;
        private float accumAngle;
        private Vector3 rotAxis = Vector3.up;
        private float rotSignedAngle;
        private bool hasSpan;
        private SpanPose primarySpan;
        private int undoGroup;
        private bool toolsHiddenBefore;

        private string UndoName => $"Prefab Placer {Op}";

        public void Request(ModalOp op)
        {
            PendingOp = op;
        }

        public bool TryBegin(SceneView view, Vector2 mouse)
        {
            ModalOp op = PendingOp;
            PendingOp = ModalOp.None;
            if (op == ModalOp.None || view == null) return false;

            Transform[] selection = GetEditableSceneSelection();
            if (selection.Length == 0) return false;

            Op = op;
            Axis = ModalAxis.None;
            View = view;
            targets = selection;
            startPos = targets.Select(t => t.position).ToArray();
            startRot = targets.Select(t => t.rotation).ToArray();
            startScale = targets.Select(t => t.localScale).ToArray();
            localBounds = targets.Select(t => PlacementMath.GetLocalBounds(t.gameObject)).ToArray();
            localUps = targets.Select(GetLocalUp).ToArray();
            grabRot = new Quaternion[targets.Length];
            for (int i = 0; i < targets.Length; i++)
            {
                grabRot[i] = op == ModalOp.Grab && PrefabPlacerSettings.RandomRotate
                    ? PlacementMath.ApplySpin(startRot[i], localUps[i], PlacementMath.RandomSpinAngle())
                    : startRot[i];
            }
            ignore = PlacementMath.ExpandHierarchy(targets);

            primary = Mathf.Max(0, System.Array.IndexOf(targets, Selection.activeTransform));
            pivot = Vector3.zero;
            foreach (var p in startPos) pivot += p;
            pivot /= startPos.Length;

            startMouse = prevMouse = currentMouse = mouse;
            // Screen offset from the cursor to the primary pivot, used by GrabMode.Offset.
            grabScreenOffset = HandleUtility.WorldToGUIPoint(startPos[primary]) - mouse;
            accumAngle = 0f;
            ValueText = string.Empty;
            YPlaneActive = false;

            Undo.IncrementCurrentGroup();
            undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(UndoName);

            toolsHiddenBefore = Tools.hidden;
            Tools.hidden = true;
            return true;
        }

        public static Transform[] GetEditableSceneSelection()
        {
            return Selection.GetTransforms(SelectionMode.TopLevel | SelectionMode.Editable)
                .Where(t => t != null && !EditorUtility.IsPersistent(t))
                .ToArray();
        }

        /// <summary>Up axis from the prefab's authored rotation when available, otherwise from the current rotation.</summary>
        private static Vector3 GetLocalUp(Transform t)
        {
            if (PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject))
            {
                var asset = PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject);
                if (asset != null) return PlacementMath.GetLocalUpAxis(asset.transform.localRotation);
            }
            return PlacementMath.GetLocalUpAxis(t.rotation);
        }

        public void ToggleAxis(ModalAxis axis)
        {
            if (!IsActive) return;
            Axis = Axis == axis ? ModalAxis.None : axis;
        }

        public void Update(Vector2 mouse, bool ctrl, bool shift)
        {
            if (!IsActive) return;
            if (targets.Any(t => t == null))
            {
                Abort();
                return;
            }

            currentMouse = mouse;
            Undo.RecordObjects(targets, UndoName);

            switch (Op)
            {
                case ModalOp.Grab: UpdateGrab(mouse, ctrl, shift); break;
                case ModalOp.Rotate: UpdateRotate(mouse, ctrl); break;
                case ModalOp.Scale: UpdateScale(mouse, ctrl); break;
            }

            prevMouse = mouse;
        }

        public void Confirm()
        {
            if (!IsActive) return;
            Undo.CollapseUndoOperations(undoGroup);
            End();
        }

        public void Cancel()
        {
            if (!IsActive) return;
            for (int i = 0; i < targets.Length; i++)
            {
                if (targets[i] == null) continue;
                targets[i].SetPositionAndRotation(startPos[i], startRot[i]);
                targets[i].localScale = startScale[i];
            }
            Undo.RevertAllDownToGroup(undoGroup);
            End();
        }

        /// <summary>Ends the operation without touching the transforms (e.g. after an external undo).</summary>
        public void Abort()
        {
            PendingOp = ModalOp.None;
            if (!IsActive) return;
            End();
        }

        private void End()
        {
            Op = ModalOp.None;
            Axis = ModalAxis.None;
            Tools.hidden = toolsHiddenBefore;
            View = null;
            targets = null;
        }

        // ---------------- Grab ----------------

        private void UpdateGrab(Vector2 mouse, bool ctrl, bool shift)
        {
            Ray ray = HandleUtility.GUIPointToWorldRay(mouse);
            Ray startRay = HandleUtility.GUIPointToWorldRay(startMouse);
            hasSpan = false;

            if (Axis != ModalAxis.None)
            {
                Vector3 dir = AxisDirection(Axis, primary);
                Vector3 origin = startPos[primary];
                float t = ClosestParamOnLine(origin, dir, ray) - ClosestParamOnLine(origin, dir, startRay);
                if (ctrl)
                {
                    float step = EditorSnapSettings.move[AxisIndex(Axis)];
                    if (step > 0f) t = Mathf.Round(t / step) * step;
                }
                ApplyTranslation(dir * t, keepRotation: true);
                return;
            }

            // Offset mode samples the surface where the pivot would be on screen, keeping the grab offset
            // (the cursor itself is not moved).
            Vector2 samplePoint = PrefabPlacerSettings.GrabMode == GrabMode.Offset ? mouse + grabScreenOffset : mouse;

            SnapMode mode = PrefabPlacerSettings.SnapMode;

            // Y Plane (snap mode, or hold Shift from any mode): no surface snapping, slide on the
            // horizontal plane at the object's previous Y. Rotation is left untouched.
            YPlaneActive = shift || mode == SnapMode.YPlane;
            if (YPlaneActive)
            {
                var yPlane = new Plane(Vector3.up, startPos[primary]);
                Ray sampleRay = HandleUtility.GUIPointToWorldRay(samplePoint);
                if (yPlane.Raycast(sampleRay, out float enter))
                {
                    Vector3 delta = sampleRay.GetPoint(enter) - startPos[primary];
                    delta.y = 0f;
                    if (ctrl) delta = SnapVector(delta, EditorSnapSettings.move);
                    ApplyTranslation(delta, keepRotation: true);
                }
                return;
            }

            if (mode != SnapMode.Off && SurfaceRaycaster.TryHit(samplePoint, ignore, out SurfaceHit hit))
            {
                if (mode == SnapMode.Span && UpdateGrabSpan(hit)) return;

                Quaternion rotation = ResolveGrabRotation(primary, mode, hit.Normal);
                Vector3 position = PlacementMath.ResolvePosition(hit.Point, rotation, localUps[primary], GrabWorldScale(primary), localBounds[primary]);
                Vector3 delta = position - startPos[primary];

                for (int i = 0; i < targets.Length; i++)
                {
                    targets[i].SetPositionAndRotation(startPos[i] + delta, ResolveGrabRotation(i, mode, hit.Normal));
                }

                ValueText = FormatVector(delta);
                return;
            }

            // Snap off (or nothing under the cursor): move on a camera-facing plane through the pivot.
            var plane = new Plane(-View.camera.transform.forward, startPos[primary]);
            if (plane.Raycast(ray, out float d) && plane.Raycast(startRay, out float d0))
            {
                Vector3 delta = ray.GetPoint(d) - startRay.GetPoint(d0);
                if (ctrl) delta = SnapVector(delta, EditorSnapSettings.move);
                ApplyTranslation(delta, keepRotation: true);
            }
        }

        /// <summary>
        /// Span: each target rests its own two ends on the surface where the primary's move takes it.
        /// Falls back to the regular snap (returns false) when the primary finds no surface under its ends.
        /// </summary>
        private bool UpdateGrabSpan(SurfaceHit hit)
        {
            Vector3 shift = hit.Point - startPos[primary];
            if (!SpanPlacement.TryResolve(hit.Point, hit.GameObject, grabRot[primary], GrabWorldScale(primary), localBounds[primary], ignore, out primarySpan))
            {
                return false;
            }

            Vector3 delta = primarySpan.Position - startPos[primary];
            for (int i = 0; i < targets.Length; i++)
            {
                if (i == primary)
                {
                    targets[i].SetPositionAndRotation(primarySpan.Position, primarySpan.Rotation);
                }
                else if (SpanPlacement.TryResolve(startPos[i] + shift, null, grabRot[i], GrabWorldScale(i), localBounds[i], ignore, out SpanPose pose))
                {
                    targets[i].SetPositionAndRotation(pose.Position, pose.Rotation);
                }
                else
                {
                    targets[i].SetPositionAndRotation(startPos[i] + delta, PlacementMath.Align(grabRot[i], PlacementMath.GetLocalUpAxis(grabRot[i]), Vector3.up));
                }
            }

            hasSpan = true;
            ValueText = FormatVector(delta);
            return true;
        }

        private Vector3 GrabWorldScale(int index)
        {
            Transform parent = targets[index].parent;
            return parent != null ? Vector3.Scale(parent.lossyScale, startScale[index]) : startScale[index];
        }

        /// <summary>Re-aligns the object's up axis to the surface, or with Keep Rotation layers the alignment over its existing rotation.</summary>
        private Quaternion ResolveGrabRotation(int index, SnapMode mode, Vector3 normal)
        {
            return PrefabPlacerSettings.GrabKeepRotation
                ? PlacementMath.ResolveRotationRetained(grabRot[index], mode, normal)
                : PlacementMath.ResolveRotation(grabRot[index], localUps[index], mode, normal);
        }


        private void ApplyTranslation(Vector3 delta, bool keepRotation)
        {
            for (int i = 0; i < targets.Length; i++)
            {
                targets[i].SetPositionAndRotation(startPos[i] + delta, keepRotation ? grabRot[i] : targets[i].rotation);
            }
            ValueText = FormatVector(delta);
        }

        // ---------------- Rotate ----------------

        private void UpdateRotate(Vector2 mouse, bool ctrl)
        {
            Vector2 center = HandleUtility.WorldToGUIPoint(pivot);
            Vector2 a = prevMouse - center;
            Vector2 b = mouse - center;
            if (a.sqrMagnitude > 1f && b.sqrMagnitude > 1f)
            {
                accumAngle += Vector2.SignedAngle(a, b);
            }

            float angle = accumAngle;
            if (ctrl)
            {
                float step = PrefabPlacerSettings.RotateStep;
                angle = Mathf.Round(angle / step) * step;
            }

            // GUI space is y-down, so a positive SignedAngle is a visually clockwise mouse motion.
            // Unity is left-handed: rotating about an axis pointing away from the viewer is visually
            // counter-clockwise, so flip the sign when the axis faces away from the camera.
            Vector3 viewForward = View.camera.transform.forward;
            for (int i = 0; i < targets.Length; i++)
            {
                // With a constrained axis in Local pivot rotation, each object spins around its own axis.
                Vector3 axis = Axis != ModalAxis.None ? AxisDirection(Axis, i)
                    : PrefabPlacerSettings.RotateWorldY ? Vector3.up
                    : viewForward;
                float sign = Vector3.Dot(axis, viewForward) >= 0f ? -1f : 1f;
                Quaternion q = Quaternion.AngleAxis(angle * sign, axis);
                targets[i].SetPositionAndRotation(startPos[i], q * startRot[i]);
                if (i == primary)
                {
                    rotAxis = axis;
                    rotSignedAngle = angle * sign;
                }
            }

            ValueText = $"{angle:0.#}°";
        }

        // ---------------- Scale ----------------

        private void UpdateScale(Vector2 mouse, bool ctrl)
        {
            Vector2 center = HandleUtility.WorldToGUIPoint(pivot);
            float startDistance = Mathf.Max((startMouse - center).magnitude, 1f);
            float factor = (mouse - center).magnitude / startDistance;

            if (ctrl)
            {
                float step = PrefabPlacerSettings.ScaleStep;
                factor = Mathf.Max(step, Mathf.Round(factor / step) * step);
            }

            for (int i = 0; i < targets.Length; i++)
            {
                Vector3 s = startScale[i];
                if (Axis == ModalAxis.None) s *= factor;
                else s[ScaleAxisIndex(Axis, i)] *= factor;
                targets[i].localScale = s;
            }

            ValueText = $"×{factor:0.###}";
        }

        // ---------------- Drawing ----------------

        public void DrawHandles()
        {
            if (!IsActive || targets == null) return;

            Vector3 center = Op == ModalOp.Grab ? targets[primary].position : pivot;

            if (Axis != ModalAxis.None)
            {
                Vector3 dir = AxisDirection(Axis, primary);
                using (new Handles.DrawingScope(AxisColor(Axis)))
                {
                    // Endpoints behind / near the camera make the screen-space line balloon, so keep both in front of it.
                    float size = HandleUtility.GetHandleSize(center) * 100f;
                    Vector3 a = center - dir * size;
                    Vector3 b = center + dir * size;
                    if (ClipToNearPlane(View.camera, ref a, ref b))
                    {
                        DrawSolidLine(View.camera, a, b, dir, 3f);
                    }
                }
            }

            if (Op == ModalOp.Grab)
            {
                Vector3 from = startPos[primary];
                Vector3 to = targets[primary].position;
                float distance = Vector3.Distance(from, to);
                using (new Handles.DrawingScope(new Color(1f, 1f, 1f, 0.8f)))
                {
                    Vector3 facing = View != null ? View.camera.transform.forward : Vector3.forward;
                    Handles.DrawSolidDisc(from, facing, HandleUtility.GetHandleSize(from) * 0.05f);
                    if (distance > 1e-4f) Handles.DrawDottedLine(from, to, 4f);
                }
                if (distance > 1e-4f) Handles.Label(to, $"  {distance:0.###} u");
                if (hasSpan) PrefabPlacer.DrawSpan(primarySpan, new Color(0.4f, 0.8f, 1f, 0.9f));
            }
            else if (!string.IsNullOrEmpty(ValueText))
            {
                if (Op == ModalOp.Rotate) DrawRotationPie();
                // Rotate: angle from the original orientation. Scale: factor from the original size.
                Handles.Label(pivot, $"  {ValueText}");
            }

            if (Op != ModalOp.Grab && View != null)
            {
                Ray ray = HandleUtility.GUIPointToWorldRay(currentMouse);
                var plane = new Plane(View.camera.transform.forward, center);
                if (plane.Raycast(ray, out float enter))
                {
                    using (new Handles.DrawingScope(new Color(1f, 1f, 1f, 0.6f)))
                    {
                        Handles.DrawDottedLine(center, ray.GetPoint(enter), 4f);
                    }
                }
            }
        }

        public string GetHudText()
        {
            string axis = Axis == ModalAxis.None
                ? (Op == ModalOp.Rotate ? (PrefabPlacerSettings.RotateWorldY ? "World Y" : "View") : Op == ModalOp.Scale ? "Uniform" : (YPlaneActive ? $"Y Plane · {PrefabPlacerSettings.GrabMode}" : PrefabPlacerSettings.GrabMode.ToString()) + (PrefabPlacerSettings.RandomRotate ? " · Random" : ""))
                : $"{(IsLocalSpace ? "Local" : "Global")} {Axis}";
            return $"{Op.ToString().ToUpperInvariant()}  {ValueText}   ·   Axis: {axis} (X/Y/Z)   ·   Ctrl: step   ·   {(Op == ModalOp.Grab ? "Shift: Y plane   ·   " : "")}LMB/Enter confirm   ·   RMB/Esc cancel";
        }

        // ---------------- Helpers ----------------

        /// <summary>Pie like Unity's rotate tool: a ring around the pivot with the swept angle filled in.</summary>
        private void DrawRotationPie()
        {
            if (View == null) return;
            Vector3 axis = rotAxis.normalized;
            float radius = HandleUtility.GetHandleSize(pivot);

            // Start direction: where the cursor was when the operation began, flattened onto the rotation plane.
            Vector3 from = Vector3.zero;
            var plane = new Plane(axis, pivot);
            Ray startRay = HandleUtility.GUIPointToWorldRay(startMouse);
            if (plane.Raycast(startRay, out float enter)) from = Vector3.ProjectOnPlane(startRay.GetPoint(enter) - pivot, axis);
            if (from.sqrMagnitude < 1e-6f) from = Vector3.ProjectOnPlane(View.camera.transform.up, axis);
            if (from.sqrMagnitude < 1e-6f) from = Vector3.ProjectOnPlane(View.camera.transform.right, axis);
            from.Normalize();

            var yellow = new Color(1f, 0.92f, 0.2f, 1f);
            using (new Handles.DrawingScope(yellow))
            {
                Handles.DrawWireDisc(pivot, axis, radius);
                Handles.DrawLine(pivot, pivot + from * radius);
                Handles.DrawLine(pivot, pivot + Quaternion.AngleAxis(rotSignedAngle, axis) * from * radius);
            }

            float sweep = rotSignedAngle;
            Vector3 arcFrom = from;
            if (sweep < 0f)
            {
                arcFrom = Quaternion.AngleAxis(sweep, axis) * from;
                sweep = -sweep;
            }
            sweep = Mathf.Min(sweep, 360f);
            using (new Handles.DrawingScope(new Color(1f, 0.92f, 0.2f, 0.25f)))
            {
                Handles.DrawSolidArc(pivot, axis, arcFrom, sweep, radius);
            }
        }

        /// <summary>Solid (non-feathered) line of constant on-screen width, drawn as a camera-facing quad.</summary>
        private static void DrawSolidLine(Camera cam, Vector3 a, Vector3 b, Vector3 dir, float widthPoints)
        {
            Vector3 side = Vector3.Cross(cam.transform.forward, dir);
            if (side.sqrMagnitude < 1e-8f) return;
            side.Normalize();

            float heightPoints = cam.pixelHeight / EditorGUIUtility.pixelsPerPoint;
            Vector3 offsetA = side * (WorldUnitsPerPoint(cam, a, heightPoints) * widthPoints * 0.5f);
            Vector3 offsetB = side * (WorldUnitsPerPoint(cam, b, heightPoints) * widthPoints * 0.5f);
            Handles.DrawAAConvexPolygon(a + offsetA, b + offsetB, b - offsetB, a - offsetA);
        }

        private static float WorldUnitsPerPoint(Camera cam, Vector3 point, float heightPoints)
        {
            if (cam.orthographic) return cam.orthographicSize * 2f / heightPoints;
            float depth = Vector3.Dot(point - cam.transform.position, cam.transform.forward);
            return 2f * depth * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / heightPoints;
        }

        private static bool ClipToNearPlane(Camera cam, ref Vector3 a, ref Vector3 b)
        {
            Transform ct = cam.transform;
            float min = cam.nearClipPlane + 0.05f;
            float da = Vector3.Dot(a - ct.position, ct.forward);
            float db = Vector3.Dot(b - ct.position, ct.forward);
            if (da < min && db < min) return false;
            if (da < min) a = Vector3.Lerp(a, b, (min - da) / (db - da));
            else if (db < min) b = Vector3.Lerp(b, a, (min - db) / (da - db));
            return true;
        }

        /// <summary>Follows the Scene View's native Global / Local pivot rotation toggle.</summary>
        private static bool IsLocalSpace => Tools.pivotRotation == PivotRotation.Local;

        /// <summary>World-space direction of the constrained axis for a target, honouring the Global / Local toggle.</summary>
        private Vector3 AxisDirection(ModalAxis axis, int index)
        {
            Vector3 v = AxisVector(axis);
            return IsLocalSpace ? startRot[index] * v : v;
        }

        /// <summary>Local scale component to change: the matching local axis, or in Global the local axis closest to the world axis.</summary>
        private int ScaleAxisIndex(ModalAxis axis, int index)
        {
            if (!IsLocalSpace)
            {
                Vector3 world = AxisVector(axis);
                Quaternion r = startRot[index];
                int best = 0;
                float bestDot = -1f;
                for (int c = 0; c < 3; c++)
                {
                    float d = Mathf.Abs(Vector3.Dot(r * (c == 0 ? Vector3.right : c == 1 ? Vector3.up : Vector3.forward), world));
                    if (d > bestDot) { bestDot = d; best = c; }
                }
                return best;
            }
            return AxisIndex(axis);
        }

        private static Vector3 AxisVector(ModalAxis axis)
        {
            switch (axis)
            {
                case ModalAxis.X: return Vector3.right;
                case ModalAxis.Y: return Vector3.up;
                case ModalAxis.Z: return Vector3.forward;
                default: return Vector3.zero;
            }
        }

        private static int AxisIndex(ModalAxis axis)
        {
            return axis == ModalAxis.X ? 0 : axis == ModalAxis.Y ? 1 : 2;
        }

        private static Color AxisColor(ModalAxis axis)
        {
            switch (axis)
            {
                case ModalAxis.X: return Handles.xAxisColor;
                case ModalAxis.Y: return Handles.yAxisColor;
                default: return Handles.zAxisColor;
            }
        }

        /// <summary>Parameter t along the line (origin + dir * t) closest to the ray.</summary>
        private static float ClosestParamOnLine(Vector3 origin, Vector3 dir, Ray ray)
        {
            Vector3 w = origin - ray.origin;
            float b = Vector3.Dot(dir, ray.direction);
            float d = Vector3.Dot(dir, w);
            float e = Vector3.Dot(ray.direction, w);
            float denom = 1f - b * b;
            if (Mathf.Abs(denom) < 1e-6f) return 0f;
            return (b * e - d) / denom;
        }

        private static Vector3 SnapVector(Vector3 v, Vector3 step)
        {
            for (int i = 0; i < 3; i++)
            {
                if (step[i] > 0f) v[i] = Mathf.Round(v[i] / step[i]) * step[i];
            }
            return v;
        }

        private static string FormatVector(Vector3 v)
        {
            return $"{v.magnitude:0.###} u   ·   Δ {v.x:0.###}, {v.y:0.###}, {v.z:0.###}";
        }
    }
}
