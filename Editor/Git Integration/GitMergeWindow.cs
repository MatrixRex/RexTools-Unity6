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
        private Label commitHashLabel;
        private Label commitIncomingBadge;
        private Label commitMsgLabel;
        private Label commitMetaLabel;
        private Toggle autostashToggle;
        private Label errorLabel;
        private Button cancelBtn;
        private Button mergeBtn;

        private string currentTargetBranch = "";
        private List<string> availableSourceBranches = new List<string>();
        private Action onMergeCompletedCallback;
        private bool isExecuting = false;
        private int previewTaskId = 0;

        /// <summary>
        /// Opens the Merge Branch modal utility window.
        /// </summary>
        public static void Open(string targetBranch, string defaultSourceBranch = null, Action onMerged = null)
        {
            var window = GetWindow<GitMergeWindow>(true, "Merge Branch", true);
            window.minSize = new Vector2(380, 260);
            window.maxSize = new Vector2(580, 460);
            window.currentTargetBranch = targetBranch ?? "";
            window.onMergeCompletedCallback = onMerged;
            window.SetTargetBranch(targetBranch);
            window.Initialize(defaultSourceBranch);
            window.Show();
        }

        private void SetTargetBranch(string branch)
        {
            currentTargetBranch = branch ?? "";
            if (targetBranchLabel != null)
            {
                targetBranchLabel.text = string.IsNullOrEmpty(currentTargetBranch) ? "--" : currentTargetBranch;
            }
            if (mergeBtn != null)
            {
                mergeBtn.text = string.IsNullOrEmpty(currentTargetBranch) ? "MERGE BRANCH" : $"MERGE INTO {currentTargetBranch.ToUpperInvariant()}";
            }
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
            commitHashLabel = root.Q<Label>("commit-hash-label");
            commitIncomingBadge = root.Q<Label>("commit-incoming-badge");
            commitMsgLabel = root.Q<Label>("commit-msg-label");
            commitMetaLabel = root.Q<Label>("commit-meta-label");
            autostashToggle = root.Q<Toggle>("autostash-toggle");
            errorLabel = root.Q<Label>("error-label");
            cancelBtn = root.Q<Button>("cancel-btn");
            mergeBtn = root.Q<Button>("merge-btn");

            SetTargetBranch(currentTargetBranch);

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
                    _ = UpdateSourceCommitInfoAsync(evt.newValue);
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
            }
            SetTargetBranch(currentTargetBranch);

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
                    _ = UpdateSourceCommitInfoAsync(targetSelection);
                }
            }

            // Check if dirty to guide auto-stash toggle default
            int modifiedCount = await GitRunner.GetModifiedFilesCountAsync();
            if (autostashToggle != null)
            {
                autostashToggle.value = modifiedCount > 0;
            }
        }

        private async Task UpdateSourceCommitInfoAsync(string sourceBranch)
        {
            if (string.IsNullOrEmpty(sourceBranch) || string.IsNullOrEmpty(currentTargetBranch))
            {
                if (commitHashLabel != null) commitHashLabel.text = "-------";
                if (commitIncomingBadge != null)
                {
                    commitIncomingBadge.text = "No selection";
                    commitIncomingBadge.RemoveFromClassList("git-merge-incoming-badge--incoming");
                    commitIncomingBadge.AddToClassList("git-merge-incoming-badge--uptodate");
                }
                if (commitMsgLabel != null) commitMsgLabel.text = "No source branch selected.";
                if (commitMetaLabel != null) commitMetaLabel.text = "";
                if (mergeBtn != null) mergeBtn.SetEnabled(false);
                return;
            }

            int taskId = ++previewTaskId;

            if (commitHashLabel != null) commitHashLabel.text = ".......";
            if (commitIncomingBadge != null)
            {
                commitIncomingBadge.text = "Checking...";
                commitIncomingBadge.RemoveFromClassList("git-merge-incoming-badge--incoming");
                commitIncomingBadge.AddToClassList("git-merge-incoming-badge--uptodate");
            }
            if (commitMsgLabel != null) commitMsgLabel.text = "Inspecting commit details...";
            if (commitMetaLabel != null) commitMetaLabel.text = "";

            if (mergeBtn != null)
            {
                mergeBtn.text = string.IsNullOrEmpty(currentTargetBranch) ? "MERGE BRANCH" : $"MERGE INTO {currentTargetBranch.ToUpperInvariant()}";
                mergeBtn.SetEnabled(false);
            }

            var (hash, subject, author, relativeDate) = await GitRunner.GetLatestCommitDetailAsync(sourceBranch);
            if (taskId != previewTaskId) return;

            int count = await GitRunner.GetIncomingCommitCountAsync(sourceBranch);
            if (taskId != previewTaskId) return;

            if (commitHashLabel != null)
            {
                commitHashLabel.text = string.IsNullOrEmpty(hash) ? "HEAD" : hash;
            }

            if (commitMsgLabel != null)
            {
                commitMsgLabel.text = string.IsNullOrEmpty(subject) ? "(No commit message)" : subject;
            }

            if (commitMetaLabel != null)
            {
                var meta = "";
                if (!string.IsNullOrEmpty(author)) meta += author;
                if (!string.IsNullOrEmpty(relativeDate)) meta += (meta.Length > 0 ? " • " : "") + relativeDate;
                commitMetaLabel.text = meta;
            }

            if (count == 0)
            {
                if (commitIncomingBadge != null)
                {
                    commitIncomingBadge.text = "Up to date";
                    commitIncomingBadge.RemoveFromClassList("git-merge-incoming-badge--incoming");
                    commitIncomingBadge.AddToClassList("git-merge-incoming-badge--uptodate");
                }
                if (mergeBtn != null) mergeBtn.SetEnabled(false);
            }
            else
            {
                if (commitIncomingBadge != null)
                {
                    commitIncomingBadge.text = $"{count} incoming commit{(count == 1 ? "" : "s")}";
                    commitIncomingBadge.RemoveFromClassList("git-merge-incoming-badge--uptodate");
                    commitIncomingBadge.AddToClassList("git-merge-incoming-badge--incoming");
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
                var options = new GitMergeOptions
                {
                    FetchBeforeMerge = true, // Always fetch latest from remote in background by default
                    Strategy = GitMergeStrategy.Default,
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
