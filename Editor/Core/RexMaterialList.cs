using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace RexTools.Editor.Core
{
    public class RexMaterialList : VisualElement
    {
        private readonly List<Material> _materials = new List<Material>();
        private readonly HashSet<Material> _selectedMaterials = new HashSet<Material>();

        private readonly VisualElement _headerRow;
        private readonly Label _titleLabel;
        private readonly Label _countBadge;
        private readonly VisualElement _customActionsContainer;
        private readonly VisualElement _standardActionsContainer;
        private readonly Button _btnGetSelection;
        private readonly Button _btnSelectAll;
        private readonly Button _btnDeselectAll;
        private readonly Button _btnClear;
        private readonly ScrollView _scrollView;
        private readonly Label _emptyLabel;

        private string _title = "MATERIALS";
        private string _emptyText = "Drag materials or prefabs here, or click GET SELECTION";
        private bool _enableSelection = false;
        private bool _showGetSelectionButton = true;
        private bool _showClearButton = true;
        private bool _showSelectAllButtons = true;

        public string Title
        {
            get => _title;
            set
            {
                _title = value;
                if (_titleLabel != null) _titleLabel.text = _title;
            }
        }

        public string EmptyText
        {
            get => _emptyText;
            set
            {
                _emptyText = value;
                if (_emptyLabel != null) _emptyLabel.text = _emptyText;
            }
        }

        public bool EnableSelection
        {
            get => _enableSelection;
            set
            {
                if (_enableSelection != value)
                {
                    _enableSelection = value;
                    UpdateActionButtonsVisibility();
                    RefreshUI();
                }
            }
        }

        public bool ShowGetSelectionButton
        {
            get => _showGetSelectionButton;
            set
            {
                _showGetSelectionButton = value;
                UpdateActionButtonsVisibility();
            }
        }

        public bool ShowClearButton
        {
            get => _showClearButton;
            set
            {
                _showClearButton = value;
                UpdateActionButtonsVisibility();
            }
        }

        public bool ShowSelectAllButtons
        {
            get => _showSelectAllButtons;
            set
            {
                _showSelectAllButtons = value;
                UpdateActionButtonsVisibility();
            }
        }

        public List<Material> Materials => new List<Material>(_materials);
        public HashSet<Material> SelectedMaterials => new HashSet<Material>(_selectedMaterials);
        public int Count => _materials.Count;
        public int SelectedCount => _selectedMaterials.Count;

        public event Action OnMaterialsChanged;
        public event Action<HashSet<Material>> OnSelectionChanged;

        public RexMaterialList(string title = "MATERIALS", bool enableSelection = false)
        {
            _title = title;
            _enableSelection = enableSelection;

            AddToClassList("rex-box");
            AddToClassList("rex-material-list");
            style.flexDirection = FlexDirection.Column;
            style.flexGrow = 1;

            // Header Row
            _headerRow = new VisualElement();
            _headerRow.AddToClassList("rex-row");
            _headerRow.AddToClassList("rex-material-list__header");
            _headerRow.style.justifyContent = Justify.SpaceBetween;
            _headerRow.style.alignItems = Align.Center;
            _headerRow.style.marginBottom = 4;
            _headerRow.style.flexShrink = 0;
            Add(_headerRow);

            var titleContainer = new VisualElement();
            titleContainer.AddToClassList("rex-material-list__title-row");
            titleContainer.style.flexDirection = FlexDirection.Row;
            titleContainer.style.alignItems = Align.Center;

            _titleLabel = new Label(_title);
            _titleLabel.AddToClassList("rex-section-label");
            _titleLabel.style.marginBottom = 0;
            titleContainer.Add(_titleLabel);

            _countBadge = new Label("(0)");
            _countBadge.AddToClassList("rex-material-list__count-badge");
            _countBadge.style.fontSize = 10;
            _countBadge.style.color = new Color(0.6f, 0.6f, 0.6f);
            _countBadge.style.marginLeft = 5;
            titleContainer.Add(_countBadge);
            _headerRow.Add(titleContainer);

            // Actions Area
            var actionsWrapper = new VisualElement();
            actionsWrapper.AddToClassList("rex-material-list__actions");
            actionsWrapper.style.flexDirection = FlexDirection.Row;
            actionsWrapper.style.alignItems = Align.Center;

            _customActionsContainer = new VisualElement();
            _customActionsContainer.style.flexDirection = FlexDirection.Row;
            actionsWrapper.Add(_customActionsContainer);

            _standardActionsContainer = new VisualElement();
            _standardActionsContainer.style.flexDirection = FlexDirection.Row;

            _btnGetSelection = new Button(AddFromSelection) { text = "GET SELECTION" };
            _btnGetSelection.AddToClassList("rex-button-small");
            _btnGetSelection.style.fontSize = 9;
            _btnGetSelection.style.marginRight = 4;
            _standardActionsContainer.Add(_btnGetSelection);

            _btnSelectAll = new Button(() => SelectAll(true)) { text = "ALL" };
            _btnSelectAll.AddToClassList("rex-button-small");
            _btnSelectAll.style.fontSize = 9;
            _btnSelectAll.style.marginRight = 4;
            _standardActionsContainer.Add(_btnSelectAll);

            _btnDeselectAll = new Button(() => SelectAll(false)) { text = "NONE" };
            _btnDeselectAll.AddToClassList("rex-button-small");
            _btnDeselectAll.style.fontSize = 9;
            _btnDeselectAll.style.marginRight = 4;
            _standardActionsContainer.Add(_btnDeselectAll);

            _btnClear = new Button(ClearMaterials) { text = "CLEAR" };
            _btnClear.AddToClassList("rex-button-small");
            _btnClear.style.fontSize = 9;
            _standardActionsContainer.Add(_btnClear);

            actionsWrapper.Add(_standardActionsContainer);
            _headerRow.Add(actionsWrapper);

            // Scroll Area
            _scrollView = new ScrollView();
            _scrollView.AddToClassList("rex-result-list");
            _scrollView.AddToClassList("rex-material-list__scroll");
            Add(_scrollView);

            // Empty State
            _emptyLabel = new Label(_emptyText);
            _emptyLabel.AddToClassList("rex-empty-label");
            _emptyLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            _emptyLabel.style.fontSize = 10;
            _emptyLabel.style.color = new Color(0.5f, 0.5f, 0.5f);
            _emptyLabel.style.marginTop = 15;
            _emptyLabel.style.marginBottom = 15;

            // Setup Drag & Drop
            RegisterDragAndDropHandlers(this);
            RegisterDragAndDropHandlers(_scrollView);

            UpdateActionButtonsVisibility();
            RefreshUI();
        }

        private void RegisterDragAndDropHandlers(VisualElement target)
        {
            target.RegisterCallback<DragUpdatedEvent>(e =>
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                AddToClassList("rex-material-list--dragging");
                e.StopPropagation();
            });

            target.RegisterCallback<DragLeaveEvent>(e =>
            {
                RemoveFromClassList("rex-material-list--dragging");
            });

            target.RegisterCallback<DragExitedEvent>(e =>
            {
                RemoveFromClassList("rex-material-list--dragging");
            });

            target.RegisterCallback<DragPerformEvent>(e =>
            {
                DragAndDrop.AcceptDrag();
                RemoveFromClassList("rex-material-list--dragging");

                var droppedMaterials = new HashSet<Material>();

                if (DragAndDrop.objectReferences != null)
                {
                    foreach (var obj in DragAndDrop.objectReferences)
                    {
                        ExtractMaterialsFromObject(obj, droppedMaterials);
                    }
                }

                if (DragAndDrop.paths != null)
                {
                    foreach (var path in DragAndDrop.paths)
                    {
                        ExtractMaterialsFromPath(path, droppedMaterials);
                    }
                }

                if (droppedMaterials.Count > 0)
                {
                    AddMaterials(droppedMaterials, select: _enableSelection);
                }

                e.StopPropagation();
            });
        }

        private void UpdateActionButtonsVisibility()
        {
            if (_btnGetSelection != null)
                _btnGetSelection.style.display = _showGetSelectionButton ? DisplayStyle.Flex : DisplayStyle.None;

            if (_btnSelectAll != null)
                _btnSelectAll.style.display = (_enableSelection && _showSelectAllButtons) ? DisplayStyle.Flex : DisplayStyle.None;

            if (_btnDeselectAll != null)
                _btnDeselectAll.style.display = (_enableSelection && _showSelectAllButtons) ? DisplayStyle.Flex : DisplayStyle.None;

            if (_btnClear != null)
                _btnClear.style.display = _showClearButton ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public void AddHeaderAction(Button button)
        {
            if (button != null) _customActionsContainer.Add(button);
        }

        public void AddHeaderAction(string text, Action onClick, string className = "rex-button-small")
        {
            var btn = new Button(onClick) { text = text };
            if (!string.IsNullOrEmpty(className)) btn.AddToClassList(className);
            btn.style.fontSize = 9;
            btn.style.marginRight = 4;
            _customActionsContainer.Add(btn);
        }

        public void SetMaterials(IEnumerable<Material> materials, bool preserveSelection = false)
        {
            _materials.Clear();
            if (!preserveSelection)
            {
                _selectedMaterials.Clear();
            }

            if (materials != null)
            {
                foreach (var mat in materials)
                {
                    if (mat != null && !_materials.Contains(mat))
                    {
                        _materials.Add(mat);
                    }
                }
            }

            if (preserveSelection)
            {
                _selectedMaterials.RemoveWhere(m => !_materials.Contains(m));
            }

            RefreshUI();
            OnMaterialsChanged?.Invoke();
            if (!preserveSelection)
            {
                OnSelectionChanged?.Invoke(new HashSet<Material>(_selectedMaterials));
            }
        }

        public void AddMaterial(Material mat, bool select = false)
        {
            if (mat == null || _materials.Contains(mat)) return;

            _materials.Add(mat);
            if (select) _selectedMaterials.Add(mat);

            RefreshUI();
            OnMaterialsChanged?.Invoke();
            if (select) OnSelectionChanged?.Invoke(new HashSet<Material>(_selectedMaterials));
        }

        public void AddMaterials(IEnumerable<Material> materials, bool select = false)
        {
            if (materials == null) return;

            bool added = false;
            foreach (var mat in materials)
            {
                if (mat != null && !_materials.Contains(mat))
                {
                    _materials.Add(mat);
                    if (select) _selectedMaterials.Add(mat);
                    added = true;
                }
            }

            if (added)
            {
                RefreshUI();
                OnMaterialsChanged?.Invoke();
                if (select) OnSelectionChanged?.Invoke(new HashSet<Material>(_selectedMaterials));
            }
        }

        public void RemoveMaterial(Material mat)
        {
            if (mat == null) return;

            bool removed = _materials.Remove(mat);
            _selectedMaterials.Remove(mat);

            if (removed)
            {
                RefreshUI();
                OnMaterialsChanged?.Invoke();
                OnSelectionChanged?.Invoke(new HashSet<Material>(_selectedMaterials));
            }
        }

        public void ClearMaterials()
        {
            if (_materials.Count == 0 && _selectedMaterials.Count == 0) return;

            _materials.Clear();
            _selectedMaterials.Clear();

            RefreshUI();
            OnMaterialsChanged?.Invoke();
            OnSelectionChanged?.Invoke(new HashSet<Material>(_selectedMaterials));
        }

        public void SelectAll(bool select)
        {
            if (!_enableSelection) return;

            _selectedMaterials.Clear();
            if (select)
            {
                foreach (var mat in _materials)
                {
                    if (mat != null) _selectedMaterials.Add(mat);
                }
            }

            UpdateCountBadge();
            UpdateToggles();
            OnSelectionChanged?.Invoke(new HashSet<Material>(_selectedMaterials));
        }

        public void AddFromSelection()
        {
            var extracted = new HashSet<Material>();

            if (Selection.objects != null)
            {
                foreach (var obj in Selection.objects)
                {
                    ExtractMaterialsFromObject(obj, extracted);
                }
            }

            if (extracted.Count > 0)
            {
                AddMaterials(extracted, select: _enableSelection);
            }
        }

        private void UpdateCountBadge()
        {
            if (_countBadge == null) return;

            if (_enableSelection && _materials.Count > 0)
            {
                _countBadge.text = $"({_selectedMaterials.Count}/{_materials.Count})";
            }
            else
            {
                _countBadge.text = $"({_materials.Count})";
            }
        }

        private void UpdateToggles()
        {
            var toggles = _scrollView.Query<Toggle>("mat-toggle").ToList();
            foreach (var toggle in toggles)
            {
                if (toggle.userData is Material mat)
                {
                    toggle.SetValueWithoutNotify(_selectedMaterials.Contains(mat));
                }
            }
        }

        public void RefreshUI()
        {
            if (_scrollView == null) return;

            _scrollView.Clear();
            UpdateCountBadge();

            if (_materials.Count == 0)
            {
                _emptyLabel.text = _emptyText;
                _scrollView.Add(_emptyLabel);
                return;
            }

            for (int i = 0; i < _materials.Count; i++)
            {
                var mat = _materials[i];
                if (mat == null) continue;

                var row = new VisualElement();
                row.AddToClassList("rex-result-item");
                row.AddToClassList("rex-material-list__item");
                row.style.height = 26;

                // Selection toggle
                if (_enableSelection)
                {
                    var toggle = new Toggle { name = "mat-toggle", value = _selectedMaterials.Contains(mat) };
                    toggle.userData = mat;
                    toggle.AddToClassList("rex-material-list__item-toggle");
                    toggle.style.marginRight = 4;
                    toggle.style.marginLeft = 0;
                    toggle.RegisterValueChangedCallback(evt =>
                    {
                        if (evt.newValue) _selectedMaterials.Add(mat);
                        else _selectedMaterials.Remove(mat);

                        UpdateCountBadge();
                        OnSelectionChanged?.Invoke(new HashSet<Material>(_selectedMaterials));
                    });
                    row.Add(toggle);
                }

                // Material Icon / Thumbnail
                var iconElement = new Image();
                iconElement.AddToClassList("rex-material-list__item-icon");
                iconElement.style.width = 16;
                iconElement.style.height = 16;
                iconElement.style.marginRight = 6;
                iconElement.style.flexShrink = 0;
                
                var thumb = AssetPreview.GetMiniThumbnail(mat);
                if (thumb != null)
                {
                    iconElement.image = thumb;
                }
                else
                {
                    var fallback = EditorGUIUtility.IconContent("Material Icon").image as Texture2D;
                    if (fallback != null) iconElement.image = fallback;
                }
                row.Add(iconElement);

                // Pingable Name Button
                var nameBtn = new Button(() =>
                {
                    EditorGUIUtility.PingObject(mat);
                    Selection.activeObject = mat;
                })
                {
                    text = mat.name
                };
                nameBtn.AddToClassList("rex-result-name-btn");
                nameBtn.AddToClassList("rex-material-list__item-name");
                string assetPath = AssetDatabase.GetAssetPath(mat);
                nameBtn.tooltip = !string.IsNullOrEmpty(assetPath) ? $"{mat.name}\n{assetPath}\n(Click to ping in Project)" : $"{mat.name}\n(Click to ping)";
                row.Add(nameBtn);

                // Delete Button
                var deleteBtn = new Button(() => RemoveMaterial(mat));
                deleteBtn.AddToClassList("rex-result-delete-btn");
                deleteBtn.tooltip = "Remove from list";

                var trashIcon = new VisualElement();
                trashIcon.AddToClassList("rex-result-delete-icon");
                deleteBtn.Add(trashIcon);
                row.Add(deleteBtn);

                _scrollView.Add(row);
            }
        }

        #region Extraction Utilities

        public static HashSet<Material> ExtractMaterials(IEnumerable<UnityEngine.Object> objects)
        {
            var results = new HashSet<Material>();
            if (objects == null) return results;

            foreach (var obj in objects)
            {
                ExtractMaterialsFromObject(obj, results);
            }
            return results;
        }

        public static void ExtractMaterialsFromObject(UnityEngine.Object obj, HashSet<Material> outMaterials)
        {
            if (obj == null || outMaterials == null) return;

            if (obj is Material mat)
            {
                outMaterials.Add(mat);
                return;
            }

            if (obj is GameObject go)
            {
                // Handles scene GameObjects, Prefab assets, and 3D Models
                var renderers = go.GetComponentsInChildren<Renderer>(true);
                foreach (var r in renderers)
                {
                    if (r == null || r.sharedMaterials == null) continue;
                    foreach (var sm in r.sharedMaterials)
                    {
                        if (sm != null) outMaterials.Add(sm);
                    }
                }
                return;
            }

            // Check if it's a project asset with a valid path (folder or prefab file)
            string path = AssetDatabase.GetAssetPath(obj);
            if (!string.IsNullOrEmpty(path))
            {
                ExtractMaterialsFromPath(path, outMaterials);
            }
        }

        public static void ExtractMaterialsFromPath(string path, HashSet<Material> outMaterials)
        {
            if (string.IsNullOrEmpty(path) || outMaterials == null) return;

            if (AssetDatabase.IsValidFolder(path))
            {
                // Find all materials in folder
                string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { path });
                foreach (var guid in matGuids)
                {
                    var p = AssetDatabase.GUIDToAssetPath(guid);
                    var m = AssetDatabase.LoadAssetAtPath<Material>(p);
                    if (m != null) outMaterials.Add(m);
                }

                // Find all prefabs in folder
                string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { path });
                foreach (var guid in prefabGuids)
                {
                    var p = AssetDatabase.GUIDToAssetPath(guid);
                    var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                    if (go != null)
                    {
                        var renderers = go.GetComponentsInChildren<Renderer>(true);
                        foreach (var r in renderers)
                        {
                            if (r == null || r.sharedMaterials == null) continue;
                            foreach (var sm in r.sharedMaterials)
                            {
                                if (sm != null) outMaterials.Add(sm);
                            }
                        }
                    }
                }
            }
            else if (path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go != null)
                {
                    var renderers = go.GetComponentsInChildren<Renderer>(true);
                    foreach (var r in renderers)
                    {
                        if (r == null || r.sharedMaterials == null) continue;
                        foreach (var sm in r.sharedMaterials)
                        {
                            if (sm != null) outMaterials.Add(sm);
                        }
                    }
                }
            }
            else if (path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m != null) outMaterials.Add(m);
            }
        }

        #endregion
    }
}
