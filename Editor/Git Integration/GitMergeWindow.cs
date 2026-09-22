using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace RexTools.GitIntegration.Editor
{
    /// <summary>
    /// Modal utility window for configuring and executing Git branch merges with preview and options.
    /// </summary>
    public class GitMergeWindow : EditorWindow
    {
        private const string PackagePath = "Packages/com.matrixrex.rextools/Editor/Git Integration/";
        private const string AssetsPath = "Assets/RexTools/Editor/Git Integration/";

        private Label targetBranchLabel;
        private DropdownField sourceBranchField;
        private Label previewCountLabel;
        private Label ffBadge;
        private ScrollView previewCommitsScroll;
        private Toggle fetchToggle;
        private DropdownField strategyField;
        private Toggle autostashToggle;
        private Label errorLabel;
        private Button cancelBtn;
        private Button mergeBtn;

        private string currentTargetBranch = "";
        private List<string> availableSourceBranches = new List<string>();
        private Action onMergeCompletedCallback;
        private bool isExecuting = false;
        private int previewTaskId = 0;

        private static readonly string[] StrategyChoices = 
        {
            "Default (Fast-forward if possible)",
            "No Fast-Forward (--no-ff)",
            "Squash (--squash)"
        };

        /// <summary>
        /// Opens the Merge Branch modal utility window.
        /// </summary>
        public static void Open(string targetBranch, string defaultSourceBranch = null, Action onMerged = null)
        {
            var window = GetWindow<GitMergeWindow>(true, "Merge Branch", true);
            window.minSize = new Vector2(420, 390);
            window.maxSize = new Vector2(580, 480);
            window.currentTargetBranch = targetBranch ?? "";
            window.onMergeCompletedCallback = onMerged;
            window.Initialize(defaultSourceBranch);
            window.Show();
        }

        private void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            root.Clear();

            LoadStyleSheet(root, "Packages/com.matrixrex.rextools/Editor/RexToolsStyles.uss", "Assets/RexTools/Editor/RexToolsStyles.uss");
            LoadStyleSheet(root, PackagePath + "GitIntegrationStyles.uss", AssetsPath + "GitIntegrationStyles.uss");

            VisualTreeAsset uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(PackagePath + "GitMergeWindow.uxml");
            if (uxml == null)
            {
                uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(AssetsPath + "GitMergeWindow.uxml");
            }

            if (uxml != null)
            {
                uxml.CloneTree(root);
            }
            else
            {
                Debug.LogError("GitMergeWindow: Failed to load UXML layout.");
                return;
            }

            targetBranchLabel = root.Q<Label>("target-branch-label");
            sourceBranchField = root.Q<DropdownField>("source-branch-field");
            previewCountLabel = root.Q<Label>("preview-count-label");
            ffBadge = root.Q<Label>("ff-badge");
            previewCommitsScroll = root.Q<ScrollView>("preview-commits-scroll");
            fetchToggle = root.Q<Toggle>("fetch-toggle");
            strategyField = root.Q<DropdownField>("strategy-field");
            autostashToggle = root.Q<Toggle>("autostash-toggle");
            errorLabel = root.Q<Label>("error-label");
            cancelBtn = root.Q<Button>("cancel-btn");
            mergeBtn = root.Q<Button>("merge-btn");

            if (targetBranchLabel != null)
            {
                targetBranchLabel.text = string.IsNullOrEmpty(currentTargetBranch) ? "--" : currentTargetBranch;
            }

            if (strategyField != null)
            {
                strategyField.choices = new List<string>(StrategyChoices);
                strategyField.value = StrategyChoices[0];
            }

            if (cancelBtn != null)
            {
                cancelBtn.clicked += Close;
            }

            if (mergeBtn != null)
            {
                mergeBtn.clicked += async () => await ExecuteMergeAsync();
                mergeBtn.SetEnabled(false);
            }

            if (sourceBranchField != null)
            {
                sourceBranchField.RegisterValueChangedCallback(evt =>
                {
                    _ = UpdateBranchPreviewAsync(evt.newValue);
                });
            }

            root.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.Escape)
                {
                    Close();
                    evt.StopPropagation();
                }
            });
        }

        private async void Initialize(string defaultSourceBranch)
        {
            if (!GitRunner.HasGitRepository()) return;

            if (string.IsNullOrEmpty(currentTargetBranch))
            {
                currentTargetBranch = await GitRunner.GetCurrentBranchAsync();
                if (targetBranchLabel != null)
                {
                    targetBranchLabel.text = currentTargetBranch;
                }
            }

            var (localBranches, remoteBranches) = await GitRunner.GetAllBranchesDetailedAsync();
            var sources = new List<string>();

            // Add local branches except current
            foreach (var b in localBranches)
            {
                if (!b.Name.Equals(currentTargetBranch, StringComparison.OrdinalIgnoreCase))
                {
                    sources.Add(b.Name);
                }
            }

            // Add remote branches except current HEAD/remote tracking equivalent
            foreach (var r in remoteBranches)
            {
                if (!r.EndsWith("/" + currentTargetBranch, StringComparison.OrdinalIgnoreCase))
                {
                    sources.Add(r);
                }
            }

            availableSourceBranches = sources;

            if (sourceBranchField != null)
            {
                sourceBranchField.choices = new List<string>(availableSourceBranches);
                
                string targetSelection = "";
                if (!string.IsNullOrEmpty(defaultSourceBranch) && availableSourceBranches.Contains(defaultSourceBranch))
                {
                    targetSelection = defaultSourceBranch;
                }
                else if (availableSourceBranches.Count > 0)
                {
                    targetSelection = availableSourceBranches[0];
                }

                sourceBranchField.value = targetSelection;
                if (!string.IsNullOrEmpty(targetSelection))
                {
                    _ = UpdateBranchPreviewAsync(targetSelection);
                }
            }

            // Check if dirty to guide auto-stash toggle default
            int modifiedCount = await GitRunner.GetModifiedFilesCountAsync();
            if (autostashToggle != null)
            {
                autostashToggle.value = modifiedCount > 0;
            }
        }

        private async Task UpdateBranchPreviewAsync(string sourceBranch)
        {
            if (string.IsNullOrEmpty(sourceBranch) || string.IsNullOrEmpty(currentTargetBranch))
            {
                if (previewCountLabel != null) previewCountLabel.text = "No source branch selected.";
                if (ffBadge != null) ffBadge.AddToClassList("rex-hidden");
                if (previewCommitsScroll != null) previewCommitsScroll.Clear();
                if (mergeBtn != null) mergeBtn.SetEnabled(false);
                return;
            }

            int taskId = ++previewTaskId;

            if (previewCountLabel != null) previewCountLabel.text = "Comparing branches...";
            if (ffBadge != null) ffBadge.AddToClassList("rex-hidden");
            if (mergeBtn != null)
            {
                mergeBtn.text = $"MERGE INTO {currentTargetBranch.ToUpperInvariant()}";
                mergeBtn.SetEnabled(false);
            }

            if (previewCommitsScroll != null)
            {
                previewCommitsScroll.Clear();
                var loadingLabel = new Label("Inspecting commits...");
                loadingLabel.AddToClassList("git-merge-commit-item-empty");
                previewCommitsScroll.Add(loadingLabel);
            }

            int count = await GitRunner.GetIncomingCommitCountAsync(sourceBranch);
            if (taskId != previewTaskId) return;

            var previews = await GitRunner.GetIncomingCommitsPreviewAsync(sourceBranch, 5);
            if (taskId != previewTaskId) return;

            bool canFF = await GitRunner.CanFastForwardAsync(sourceBranch);
            if (taskId != previewTaskId) return;

            if (previewCommitsScroll != null)
            {
                previewCommitsScroll.Clear();
            }

            if (count == 0)
            {
                if (previewCountLabel != null)
                {
                    previewCountLabel.text = $"Already up to date with '{sourceBranch}'.";
                }

                if (ffBadge != null)
                {
                    ffBadge.text = "Up to date";
                    ffBadge.RemoveFromClassList("rex-hidden");
                    ffBadge.RemoveFromClassList("git-merge-ff-badge--can-ff");
                    ffBadge.RemoveFromClassList("git-merge-ff-badge--needs-merge");
                }

                var emptyLabel = new Label($"No new commits in '{sourceBranch}' to merge into '{currentTargetBranch}'.");
                emptyLabel.AddToClassList("git-merge-commit-item-empty");
                previewCommitsScroll?.Add(emptyLabel);

                if (mergeBtn != null) mergeBtn.SetEnabled(false);
            }
            else
            {
                if (previewCountLabel != null)
                {
                    previewCountLabel.text = $"{count} incoming commit{(count == 1 ? "" : "s")} from '{sourceBranch}':";
                }

                if (ffBadge != null)
                {
                    ffBadge.text = canFF ? "Fast-Forward" : "Merge Commit";
                    ffBadge.RemoveFromClassList("rex-hidden");
                    if (canFF)
                    {
                        ffBadge.AddToClassList("git-merge-ff-badge--can-ff");
                        ffBadge.RemoveFromClassList("git-merge-ff-badge--needs-merge");
                    }
                    else
                    {
                        ffBadge.AddToClassList("git-merge-ff-badge--needs-merge");
                        ffBadge.RemoveFromClassList("git-merge-ff-badge--can-ff");
                    }
                }

                foreach (var line in previews)
                {
                    var item = new Label(line);
                    item.AddToClassList("git-merge-commit-item");
                    previewCommitsScroll?.Add(item);
                }

                if (count > previews.Count)
                {
                    var moreLabel = new Label($"...and {count - previews.Count} more commit{(count - previews.Count == 1 ? "" : "s")}");
                    moreLabel.AddToClassList("git-merge-commit-item-more");
                    previewCommitsScroll?.Add(moreLabel);
                }

                if (mergeBtn != null) mergeBtn.SetEnabled(true);
            }
        }

        private async Task ExecuteMergeAsync()
        {
            if (isExecuting) return;

            string source = sourceBranchField?.value;
            if (string.IsNullOrEmpty(source)) return;

            isExecuting = true;
            if (mergeBtn != null)
            {
                mergeBtn.SetEnabled(false);
                mergeBtn.text = "MERGING...";
            }
            if (cancelBtn != null) cancelBtn.SetEnabled(false);
            if (errorLabel != null) errorLabel.AddToClassList("rex-hidden");

            try
            {
                var strategy = GitMergeStrategy.Default;
                if (strategyField != null)
                {
                    if (strategyField.value == StrategyChoices[1])
                        strategy = GitMergeStrategy.NoFastForward;
                    else if (strategyField.value == StrategyChoices[2])
                        strategy = GitMergeStrategy.Squash;
                }

                var options = new GitMergeOptions
                {
                    FetchBeforeMerge = fetchToggle != null && fetchToggle.value,
                    Strategy = strategy,
                    AutoStash = autostashToggle != null && autostashToggle.value
                };

                var (result, message) = await GitRunner.MergeBranchAsync(
                    source, 
                    options, 
                    line => Debug.Log($"[Git] {line}"), 
                    err => Debug.LogWarning($"[Git] {err}")
                );

                if (result == GitMergeResult.Success || result == GitMergeResult.FastForward)
                {
                    EditorUtility.DisplayDialog("Merge Succeeded", message, "OK");
                    onMergeCompletedCallback?.Invoke();
                    Close();
                }
                else if (result == GitMergeResult.AlreadyUpToDate)
                {
                    EditorUtility.DisplayDialog("Already Up to Date", message, "OK");
                    Close();
                }
                else if (result == GitMergeResult.Conflicts)
                {
                    EditorUtility.DisplayDialog(
                        "Merge Conflicts Detected", 
                        $"{message}\n\nPlease resolve the conflicted files in the Git Integration window and complete the merge, or abort.", 
                        "OK"
                    );
                    onMergeCompletedCallback?.Invoke();
                    Close();
                }
                else
                {
                    if (errorLabel != null)
                    {
                        errorLabel.text = message;
                        errorLabel.RemoveFromClassList("rex-hidden");
                    }
                    else
                    {
                        EditorUtility.DisplayDialog("Merge Failed", message, "OK");
                    }
                }
            }
            finally
            {
                isExecuting = false;
                if (cancelBtn != null) cancelBtn.SetEnabled(true);
                if (mergeBtn != null)
                {
                    mergeBtn.SetEnabled(true);
                    mergeBtn.text = $"MERGE INTO {currentTargetBranch.ToUpperInvariant()}";
                }
            }
        }

        private void LoadStyleSheet(VisualElement root, string packagePath, string assetsPath)
        {
            var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(packagePath);
            if (sheet == null)
            {
                sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(assetsPath);
            }
            if (sheet != null)
            {
                root.styleSheets.Add(sheet);
            }
        }
    }
}
