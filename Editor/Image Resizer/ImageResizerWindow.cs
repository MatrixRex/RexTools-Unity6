using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using RexTools.Editor.Core;

namespace RexTools.ImageResizer.Editor
{
    public class ImageResizerWindow : EditorWindow
    {
        private const string PrefKeyFolder = "ImageResizer_FolderPath";
        private const string PrefKeySubfolders = "ImageResizer_Subfolders";
        private const string PrefKeyBackup = "ImageResizer_Backup";
        private const string PrefKeyPOT = "ImageResizer_EnforcePOT";
        private const string PrefKeyCheckMode = "ImageResizer_CheckMode";

        private string folderPath = "Assets";
        private bool includeSubfolders = true;
        private bool createBackup = true;
        private bool enforcePOT = false;
        private CheckTargetMode targetMode = CheckTargetMode.DefaultMaxSize;

        private List<ImageResizerItem> allScannedItems = new List<ImageResizerItem>();
        private string searchQuery = "";
        private FilterTab activeFilter = FilterTab.All;
        private bool showHelp = false;

        // UI References
        private VisualElement root;
        private VisualElement helpBox;
        private Button helpBtn;
        private RexFolderSelector folderSelector;
        private Toggle subfoldersToggle;
        private Toggle backupToggle;
        private Toggle potToggle;
        private DropdownField checkModeField;
        private Button scanBtn;
        private VisualElement resultsSummaryPanel;
        private VisualElement resultsTablePanel;
        private Label statTotalLabel;
        private Label statOversizedLabel;
        private Label statOptimalLabel;
        private Label statSavingsLabel;
        private VisualElement searchBarContainer;
        private RexSearchBar searchBar;
        private Button filterAllBtn;
        private Button filterOversizedBtn;
        private Button filterOptimalBtn;
        private Button selectAllBtn;
        private Button deselectAllBtn;
        private Button selectOversizedBtn;
        private ScrollView itemsScrollView;
        private Button clearBtn;
        private Button resizeBtn;

        private enum FilterTab
        {
            All,
            Oversized,
            Optimal
        }

        [MenuItem("Tools/Rex Tools/Image Resizer", false, 150)]
        public static void ShowWindow()
        {
            var window = GetWindow<ImageResizerWindow>("Image Resizer");
            window.minSize = new Vector2(380, 460);
            window.Show();
        }

        private void OnEnable()
        {
            folderPath = RexProjectPrefs.GetString("ImageResizer", PrefKeyFolder, "Assets");
            includeSubfolders = RexProjectPrefs.GetBool("ImageResizer", PrefKeySubfolders, true);
            createBackup = RexProjectPrefs.GetBool("ImageResizer", PrefKeyBackup, true);
            enforcePOT = RexProjectPrefs.GetBool("ImageResizer", PrefKeyPOT, false);
            targetMode = (CheckTargetMode)RexProjectPrefs.GetInt("ImageResizer", PrefKeyCheckMode, 0);
        }

        private void OnDisable()
        {
            RexProjectPrefs.SetString("ImageResizer", PrefKeyFolder, folderPath);
            RexProjectPrefs.SetBool("ImageResizer", PrefKeySubfolders, includeSubfolders);
            RexProjectPrefs.SetBool("ImageResizer", PrefKeyBackup, createBackup);
            RexProjectPrefs.SetBool("ImageResizer", PrefKeyPOT, enforcePOT);
            RexProjectPrefs.SetInt("ImageResizer", PrefKeyCheckMode, (int)targetMode);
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
                "Packages/com.matrixrex.rextools/Editor/Image Resizer/ImageResizerWindow.uss",
                "Assets/Editor/Image Resizer/ImageResizerWindow.uss");

            // Load UXML
            VisualTreeAsset uxml = LoadAsset<VisualTreeAsset>(
                "Packages/com.matrixrex.rextools/Editor/Image Resizer/ImageResizerWindow.uxml",
                "Assets/Editor/Image Resizer/ImageResizerWindow.uxml");

            if (uxml != null)
            {
                uxml.CloneTree(root);
            }
            else
            {
                var errorLabel = new Label("Failed to load ImageResizerWindow.uxml layout.");
                errorLabel.style.color = Color.red;
                root.Add(errorLabel);
                return;
            }

            BindUI();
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
                    RexProjectPrefs.SetString("ImageResizer", PrefKeyFolder, folderPath);
                };
                folderContainer.Add(folderSelector);
            }

            // Toggles
            subfoldersToggle = root.Q<Toggle>("subfolders-toggle");
            if (subfoldersToggle != null)
            {
                subfoldersToggle.value = includeSubfolders;
                subfoldersToggle.RegisterValueChangedCallback(e =>
                {
                    includeSubfolders = e.newValue;
                    RexProjectPrefs.SetBool("ImageResizer", PrefKeySubfolders, includeSubfolders);
                });
            }

            backupToggle = root.Q<Toggle>("backup-toggle");
            if (backupToggle != null)
            {
                backupToggle.value = createBackup;
                backupToggle.RegisterValueChangedCallback(e =>
                {
                    createBackup = e.newValue;
                    RexProjectPrefs.SetBool("ImageResizer", PrefKeyBackup, createBackup);
                });
            }

            potToggle = root.Q<Toggle>("pot-toggle");
            if (potToggle != null)
            {
                potToggle.value = enforcePOT;
                potToggle.RegisterValueChangedCallback(e =>
                {
                    enforcePOT = e.newValue;
                    RexProjectPrefs.SetBool("ImageResizer", PrefKeyPOT, enforcePOT);
                });
            }

            // Dropdown & Slider
            checkModeField = root.Q<DropdownField>("check-mode-field");
            if (checkModeField != null)
            {
                checkModeField.choices = new List<string> { "Default Max Size", "Active Platform Override" };
                checkModeField.index = (int)targetMode;
                checkModeField.RegisterValueChangedCallback(e =>
                {
                    targetMode = (CheckTargetMode)checkModeField.index;
                    RexProjectPrefs.SetInt("ImageResizer", PrefKeyCheckMode, (int)targetMode);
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
            statOversizedLabel = root.Q<Label>("stat-oversized");
            statOptimalLabel = root.Q<Label>("stat-optimal");
            statSavingsLabel = root.Q<Label>("stat-savings");

            // Search Bar
            searchBarContainer = root.Q<VisualElement>("search-bar-container");
            if (searchBarContainer != null)
            {
                searchBar = new RexSearchBar("Search textures by name...");
                searchBar.OnValueChanged += query =>
                {
                    searchQuery = query ?? "";
                    RefreshItemsView();
                };
                searchBarContainer.Add(searchBar);
            }

            // Filter Tabs
            filterAllBtn = root.Q<Button>("filter-all-btn");
            filterOversizedBtn = root.Q<Button>("filter-oversized-btn");
            filterOptimalBtn = root.Q<Button>("filter-optimal-btn");

            if (filterAllBtn != null) filterAllBtn.clicked += () => SetFilter(FilterTab.All);
            if (filterOversizedBtn != null) filterOversizedBtn.clicked += () => SetFilter(FilterTab.Oversized);
            if (filterOptimalBtn != null) filterOptimalBtn.clicked += () => SetFilter(FilterTab.Optimal);

            // Selection Helpers
            selectAllBtn = root.Q<Button>("select-all-btn");
            deselectAllBtn = root.Q<Button>("deselect-all-btn");
            selectOversizedBtn = root.Q<Button>("select-oversized-btn");

            if (selectAllBtn != null) selectAllBtn.clicked += () => SetSelectionState(item => true);
            if (deselectAllBtn != null) deselectAllBtn.clicked += () => SetSelectionState(item => false);
            if (selectOversizedBtn != null) selectOversizedBtn.clicked += () => SetSelectionState(item => item.IsOversized);

            // Items Container
            itemsScrollView = root.Q<ScrollView>("items-scroll-view");

            // Footer Buttons
            clearBtn = root.Q<Button>("clear-btn");
            resizeBtn = root.Q<Button>("resize-btn");

            if (clearBtn != null) clearBtn.clicked += ClearResults;
            if (resizeBtn != null) resizeBtn.clicked += ResizeSelected;
        }

        private void ScanFolder()
        {
            if (string.IsNullOrEmpty(folderPath))
            {
                EditorUtility.DisplayDialog("Image Resizer", "Please select a valid folder to scan.", "OK");
                return;
            }

            string diskPath = ImageResizerCore.ResolveDiskPath(folderPath);
            if (!Directory.Exists(diskPath))
            {
                EditorUtility.DisplayDialog("Image Resizer", $"Directory not found:\n{diskPath}", "OK");
                return;
            }

            try
            {
                EditorUtility.DisplayProgressBar("Scanning Images", "Reading image headers...", 0.1f);

                allScannedItems = ImageResizerCore.ScanFolder(
                    folderPath,
                    includeSubfolders,
                    targetMode,
                    enforcePOT,
                    (msg, progress) =>
                    {
                        EditorUtility.DisplayProgressBar("Scanning Images", msg, progress);
                    });
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            if (resultsSummaryPanel != null) resultsSummaryPanel.RemoveFromClassList("rex-hidden");
            if (resultsTablePanel != null) resultsTablePanel.RemoveFromClassList("rex-hidden");

            RefreshItemsView();
            UpdateStatsAndButtons();
        }

        private void ClearResults()
        {
            allScannedItems.Clear();
            if (resultsSummaryPanel != null) resultsSummaryPanel.AddToClassList("rex-hidden");
            if (resultsTablePanel != null) resultsTablePanel.AddToClassList("rex-hidden");
            if (itemsScrollView != null) itemsScrollView.Clear();
            UpdateStatsAndButtons();
        }

        private void SetFilter(FilterTab tab)
        {
            activeFilter = tab;
            filterAllBtn?.EnableInClassList("rex-filter-btn--active", activeFilter == FilterTab.All);
            filterOversizedBtn?.EnableInClassList("rex-filter-btn--active", activeFilter == FilterTab.Oversized);
            filterOptimalBtn?.EnableInClassList("rex-filter-btn--active", activeFilter == FilterTab.Optimal);
            RefreshItemsView();
        }

        private void SetSelectionState(Func<ImageResizerItem, bool> predicate)
        {
            foreach (var item in allScannedItems)
            {
                item.IsSelected = predicate(item);
            }
            RefreshItemsView();
            UpdateStatsAndButtons();
        }

        private void RefreshItemsView()
        {
            if (itemsScrollView == null) return;
            itemsScrollView.Clear();

            var visibleItems = allScannedItems.Where(item =>
            {
                // Tab filter
                if (activeFilter == FilterTab.Oversized && !item.IsOversized) return false;
                if (activeFilter == FilterTab.Optimal && item.IsOversized) return false;

                // Search query
                if (!string.IsNullOrEmpty(searchQuery) &&
                    item.FileName.IndexOf(searchQuery, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    return false;
                }

                return true;
            }).ToList();

            foreach (var item in visibleItems)
            {
                var row = CreateItemRow(item);
                itemsScrollView.Add(row);
            }

            UpdateStatsAndButtons();
        }

        private VisualElement CreateItemRow(ImageResizerItem item)
        {
            var row = new VisualElement();
            row.AddToClassList("rex-resizer-item");
            if (item.IsSelected) row.AddToClassList("rex-resizer-item--selected");

            // Checkbox
            var toggle = new Toggle { value = item.IsSelected };
            toggle.AddToClassList("rex-item-checkbox");
            toggle.RegisterValueChangedCallback(e =>
            {
                item.IsSelected = e.newValue;
                row.EnableInClassList("rex-resizer-item--selected", item.IsSelected);
                UpdateStatsAndButtons();
            });
            row.Add(toggle);

            // Icon
            var icon = new Image
            {
                image = AssetDatabase.GetCachedIcon(item.AssetPath) as Texture2D
            };
            icon.AddToClassList("rex-item-icon");
            row.Add(icon);

            // File Name (Clicking pings in Project)
            var nameLabel = new Label(item.FileName)
            {
                tooltip = $"{item.AssetPath}\n\nClick to highlight in Project view."
            };
            nameLabel.AddToClassList("rex-item-name");
            nameLabel.RegisterCallback<ClickEvent>(e =>
            {
                var obj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(item.AssetPath);
                if (obj != null)
                {
                    EditorGUIUtility.PingObject(obj);
                    Selection.activeObject = obj;
                }
            });
            row.Add(nameLabel);

            // Resolution
            string resText = item.IsOversized
                ? (item.SourceWidth == item.SourceHeight
                    ? $"{item.SourceWidth} → {item.TargetWidth}"
                    : $"{item.SourceWidth}×{item.SourceHeight} → {item.TargetWidth}×{item.TargetHeight}")
                : (item.SourceWidth == item.SourceHeight
                    ? $"{item.SourceWidth}"
                    : $"{item.SourceWidth}×{item.SourceHeight}");

            var resLabel = new Label(resText)
            {
                tooltip = $"Source: {item.SourceWidth} × {item.SourceHeight}\nImport Max Size: {item.MaxImportSize}\nTarget: {item.TargetWidth} × {item.TargetHeight}"
            };
            resLabel.AddToClassList("rex-item-dim");
            resLabel.style.width = 110;
            if (item.IsOversized) resLabel.AddToClassList("rex-item-dim--oversized");
            else resLabel.AddToClassList("rex-item-dim--optimal");
            row.Add(resLabel);

            // Disk Size
            var sizeLabel = new Label(item.FormattedOriginalSize);
            sizeLabel.AddToClassList("rex-item-size");
            row.Add(sizeLabel);

            // Status Badge
            string badgeText;
            switch (item.Status)
            {
                case ResizerItemStatus.Oversized:
                    badgeText = "Resize";
                    break;
                case ResizerItemStatus.Optimal:
                    badgeText = "Optimal";
                    break;
                case ResizerItemStatus.Success:
                    badgeText = "Done";
                    break;
                case ResizerItemStatus.Failed:
                    badgeText = "Error";
                    break;
                default:
                    badgeText = "Pending";
                    break;
            }

            var badge = new Label(badgeText)
            {
                tooltip = item.StatusMessage
            };
            badge.AddToClassList("rex-status-badge");
            switch (item.Status)
            {
                case ResizerItemStatus.Oversized:
                    badge.AddToClassList("rex-status-badge--oversized");
                    break;
                case ResizerItemStatus.Optimal:
                    badge.AddToClassList("rex-status-badge--optimal");
                    break;
                case ResizerItemStatus.Success:
                    badge.AddToClassList("rex-status-badge--success");
                    break;
                case ResizerItemStatus.Failed:
                    badge.AddToClassList("rex-status-badge--failed");
                    break;
                default:
                    badge.AddToClassList("rex-status-badge--pending");
                    break;
            }
            row.Add(badge);

            return row;
        }

        private void UpdateStatsAndButtons()
        {
            int total = allScannedItems.Count;
            int oversized = allScannedItems.Count(i => i.IsOversized);
            int optimal = total - oversized;
            int selected = allScannedItems.Count(i => i.IsSelected);
            long potentialSavings = allScannedItems.Where(i => i.IsSelected).Sum(i => i.EstimatedSavingsBytes);

            if (statTotalLabel != null) statTotalLabel.text = total.ToString();
            if (statOversizedLabel != null) statOversizedLabel.text = oversized.ToString();
            if (statOptimalLabel != null) statOptimalLabel.text = optimal.ToString();
            if (statSavingsLabel != null) statSavingsLabel.text = EditorUtility.FormatBytes(potentialSavings);

            if (filterAllBtn != null) filterAllBtn.text = $"All ({total})";
            if (filterOversizedBtn != null) filterOversizedBtn.text = $"Oversized ({oversized})";
            if (filterOptimalBtn != null) filterOptimalBtn.text = $"Optimal ({optimal})";

            if (resizeBtn != null)
            {
                resizeBtn.text = $"RESIZE SELECTED ({selected})";
                resizeBtn.SetEnabled(selected > 0);
            }
        }

        private void ResizeSelected()
        {
            var selectedItems = allScannedItems.Where(i => i.IsSelected).ToList();
            if (selectedItems.Count == 0)
                return;

            string backupNotice = createBackup
                ? "A safety backup of the original images will be saved in the 'TextureBackups' project folder."
                : "WARNING: Backup is currently DISABLED. Original files will be overwritten permanently.";

            bool confirmed = EditorUtility.DisplayDialog(
                "Confirm Batch Resize",
                $"You are about to resize {selectedItems.Count} image file(s) on disk.\n\n" +
                $"Target Max Size will match the Texture Import Settings.\n\n" +
                $"{backupNotice}\n\n" +
                "Proceed with resizing?",
                "Resize Images",
                "Cancel"
            );

            if (!confirmed)
                return;

            var options = new ResizeOptions
            {
                CreateBackup = createBackup,
                JpegQuality = 100,
                RoundToPowerOfTwo = enforcePOT,
                SyncImporterSettings = true
            };

            bool wasCanceled = false;
            long totalSavedBytes = 0;
            int successCount = 0;
            int failCount = 0;

            try
            {
                ImageResizerCore.BatchResize(
                    selectedItems,
                    options,
                    (current, total, item, result) =>
                    {
                        if (result.Success)
                        {
                            successCount++;
                            totalSavedBytes += Math.Max(0, result.OldSizeBytes - result.NewSizeBytes);
                        }
                        else
                        {
                            failCount++;
                        }

                        wasCanceled = EditorUtility.DisplayCancelableProgressBar(
                            "Resizing Images",
                            $"Resizing {item.FileName} ({current}/{total})...",
                            (float)current / total
                        );
                    },
                    () => wasCanceled
                );
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            RefreshItemsView();
            UpdateStatsAndButtons();

            string summaryMsg = $"Resizing finished!\n\n" +
                                $"• Successfully resized: {successCount}\n" +
                                $"• Failed: {failCount}\n" +
                                $"• Total disk space saved: {EditorUtility.FormatBytes(totalSavedBytes)}";

            if (createBackup)
            {
                summaryMsg += $"\n\nBackups saved to:\nTextureBackups/";
            }

            EditorUtility.DisplayDialog("Resize Complete", summaryMsg, "OK");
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
