using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using RexTools.Editor.Core;

namespace RexTools.BatchMaterialEditor.Editor.Tabs
{
    public class ScannerTab
    {
        private ScannerUI ui;
        private BatchMaterialEditorWindow window;

        public ScannerTab(BatchMaterialEditorWindow window, VisualElement container)
        {
            this.window = window;
            ui = new ScannerUI(container);

            ui.BtnScan.clicked += PerformScan;
            ui.BtnCreateGroupFromSelection.clicked += CreateGroupFromSelection;

            ui.MaterialList.OnSelectionChanged += selected =>
            {
                window.SelectedMaterials.Clear();
                foreach (var m in selected) window.SelectedMaterials.Add(m);
                UpdateCreateGroupButtonVisibility();
            };

            ui.MaterialList.OnMaterialsChanged += () =>
            {
                window.SelectedMaterials.RemoveWhere(m => !ui.MaterialList.Materials.Contains(m));
                UpdateCreateGroupButtonVisibility();
                UpdateInfoLabel();
            };

            SetupRootDragAndDrop();
            UpdateCreateGroupButtonVisibility();
        }

        public void SetDisplay(bool isVisible)
        {
            ui.Root.style.display = isVisible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void SetupRootDragAndDrop()
        {
            ui.Root.RegisterCallback<DragUpdatedEvent>(e =>
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                e.StopPropagation();
            });

            ui.Root.RegisterCallback<DragPerformEvent>(e =>
            {
                DragAndDrop.AcceptDrag();
                var extracted = new HashSet<Material>();

                if (DragAndDrop.objectReferences != null)
                {
                    foreach (var obj in DragAndDrop.objectReferences)
                    {
                        RexMaterialList.ExtractMaterialsFromObject(obj, extracted);
                    }
                }

                if (DragAndDrop.paths != null)
                {
                    foreach (var path in DragAndDrop.paths)
                    {
                        RexMaterialList.ExtractMaterialsFromPath(path, extracted);
                    }
                }

                if (extracted.Count > 0)
                {
                    ui.MaterialList.AddMaterials(extracted, select: true);
                    ui.InfoLabel.text = $"Added {extracted.Count} materials from dropped item(s).";
                }

                e.StopPropagation();
            });
        }

        public void PerformScan()
        {
            HashSet<Material> foundMaterials = new HashSet<Material>();
            var renderers = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var r in renderers)
            {
                if (r == null || r.sharedMaterials == null) continue;
                foreach (var mat in r.sharedMaterials)
                {
                    if (mat != null) foundMaterials.Add(mat);
                }
            }

            if (foundMaterials.Count == 0)
            {
                ui.InfoLabel.text = "No materials found in current scenes.";
                return;
            }

            ui.InfoLabel.text = $"Found {foundMaterials.Count} unique materials in scene.";
            ui.MaterialList.AddMaterials(foundMaterials, select: true);
        }

        private void UpdateCreateGroupButtonVisibility()
        {
            int count = window.SelectedMaterials.Count;
            if (count > 0)
            {
                ui.BtnCreateGroupFromSelection.RemoveFromClassList("rex-hidden");
                ui.BtnCreateGroupFromSelection.style.display = DisplayStyle.Flex;
                ui.BtnCreateGroupFromSelection.text = $"Create PropertyGroup from Selection ({count})";
            }
            else
            {
                ui.BtnCreateGroupFromSelection.AddToClassList("rex-hidden");
                ui.BtnCreateGroupFromSelection.style.display = DisplayStyle.None;
            }
        }

        private void UpdateInfoLabel()
        {
            if (ui.MaterialList.Count == 0)
            {
                ui.InfoLabel.text = "Scan scene or drop prefabs/materials to collect materials.";
            }
            else
            {
                ui.InfoLabel.text = $"{ui.MaterialList.Count} unique materials in list.";
            }
        }

        private void CreateGroupFromSelection()
        {
            if (window.SelectedMaterials.Count == 0) return;

            var newGroup = new PropertyGroup
            {
                groupName = "Group " + (window.PropertyGroups.Count + 1),
                isExpanded = true
            };

            foreach (var mat in window.SelectedMaterials)
            {
                newGroup.materials.Add(new MaterialEntry { material = mat, propertyName = "_BaseColor" });
            }
            window.PropertyGroups.Add(newGroup);

            // Re-sync UI state on the main window
            window.RefreshGroupsUI();
            window.SwitchToTab(1);

            ui.MaterialList.SelectAll(false);
            window.SelectedMaterials.Clear();
            UpdateCreateGroupButtonVisibility();
        }
    }
}
