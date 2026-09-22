using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEditor.UIElements;
using RexTools.Editor.Core;

namespace RexTools.GitIntegration.Editor
{
    public class GitIntegrationWindow : EditorWindow
    {
        private Label branchStatusLabel;
        private Label syncStatusLabel;
        private Button refreshStatusBtn;
        private string cachedCurrentBranch = "";

        private VisualElement branchesContainer;
        private ScrollView branchesScroll;
        private RexSearchBar branchSearchBar;
        private List<GitBranchInfo> cachedLocalBranches = new List<GitBranchInfo>();
        private List<string> cachedRemoteBranches = new List<string>();
        private string currentBranchFilter = "";
        
        private Button fetchBtn;
        private Button pullBtn;
        private Button pushBtn;
        private Button commitBtn;
        private Button discardBtn;
        private TextField commitMsgField;
        private ScrollView treeViewScroll;
        private ScrollView listViewScroll;
        private FolderTreeNode rootTreeNode;
        private readonly Dictionary<string, Toggle> flatFileToggles = new Dictionary<string, Toggle>();
        private Label changedFilesHeaderLabel;
        
        private VisualElement mainContentContainer;
        private VisualElement noRepoContainer;
        
        private bool isExecuting = false;
        private double lastFetchTime = 0.0f;
        private const double FetchInterval = 60.0; // 60 seconds

        private static readonly string[] SpinnerFrames = { "/", "-", "\\", "|" };
        private int spinnerIndex = 0;
        private double lastSpinnerTime = 0.0;

        private readonly HashSet<string> selectedFiles = new HashSet<string>();
        private HashSet<string> pendingSelectedGitPaths = null;
        private List<string> pendingSelectedFolders = null;
        private List<string> currentChangedFileLines = new List<string>();
        private List<string> rawChangedFileLines = new List<string>();

        private RexTabGroup tabGroup;
        private int currentTabIndex = 0; // 0 = Changes, 1 = History
        private HashSet<string> collapsedFolders = new HashSet<string>();
        private int updatingCheckboxesCount = 0;
        private Button expandAllBtn;
        private Button collapseAllBtn;
        private readonly Dictionary<string, Texture> iconCache = new Dictionary<string, Texture>();
        private bool isRefreshingStatus = false;

        private ScrollView historyScroll;
        private Button loadMoreBtn;
        private Button treeToggleBtn;
        private Button listToggleBtn;
        private int currentHistoryOffset = 0;
        private List<string> historyLines = new List<string>();
        private Label historyGraphHeaderCol;
        private float currentHistoryGraphWidth = 90f;
        private readonly List<GitGraphCell> renderedGraphCells = new List<GitGraphCell>();
        private VisualElement changesSubToggleContainer;
        private VisualElement changesContainer;
        private VisualElement operationsBox;
        private bool isFirstHistoryLoad = true;
        private int currentSubViewIndex = 0; // 0 = Tree, 1 = List
        private VisualElement pullBadge;
        private VisualElement pushBadge;
        private VisualElement mergeConflictBanner;
        private Label conflictCountBadge;
        private Label conflictDescLabel;
        private Button abortMergeBtn;
        private Button resolveOursBtn;
        private Button resolveTheirsBtn;
        private Button completeMergeBtn;
        private HashSet<string> currentConflictedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        [MenuItem("Tools/Rex Tools/Git Integration")]
        public static void ShowWindow()
        {
            var window = GetWindow<GitIntegrationWindow>("Git Integration");
            window.minSize = new Vector2(380, 390);
        }

        public static void RefreshAfterBranchOperation()
        {
            if (HasOpenInstances<GitIntegrationWindow>())
            {
                var window = GetWindow<GitIntegrationWindow>("Git Integration", false);
                if (window != null)
                {
                    _ = window.RefreshStatusAsync();
                    if (window.currentTabIndex == 2)
                    {
                        _ = window.RefreshBranchesTabAsync();
                    }
                }
            }
        }

        [MenuItem("Assets/Commit Selected", false, 2000)]
        private static void ContextMenuCommitSelected()
        {
            ExecuteContextMenuCommit(includeDependencies: false);
        }

        [MenuItem("Assets/Commit Selected", true)]
        private static bool ValidateContextMenuCommitSelected()
        {
            return Selection.objects != null && Selection.objects.Length > 0 && GitRunner.HasGitRepository();
        }

        [MenuItem("Assets/Commit Selected with Dependencies", false, 2001)]
        private static void ContextMenuCommitSelectedWithDependencies()
        {
            ExecuteContextMenuCommit(includeDependencies: true);
        }

        [MenuItem("Assets/Commit Selected with Dependencies", true)]
        private static bool ValidateContextMenuCommitSelectedWithDependencies()
        {
            return Selection.objects != null && Selection.objects.Length > 0 && GitRunner.HasGitRepository();
        }

        private static void ExecuteContextMenuCommit(bool includeDependencies)
        {
            var targetGitPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var targetFolders = new List<string>();

            if (Selection.objects != null)
            {
                var selectedAssetPaths = new List<string>();
                var folderAssetPaths = new List<string>();

                foreach (var obj in Selection.objects)
                {
                    string path = AssetDatabase.GetAssetPath(obj);
                    if (string.IsNullOrEmpty(path)) continue;

                    if (AssetDatabase.IsValidFolder(path))
                    {
                        folderAssetPaths.Add(path);
                        string gitFolder = ConvertAssetPathToGitPath(path);
                        targetFolders.Add(gitFolder);
                        targetGitPaths.Add(gitFolder);
                        targetGitPaths.Add(gitFolder + ".meta");
                    }
                    else
                    {
                        selectedAssetPaths.Add(path);
                        string gitFile = ConvertAssetPathToGitPath(path);
                        targetGitPaths.Add(gitFile);
                        targetGitPaths.Add(gitFile + ".meta");
                    }
                }

                if (includeDependencies)
                {
                    var allAssetPathsToQuery = new HashSet<string>(selectedAssetPaths, StringComparer.OrdinalIgnoreCase);

                    foreach (var folderPath in folderAssetPaths)
                    {
                        string[] guids = AssetDatabase.FindAssets("", new[] { folderPath });
                        foreach (var guid in guids)
                        {
                            string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                            if (!string.IsNullOrEmpty(assetPath) && !AssetDatabase.IsValidFolder(assetPath))
                            {
                                allAssetPathsToQuery.Add(assetPath);
                            }
                        }
                    }

                    if (allAssetPathsToQuery.Count > 0)
                    {
                        string[] dependencies = AssetDatabase.GetDependencies(allAssetPathsToQuery.ToArray(), recursive: true);
                        foreach (var depPath in dependencies)
                        {
                            if (string.IsNullOrEmpty(depPath)) continue;
                            string gitDep = ConvertAssetPathToGitPath(depPath);
                            targetGitPaths.Add(gitDep);
                            targetGitPaths.Add(gitDep + ".meta");
                        }
                    }
                }
            }

            OpenWithSelection(targetGitPaths, targetFolders);
        }

        public static void OpenWithSelection(HashSet<string> targetGitPaths, List<string> targetFolders)
        {
            var window = GetWindow<GitIntegrationWindow>("Git Integration");
            window.minSize = new Vector2(380, 390);
            window.pendingSelectedGitPaths = targetGitPaths;
            window.pendingSelectedFolders = targetFolders;
            window.SwitchMainTab(0);
            window.Show();
            window.Focus();
            _ = window.RefreshStatusAsync();
        }

        private static string ConvertAssetPathToGitPath(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath)) return string.Empty;
            assetPath = assetPath.Replace("\\", "/");
            string repoRoot = GitRunner.FindRepositoryRoot();
            if (string.IsNullOrEmpty(repoRoot)) return assetPath;

            string projectPath = Directory.GetCurrentDirectory().Replace("\\", "/");
            string fullPath = Path.Combine(projectPath, assetPath).Replace("\\", "/");

            if (fullPath.StartsWith(repoRoot, StringComparison.OrdinalIgnoreCase))
            {
                return fullPath.Substring(repoRoot.Length).TrimStart('/');
            }
            return assetPath;
        }

        private void OnEnable()
        {
            currentTabIndex = RexProjectPrefs.GetInt("GitIntegration", "CurrentTabIndex", 0);
            currentSubViewIndex = RexProjectPrefs.GetInt("GitIntegration", "CurrentSubViewIndex", 0);
            EditorApplication.update += OnEditorUpdate;
            lastFetchTime = EditorApplication.timeSinceStartup;
        }

        private void OnDisable()
        {
            RexProjectPrefs.SetInt("GitIntegration", "CurrentTabIndex", currentTabIndex);
            RexProjectPrefs.SetInt("GitIntegration", "CurrentSubViewIndex", currentSubViewIndex);
            EditorApplication.update -= OnEditorUpdate;
        }

        public void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            root.AddToClassList("rex-root-padding");

            // Load stylesheets
            LoadStyleSheet(root, "Packages/com.matrixrex.rextools/Editor/RexToolsStyles.uss", "Assets/Editor/RexToolsStyles.uss");
            LoadStyleSheet(root, "Packages/com.matrixrex.rextools/Editor/Git Integration/GitIntegrationStyles.uss", "Assets/Editor/Git Integration/GitIntegrationStyles.uss");

            // Load UXML
            VisualTreeAsset uxml = null;
            string[] possibleUxmlPaths = {
                "Packages/com.matrixrex.rextools/Editor/Git Integration/GitIntegrationWindow.uxml",
                "Assets/Editor/Git Integration/GitIntegrationWindow.uxml"
            };
            foreach (var path in possibleUxmlPaths)
            {
                uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path);
                if (uxml != null) break;
            }

            if (uxml != null)
            {
                uxml.CloneTree(root);
            }
            else
            {
                Debug.LogError("GitIntegrationWindow: Failed to load UXML layout.");
                return;
            }

            // --- BRANDED HEADER & HELP BOX ---
            var helpBox = new RexHelpBox(
                "Fetch: Fetch updates from remote tracking branch.",
                "Pull: Integrates remote branch updates to local.",
                "Commit: Stage modified files and commit changes.",
                "Push: Upload committed changes to remote repository.",
                "Branch Picker: Click the branch button to quickly switch branches.",
                "New Branch: Click '+ New' to create a branch from current or selected branch.",
                "Branches Tab: View, filter, switch, and delete local/remote branches."
            );

            var header = new RexHeader("Git Integration", showHelpButton: true);
            bool showHelp = false;
            header.OnHelpClicked += () => {
                showHelp = !showHelp;
                helpBox.ToggleVisibility();
                header.SetHelpButtonActive(showHelp);
            };

            root.Insert(0, header);
            root.Insert(1, helpBox);

            // Query elements
            mainContentContainer = root.Q<VisualElement>("main-content-container");
            noRepoContainer = root.Q<VisualElement>("no-repo-container");
            branchStatusLabel = root.Q<Label>("branch-status-label");
            syncStatusLabel = root.Q<Label>("sync-status-label");
            refreshStatusBtn = root.Q<Button>("refresh-status-btn");

            if (refreshStatusBtn != null) refreshStatusBtn.clicked += async () => await RefreshStatusAsync();

            var tabPlaceholder = root.Q<VisualElement>("tab-group-container");
            if (tabPlaceholder != null)
            {
                tabGroup = new RexTabGroup(new[] { "Changes", "History", "Branches" });
                tabGroup.OnTabChanged += SwitchMainTab;
                tabPlaceholder.Add(tabGroup);
            }

            fetchBtn = root.Q<Button>("fetch-btn");
            pullBtn = root.Q<Button>("pull-btn");
            pushBtn = root.Q<Button>("push-btn");
            commitBtn = root.Q<Button>("commit-btn");
            discardBtn = root.Q<Button>("discard-btn");
            commitMsgField = root.Q<TextField>("commit-msg-field");

            // Setup buttons with icons and labels
            SetupButtonWithIcon(fetchBtn, "Fetch", GetFetchIcon());
            SetupButtonWithIcon(pullBtn, "Pull", GetPullIcon());
            SetupButtonWithIcon(pushBtn, "Push", GetPushIcon());

            // Initialize and append badges to Pull and Push buttons
            pullBadge = new VisualElement();
            pullBadge.AddToClassList("git-btn-badge-dot");
            pullBadge.style.display = DisplayStyle.None;
            pullBtn.Add(pullBadge);

            pushBadge = new VisualElement();
            pushBadge.AddToClassList("git-btn-badge-dot");
            pushBadge.style.display = DisplayStyle.None;
            pushBtn.Add(pushBadge);


            // Bind button callbacks
            var scanBtn = root.Q<Button>("scan-btn");
            if (scanBtn != null) scanBtn.clicked += RefreshLayout;

            fetchBtn.clicked += async () => await RunFetchAsync(false);
            pullBtn.clicked += async () => await RunPullAsync();
            pushBtn.clicked += async () => await RunPushAsync();
            commitBtn.clicked += async () => await RunCommitAsync();
            discardBtn.clicked += async () => await RunDiscardSelectedAsync();

            // Query conflict banner elements
            mergeConflictBanner = root.Q<VisualElement>("merge-conflict-banner");
            conflictCountBadge = root.Q<Label>("conflict-count-badge");
            conflictDescLabel = root.Q<Label>("conflict-desc-label");
            abortMergeBtn = root.Q<Button>("abort-merge-btn");
            resolveOursBtn = root.Q<Button>("resolve-ours-btn");
            resolveTheirsBtn = root.Q<Button>("resolve-theirs-btn");
            completeMergeBtn = root.Q<Button>("complete-merge-btn");

            if (abortMergeBtn != null) abortMergeBtn.clicked += async () => await RunAbortMergeAsync();
            if (resolveOursBtn != null) resolveOursBtn.clicked += async () => await RunResolveAllOursAsync();
            if (resolveTheirsBtn != null) resolveTheirsBtn.clicked += async () => await RunResolveAllTheirsAsync();
            if (completeMergeBtn != null) completeMergeBtn.clicked += async () => await RunCompleteMergeAsync();

            // Dynamically build list inside the container placeholder
            var foldoutContainer = root.Q<VisualElement>("changed-files-foldout-container");
            if (foldoutContainer != null)
            {
                var listHeader = new VisualElement();
                listHeader.AddToClassList("git-list-header");

                changedFilesHeaderLabel = new Label("Changed Files");
                changedFilesHeaderLabel.AddToClassList("rex-section-label");
                changedFilesHeaderLabel.AddToClassList("git-list-header-label");
                listHeader.Add(changedFilesHeaderLabel);

                var buttonContainer = new VisualElement();
                buttonContainer.AddToClassList("git-header-btn-row");

                var selectAllBtn = new Button { text = "Select All" };
                selectAllBtn.AddToClassList("rex-button");
                selectAllBtn.AddToClassList("git-header-btn");
                selectAllBtn.AddToClassList("git-header-btn--left");
                selectAllBtn.clicked += SelectAllChangedFiles;

                var deselectAllBtn = new Button { text = "Deselect All" };
                deselectAllBtn.AddToClassList("rex-button");
                deselectAllBtn.AddToClassList("git-header-btn");
                deselectAllBtn.AddToClassList("git-header-btn--left");
                deselectAllBtn.clicked += DeselectAllChangedFiles;

                expandAllBtn = new Button { text = "Expand All" };
                expandAllBtn.AddToClassList("rex-button");
                expandAllBtn.AddToClassList("git-header-btn");
                expandAllBtn.AddToClassList("git-header-btn--left");
                expandAllBtn.clicked += ExpandAllFolders;

                collapseAllBtn = new Button { text = "Collapse All" };
                collapseAllBtn.AddToClassList("rex-button");
                collapseAllBtn.AddToClassList("git-header-btn");
                collapseAllBtn.clicked += CollapseAllFolders;

                buttonContainer.Add(selectAllBtn);
                buttonContainer.Add(deselectAllBtn);
                buttonContainer.Add(expandAllBtn);
                buttonContainer.Add(collapseAllBtn);
                listHeader.Add(buttonContainer);
                foldoutContainer.Add(listHeader);

                treeViewScroll = new ScrollView(ScrollViewMode.Vertical);
                treeViewScroll.AddToClassList("rex-result-list");
                treeViewScroll.AddToClassList("git-changed-files-scroll");

                listViewScroll = new ScrollView(ScrollViewMode.Vertical);
                listViewScroll.AddToClassList("rex-result-list");
                listViewScroll.AddToClassList("git-changed-files-scroll");

                foldoutContainer.Add(treeViewScroll);
                foldoutContainer.Add(listViewScroll);
            }

            // Build changes sub-toggle container
            changesSubToggleContainer = new VisualElement();
            changesSubToggleContainer.AddToClassList("git-changes-sub-toggle-container");
            
            var toggleLabel = new Label("View Mode:");
            toggleLabel.style.fontSize = 10;
            toggleLabel.style.color = new Color(0.6f, 0.6f, 0.6f);
            changesSubToggleContainer.Add(toggleLabel);

            treeToggleBtn = new Button { text = "Tree" };
            treeToggleBtn.AddToClassList("rex-button");
            treeToggleBtn.AddToClassList("git-changes-sub-toggle-btn");
            treeToggleBtn.clicked += () => SwitchChangesViewMode(0);
            changesSubToggleContainer.Add(treeToggleBtn);

            listToggleBtn = new Button { text = "List" };
            listToggleBtn.AddToClassList("rex-button");
            listToggleBtn.AddToClassList("git-changes-sub-toggle-btn");
            listToggleBtn.clicked += () => SwitchChangesViewMode(1);
            changesSubToggleContainer.Add(listToggleBtn);

            // Find main elements for containment
            changesContainer = new VisualElement();
            changesContainer.style.flexGrow = 1;

            var originalScroll = root.Q<ScrollView>("main-scroll-view");
            if (originalScroll != null)
            {
                originalScroll.parent.Insert(originalScroll.parent.IndexOf(originalScroll), changesContainer);
                changesContainer.Add(changesSubToggleContainer);
                changesContainer.Add(originalScroll);
            }

            operationsBox = root.Q<VisualElement>("main-content-container").Q<VisualElement>(null, "git-ops-box");

            // Build History Scroll Container
            historyScroll = new ScrollView(ScrollViewMode.Vertical);
            historyScroll.AddToClassList("git-history-scroll");
            historyScroll.style.display = DisplayStyle.None;

            // Build Branches Container
            branchesContainer = new VisualElement();
            branchesContainer.AddToClassList("git-branches-container");
            branchesContainer.style.display = DisplayStyle.None;

            var filterBar = new VisualElement();
            filterBar.AddToClassList("git-branches-filter-bar");

            branchSearchBar = new RexSearchBar("Filter branches...");
            branchSearchBar.AddToClassList("git-branches-search-bar");
            branchSearchBar.OnValueChanged += text =>
            {
                currentBranchFilter = text?.Trim() ?? "";
                RebuildBranchesUI();
            };
            filterBar.Add(branchSearchBar);

            var tabNewBranchBtn = new Button(() => GitCreateBranchWindow.Open(cachedCurrentBranch, RefreshAfterBranchOperation))
            {
                text = "+ New"
            };
            tabNewBranchBtn.AddToClassList("rex-button");
            tabNewBranchBtn.AddToClassList("git-branches-filter-btn");
            tabNewBranchBtn.tooltip = "Create a new branch";
            filterBar.Add(tabNewBranchBtn);

            var tabRefreshBtn = new Button(async () => await RefreshBranchesTabAsync())
            {
                text = "↻"
            };
            tabRefreshBtn.AddToClassList("rex-button");
            tabRefreshBtn.AddToClassList("git-branches-filter-btn");
            tabRefreshBtn.tooltip = "Refresh branches";
            filterBar.Add(tabRefreshBtn);

            branchesContainer.Add(filterBar);

            branchesScroll = new ScrollView(ScrollViewMode.Vertical);
            branchesScroll.AddToClassList("git-branches-scroll");
            branchesContainer.Add(branchesScroll);

            var mainContent = root.Q<VisualElement>("main-content-container");
            if (operationsBox != null)
            {
                operationsBox.parent.Insert(operationsBox.parent.IndexOf(operationsBox), historyScroll);
                operationsBox.parent.Insert(operationsBox.parent.IndexOf(operationsBox), branchesContainer);
            }
            else
            {
                mainContent.Add(historyScroll);
                mainContent.Add(branchesContainer);
            }

            RefreshLayout();
            tabGroup?.SetSelectedTabWithoutNotify(currentTabIndex);
            SwitchMainTab(currentTabIndex);
        }

        private void LoadStyleSheet(VisualElement root, string packagePath, string assetsPath)
        {
            StyleSheet styleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(packagePath);
            if (styleSheet == null)
            {
                styleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(assetsPath);
            }
            if (styleSheet != null)
            {
                root.styleSheets.Add(styleSheet);
            }
        }

        private async void RefreshLayout()
        {
            if (GitRunner.HasGitRepository())
            {
                mainContentContainer.RemoveFromClassList("rex-hidden");
                noRepoContainer.AddToClassList("rex-hidden");
                await RefreshStatusAsync();
            }
            else
            {
                mainContentContainer.AddToClassList("rex-hidden");
                noRepoContainer.RemoveFromClassList("rex-hidden");
            }
        }

        private async Task RefreshStatusAsync()
        {
            if (!GitRunner.HasGitRepository() || isExecuting || isRefreshingStatus) return;

            isRefreshingStatus = true;
            if (treeViewScroll != null && listViewScroll != null)
            {
                treeViewScroll.Clear();
                listViewScroll.Clear();

                var loadingLabel = new Label("Refreshing Git status... [/]");
                loadingLabel.AddToClassList("git-row-path");
                treeViewScroll.Add(loadingLabel);

                var loadingLabelList = new Label("Refreshing Git status... [/]");
                loadingLabelList.AddToClassList("git-row-path");
                listViewScroll.Add(loadingLabelList);
            }

            try
            {
                iconCache.Clear();
                AssetDatabase.Refresh();

                string branch = await GitRunner.GetCurrentBranchAsync();
                bool hasUpstream = await GitRunner.HasUpstreamBranchAsync();
                var (ahead, behind) = await GitRunner.GetSyncCountsAsync();

                cachedCurrentBranch = branch;
                if (branchStatusLabel != null) branchStatusLabel.text = branch;
                
                // Check merge and conflicts status
                bool isMergeInProgress = await GitRunner.IsMergeInProgressAsync();
                var conflictedList = isMergeInProgress ? await GitRunner.GetConflictedFilesAsync() : new List<string>();
                currentConflictedFiles = new HashSet<string>(conflictedList, StringComparer.OrdinalIgnoreCase);

                if (mergeConflictBanner != null)
                {
                    if (isMergeInProgress)
                    {
                        mergeConflictBanner.RemoveFromClassList("rex-hidden");
                        string mergeHeadInfo = await GitRunner.GetMergeHeadInfoAsync();
                        if (conflictCountBadge != null)
                        {
                            conflictCountBadge.text = $"{conflictedList.Count} conflict{(conflictedList.Count == 1 ? "" : "s")}";
                        }
                        if (conflictDescLabel != null)
                        {
                            conflictDescLabel.text = conflictedList.Count > 0
                                ? $"Merging: {mergeHeadInfo}. {conflictedList.Count} file(s) have unresolved conflicts."
                                : $"All conflicts resolved for: {mergeHeadInfo}. Ready to complete merge.";
                        }
                        if (completeMergeBtn != null)
                        {
                            completeMergeBtn.SetEnabled(conflictedList.Count == 0);
                        }
                    }
                    else
                    {
                        mergeConflictBanner.AddToClassList("rex-hidden");
                    }
                }

                // Rebuild the changed files list first to get correct count
                if (treeViewScroll != null)
                {
                    rawChangedFileLines = await GitRunner.GetChangedFilesAsync();
                    currentChangedFileLines = GitRunner.FilterAndDeduplicateChangedFiles(rawChangedFileLines);
                    RebuildChangedFilesListUI();
                }

                int modifiedCount = currentChangedFileLines.Count;
                
                string syncText = "";
                if (isMergeInProgress)
                {
                    syncText = $"⚠️ Merge in progress ({conflictedList.Count} conflict{(conflictedList.Count == 1 ? "" : "s")}).";
                }
                else if (!hasUpstream)
                {
                    if (ahead > 0)
                        syncText = $"Branch not published to remote ({ahead} unpushed commit{(ahead == 1 ? "" : "s")}).";
                    else
                        syncText = "Branch not published to remote (no upstream branch).";
                }
                else
                {
                    if (ahead == 0 && behind == 0)
                        syncText = "Local is up-to-date with remote.";
                    else
                        syncText = $"Ahead: {ahead} commits | Behind: {behind} commits.";
                }

                if (modifiedCount > 0)
                    syncText += $" ({modifiedCount} local uncommitted files)";
                else
                    syncText += " (Clean working directory)";

                syncStatusLabel.text = syncText;

                // Update notification badges (dots)
                if (tabGroup != null)
                {
                    tabGroup.SetTabBadge(0, modifiedCount > 0);
                    tabGroup.SetTabBadge(1, (!hasUpstream && ahead > 0) || ahead > 0 || behind > 0);
                }

                if (pullBadge != null)
                {
                    pullBadge.style.display = (hasUpstream && behind > 0) ? DisplayStyle.Flex : DisplayStyle.None;
                }

                if (pushBadge != null)
                {
                    pushBadge.style.display = (!hasUpstream || ahead > 0) ? DisplayStyle.Flex : DisplayStyle.None;
                }

                if (pushBtn != null)
                {
                    pushBtn.tooltip = !hasUpstream 
                        ? "Publish new branch to remote repository" 
                        : "Push committed changes to remote repository";
                }
                
                // Sync status to playmode toolbar button
                GitToolbarExtender.ForceRefresh();
            }
            finally
            {
                isRefreshingStatus = false;
            }
        }

        private void SwitchMainTab(int index)
        {
            currentTabIndex = index;
            RexProjectPrefs.SetInt("GitIntegration", "CurrentTabIndex", currentTabIndex);
            if (changesContainer != null)
            {
                changesContainer.style.display = index == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (historyScroll != null)
            {
                historyScroll.style.display = index == 1 ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (branchesContainer != null)
            {
                branchesContainer.style.display = index == 2 ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (operationsBox != null)
            {
                operationsBox.style.display = index == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (index == 0)
            {
                SwitchChangesViewMode(currentSubViewIndex);
            }
            else if (index == 1)
            {
                if (isFirstHistoryLoad)
                {
                    isFirstHistoryLoad = false;
                    _ = RefreshHistoryAsync(true);
                }
            }
            else if (index == 2)
            {
                if (cachedLocalBranches.Count > 0 || cachedRemoteBranches.Count > 0)
                {
                    RebuildBranchesUI();
                }
                _ = RefreshBranchesTabAsync();
            }
        }

        private void SwitchChangesViewMode(int viewMode)
        {
            currentSubViewIndex = viewMode;
            RexProjectPrefs.SetInt("GitIntegration", "CurrentSubViewIndex", currentSubViewIndex);
            if (treeToggleBtn != null && listToggleBtn != null)
            {
                if (viewMode == 0)
                {
                    treeToggleBtn.AddToClassList("git-changes-sub-toggle-btn--active");
                    listToggleBtn.RemoveFromClassList("git-changes-sub-toggle-btn--active");
                }
                else
                {
                    listToggleBtn.AddToClassList("git-changes-sub-toggle-btn--active");
                    treeToggleBtn.RemoveFromClassList("git-changes-sub-toggle-btn--active");
                }
            }

            if (expandAllBtn != null && collapseAllBtn != null)
            {
                expandAllBtn.style.display = viewMode == 0 ? DisplayStyle.Flex : DisplayStyle.None;
                collapseAllBtn.style.display = viewMode == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (treeViewScroll != null && listViewScroll != null)
            {
                treeViewScroll.style.display = viewMode == 0 ? DisplayStyle.Flex : DisplayStyle.None;
                listViewScroll.style.display = viewMode == 1 ? DisplayStyle.Flex : DisplayStyle.None;
            }

            SyncCheckboxStates();
        }

        private async Task RefreshHistoryAsync(bool resetOffset)
        {
            if (resetOffset)
            {
                currentHistoryOffset = 0;
                historyLines.Clear();
                renderedGraphCells.Clear();
                currentHistoryGraphWidth = 90f;
                if (historyScroll != null) historyScroll.Clear();
            }

            if (currentHistoryOffset == 0 && historyScroll != null)
            {
                var header = new VisualElement();
                header.AddToClassList("git-history-header");

                historyGraphHeaderCol = new Label("Graph") { style = { width = currentHistoryGraphWidth } };
                historyGraphHeaderCol.AddToClassList("git-history-header-cell");
                header.Add(historyGraphHeaderCol);

                var sCol = new Label("Commit") { style = { width = 70 } };
                sCol.AddToClassList("git-history-header-cell");
                header.Add(sCol);

                var mCol = new Label("Message") { style = { flexGrow = 1 } };
                mCol.AddToClassList("git-history-header-cell");
                header.Add(mCol);

                var dCol = new Label("Date") { style = { width = 90 } };
                dCol.AddToClassList("git-history-header-cell");
                header.Add(dCol);

                historyScroll.Add(header);
            }

            var newLines = await GitRunner.GetCommitHistoryAsync(currentHistoryOffset, 50);
            historyLines.AddRange(newLines);
            currentHistoryOffset += newLines.Count;

            RenderHistoryRows(newLines);

            if (newLines.Count == 50)
            {
                if (loadMoreBtn == null)
                {
                    loadMoreBtn = new Button(() => _ = RefreshHistoryAsync(false)) { text = "Load More" };
                    loadMoreBtn.AddToClassList("rex-button");
                    loadMoreBtn.AddToClassList("git-history-load-more-btn");
                }
                if (historyScroll != null)
                {
                    historyScroll.Remove(loadMoreBtn);
                    historyScroll.Add(loadMoreBtn);
                }
            }
            else if (loadMoreBtn != null && historyScroll != null)
            {
                historyScroll.Remove(loadMoreBtn);
            }
        }

        private void RenderHistoryRows(List<string> lines)
        {
            if (historyScroll == null) return;

            // Determine if any incoming line requires a wider graph cell
            float maxNeededWidth = currentHistoryGraphWidth;
            foreach (var line in lines)
            {
                string[] parts = line.Split('\t');
                string graphPart = parts.Length > 0 ? parts[0] : "";
                if (parts.Length > 1)
                {
                    int lastSpace = parts[0].LastIndexOf(' ');
                    if (lastSpace != -1) graphPart = parts[0].Substring(0, lastSpace);
                }
                float needed = Mathf.Max(90f, 16f + graphPart.Length * 9f);
                if (needed > maxNeededWidth) maxNeededWidth = needed;
            }

            if (maxNeededWidth > currentHistoryGraphWidth)
            {
                currentHistoryGraphWidth = maxNeededWidth;
                if (historyGraphHeaderCol != null)
                {
                    historyGraphHeaderCol.style.width = currentHistoryGraphWidth;
                }
                foreach (var cell in renderedGraphCells)
                {
                    cell.SetCellWidth(currentHistoryGraphWidth);
                }
            }

            foreach (var line in lines)
            {
                string[] parts = line.Split('\t');
                string graphPart = "";
                string sha = "";
                string message = "";
                string date = "";

                if (parts.Length == 1)
                {
                    graphPart = parts[0];
                }
                else if (parts.Length > 1)
                {
                    int lastSpace = parts[0].LastIndexOf(' ');
                    graphPart = lastSpace != -1 ? parts[0].Substring(0, lastSpace) : "";
                    sha = lastSpace != -1 ? parts[0].Substring(lastSpace + 1) : parts[0];
                    message = parts[1];
                    if (parts.Length > 3)
                    {
                        date = parts[3];
                    }
                }

                var row = new VisualElement();
                row.AddToClassList("git-history-row");
                bool isCommit = !string.IsNullOrEmpty(sha);
                if (!isCommit)
                {
                    row.AddToClassList("git-history-row--connector");
                }

                var gCell = new GitGraphCell(graphPart, isCommit, currentHistoryGraphWidth);
                renderedGraphCells.Add(gCell);
                row.Add(gCell);

                var sLabel = new Label(sha) { style = { width = 70 } };
                sLabel.AddToClassList("git-history-cell-sha");
                if (!string.IsNullOrEmpty(sha))
                {
                    string currentSha = sha;
                    sLabel.RegisterCallback<ClickEvent>(evt =>
                    {
                        GUIUtility.systemCopyBuffer = currentSha;
                        Log($"Copied commit SHA {currentSha} to clipboard.");
                    });
                }
                row.Add(sLabel);

                var mLabel = new Label(message) { style = { flexGrow = 1 } };
                mLabel.AddToClassList("git-history-cell-message");
                row.Add(mLabel);

                var dLabel = new Label(date) { style = { width = 90 } };
                dLabel.AddToClassList("git-history-cell-date");
                row.Add(dLabel);

                if (loadMoreBtn != null)
                {
                    historyScroll.Insert(historyScroll.IndexOf(loadMoreBtn), row);
                }
                else
                {
                    historyScroll.Add(row);
                }
            }
        }

        private void ExpandAllFolders()
        {
            collapsedFolders.Clear();
            if (rootTreeNode != null)
            {
                SetTreeExpandedRecursive(rootTreeNode, true);
            }
        }

        private void CollapseAllFolders()
        {
            foreach (var fileLine in currentChangedFileLines)
            {
                string cleanPath = GitRunner.GetFilePathFromLine(fileLine);
                var parents = GitRunner.GetParentDirectories(cleanPath);
                foreach (var parent in parents)
                {
                    collapsedFolders.Add(parent);
                }
            }
            if (rootTreeNode != null)
            {
                SetTreeExpandedRecursive(rootTreeNode, false);
            }
        }

        private void SetTreeExpandedRecursive(FolderTreeNode node, bool expanded)
        {
            foreach (var child in node.children)
            {
                if (child.isFolder)
                {
                    if (expanded)
                    {
                        collapsedFolders.Remove(child.fullPath);
                        if (child.arrowLabel != null) child.arrowLabel.text = "▼";
                        if (child.contentContainer != null) child.contentContainer.style.display = DisplayStyle.Flex;
                    }
                    else
                    {
                        collapsedFolders.Add(child.fullPath);
                        if (child.arrowLabel != null) child.arrowLabel.text = "▶";
                        if (child.contentContainer != null) child.contentContainer.style.display = DisplayStyle.None;
                    }
                    SetTreeExpandedRecursive(child, expanded);
                }
            }
        }

        private void SyncCheckboxStates()
        {
            updatingCheckboxesCount++;
            try
            {
                if (currentSubViewIndex == 0) // Tree View
                {
                    if (rootTreeNode != null)
                    {
                        SyncTreeCheckboxesRecursive(rootTreeNode);
                    }
                }
                else // List View
                {
                    foreach (var kvp in flatFileToggles)
                    {
                        if (kvp.Value != null)
                        {
                            kvp.Value.SetValueWithoutNotify(selectedFiles.Contains(kvp.Key));
                        }
                    }
                }
            }
            finally
            {
                updatingCheckboxesCount--;
            }
        }

        private bool SyncTreeCheckboxesRecursive(FolderTreeNode node)
        {
            bool allChecked = true;
            foreach (var child in node.children)
            {
                if (child.isFolder)
                {
                    bool childAllChecked = SyncTreeCheckboxesRecursive(child);
                    if (child.checkbox != null)
                    {
                        child.checkbox.SetValueWithoutNotify(childAllChecked);
                    }
                    if (!childAllChecked)
                    {
                        allChecked = false;
                    }
                }
                else
                {
                    bool isChecked = selectedFiles.Contains(child.cleanPath);
                    if (child.checkbox != null)
                    {
                        child.checkbox.SetValueWithoutNotify(isChecked);
                    }
                    if (!isChecked)
                    {
                        allChecked = false;
                    }
                }
            }
            return allChecked;
        }

        private void InsertPathIntoTree(FolderTreeNode root, string fileLine)
        {
            string cleanPath = GitRunner.GetFilePathFromLine(fileLine);
            string[] parts = cleanPath.Split('/');
            FolderTreeNode current = root;

            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                bool isLast = (i == parts.Length - 1);

                FolderTreeNode child = current.children.Find(c => c.name == part);
                if (child == null)
                {
                    child = new FolderTreeNode
                    {
                        name = part,
                        fullPath = string.Join("/", parts.Take(i + 1)),
                        isFolder = !isLast,
                        fileLine = isLast ? fileLine : null,
                        cleanPath = isLast ? cleanPath : null,
                        parent = current
                    };
                    current.children.Add(child);
                }
                current = child;
            }
        }

        private bool IsAllChildrenChecked(FolderTreeNode node)
        {
            if (node.children.Count == 0) return false;
            foreach (var child in node.children)
            {
                if (child.isFolder)
                {
                    if (child.checkbox != null && !child.checkbox.value) return false;
                }
                else
                {
                    if (!selectedFiles.Contains(child.cleanPath)) return false;
                }
            }
            return true;
        }

        private void SetCheckboxesRecursive(FolderTreeNode node, bool value)
        {
            updatingCheckboxesCount++;
            try
            {
                foreach (var child in node.children)
                {
                    if (child.checkbox != null) child.checkbox.SetValueWithoutNotify(value);
                    if (child.isFolder)
                    {
                        SetCheckboxesRecursive(child, value);
                    }
                    else
                    {
                        if (value)
                            selectedFiles.Add(child.cleanPath);
                        else
                            selectedFiles.Remove(child.cleanPath);
                    }
                }
            }
            finally
            {
                updatingCheckboxesCount--;
            }
        }

        private void UpdateParentCheckboxes(FolderTreeNode node)
        {
            updatingCheckboxesCount++;
            try
            {
                FolderTreeNode p = node.parent;
                while (p != null && p.parent != null) // parent.parent != null skips virtual root
                {
                    if (p.checkbox != null)
                    {
                        p.checkbox.SetValueWithoutNotify(IsAllChildrenChecked(p));
                    }
                    p = p.parent;
                }
            }
            finally
            {
                updatingCheckboxesCount--;
            }
        }

        private static void FocusAssetInProject(string cleanPath)
        {
            if (string.IsNullOrEmpty(cleanPath)) return;

            string repoRoot = GitRunner.FindRepositoryRoot();
            string fullPath = string.IsNullOrEmpty(repoRoot) ? cleanPath : Path.Combine(repoRoot, cleanPath).Replace("\\", "/");

            // If file does not exist on disk, do not attempt to focus
            if (!File.Exists(fullPath) && !Directory.Exists(fullPath))
            {
                return;
            }

            // 1. Try cleanPath directly
            UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(cleanPath);

            // 2. Try resolving relative to Unity project directory
            if (asset == null)
            {
                string projectDir = Directory.GetCurrentDirectory().Replace("\\", "/");
                if (fullPath.StartsWith(projectDir + "/", StringComparison.OrdinalIgnoreCase))
                {
                    string relativePath = fullPath.Substring(projectDir.Length).TrimStart('/');
                    asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(relativePath);
                }
            }

            // 3. Try resolving if path is within Packages
            if (asset == null && cleanPath.IndexOf("Packages/", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                int pkgIdx = cleanPath.IndexOf("Packages/", StringComparison.OrdinalIgnoreCase);
                string pkgRelative = cleanPath.Substring(pkgIdx);
                asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(pkgRelative);
            }

            // 4. Try finding by file name among project assets
            if (asset == null)
            {
                string fileName = Path.GetFileNameWithoutExtension(cleanPath);
                if (!string.IsNullOrEmpty(fileName))
                {
                    string[] guids = AssetDatabase.FindAssets(fileName);
                    foreach (var guid in guids)
                    {
                        string candidatePath = AssetDatabase.GUIDToAssetPath(guid);
                        if (candidatePath.EndsWith(cleanPath, StringComparison.OrdinalIgnoreCase) || 
                            cleanPath.EndsWith(candidatePath, StringComparison.OrdinalIgnoreCase))
                        {
                            asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(candidatePath);
                            if (asset != null) break;
                        }
                    }
                }
            }

            if (asset != null)
            {
                Selection.activeObject = asset;
                EditorGUIUtility.PingObject(asset);
                EditorUtility.FocusProjectWindow();
            }
        }

        private void RenderTree(FolderTreeNode node, VisualElement container, int indentLevel)
        {
            foreach (var child in node.children)
            {
                if (child.isFolder)
                {
                    var folderContainer = new VisualElement();

                    var folderRow = new VisualElement();
                    folderRow.AddToClassList("git-folder-row");
                    folderRow.style.paddingLeft = indentLevel * 12;

                    bool isCollapsed = collapsedFolders.Contains(child.fullPath);
                    var arrowLabel = new Label(isCollapsed ? "▶" : "▼");
                    arrowLabel.AddToClassList("git-folder-arrow");
                    arrowLabel.RegisterCallback<ClickEvent>(evt =>
                    {
                        if (collapsedFolders.Contains(child.fullPath))
                        {
                            collapsedFolders.Remove(child.fullPath);
                            arrowLabel.text = "▼";
                            child.contentContainer.style.display = DisplayStyle.Flex;
                        }
                        else
                        {
                            collapsedFolders.Add(child.fullPath);
                            arrowLabel.text = "▶";
                            child.contentContainer.style.display = DisplayStyle.None;
                        }
                        evt.StopPropagation();
                    });
                    folderRow.Add(arrowLabel);
                    child.arrowLabel = arrowLabel;

                    var toggle = new Toggle();
                    toggle.AddToClassList("git-row-checkbox");
                    toggle.value = IsAllChildrenChecked(child);
                    toggle.RegisterValueChangedCallback(evt =>
                    {
                        if (updatingCheckboxesCount > 0) return;
                        SetCheckboxesRecursive(child, evt.newValue);
                        UpdateParentCheckboxes(child);
                        UpdateCommitButtonState();
                    });
                    folderRow.Add(toggle);
                    child.checkbox = toggle;

                    var folderIcon = new Image();
                    folderIcon.image = EditorGUIUtility.IconContent("Folder Icon")?.image;
                    folderIcon.AddToClassList("git-row-icon");
                    folderRow.Add(folderIcon);

                    var nameLabel = new Label(child.name);
                    nameLabel.AddToClassList("rex-section-label");
                    nameLabel.style.marginBottom = 0;
                    nameLabel.style.marginLeft = 4;
                    nameLabel.AddToClassList("rex-result-name-btn");
                    folderRow.Add(nameLabel);

                    folderRow.RegisterCallback<ClickEvent>(e =>
                    {
                        if (e.target is Toggle || (e.target as VisualElement)?.GetFirstAncestorOfType<Toggle>() != null) return;
                        if (e.target == arrowLabel) return;

                        FocusAssetInProject(child.fullPath);
                    });

                    folderContainer.Add(folderRow);

                    var childContainer = new VisualElement();
                    childContainer.style.display = isCollapsed ? DisplayStyle.None : DisplayStyle.Flex;
                    folderContainer.Add(childContainer);
                    child.contentContainer = childContainer;

                    RenderTree(child, childContainer, indentLevel + 1);
                    container.Add(folderContainer);
                }
                else
                {
                    var row = new VisualElement();
                    row.AddToClassList("rex-result-item");
                    row.style.flexDirection = FlexDirection.Row;
                    row.style.alignItems = Align.Center;
                    row.style.paddingLeft = (indentLevel * 12) + 12;

                    var toggle = new Toggle();
                    toggle.value = selectedFiles.Contains(child.cleanPath);
                    toggle.AddToClassList("git-row-checkbox");
                    toggle.RegisterValueChangedCallback(evt =>
                    {
                        if (updatingCheckboxesCount > 0) return;
                        if (evt.newValue)
                            selectedFiles.Add(child.cleanPath);
                        else
                            selectedFiles.Remove(child.cleanPath);

                        UpdateParentCheckboxes(child);
                        UpdateCommitButtonState();
                    });
                    row.Add(toggle);
                    child.checkbox = toggle;

                    string prefix = child.fileLine.Substring(0, 2);
                    bool isConflict = currentConflictedFiles.Contains(child.cleanPath) ||
                                      prefix == "UU" || prefix == "AA" || prefix == "DD" || prefix.Contains("U");

                    var prefixLabel = new Label(isConflict ? "[!C]" : $"[{prefix.Trim()}]");
                    prefixLabel.AddToClassList("git-row-prefix");

                    if (isConflict)
                    {
                        prefixLabel.AddToClassList("git-row-prefix--conflict");
                        prefixLabel.tooltip = "Merge conflict. Click 'Resolve' to choose version.";
                    }
                    else if (prefix.Contains("M"))
                        prefixLabel.AddToClassList("git-row-prefix--modified");
                    else if (prefix.Contains("D"))
                        prefixLabel.AddToClassList("git-row-prefix--deleted");
                    else if (prefix.Contains("A") || prefix.Contains("?"))
                        prefixLabel.AddToClassList("git-row-prefix--added");
                    else
                        prefixLabel.AddToClassList("git-row-prefix--fallback");

                    row.Add(prefixLabel);

                    Texture iconTexture = GetAssetIcon(child.cleanPath);
                    if (iconTexture != null)
                    {
                        var assetIcon = new Image();
                        assetIcon.image = iconTexture;
                        assetIcon.AddToClassList("git-row-icon");
                        row.Add(assetIcon);
                    }

                    var pathLabel = new Label(child.name);
                    pathLabel.AddToClassList("rex-result-name-btn");
                    pathLabel.AddToClassList("git-row-path");

                    pathLabel.RegisterCallback<ClickEvent>(e =>
                    {
                        FocusAssetInProject(child.cleanPath);
                    });
                    row.Add(pathLabel);

                    row.RegisterCallback<ClickEvent>(e =>
                    {
                        if (e.target is Toggle || (e.target as VisualElement)?.GetFirstAncestorOfType<Toggle>() != null) return;
                        if (e.target is Button || (e.target as VisualElement)?.GetFirstAncestorOfType<Button>() != null) return;

                        FocusAssetInProject(child.cleanPath);
                    });

                    if (isConflict)
                    {
                        var resolveBtn = new Button(() => ShowConflictMenu(child.cleanPath)) { text = "Resolve ▾" };
                        resolveBtn.AddToClassList("rex-button");
                        resolveBtn.AddToClassList("git-conflict-resolve-btn");
                        row.Add(resolveBtn);
                        AttachConflictContextMenu(row, child.cleanPath);
                    }

                    container.Add(row);
                }
            }
        }

        private void RebuildChangedFilesListUI()
        {
            if (treeViewScroll == null || listViewScroll == null) return;
            
            treeViewScroll.Clear();
            listViewScroll.Clear();
            flatFileToggles.Clear();
            if (changedFilesHeaderLabel != null)
            {
                changedFilesHeaderLabel.text = $"Changed Files ({currentChangedFileLines.Count})";
            }

            if (currentChangedFileLines.Count == 0)
            {
                var cleanLabel = new Label("No changed files (Working directory clean)");
                cleanLabel.AddToClassList("git-row-path");
                treeViewScroll.Add(cleanLabel);
                
                var cleanLabelList = new Label("No changed files (Working directory clean)");
                cleanLabelList.AddToClassList("git-row-path");
                listViewScroll.Add(cleanLabelList);
                
                rootTreeNode = null;
                UpdateCommitButtonState();
                return;
            }

            // 1. Build and render Hierarchical Tree (into treeViewScroll)
            rootTreeNode = new FolderTreeNode { name = "Root", isFolder = true };
            foreach (var fileLine in currentChangedFileLines)
            {
                InsertPathIntoTree(rootTreeNode, fileLine);
            }
            RenderTree(rootTreeNode, treeViewScroll, 0);

            // 2. Build and render Flat List (into listViewScroll)
            foreach (var fileLine in currentChangedFileLines)
            {
                if (fileLine.Length < 3) continue;

                string prefix = fileLine.Substring(0, 2);
                string path = fileLine.Substring(2).Trim();
                string cleanPath = GitRunner.GetFilePathFromLine(fileLine);

                var row = new VisualElement();
                row.AddToClassList("rex-result-item");
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;

                // Checkbox (Tick)
                var toggle = new Toggle();
                toggle.AddToClassList("git-row-checkbox");
                toggle.RegisterValueChangedCallback(evt =>
                {
                    if (updatingCheckboxesCount > 0) return;
                    if (evt.newValue)
                    {
                        selectedFiles.Add(cleanPath);
                    }
                    else
                    {
                        selectedFiles.Remove(cleanPath);
                    }
                    UpdateCommitButtonState();
                });
                row.Add(toggle);
                flatFileToggles[cleanPath] = toggle;

                // Prefix Label
                bool isConflict = currentConflictedFiles.Contains(cleanPath) ||
                                  prefix == "UU" || prefix == "AA" || prefix == "DD" || prefix.Contains("U");

                var prefixLabel = new Label(isConflict ? "[!C]" : $"[{prefix.Trim()}]");
                prefixLabel.AddToClassList("git-row-prefix");

                if (isConflict)
                {
                    prefixLabel.AddToClassList("git-row-prefix--conflict");
                    prefixLabel.tooltip = "Merge conflict. Click 'Resolve' to choose version.";
                }
                else if (prefix.Contains("M"))
                    prefixLabel.AddToClassList("git-row-prefix--modified");
                else if (prefix.Contains("D"))
                    prefixLabel.AddToClassList("git-row-prefix--deleted");
                else if (prefix.Contains("A") || prefix.Contains("?"))
                    prefixLabel.AddToClassList("git-row-prefix--added");
                else
                    prefixLabel.AddToClassList("git-row-prefix--fallback");

                row.Add(prefixLabel);

                // Asset Icon
                Texture iconTexture = GetAssetIcon(cleanPath);
                if (iconTexture != null)
                {
                    var assetIcon = new Image();
                    assetIcon.image = iconTexture;
                    assetIcon.AddToClassList("git-row-icon");
                    row.Add(assetIcon);
                }

                // File path label
                var pathLabel = new Label(path);
                pathLabel.AddToClassList("rex-result-name-btn");
                pathLabel.AddToClassList("git-row-path");

                pathLabel.RegisterCallback<ClickEvent>(e =>
                {
                    FocusAssetInProject(cleanPath);
                });
                row.Add(pathLabel);

                row.RegisterCallback<ClickEvent>(e =>
                {
                    if (e.target is Toggle || (e.target as VisualElement)?.GetFirstAncestorOfType<Toggle>() != null) return;
                    if (e.target is Button || (e.target as VisualElement)?.GetFirstAncestorOfType<Button>() != null) return;

                    FocusAssetInProject(cleanPath);
                });

                if (isConflict)
                {
                    var resolveBtn = new Button(() => ShowConflictMenu(cleanPath)) { text = "Resolve ▾" };
                    resolveBtn.AddToClassList("rex-button");
                    resolveBtn.AddToClassList("git-conflict-resolve-btn");
                    row.Add(resolveBtn);
                    AttachConflictContextMenu(row, cleanPath);
                }

                listViewScroll.Add(row);
            }

            if (pendingSelectedGitPaths != null || pendingSelectedFolders != null)
            {
                ApplyPendingSelection();
            }
            else
            {
                var existingChangedPaths = new HashSet<string>(currentChangedFileLines.Select(GitRunner.GetFilePathFromLine), StringComparer.OrdinalIgnoreCase);
                selectedFiles.RemoveWhere(path => !existingChangedPaths.Contains(path));
            }

            // Sync visual states to current selection
            SyncCheckboxStates();

            // Setup active view visibility
            treeViewScroll.style.display = currentSubViewIndex == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            listViewScroll.style.display = currentSubViewIndex == 1 ? DisplayStyle.Flex : DisplayStyle.None;

            UpdateCommitButtonState();
        }

        private void ApplyPendingSelection()
        {
            selectedFiles.Clear();
            foreach (var fileLine in currentChangedFileLines)
            {
                string cleanPath = GitRunner.GetFilePathFromLine(fileLine);
                if (string.IsNullOrEmpty(cleanPath)) continue;

                bool shouldSelect = pendingSelectedGitPaths != null && pendingSelectedGitPaths.Contains(cleanPath);
                if (!shouldSelect && pendingSelectedFolders != null)
                {
                    foreach (var folder in pendingSelectedFolders)
                    {
                        if (cleanPath.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase))
                        {
                            shouldSelect = true;
                            break;
                        }
                    }
                }

                if (shouldSelect)
                {
                    selectedFiles.Add(cleanPath);
                }
            }

            pendingSelectedGitPaths = null;
            pendingSelectedFolders = null;
        }

        private void SelectAllChangedFiles()
        {
            selectedFiles.Clear();
            foreach (var fileLine in currentChangedFileLines)
            {
                string cleanPath = GitRunner.GetFilePathFromLine(fileLine);
                if (!string.IsNullOrEmpty(cleanPath))
                {
                    selectedFiles.Add(cleanPath);
                }
            }
            SyncCheckboxStates();
            UpdateCommitButtonState();
        }

        private void DeselectAllChangedFiles()
        {
            selectedFiles.Clear();
            SyncCheckboxStates();
            UpdateCommitButtonState();
        }

        private Texture GetAssetIcon(string cleanPath)
        {
            if (iconCache.TryGetValue(cleanPath, out Texture cachedIcon))
            {
                return cachedIcon;
            }

            Texture resolvedIcon = GetAssetIconDirect(cleanPath);
            iconCache[cleanPath] = resolvedIcon;
            return resolvedIcon;
        }

        private Texture GetAssetIconDirect(string cleanPath)
        {
            // 1. Explicitly check if it's a folder/directory first
            string repoRoot = GitRunner.FindRepositoryRoot();
            string fullPath = Path.Combine(repoRoot, cleanPath).Replace("\\", "/");
            if (Directory.Exists(fullPath) || string.IsNullOrEmpty(Path.GetExtension(cleanPath)))
            {
                return EditorGUIUtility.IconContent("Folder Icon")?.image;
            }

            // 2. Try to get the main asset type if the file exists on disk
            Type assetType = AssetDatabase.GetMainAssetTypeAtPath(cleanPath);
            if (assetType != null)
            {
                var content = EditorGUIUtility.ObjectContent(null, assetType);
                if (content != null && content.image != null)
                {
                    return content.image;
                }
            }

            // 3. Fallback based on extension (for deleted files or files not imported yet)
            string ext = Path.GetExtension(cleanPath).ToLowerInvariant();
            switch (ext)
            {
                case ".cs":
                    return EditorGUIUtility.ObjectContent(null, typeof(MonoScript))?.image;
                case ".prefab":
                    return EditorGUIUtility.IconContent("Prefab Icon")?.image ?? EditorGUIUtility.ObjectContent(null, typeof(GameObject))?.image;
                case ".unity":
                    return EditorGUIUtility.IconContent("SceneAsset Icon")?.image ?? EditorGUIUtility.ObjectContent(null, typeof(SceneAsset))?.image;
                case ".mat":
                    return EditorGUIUtility.ObjectContent(null, typeof(Material))?.image;
                case ".png":
                case ".jpg":
                case ".jpeg":
                case ".tga":
                case ".psd":
                case ".tif":
                case ".tiff":
                case ".bmp":
                case ".exr":
                    return EditorGUIUtility.ObjectContent(null, typeof(Texture2D))?.image;
                case ".mp3":
                case ".wav":
                case ".ogg":
                case ".aif":
                case ".aiff":
                    return EditorGUIUtility.ObjectContent(null, typeof(AudioClip))?.image;
                case ".txt":
                case ".json":
                case ".xml":
                case ".csv":
                case ".yaml":
                case ".md":
                case ".uss":
                case ".uxml":
                    return EditorGUIUtility.ObjectContent(null, typeof(TextAsset))?.image;
                case ".shader":
                case ".shaderview":
                case ".shadergraph":
                case ".subgraph":
                    return EditorGUIUtility.IconContent("Shader Icon")?.image ?? EditorGUIUtility.ObjectContent(null, typeof(Shader))?.image;
                case ".anim":
                    return EditorGUIUtility.ObjectContent(null, typeof(AnimationClip))?.image;
                case ".controller":
                    return EditorGUIUtility.ObjectContent(null, typeof(RuntimeAnimatorController))?.image;
                case ".fbx":
                case ".obj":
                case ".blend":
                    return EditorGUIUtility.ObjectContent(null, typeof(Mesh))?.image;
                default:
                    return EditorGUIUtility.IconContent("DefaultAsset Icon")?.image;
            }
        }

        private async Task RunDiscardSelectedAsync()
        {
            var selectedCleanPaths = new List<string>();
            foreach (var fileLine in currentChangedFileLines)
            {
                string cleanPath = GitRunner.GetFilePathFromLine(fileLine);
                if (selectedFiles.Contains(cleanPath))
                {
                    selectedCleanPaths.Add(cleanPath);
                }
            }

            if (selectedCleanPaths.Count == 0)
            {
                Log("No files selected to discard.");
                return;
            }

            string fileListStr = string.Join("\n", selectedCleanPaths);
            if (EditorUtility.DisplayDialog("Discard Selected Changes", 
                $"Are you sure you want to discard changes for the {selectedCleanPaths.Count} selected file(s)?\n\n{fileListStr}\n\nThis action cannot be undone.", 
                "Yes", "No"))
            {
                SetUIExecuting(true);
                Log("> Discarding selected files...");
                await GitRunner.DiscardChangesAsync(selectedCleanPaths, rawChangedFileLines);
                Log("Discard completed.");
                SetUIExecuting(false);
                await RefreshStatusAsync();
            }
        }

        private void OnEditorUpdate()
        {
            if (!GitRunner.HasGitRepository()) return;

            double currentTime = EditorApplication.timeSinceStartup;

            if (isExecuting || isRefreshingStatus)
            {
                if (currentTime - lastSpinnerTime > 0.15)
                {
                    lastSpinnerTime = currentTime;
                    spinnerIndex = (spinnerIndex + 1) % SpinnerFrames.Length;
                    string spinner = SpinnerFrames[spinnerIndex];
                    
                    if (isExecuting)
                    {
                        syncStatusLabel.text = $"Executing Git command... [{spinner}]";
                    }
                    else if (isRefreshingStatus)
                    {
                        syncStatusLabel.text = $"Refreshing Git status... [{spinner}]";
                        
                        // Update the text of the loading label in the scroll views
                        if (treeViewScroll != null && treeViewScroll.childCount > 0)
                        {
                            var label = treeViewScroll[0] as Label;
                            if (label != null && label.text.StartsWith("Refreshing Git status..."))
                            {
                                label.text = $"Refreshing Git status... [{spinner}]";
                            }
                        }
                        if (listViewScroll != null && listViewScroll.childCount > 0)
                        {
                            var label = listViewScroll[0] as Label;
                            if (label != null && label.text.StartsWith("Refreshing Git status..."))
                            {
                                label.text = $"Refreshing Git status... [{spinner}]";
                            }
                        }
                    }
                }
                return;
            }

            if (currentTime - lastFetchTime > FetchInterval)
            {
                lastFetchTime = currentTime;
                _ = RunFetchAsync(true); // run silent fetch in background
            }
        }

        private void SetUIExecuting(bool executing)
        {
            isExecuting = executing;
            fetchBtn.SetEnabled(!executing);
            pullBtn.SetEnabled(!executing);
            pushBtn.SetEnabled(!executing);
            commitMsgField.SetEnabled(!executing);

            if (executing)
            {
                commitBtn.SetEnabled(false);
                discardBtn.SetEnabled(false);
                if (abortMergeBtn != null) abortMergeBtn.SetEnabled(false);
                if (resolveOursBtn != null) resolveOursBtn.SetEnabled(false);
                if (resolveTheirsBtn != null) resolveTheirsBtn.SetEnabled(false);
                if (completeMergeBtn != null) completeMergeBtn.SetEnabled(false);
            }
            else
            {
                UpdateCommitButtonState();
                if (abortMergeBtn != null) abortMergeBtn.SetEnabled(true);
                if (resolveOursBtn != null) resolveOursBtn.SetEnabled(true);
                if (resolveTheirsBtn != null) resolveTheirsBtn.SetEnabled(true);
                if (completeMergeBtn != null) completeMergeBtn.SetEnabled(currentConflictedFiles.Count == 0);
            }

            // Set the global network flag on GitRunner
            GitRunner.IsRunningNetworkCommand = executing;
        }

        private void UpdateCommitButtonState()
        {
            if (isExecuting) return;

            bool hasSelected = false;
            foreach (var fileLine in currentChangedFileLines)
            {
                string cleanPath = GitRunner.GetFilePathFromLine(fileLine);
                if (selectedFiles.Contains(cleanPath))
                {
                    hasSelected = true;
                    break;
                }
            }

            commitBtn.SetEnabled(hasSelected);
            discardBtn.SetEnabled(hasSelected);
        }

        private Texture2D GetPullIcon()
        {
            return GetIcon("d_scrolldown", "scrolldown");
        }

        private Texture2D GetPushIcon()
        {
            return GetIcon("d_scrollup", "scrollup");
        }

        private Texture2D GetFetchIcon()
        {
            return GetIcon("d_Refresh", "Refresh");
        }

        private Texture2D GetIcon(params string[] names)
        {
            foreach (var name in names)
            {
                var tex = EditorGUIUtility.FindTexture(name);
                if (tex != null) return tex;

                var content = EditorGUIUtility.IconContent(name);
                if (content != null && content.image != null)
                {
                    return content.image as Texture2D;
                }
            }
            return null;
        }

        private void SetupButtonWithIcon(Button button, string labelText, Texture2D iconTexture)
        {
            if (button == null) return;
            
            button.Clear();
            button.text = "";
            button.style.position = Position.Relative;
            
            button.AddToClassList("rex-button");
            
            if (iconTexture != null)
            {
                button.AddToClassList("rex-button--with-icon");
                var iconImage = new Image { image = iconTexture, pickingMode = PickingMode.Ignore };
                iconImage.AddToClassList("rex-button__icon");
                button.Add(iconImage);
            }
            
            var label = new Label(labelText) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("rex-button__label");
            button.Add(label);
        }

        private void Log(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            Debug.Log($"[Git] {text}");
        }

        private void LogError(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            Debug.LogError($"[Git] {text}");
        }

        private async Task RunFetchAsync(bool silent)
        {
            if (isExecuting) return;
            if (!silent)
            {
                SetUIExecuting(true);
                Log("> git fetch");
            }

            var outputLines = new List<string>();
            int exitCode = await GitRunner.RunCommandAsync("fetch", 
                line => { if (!silent) { Log(line); outputLines.Add(line); } }, 
                line => { if (!silent) { Log(line); outputLines.Add(line); } }
            );

            if (!silent)
            {
                Log($"Fetch finished with exit code {exitCode}");
                SetUIExecuting(false);

                if (exitCode != 0)
                {
                    string errorSummary = outputLines.Count > 0 ? string.Join("\n", outputLines.TakeLast(5)) : "Unknown error.";
                    EditorUtility.DisplayDialog("Git Fetch Failed", 
                        $"Failed to fetch updates from remote repository (Exit Code: {exitCode}).\n\nDetails:\n{errorSummary}", 
                        "OK");
                }
                else
                {
                    EditorUtility.DisplayDialog("Git Fetch Succeeded", 
                        "Successfully fetched updates from remote tracking branches.", 
                        "OK");
                }
            }
            await RefreshStatusAsync();
        }

        private async Task RunPullAsync()
        {
            if (isExecuting) return;

            bool hasUpstream = await GitRunner.HasUpstreamBranchAsync();
            if (!hasUpstream)
            {
                string branch = await GitRunner.GetCurrentBranchAsync();
                EditorUtility.DisplayDialog("Git Pull", 
                    $"The current branch '{branch}' does not have a tracking branch on remote.\n\nPlease push/publish the branch first.", 
                    "OK");
                return;
            }

            SetUIExecuting(true);
            Log("> git pull");

            var outputLines = new List<string>();
            int exitCode = await GitRunner.RunCommandAsync("pull", 
                line => { Log(line); outputLines.Add(line); }, 
                line => { Log(line); outputLines.Add(line); }
            );
            Log($"Pull finished with exit code {exitCode}");
            
            SetUIExecuting(false);
            await RefreshStatusAsync();

            if (exitCode != 0)
            {
                string errorSummary = outputLines.Count > 0 ? string.Join("\n", outputLines.TakeLast(5)) : "Unknown error.";
                EditorUtility.DisplayDialog("Git Pull Failed", 
                    $"Failed to pull changes from remote repository (Exit Code: {exitCode}).\n\nDetails:\n{errorSummary}", 
                    "OK");
            }
            else
            {
                EditorUtility.DisplayDialog("Git Pull Succeeded", 
                    "Successfully pulled and merged changes from remote repository.", 
                    "OK");
            }
        }

        private async Task RunPushAsync()
        {
            if (isExecuting) return;

            bool hasUpstream = await GitRunner.HasUpstreamBranchAsync();
            string branch = await GitRunner.GetCurrentBranchAsync();
            string pushArgs = "push";
            bool isPublishingNewBranch = false;

            if (!hasUpstream)
            {
                string remote = await GitRunner.GetDefaultRemoteAsync();
                if (string.IsNullOrEmpty(remote))
                {
                    EditorUtility.DisplayDialog("Git Push Failed", 
                        "No remote repository is configured. Please configure a remote (e.g. 'origin') before pushing.", 
                        "OK");
                    return;
                }

                bool confirm = EditorUtility.DisplayDialog(
                    "Publish Branch",
                    $"The current branch '{branch}' has no tracking branch on remote '{remote}'.\n\nWould you like to publish this branch and set upstream to '{remote}/{branch}'?",
                    "Publish",
                    "Cancel"
                );
                if (!confirm)
                {
                    return;
                }

                pushArgs = $"push --set-upstream {remote} \"{branch}\"";
                isPublishingNewBranch = true;
            }

            SetUIExecuting(true);
            Log($"> git {pushArgs}");

            var outputLines = new List<string>();
            int exitCode = await GitRunner.RunCommandAsync(pushArgs, 
                line => { Log(line); outputLines.Add(line); }, 
                line => { Log(line); outputLines.Add(line); }
            );
            Log($"Push finished with exit code {exitCode}");
            
            SetUIExecuting(false);
            await RefreshStatusAsync();

            if (exitCode != 0)
            {
                // Fallback check: if standard git push failed specifically due to missing upstream
                bool isMissingUpstreamError = outputLines.Any(l => 
                    l.IndexOf("has no upstream branch", StringComparison.OrdinalIgnoreCase) >= 0 || 
                    l.IndexOf("--set-upstream", StringComparison.OrdinalIgnoreCase) >= 0);

                if (!isPublishingNewBranch && isMissingUpstreamError)
                {
                    string remote = await GitRunner.GetDefaultRemoteAsync();
                    if (!string.IsNullOrEmpty(remote))
                    {
                        bool retryPublish = EditorUtility.DisplayDialog(
                            "Publish Branch",
                            $"Push failed because branch '{branch}' has no upstream tracking branch on remote '{remote}'.\n\nWould you like to publish this branch to '{remote}' now?",
                            "Publish",
                            "Cancel"
                        );
                        if (retryPublish)
                        {
                            await RunPushUpstreamExplicitAsync(remote, branch);
                            return;
                        }
                    }
                }

                string errorSummary = outputLines.Count > 0 ? string.Join("\n", outputLines.TakeLast(5)) : "Unknown error.";
                EditorUtility.DisplayDialog("Git Push Failed", 
                    $"Failed to push changes to remote repository (Exit Code: {exitCode}).\n\nDetails:\n{errorSummary}", 
                    "OK");
            }
            else
            {
                string successMsg = isPublishingNewBranch
                    ? $"Successfully published and pushed branch '{branch}' to remote repository."
                    : "Successfully pushed committed changes to remote repository.";

                EditorUtility.DisplayDialog("Git Push Succeeded", 
                    successMsg, 
                    "OK");
            }
        }

        private async Task RunPushUpstreamExplicitAsync(string remote, string branch)
        {
            SetUIExecuting(true);
            string args = $"push --set-upstream {remote} \"{branch}\"";
            Log($"> git {args}");

            var outputLines = new List<string>();
            int exitCode = await GitRunner.RunCommandAsync(args, 
                line => { Log(line); outputLines.Add(line); }, 
                line => { Log(line); outputLines.Add(line); }
            );
            Log($"Push finished with exit code {exitCode}");

            SetUIExecuting(false);
            await RefreshStatusAsync();

            if (exitCode != 0)
            {
                string errorSummary = outputLines.Count > 0 ? string.Join("\n", outputLines.TakeLast(5)) : "Unknown error.";
                EditorUtility.DisplayDialog("Git Push Failed", 
                    $"Failed to publish branch to remote repository (Exit Code: {exitCode}).\n\nDetails:\n{errorSummary}", 
                    "OK");
            }
            else
            {
                EditorUtility.DisplayDialog("Git Push Succeeded", 
                    $"Successfully published and pushed branch '{branch}' to remote repository.", 
                    "OK");
            }
        }

        private async Task RunCommitAsync()
        {
            if (isExecuting) return;

            string message = commitMsgField.value.Trim();
            if (string.IsNullOrEmpty(message))
            {
                Log("Error: Commit message cannot be empty.");
                return;
            }

            var selectedCleanPaths = new List<string>();
            foreach (var fileLine in currentChangedFileLines)
            {
                string cleanPath = GitRunner.GetFilePathFromLine(fileLine);
                if (selectedFiles.Contains(cleanPath))
                {
                    selectedCleanPaths.Add(cleanPath);
                }
            }

            if (selectedCleanPaths.Count == 0)
            {
                Log("Error: No files selected to commit.");
                return;
            }

            SetUIExecuting(true);

            var outputLines = new List<string>();
            bool success = await GitRunner.CommitChangesAsync(
                selectedCleanPaths, 
                rawChangedFileLines, 
                message, 
                line => { Log(line); outputLines.Add(line); }, 
                line => { Log(line); outputLines.Add(line); }
            );

            if (success)
            {
                commitMsgField.value = "";
                EditorUtility.DisplayDialog("Commit Succeeded", 
                    "Selected changes have been successfully committed.", 
                    "OK");
            }
            else
            {
                string errorSummary = outputLines.Count > 0 ? string.Join("\n", outputLines.TakeLast(5)) : "Commit process failed.";
                EditorUtility.DisplayDialog("Commit Failed", 
                    $"Failed to commit changes.\n\nDetails:\n{errorSummary}", 
                    "OK");
            }

            SetUIExecuting(false);
            await RefreshStatusAsync();
        }



        private async Task SwitchBranchWithConfirmationAsync(string branchName)
        {
            if (isExecuting) return;

            string currentBranch = await GitRunner.GetCurrentBranchAsync();
            if (branchName.Equals(currentBranch, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            int modifiedCount = await GitRunner.GetModifiedFilesCountAsync();
            if (modifiedCount > 0)
            {
                bool proceed = EditorUtility.DisplayDialog(
                    "Uncommitted Changes",
                    $"You have {modifiedCount} uncommitted local change(s).\n\nSwitching branches might carry these changes over or fail if there are merge conflicts.\n\nDo you want to proceed with switching to '{branchName}'?",
                    "Switch Anyway",
                    "Cancel"
                );
                if (!proceed) return;
            }

            isExecuting = true;
            try
            {
                var (success, error) = await GitRunner.SwitchBranchAsync(branchName);
                if (success)
                {
                    AssetDatabase.Refresh();
                    await RefreshStatusAsync();
                    if (currentTabIndex == 2)
                    {
                        await RefreshBranchesTabAsync();
                    }
                    GitToolbarExtender.ForceRefresh();
                }
                else
                {
                    EditorUtility.DisplayDialog("Switch Branch Failed", string.IsNullOrEmpty(error) ? "Failed to switch branch." : error, "OK");
                }
            }
            finally
            {
                isExecuting = false;
            }
        }

        private async Task RefreshBranchesTabAsync()
        {
            if (branchesScroll == null || !GitRunner.HasGitRepository()) return;

            // Only show loading placeholder on cold start when no branches have been cached yet
            if (cachedLocalBranches.Count == 0 && cachedRemoteBranches.Count == 0)
            {
                branchesScroll.Clear();
                var loadingLabel = new Label("Loading branches...");
                loadingLabel.AddToClassList("git-row-path");
                branchesScroll.Add(loadingLabel);
            }

            var (localBranches, remoteBranches) = await GitRunner.GetAllBranchesDetailedAsync();
            cachedLocalBranches = localBranches;
            cachedRemoteBranches = remoteBranches;

            RebuildBranchesUI();
        }

        private void RebuildBranchesUI()
        {
            if (branchesScroll == null) return;
            branchesScroll.Clear();

            string filter = currentBranchFilter.ToLowerInvariant();

            var filteredLocal = string.IsNullOrEmpty(filter)
                ? cachedLocalBranches
                : cachedLocalBranches.Where(b => b.Name.ToLowerInvariant().Contains(filter)).ToList();

            // Active current branch sits at the very top above other local branches
            var orderedLocal = filteredLocal
                .OrderByDescending(b => b.IsCurrent)
                .ThenBy(b => b.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var filteredRemote = string.IsNullOrEmpty(filter)
                ? cachedRemoteBranches
                : cachedRemoteBranches.Where(r => r.ToLowerInvariant().Contains(filter)).ToList();

            // Local branches section
            var localHeader = new Label($"LOCAL BRANCHES ({orderedLocal.Count})");
            localHeader.AddToClassList("rex-section-label");
            localHeader.AddToClassList("git-branches-section-header");
            branchesScroll.Add(localHeader);

            if (orderedLocal.Count == 0)
            {
                var emptyLabel = new Label("No local branches match filter.");
                emptyLabel.AddToClassList("git-row-path");
                branchesScroll.Add(emptyLabel);
            }
            else
            {
                foreach (var b in orderedLocal)
                {
                    var row = CreateLocalBranchRow(b);
                    branchesScroll.Add(row);
                }
            }

            // Remote branches section
            var remoteHeader = new Label($"REMOTE BRANCHES ({filteredRemote.Count})");
            remoteHeader.AddToClassList("rex-section-label");
            remoteHeader.AddToClassList("git-branches-section-header");
            remoteHeader.style.marginTop = 12;
            branchesScroll.Add(remoteHeader);

            if (filteredRemote.Count == 0)
            {
                var emptyLabel = new Label("No remote branches match filter.");
                emptyLabel.AddToClassList("git-row-path");
                branchesScroll.Add(emptyLabel);
            }
            else
            {
                foreach (var r in filteredRemote)
                {
                    var row = CreateRemoteBranchRow(r);
                    branchesScroll.Add(row);
                }
            }
        }

        private VisualElement CreateLocalBranchRow(GitBranchInfo branch)
        {
            var row = new VisualElement();
            row.AddToClassList("git-branch-item-row");
            if (branch.IsCurrent)
            {
                row.AddToClassList("git-branch-item-row--current");
            }

            var icon = new Label(branch.IsCurrent ? "●" : "○");
            icon.AddToClassList("git-branch-item-icon");
            if (branch.IsCurrent) icon.AddToClassList("git-branch-item-icon--current");
            row.Add(icon);

            var nameLabel = new Label(branch.Name);
            nameLabel.AddToClassList("git-branch-name");
            if (branch.IsCurrent) nameLabel.AddToClassList("git-branch-name--current");
            row.Add(nameLabel);

            if (branch.IsCurrent)
            {
                var currentBadge = new Label("CURRENT");
                currentBadge.AddToClassList("git-branch-badge");
                currentBadge.AddToClassList("git-branch-badge--current");
                row.Add(currentBadge);
            }

            if (branch.HasUpstream)
            {
                var upstreamBadge = new Label(branch.Upstream);
                upstreamBadge.AddToClassList("git-branch-badge");
                upstreamBadge.AddToClassList("git-branch-badge--upstream");
                upstreamBadge.tooltip = $"Tracks {branch.Upstream}";
                row.Add(upstreamBadge);
            }
            else
            {
                var noUpstreamBadge = new Label("Unpublished");
                noUpstreamBadge.AddToClassList("git-branch-badge");
                noUpstreamBadge.AddToClassList("git-branch-badge--unpushed");
                noUpstreamBadge.tooltip = "No remote tracking branch configured";
                row.Add(noUpstreamBadge);
            }

            var btnGroup = new VisualElement();
            btnGroup.AddToClassList("git-branch-btn-group");

            if (!branch.IsCurrent)
            {
                var switchBtn = new Button(() => _ = SwitchBranchWithConfirmationAsync(branch.Name))
                {
                    text = "Switch"
                };
                switchBtn.AddToClassList("rex-button");
                switchBtn.AddToClassList("git-branch-action-btn");
                switchBtn.tooltip = $"Switch to '{branch.Name}'";
                btnGroup.Add(switchBtn);

                var mergeBtn = new Button(() => GitMergeWindow.Open(cachedCurrentBranch, branch.Name, RefreshAfterBranchOperation))
                {
                    text = "Merge"
                };
                mergeBtn.AddToClassList("rex-button");
                mergeBtn.AddToClassList("git-branch-action-btn");
                mergeBtn.AddToClassList("git-branch-merge-btn");
                mergeBtn.tooltip = $"Merge '{branch.Name}' into current branch '{cachedCurrentBranch}'";
                btnGroup.Add(mergeBtn);

                var deleteBtn = new Button(() => _ = DeleteBranchWithConfirmationAsync(branch.Name))
                {
                    text = "Delete"
                };
                deleteBtn.AddToClassList("rex-button");
                deleteBtn.AddToClassList("git-branch-action-btn");
                deleteBtn.AddToClassList("git-branch-delete-btn");
                deleteBtn.tooltip = $"Delete branch '{branch.Name}'";
                btnGroup.Add(deleteBtn);
            }

            row.Add(btnGroup);
            return row;
        }

        private VisualElement CreateRemoteBranchRow(string remoteBranch)
        {
            var row = new VisualElement();
            row.AddToClassList("git-branch-item-row");

            var icon = new Label("☁");
            icon.AddToClassList("git-branch-item-icon");
            icon.AddToClassList("git-branch-item-icon--remote");
            row.Add(icon);

            var nameLabel = new Label(remoteBranch);
            nameLabel.AddToClassList("git-branch-name");
            row.Add(nameLabel);

            var btnGroup = new VisualElement();
            btnGroup.AddToClassList("git-branch-btn-group");

            var checkoutBtn = new Button(() => _ = SwitchBranchWithConfirmationAsync(remoteBranch))
            {
                text = "Checkout"
            };
            checkoutBtn.AddToClassList("rex-button");
            checkoutBtn.AddToClassList("git-branch-action-btn");
            checkoutBtn.tooltip = $"Checkout '{remoteBranch}' as a tracking local branch";
            btnGroup.Add(checkoutBtn);

            var mergeBtn = new Button(() => GitMergeWindow.Open(cachedCurrentBranch, remoteBranch, RefreshAfterBranchOperation))
            {
                text = "Merge"
            };
            mergeBtn.AddToClassList("rex-button");
            mergeBtn.AddToClassList("git-branch-action-btn");
            mergeBtn.AddToClassList("git-branch-merge-btn");
            mergeBtn.tooltip = $"Merge '{remoteBranch}' into current branch '{cachedCurrentBranch}'";
            btnGroup.Add(mergeBtn);

            row.Add(btnGroup);
            return row;
        }

        private async Task DeleteBranchWithConfirmationAsync(string branchName)
        {
            bool confirm = EditorUtility.DisplayDialog(
                "Delete Branch",
                $"Are you sure you want to delete local branch '{branchName}'?",
                "Delete",
                "Cancel"
            );
            if (!confirm) return;

            var (success, error) = await GitRunner.DeleteBranchAsync(branchName, force: false);
            if (success)
            {
                await RefreshBranchesTabAsync();
            }
            else
            {
                // If branch not fully merged, ask to force delete
                if (error.IndexOf("not fully merged", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    bool force = EditorUtility.DisplayDialog(
                        "Force Delete Branch?",
                        $"Branch '{branchName}' is not fully merged.\n\nDo you want to force delete it (-D)? Any unmerged commits will be lost.",
                        "Force Delete",
                        "Cancel"
                    );
                    if (force)
                    {
                        var (forceSuccess, forceError) = await GitRunner.DeleteBranchAsync(branchName, force: true);
                        if (forceSuccess)
                        {
                            await RefreshBranchesTabAsync();
                        }
                        else
                        {
                            EditorUtility.DisplayDialog("Delete Branch Failed", forceError, "OK");
                        }
                    }
                }
                else
                {
                    EditorUtility.DisplayDialog("Delete Branch Failed", error, "OK");
                }
            }
        }

        private async Task RunAbortMergeAsync()
        {
            if (isExecuting) return;

            bool confirm = EditorUtility.DisplayDialog(
                "Abort Merge?",
                "Are you sure you want to abort the current merge?\n\nThis will discard all conflict resolutions and restore your branch to its pre-merge state.",
                "Abort Merge",
                "Cancel"
            );
            if (!confirm) return;

            SetUIExecuting(true);
            var (success, error) = await GitRunner.AbortMergeAsync(line => Log(line), err => Log(err));
            SetUIExecuting(false);

            if (success)
            {
                EditorUtility.DisplayDialog("Merge Aborted", "The merge has been successfully aborted.", "OK");
            }
            else
            {
                EditorUtility.DisplayDialog("Abort Merge Failed", error, "OK");
            }

            await RefreshStatusAsync();
        }

        private async Task RunResolveAllOursAsync()
        {
            if (isExecuting) return;

            bool confirm = EditorUtility.DisplayDialog(
                "Resolve All (Ours)?",
                "Are you sure you want to resolve ALL conflicting files by keeping 'Ours' (current branch version)?",
                "Resolve All",
                "Cancel"
            );
            if (!confirm) return;

            SetUIExecuting(true);
            await GitRunner.ResolveAllConflictsAsync(true);
            SetUIExecuting(false);
            await RefreshStatusAsync();
        }

        private async Task RunResolveAllTheirsAsync()
        {
            if (isExecuting) return;

            bool confirm = EditorUtility.DisplayDialog(
                "Resolve All (Theirs)?",
                "Are you sure you want to resolve ALL conflicting files by taking 'Theirs' (incoming branch version)?",
                "Resolve All",
                "Cancel"
            );
            if (!confirm) return;

            SetUIExecuting(true);
            await GitRunner.ResolveAllConflictsAsync(false);
            SetUIExecuting(false);
            await RefreshStatusAsync();
        }

        private async Task RunCompleteMergeAsync()
        {
            if (isExecuting) return;

            SetUIExecuting(true);
            var (success, error) = await GitRunner.ContinueMergeAsync(null, line => Log(line), err => Log(err));
            SetUIExecuting(false);

            if (success)
            {
                EditorUtility.DisplayDialog("Merge Completed", "The merge has been successfully committed and completed.", "OK");
            }
            else
            {
                EditorUtility.DisplayDialog("Complete Merge Failed", error, "OK");
            }

            await RefreshStatusAsync();
        }

        private void ShowConflictMenu(string cleanPath)
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Resolve with Ours (Keep Current)"), false, async () =>
            {
                await GitRunner.ResolveConflictWithOursAsync(cleanPath);
                await RefreshStatusAsync();
            });
            menu.AddItem(new GUIContent("Resolve with Theirs (Take Incoming)"), false, async () =>
            {
                await GitRunner.ResolveConflictWithTheirsAsync(cleanPath);
                await RefreshStatusAsync();
            });
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Mark as Resolved"), false, async () =>
            {
                await GitRunner.MarkConflictResolvedAsync(cleanPath);
                await RefreshStatusAsync();
            });
            menu.AddItem(new GUIContent("Open in External Editor"), false, () =>
            {
                string repoRoot = GitRunner.FindRepositoryRoot();
                if (!string.IsNullOrEmpty(repoRoot))
                {
                    string fullPath = Path.Combine(repoRoot, cleanPath);
                    if (File.Exists(fullPath))
                    {
                        EditorUtility.OpenWithDefaultApp(fullPath);
                    }
                }
            });
            menu.ShowAsContext();
        }

        private void AttachConflictContextMenu(VisualElement element, string cleanPath)
        {
            element.RegisterCallback<ContextClickEvent>(evt =>
            {
                ShowConflictMenu(cleanPath);
                evt.StopPropagation();
            });
        }

        private class FolderTreeNode
        {
            public string name;
            public string fullPath;
            public bool isFolder;
            public string fileLine;
            public string cleanPath;
            public List<FolderTreeNode> children = new List<FolderTreeNode>();
            public FolderTreeNode parent;
            
            // Cached UI Elements
            public VisualElement rowElement;
            public Toggle checkbox;
            public VisualElement contentContainer;
            public Label arrowLabel;
        }
    }
}
