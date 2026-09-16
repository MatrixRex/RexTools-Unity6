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
    /// Modal utility window for creating and checking out new Git branches with validation.
    /// </summary>
    public class GitCreateBranchWindow : EditorWindow
    {
        private const string PackagePath = "Packages/com.matrixrex.rextools/Editor/Git Integration/";
        private const string AssetsPath = "Assets/RexTools/Editor/Git Integration/";

        private TextField branchNameField;
        private DropdownField baseBranchField;
        private Toggle checkoutToggle;
        private Label errorLabel;
        private Button cancelBtn;
        private Button createBtn;

        private List<string> existingBranchNames = new List<string>();
        private Action onBranchCreatedCallback;
        private bool isCreating = false;

        /// <summary>
        /// Opens the Create Branch modal utility window.
        /// </summary>
        public static void Open(string defaultBaseBranch = null, Action onCreated = null)
        {
            var window = GetWindow<GitCreateBranchWindow>(true, "Create New Branch", true);
            window.minSize = new Vector2(380, 250);
            window.maxSize = new Vector2(500, 270);
            window.onBranchCreatedCallback = onCreated;
            window.Initialize(defaultBaseBranch);
            window.Show();
        }

        private void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            root.Clear();

            LoadStyleSheet(root, "Packages/com.matrixrex.rextools/Editor/RexToolsStyles.uss", "Assets/RexTools/Editor/RexToolsStyles.uss");
            LoadStyleSheet(root, PackagePath + "GitIntegrationStyles.uss", AssetsPath + "GitIntegrationStyles.uss");

            VisualTreeAsset uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(PackagePath + "GitCreateBranchWindow.uxml");
            if (uxml == null)
            {
                uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(AssetsPath + "GitCreateBranchWindow.uxml");
            }

            if (uxml != null)
            {
                uxml.CloneTree(root);
            }
            else
            {
                Debug.LogError("GitCreateBranchWindow: Failed to load UXML layout.");
                return;
            }

            branchNameField = root.Q<TextField>("branch-name-field");
            baseBranchField = root.Q<DropdownField>("base-branch-field");
            checkoutToggle = root.Q<Toggle>("checkout-toggle");
            errorLabel = root.Q<Label>("error-label");
            cancelBtn = root.Q<Button>("cancel-btn");
            createBtn = root.Q<Button>("create-btn");

            if (cancelBtn != null)
            {
                cancelBtn.clicked += Close;
            }

            if (createBtn != null)
            {
                createBtn.clicked += async () => await ExecuteCreateBranchAsync();
                createBtn.SetEnabled(false);
            }

            if (branchNameField != null)
            {
                branchNameField.RegisterValueChangedCallback(evt => ValidateInput(evt.newValue));
                // Delay focus so the field gets keyboard focus immediately
                EditorApplication.delayCall += () => branchNameField.Focus();
            }

            root.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
                {
                    if (createBtn != null && createBtn.enabledSelf && !isCreating)
                    {
                        _ = ExecuteCreateBranchAsync();
                        evt.StopPropagation();
                    }
                }
                else if (evt.keyCode == KeyCode.Escape)
                {
                    Close();
                    evt.StopPropagation();
                }
            });
        }

        private async void Initialize(string defaultBaseBranch)
        {
            if (!GitRunner.HasGitRepository()) return;

            var localBranches = await GitRunner.GetLocalBranchesDetailedAsync();
            existingBranchNames = localBranches.Select(b => b.Name).ToList();

            if (baseBranchField != null)
            {
                baseBranchField.choices = new List<string>(existingBranchNames);
                string currentBranch = localBranches.FirstOrDefault(b => b.IsCurrent)?.Name;
                string targetBase = !string.IsNullOrEmpty(defaultBaseBranch) && existingBranchNames.Contains(defaultBaseBranch)
                    ? defaultBaseBranch
                    : (currentBranch ?? (existingBranchNames.Count > 0 ? existingBranchNames[0] : "main"));
                baseBranchField.value = targetBase;
            }

            if (branchNameField != null)
            {
                ValidateInput(branchNameField.value);
            }
        }

        private void ValidateInput(string input)
        {
            if (errorLabel == null || createBtn == null) return;

            bool isValid = GitRunner.ValidateBranchName(input, existingBranchNames, out string error);
            if (!isValid)
            {
                errorLabel.text = error;
                errorLabel.RemoveFromClassList("rex-hidden");
                createBtn.SetEnabled(false);
            }
            else
            {
                errorLabel.text = "";
                errorLabel.AddToClassList("rex-hidden");
                createBtn.SetEnabled(true);
            }
        }

        private async Task ExecuteCreateBranchAsync()
        {
            if (isCreating) return;

            string branchName = branchNameField?.value?.Trim();
            string baseBranch = baseBranchField?.value;
            bool checkout = checkoutToggle != null && checkoutToggle.value;

            if (string.IsNullOrEmpty(branchName)) return;

            isCreating = true;
            createBtn?.SetEnabled(false);
            cancelBtn?.SetEnabled(false);
            if (errorLabel != null)
            {
                errorLabel.text = "Creating branch...";
                errorLabel.RemoveFromClassList("rex-hidden");
            }

            try
            {
                var (success, error) = await GitRunner.CreateBranchAsync(branchName, baseBranch, checkout);
                if (success)
                {
                    AssetDatabase.Refresh();
                    onBranchCreatedCallback?.Invoke();
                    GitIntegrationWindow.RefreshAfterBranchOperation();
                    GitToolbarExtender.ForceRefresh();
                    Close();
                }
                else
                {
                    if (errorLabel != null)
                    {
                        errorLabel.text = string.IsNullOrEmpty(error) ? "Failed to create branch." : error;
                        errorLabel.RemoveFromClassList("rex-hidden");
                    }
                    else
                    {
                        EditorUtility.DisplayDialog("Create Branch Failed", error, "OK");
                    }
                }
            }
            finally
            {
                isCreating = false;
                createBtn?.SetEnabled(true);
                cancelBtn?.SetEnabled(true);
            }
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
    }
}
