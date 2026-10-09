using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using RexTools.Editor.Core;

namespace RexTools.ProjectScanner.Editor
{
    public class ProjectScannerWindow : EditorWindow
    {
        private const string PrefTool = "ProjectScanner";
        private const string PrefKeyFolder = "ProjectScanner_FolderPath";
        private const string PrefKeySubfolders = "ProjectScanner_Subfolders";
        private const string PrefKeySource = "ProjectScanner_Source";
        private const string PrefKeyMaxVerts = "ProjectScanner_MaxVertices";
        private const string PrefKeyLod0 = "ProjectScanner_Lod0Only";

        private const int RowHeight = 26;
        private const int MaxListHeight = 380;
        private const int TooltipMeshLimit = 20;

        private string folderPath = "Assets";
        private bool includeSubfolders = true;
        private MeshScanSource source = MeshScanSource.Models;
        private int maxVertices = 10000;
        private bool lod0Only = true;

        private List<MeshScanItem> allScannedItems = new List<MeshScanItem>();
        private List<MeshScanItem> visibleItems = new List<MeshScanItem>();
        private string searchQuery = "";
        private FilterTab activeFilter = FilterTab.All;
        private SortColumn sortColumn = SortColumn.Verts;
        private bool sortDescending = true;
        private bool showHelp = false;

        // UI References
        private VisualElement root;
        private VisualElement helpBox;
        private Button helpBtn;
        private RexFolderSelector folderSelector;
        private Toggle subfoldersToggle;
        private Toggle lod0Toggle;
        private DropdownField sourceField;
        private IntegerField maxVertsField;
        private Button scanBtn;
        private VisualElement resultsSummaryPanel;
        private VisualElement resultsTablePanel;
        private Label statTotalLabel;
        private Label statOverLabel;
        private Label statWithinLabel;
        private Label statVertsLabel;
        private RexSearchBar searchBar;
        private Button filterAllBtn;
        private Button filterOverBtn;
        private Button filterWithinBtn;
        private readonly Dictionary<SortColumn, Label> sortHeaders = new Dictionary<SortColumn, Label>();
        private ListView itemsList;
        private Button clearBtn;
        private Button selectOverBtn;

        private enum FilterTab
        {
            All,
            OverLimit,
            Within
        }

        private enum SortColumn
        {
            Name,
            Meshes,
            Verts,
            Tris
        }

        private static readonly Dictionary<SortColumn, string> SortHeaderText = new Dictionary<SortColumn, string>
        {
            { SortColumn.Name, "NAME" },
            { SortColumn.Meshes, "MESHES" },
            { SortColumn.Verts, "VERTS" },
            { SortColumn.Tris, "TRIS" }
        };

        [MenuItem("Tools/Rex Tools/Project Scanner", false, 155)]
        public static void ShowWindow()
        {
            var window = GetWindow<ProjectScannerWindow>("Project Scanner");
            window.minSize = new Vector2(420, 460);
            window.Show();
        }

        private void OnEnable()
        {
            folderPath = RexProjectPrefs.GetString(PrefTool, PrefKeyFolder, "Assets");
            includeSubfolders = RexProjectPrefs.GetBool(PrefTool, PrefKeySubfolders, true);
            source = (MeshScanSource)RexProjectPrefs.GetInt(PrefTool, PrefKeySource, 0);
            maxVertices = RexProjectPrefs.GetInt(PrefTool, PrefKeyMaxVerts, 10000);
            lod0Only = RexProjectPrefs.GetBool(PrefTool, PrefKeyLod0, true);
        }

        private void OnDisable()
        {
            RexProjectPrefs.SetString(PrefTool, PrefKeyFolder, folderPath);
            RexProjectPrefs.SetBool(PrefTool, PrefKeySubfolders, includeSubfolders);
            RexProjectPrefs.SetInt(PrefTool, PrefKeySource, (int)source);
            RexProjectPrefs.SetInt(PrefTool, PrefKeyMaxVerts, maxVertices);
            RexProjectPrefs.SetBool(PrefTool, PrefKeyLod0, lod0Only);
        }

        public void CreateGUI()
        {
            root = rootVisualElement;
            root.Clear();

            // Load Common RexTools Styles
            LoadStyleSheet(root,
                "Packages/com.matrixrex.rextools/Editor/RexToolsStyles.uss",
                "Assets/Editor/RexToolsStyles.uss");

            // Load Tool Specific Styles
            LoadStyleSheet(root,
                "Packages/com.matrixrex.rextools/Editor/Project Scanner/ProjectScannerWindow.uss",
                "Assets/Editor/Project Scanner/ProjectScannerWindow.uss");

            // Load UXML
            VisualTreeAsset uxml = LoadAsset<VisualTreeAsset>(
                "Packages/com.matrixrex.rextools/Editor/Project Scanner/ProjectScannerWindow.uxml",
                "Assets/Editor/Project Scanner/ProjectScannerWindow.uxml");

            if (uxml != null)
            {
                uxml.CloneTree(root);
            }
            else
            {
                var errorLabel = new Label("Failed to load ProjectScannerWindow.uxml layout.");
                errorLabel.style.color = Color.red;
                root.Add(errorLabel);
                return;
            }

            BindUI();
            UpdateSortHeaders();
            UpdateStatsAndButtons();
        }

        private void BindUI()
        {
            // Help
            helpBtn = root.Q<Button>("help-btn");
            helpBox = root.Q<VisualElement>("help-box");
            if (helpBtn != null && helpBox != null)
            {
                helpBtn.clicked += () =>
                {
                    showHelp = !showHelp;
                    helpBox.EnableInClassList("rex-hidden", !showHelp);
                    helpBtn.EnableInClassList("rex-help-btn--active", showHelp);
                };
            }

            // Folder Selector
            var folderContainer = root.Q<VisualElement>("folder-selector-container");
            if (folderContainer != null)
            {
                folderSelector = new RexFolderSelector();
                folderSelector.SetPathWithoutNotify(folderPath);
                folderSelector.OnValueChanged += path =>
                {
                    folderPath = path;
                    RexProjectPrefs.SetString(PrefTool, PrefKeyFolder, folderPath);
                };
                folderContainer.Add(folderSelector);
            }

            // Asset Types
            sourceField = root.Q<DropdownField>("source-field");
            if (sourceField != null)
            {
                sourceField.choices = new List<string> { "Models", "Prefabs", "Models & Prefabs" };
                sourceField.index = (int)source;
                sourceField.RegisterValueChangedCallback(e =>
                {
                    source = (MeshScanSource)sourceField.index;
                    RexProjectPrefs.SetInt(PrefTool, PrefKeySource, (int)source);
                });
            }

            // Max Vertices (re-evaluates results live)
            maxVertsField = root.Q<IntegerField>("max-verts-field");
            if (maxVertsField != null)
            {
                maxVertsField.value = maxVertices;
                maxVertsField.RegisterValueChangedCallback(e =>
                {
                    maxVertices = Mathf.Max(0, e.newValue);
                    if (e.newValue < 0) maxVertsField.SetValueWithoutNotify(maxVertices);
                    RexProjectPrefs.SetInt(PrefTool, PrefKeyMaxVerts, maxVertices);
                    RefreshItemsView();
                });
            }

            // Toggles
            subfoldersToggle = root.Q<Toggle>("subfolders-toggle");
            if (subfoldersToggle != null)
            {
                subfoldersToggle.value = includeSubfolders;
                subfoldersToggle.RegisterValueChangedCallback(e =>
                {
                    includeSubfolders = e.newValue;
                    RexProjectPrefs.SetBool(PrefTool, PrefKeySubfolders, includeSubfolders);
                });
            }

            lod0Toggle = root.Q<Toggle>("lod0-toggle");
            if (lod0Toggle != null)
            {
                lod0Toggle.value = lod0Only;
                lod0Toggle.RegisterValueChangedCallback(e =>
                {
                    lod0Only = e.newValue;
                    RexProjectPrefs.SetBool(PrefTool, PrefKeyLod0, lod0Only);
                });
            }

            // Scan Button
            scanBtn = root.Q<Button>("scan-btn");
            if (scanBtn != null)
            {
                scanBtn.clicked += ScanFolder;
            }

            // Results Panels
            resultsSummaryPanel = root.Q<VisualElement>("results-summary-panel");
            resultsTablePanel = root.Q<VisualElement>("results-table-panel");

            statTotalLabel = root.Q<Label>("stat-total");
            statOverLabel = root.Q<Label>("stat-over");
            statWithinLabel = root.Q<Label>("stat-within");
            statVertsLabel = root.Q<Label>("stat-verts");

            // Search Bar
            var searchBarContainer = root.Q<VisualElement>("search-bar-container");
            if (searchBarContainer != null)
            {
                searchBar = new RexSearchBar("Search objects by name...");
                searchBar.OnValueChanged += query =>
                {
                    searchQuery = query ?? "";
                    RefreshItemsView();
                };
                searchBarContainer.Add(searchBar);
            }

            // Filter Tabs
            filterAllBtn = root.Q<Button>("filter-all-btn");
            filterOverBtn = root.Q<Button>("filter-over-btn");
            filterWithinBtn = root.Q<Button>("filter-within-btn");

            if (filterAllBtn != null) filterAllBtn.clicked += () => SetFilter(FilterTab.All);
            if (filterOverBtn != null) filterOverBtn.clicked += () => SetFilter(FilterTab.OverLimit);
            if (filterWithinBtn != null) filterWithinBtn.clicked += () => SetFilter(FilterTab.Within);

            // Sortable Headers
            BindSortHeader("sort-name", SortColumn.Name);
            BindSortHeader("sort-meshes", SortColumn.Meshes);
            BindSortHeader("sort-verts", SortColumn.Verts);
            BindSortHeader("sort-tris", SortColumn.Tris);

            // Items List
            itemsList = root.Q<ListView>("items-list");
            if (itemsList != null)
            {
                itemsList.fixedItemHeight = RowHeight;
                itemsList.makeItem = MakeItemRow;
                itemsList.bindItem = (element, index) => BindItemRow(element, visibleItems[index]);
                itemsList.itemsSource = visibleItems;
            }

            // Footer Buttons
            clearBtn = root.Q<Button>("clear-btn");
            selectOverBtn = root.Q<Button>("select-over-btn");

            if (clearBtn != null) clearBtn.clicked += ClearResults;
            if (selectOverBtn != null) selectOverBtn.clicked += SelectOverLimit;
        }

        private void BindSortHeader(string name, SortColumn column)
        {
            var label = root.Q<Label>(name);
            if (label == null) return;

            sortHeaders[column] = label;
            label.RegisterCallback<ClickEvent>(e =>
            {
                if (sortColumn == column)
                {
                    sortDescending = !sortDescending;
                }
                else
                {
                    sortColumn = column;
                    sortDescending = column != SortColumn.Name;
                }
                UpdateSortHeaders();
                RefreshItemsView();
            });
        }

        private void UpdateSortHeaders()
        {
            foreach (var pair in sortHeaders)
            {
                bool active = pair.Key == sortColumn;
                pair.Value.text = active
                    ? $"{SortHeaderText[pair.Key]} {(sortDescending ? "▼" : "▲")}"
                    : SortHeaderText[pair.Key];
                pair.Value.EnableInClassList("project-scanner-sortable--active", active);
            }
        }

        private void ScanFolder()
        {
            string assetFolder = MeshScanCore.ToAssetPath(folderPath);
            if (string.IsNullOrEmpty(assetFolder) || !AssetDatabase.IsValidFolder(assetFolder))
            {
                EditorUtility.DisplayDialog("Project Scanner",
                    $"Please select a folder inside this project's Assets or Packages.\n\n{folderPath}", "OK");
                return;
            }

            var options = new MeshScanOptions
            {
                Recursive = includeSubfolders,
                Source = source,
                Lod0Only = lod0Only
            };

            try
            {
                allScannedItems = MeshScanCore.ScanFolder(
                    assetFolder,
                    options,
                    (msg, progress) => EditorUtility.DisplayCancelableProgressBar("Scanning Meshes", msg, progress));
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            if (resultsSummaryPanel != null) resultsSummaryPanel.RemoveFromClassList("rex-hidden");
            if (resultsTablePanel != null) resultsTablePanel.RemoveFromClassList("rex-hidden");

            RefreshItemsView();
        }

        private void ClearResults()
        {
            allScannedItems.Clear();
            if (resultsSummaryPanel != null) resultsSummaryPanel.AddToClassList("rex-hidden");
            if (resultsTablePanel != null) resultsTablePanel.AddToClassList("rex-hidden");
            RefreshItemsView();
        }

        private void SetFilter(FilterTab tab)
        {
            activeFilter = tab;
            filterAllBtn?.EnableInClassList("rex-filter-btn--active", activeFilter == FilterTab.All);
            filterOverBtn?.EnableInClassList("rex-filter-btn--active", activeFilter == FilterTab.OverLimit);
            filterWithinBtn?.EnableInClassList("rex-filter-btn--active", activeFilter == FilterTab.Within);
            RefreshItemsView();
        }

        private void RefreshItemsView()
        {
            IEnumerable<MeshScanItem> query = allScannedItems.Where(item =>
            {
                bool over = item.IsOverLimit(maxVertices);
                if (activeFilter == FilterTab.OverLimit && !over) return false;
                if (activeFilter == FilterTab.Within && over) return false;

                return string.IsNullOrEmpty(searchQuery) ||
                       item.FileName.IndexOf(searchQuery, StringComparison.OrdinalIgnoreCase) >= 0;
            });

            Func<MeshScanItem, IComparable> key;
            switch (sortColumn)
            {
                case SortColumn.Name: key = i => i.FileName; break;
                case SortColumn.Meshes: key = i => i.MeshCount; break;
                case SortColumn.Tris: key = i => i.TriangleCount; break;
                default: key = i => i.VertexCount; break;
            }
            query = sortDescending ? query.OrderByDescending(key) : query.OrderBy(key);

            visibleItems.Clear();
            visibleItems.AddRange(query);

            if (itemsList != null)
            {
                itemsList.style.height = Mathf.Clamp(visibleItems.Count * RowHeight, RowHeight, MaxListHeight);
                itemsList.RefreshItems();
            }

            UpdateStatsAndButtons();
        }

        private VisualElement MakeItemRow()
        {
            var row = new VisualElement();
            row.AddToClassList("project-scanner-item");

            var icon = new Image { name = "icon" };
            icon.AddToClassList("project-scanner-item-icon");
            row.Add(icon);

            // Name (click pings the asset in the Project view)
            var nameLabel = new Label { name = "name" };
            nameLabel.AddToClassList("project-scanner-item-name");
            nameLabel.RegisterCallback<ClickEvent>(e =>
            {
                if (!(row.userData is MeshScanItem item)) return;
                var obj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(item.AssetPath);
                if (obj != null)
                {
                    EditorGUIUtility.PingObject(obj);
                    Selection.activeObject = obj;
                }
            });
            row.Add(nameLabel);

            row.Add(MakeNumLabel("meshes", 50, 0));
            row.Add(MakeNumLabel("verts", 72, 0));
            row.Add(MakeNumLabel("tris", 72, 6));

            var badge = new Label { name = "badge" };
            badge.AddToClassList("rex-status-badge");
            row.Add(badge);

            return row;
        }

        private static Label MakeNumLabel(string name, int width, int marginRight)
        {
            var label = new Label { name = name };
            label.AddToClassList("project-scanner-item-num");
            label.style.width = width;
            label.style.marginRight = marginRight;
            return label;
        }

        private void BindItemRow(VisualElement row, MeshScanItem item)
        {
            row.userData = item;
            bool over = item.IsOverLimit(maxVertices);
            row.EnableInClassList("project-scanner-item--over", over);

            row.Q<Image>("icon").image = AssetDatabase.GetCachedIcon(item.AssetPath);

            var nameLabel = row.Q<Label>("name");
            nameLabel.text = item.FileName;
            nameLabel.tooltip = $"{item.AssetPath}\n\nClick to highlight in Project view.";

            var meshesLabel = row.Q<Label>("meshes");
            meshesLabel.text = item.MeshCount.ToString();
            meshesLabel.tooltip = BuildMeshBreakdown(item);

            var vertsLabel = row.Q<Label>("verts");
            vertsLabel.text = item.VertexCount.ToString("N0");
            vertsLabel.tooltip = $"{item.VertexCount:N0} vertices (limit {maxVertices:N0})";
            vertsLabel.EnableInClassList("project-scanner-item-num--over", over);
            vertsLabel.EnableInClassList("project-scanner-item-num--within", !over);

            row.Q<Label>("tris").text = item.TriangleCount.ToString("N0");

            var badge = row.Q<Label>("badge");
            badge.text = over ? "Over" : "OK";
            badge.tooltip = over
                ? $"{item.VertexCount - maxVertices:N0} vertices over the limit"
                : "Within the vertex limit";
            badge.EnableInClassList("rex-status-badge--over", over);
            badge.EnableInClassList("rex-status-badge--within", !over);
        }

        private static string BuildMeshBreakdown(MeshScanItem item)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"{item.MeshCount} mesh(es), sorted by vertex count:");
            foreach (var mesh in item.Meshes.Take(TooltipMeshLimit))
            {
                string meshName = mesh.MeshName == mesh.ObjectName ? mesh.ObjectName : $"{mesh.ObjectName} ({mesh.MeshName})";
                sb.AppendLine($"• {meshName}: {mesh.VertexCount:N0} verts, {mesh.TriangleCount:N0} tris");
            }
            if (item.MeshCount > TooltipMeshLimit)
                sb.AppendLine($"… and {item.MeshCount - TooltipMeshLimit} more");
            return sb.ToString().TrimEnd();
        }

        private void UpdateStatsAndButtons()
        {
            int total = allScannedItems.Count;
            int over = allScannedItems.Count(i => i.IsOverLimit(maxVertices));
            int within = total - over;
            long totalVerts = allScannedItems.Sum(i => i.VertexCount);

            if (statTotalLabel != null) statTotalLabel.text = total.ToString();
            if (statOverLabel != null) statOverLabel.text = over.ToString();
            if (statWithinLabel != null) statWithinLabel.text = within.ToString();
            if (statVertsLabel != null)
            {
                statVertsLabel.text = FormatCompact(totalVerts);
                statVertsLabel.tooltip = $"{totalVerts:N0} vertices across all scanned objects";
            }

            if (filterAllBtn != null) filterAllBtn.text = $"All ({total})";
            if (filterOverBtn != null) filterOverBtn.text = $"Over Limit ({over})";
            if (filterWithinBtn != null) filterWithinBtn.text = $"Within ({within})";

            if (selectOverBtn != null)
            {
                selectOverBtn.text = $"SELECT OVER LIMIT ({over})";
                selectOverBtn.SetEnabled(over > 0);
            }
        }

        private void SelectOverLimit()
        {
            var objects = allScannedItems
                .Where(i => i.IsOverLimit(maxVertices))
                .Select(i => AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(i.AssetPath))
                .Where(o => o != null)
                .ToArray();

            if (objects.Length == 0) return;

            Selection.objects = objects;
            EditorUtility.FocusProjectWindow();
        }

        private static string FormatCompact(long value)
        {
            if (value >= 1_000_000) return $"{value / 1_000_000f:0.##}M";
            if (value >= 10_000) return $"{value / 1_000f:0.#}K";
            return value.ToString("N0");
        }

        private static void LoadStyleSheet(VisualElement target, params string[] paths)
        {
            foreach (var path in paths)
            {
                var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(path);
                if (sheet != null)
                {
                    target.styleSheets.Add(sheet);
                    return;
                }
            }
        }

        private static T LoadAsset<T>(params string[] paths) where T : UnityEngine.Object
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
