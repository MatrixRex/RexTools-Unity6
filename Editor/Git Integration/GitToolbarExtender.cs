using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
#if UNITY_6000_3_OR_NEWER
using UnityEditor.Toolbars;
#endif

namespace RexTools.GitIntegration.Editor
{
    /// <summary>
    /// Injects a Git branch label and status indicator into the Unity main editor toolbar.
    /// Uses official UnityEditor.Toolbars API in Unity 6000.3+ and falls back to reflection-based injection in older versions.
    /// </summary>
    [InitializeOnLoad]
    public static class GitToolbarExtender
    {
#if UNITY_6000_3_OR_NEWER
        public const string ToolbarElementPath = "RexTools/Git Status";
#endif

        private static string cachedBranchName = "--";
        private static bool cachedHasUpstream = true;
        private static int cachedAhead = 0;
        private static int cachedBehind = 0;
        private static int cachedModified = 0;
        private static List<GitBranchInfo> cachedLocalBranches = new List<GitBranchInfo>();
        private static List<string> cachedRemoteBranches = new List<string>();
        private static bool isUpdatingStatus = false;

        private static double lastGitUpdateTime = 0.0;
        private const double GitUpdateInterval = 60.0; // 60 seconds

        private static double lastInjectionCheck = 0.0;
        private const double InjectionCheckInterval = 2.0; // Check layout every 2 seconds

        private static readonly string[] SpinnerFrames = { "/", "-", "\\", "|" };
        private static int spinnerIndex = 0;
        private static double lastSpinnerTime = 0.0;

        static GitToolbarExtender()
        {
            EditorApplication.delayCall += Initialize;
        }

        private static void Initialize()
        {
            EditorApplication.update += OnEditorUpdate;
            EditorApplication.focusChanged += OnFocusChanged;

#if UNITY_6000_3_OR_NEWER
            // Clean up any legacy injected element from earlier reloads or older versions
            CleanupLegacyToolbarElement();
            _ = UpdateGitStatusAsync(true);
#else
            // Initial check for older Unity versions
            CheckAndInject(true);
#endif
        }

        private static void OnFocusChanged(bool focused)
        {
            if (focused)
            {
                ForceRefresh();
            }
        }

        private static void OnEditorUpdate()
        {
            double now = EditorApplication.timeSinceStartup;

            if (GitRunner.IsRunningNetworkCommand)
            {
                if (now - lastSpinnerTime > 0.15)
                {
                    lastSpinnerTime = now;
                    spinnerIndex = (spinnerIndex + 1) % SpinnerFrames.Length;
#if UNITY_6000_3_OR_NEWER
                    RequestToolbarRefresh();
#else
                    UpdateSpinnerOnly();
#endif
                }
            }

#if UNITY_6000_3_OR_NEWER
            if (now - lastGitUpdateTime > GitUpdateInterval)
            {
                _ = UpdateGitStatusAsync(false);
            }
#else
            if (now - lastInjectionCheck > InjectionCheckInterval)
            {
                lastInjectionCheck = now;
                CheckAndInject(false);
            }
#endif
        }

        /// <summary>
        /// Resets the git check timer to trigger a fresh git CLI query next check.
        /// </summary>
        public static void ForceRefresh()
        {
            lastGitUpdateTime = 0.0;
#if UNITY_6000_3_OR_NEWER
            _ = UpdateGitStatusAsync(true);
#else
            CheckAndInject(true);
#endif
        }

        private static string GetButtonText()
        {
            string text = $"Git: {cachedBranchName}";
            if (GitRunner.IsRunningNetworkCommand)
            {
                text += $" [{SpinnerFrames[spinnerIndex]}]";
            }
            else if (!cachedHasUpstream || cachedAhead > 0 || cachedBehind > 0 || cachedModified > 0)
            {
                text += " *";
            }
            return text;
        }

        private static string GetButtonTooltip()
        {
            string tooltip = $"Branch: {cachedBranchName}\n";
            if (GitRunner.HasGitRepository())
            {
                if (!cachedHasUpstream)
                {
                    tooltip += "Branch not published to remote\n";
                }
                tooltip += $"Ahead: {cachedAhead} commits\nBehind: {cachedBehind} commits\nModified files: {cachedModified}\nLeft-click: Open window | Right-click: Branch menu";
            }
            else
            {
                tooltip += "No Git repository found.";
            }
            return tooltip;
        }

        private static async Task UpdateGitStatusAsync(bool force)
        {
            if (isUpdatingStatus) return;

            double now = EditorApplication.timeSinceStartup;
            if (!force && now - lastGitUpdateTime <= GitUpdateInterval && cachedBranchName != "--")
            {
                return;
            }

            isUpdatingStatus = true;
            try
            {
                lastGitUpdateTime = now;
                cachedBranchName = await GitRunner.GetCurrentBranchAsync();

                if (GitRunner.HasGitRepository())
                {
                    cachedHasUpstream = await GitRunner.HasUpstreamBranchAsync();
                    (cachedAhead, cachedBehind) = await GitRunner.GetSyncCountsAsync();
                    cachedModified = await GitRunner.GetModifiedFilesCountAsync();

                    try
                    {
                        cachedLocalBranches = await GitRunner.GetLocalBranchesDetailedAsync();
                        cachedRemoteBranches = await GitRunner.GetRemoteBranchesAsync();
                    }
                    catch { }
                }
                else
                {
                    cachedHasUpstream = true;
                    cachedAhead = 0;
                    cachedBehind = 0;
                    cachedModified = 0;
                    cachedLocalBranches.Clear();
                    cachedRemoteBranches.Clear();
                }

#if UNITY_6000_3_OR_NEWER
                RequestToolbarRefresh();
#endif
            }
            finally
            {
                isUpdatingStatus = false;
            }
        }

#if UNITY_6000_3_OR_NEWER
        private static void RequestToolbarRefresh()
        {
            EditorApplication.delayCall += () =>
            {
                try
                {
                    MainToolbar.Refresh(ToolbarElementPath);
                }
                catch { }
            };
        }

        [MainToolbarElement(ToolbarElementPath, defaultDockPosition = MainToolbarDockPosition.Middle)]
        public static MainToolbarElement CreateGitToolbarButton()
        {
            if (cachedBranchName == "--" && !isUpdatingStatus)
            {
                _ = UpdateGitStatusAsync(false);
            }

            var content = new MainToolbarContent(GetButtonText(), GetButtonTooltip());
            var btn = new MainToolbarButton(content, () =>
            {
                GitIntegrationWindow.ShowWindow();
            })
            {
                populateContextMenu = PopulateToolbarContextMenu
            };
            return btn;
        }

        private static void PopulateToolbarContextMenu(DropdownMenu menu)
        {
            if (menu == null) return;

            if (!GitRunner.HasGitRepository())
            {
                menu.AppendAction("Open Git Integration Window", _ => GitIntegrationWindow.ShowWindow());
                menu.AppendAction("Refresh Git Status", _ => ForceRefresh());
                return;
            }

            string currentBranch = cachedBranchName;
            if (cachedLocalBranches != null && cachedLocalBranches.Count > 0)
            {
                foreach (var b in cachedLocalBranches)
                {
                    string bName = b.Name;
                    bool isCurrent = b.IsCurrent || bName == currentBranch;
                    menu.AppendAction(
                        $"Switch Branch/Local/{bName}",
                        async _ =>
                        {
                            if (!isCurrent)
                            {
                                var (success, error) = await GitRunner.SwitchBranchAsync(bName);
                                if (success)
                                {
                                    AssetDatabase.Refresh();
                                    ForceRefresh();
                                    GitIntegrationWindow.RefreshAfterBranchOperation();
                                }
                                else
                                {
                                    EditorUtility.DisplayDialog("Switch Branch Failed", error, "OK");
                                }
                            }
                        },
                        _ => isCurrent ? DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal
                    );
                }
            }

            if (cachedRemoteBranches != null && cachedRemoteBranches.Count > 0)
            {
                foreach (var r in cachedRemoteBranches)
                {
                    string rName = r;
                    menu.AppendAction(
                        $"Switch Branch/Remote/{rName}",
                        async _ =>
                        {
                            var (success, error) = await GitRunner.SwitchBranchAsync(rName);
                            if (success)
                            {
                                AssetDatabase.Refresh();
                                ForceRefresh();
                                GitIntegrationWindow.RefreshAfterBranchOperation();
                            }
                            else
                            {
                                EditorUtility.DisplayDialog("Checkout Remote Branch Failed", error, "OK");
                            }
                        }
                    );
                }
            }

            menu.AppendSeparator("");
            menu.AppendAction("Create New Branch...", _ =>
            {
                GitCreateBranchWindow.Open(currentBranch, ForceRefresh);
            });
            menu.AppendAction("Open Git Integration Window", _ =>
            {
                GitIntegrationWindow.ShowWindow();
            });
            menu.AppendAction("Refresh Git Status", _ =>
            {
                ForceRefresh();
            });
        }

        private static void CleanupLegacyToolbarElement()
        {
            try
            {
                Type toolbarType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.Toolbar");
                if (toolbarType == null) return;
                var toolbars = Resources.FindObjectsOfTypeAll(toolbarType);
                if (toolbars == null || toolbars.Length == 0) return;
                var toolbar = toolbars[0];
                var rootField = toolbarType.GetField("m_Root", BindingFlags.NonPublic | BindingFlags.Instance);
                var root = rootField?.GetValue(toolbar) as VisualElement;
                if (root == null) return;

                var legacyBtn = root.Q("rex-git-toolbar-btn");
                if (legacyBtn != null)
                {
                    legacyBtn.RemoveFromHierarchy();
                }
            }
            catch { }
        }
#else
        private static void UpdateSpinnerOnly()
        {
            try
            {
                Type toolbarType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.Toolbar");
                if (toolbarType == null) return;
                var toolbars = Resources.FindObjectsOfTypeAll(toolbarType);
                if (toolbars == null || toolbars.Length == 0) return;
                var toolbar = toolbars[0];
                var rootField = toolbarType.GetField("m_Root", BindingFlags.NonPublic | BindingFlags.Instance);
                var root = rootField?.GetValue(toolbar) as VisualElement;
                if (root == null) return;

                var playZone = root.Q("ToolbarZonePlayMode");
                if (playZone == null) return;

                var btn = playZone.Q<Label>("rex-git-toolbar-btn");
                if (btn != null)
                {
                    btn.text = GetButtonText();
                }
            }
            catch { }
        }

        private static void CheckAndInject(bool forceGitUpdate)
        {
            try
            {
                // Retrieve internal Toolbar type
                Type toolbarType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.Toolbar");
                if (toolbarType == null) return;

                var toolbars = Resources.FindObjectsOfTypeAll(toolbarType);
                if (toolbars == null || toolbars.Length == 0) return;

                var toolbar = toolbars[0];
                var rootField = toolbarType.GetField("m_Root", BindingFlags.NonPublic | BindingFlags.Instance);
                var root = rootField?.GetValue(toolbar) as VisualElement;
                if (root == null) return;

                // Find playmode buttons zone
                var playZone = root.Q("ToolbarZonePlayMode");
                if (playZone == null) return;

                var btn = playZone.Q<Label>("rex-git-toolbar-btn");
                if (btn == null)
                {
                    btn = new Label();
                    btn.name = "rex-git-toolbar-btn";
                    btn.style.unityFontStyleAndWeight = FontStyle.Bold;
                    btn.style.fontSize = 11;
                    btn.style.paddingLeft = 8;
                    btn.style.paddingRight = 8;
                    btn.style.marginLeft = 6;
                    btn.style.marginRight = 6;
                    btn.style.height = 20;
                    btn.style.alignSelf = Align.Center;
                    btn.style.unityTextAlign = TextAnchor.MiddleCenter;

                    btn.RegisterCallback<MouseOverEvent>(evt => btn.style.backgroundColor = new Color(1, 1, 1, 0.1f));
                    btn.RegisterCallback<MouseOutEvent>(evt => btn.style.backgroundColor = Color.clear);

                    btn.RegisterCallback<ClickEvent>(evt =>
                    {
                        if (evt.button == 0)
                        {
                            GitIntegrationWindow.ShowWindow();
                        }
                    });

                    btn.RegisterCallback<ContextClickEvent>(evt =>
                    {
                        ShowToolbarContextMenu();
                        evt.StopPropagation();
                    });

                    playZone.Add(btn);

                    _ = UpdateBranchLabelAsync(btn, true);
                }
                else
                {
                    _ = UpdateBranchLabelAsync(btn, forceGitUpdate);
                }
            }
            catch
            {
                // Fail silently to prevent crashing the editor if Unity alters their toolbar implementation
            }
        }

        private static async Task UpdateBranchLabelAsync(Label btn, bool force)
        {
            if (btn == null) return;

            await UpdateGitStatusAsync(force);

            btn.text = GetButtonText();
            btn.tooltip = GetButtonTooltip();

            if (GitRunner.HasGitRepository())
            {
                if (EditorGUIUtility.isProSkin)
                    btn.style.color = new Color(0.4f, 0.8f, 1.0f);
                else
                    btn.style.color = new Color(0.0f, 0.35f, 0.7f);
            }
            else
            {
                if (EditorGUIUtility.isProSkin)
                    btn.style.color = new Color(0.7f, 0.7f, 0.7f);
                else
                    btn.style.color = new Color(0.2f, 0.2f, 0.2f);
            }
        }

        private static async void ShowToolbarContextMenu()
        {
            if (!GitRunner.HasGitRepository()) return;

            var menu = new GenericMenu();
            var localBranches = await GitRunner.GetLocalBranchesDetailedAsync();
            var remoteBranches = await GitRunner.GetRemoteBranchesAsync();
            string currentBranch = await GitRunner.GetCurrentBranchAsync();

            foreach (var b in localBranches)
            {
                string bName = b.Name;
                bool isCurrent = b.IsCurrent || bName == currentBranch;
                menu.AddItem(new GUIContent($"Switch Branch/Local/{bName}"), isCurrent, async () =>
                {
                    if (!isCurrent)
                    {
                        var (success, error) = await GitRunner.SwitchBranchAsync(bName);
                        if (success)
                        {
                            AssetDatabase.Refresh();
                            ForceRefresh();
                            GitIntegrationWindow.RefreshAfterBranchOperation();
                        }
                        else
                        {
                            EditorUtility.DisplayDialog("Switch Branch Failed", error, "OK");
                        }
                    }
                });
            }

            if (remoteBranches.Count > 0)
            {
                foreach (var r in remoteBranches)
                {
                    string rName = r;
                    menu.AddItem(new GUIContent($"Switch Branch/Remote/{rName}"), false, async () =>
                    {
                        var (success, error) = await GitRunner.SwitchBranchAsync(rName);
                        if (success)
                        {
                            AssetDatabase.Refresh();
                            ForceRefresh();
                            GitIntegrationWindow.RefreshAfterBranchOperation();
                        }
                        else
                        {
                            EditorUtility.DisplayDialog("Checkout Remote Branch Failed", error, "OK");
                        }
                    });
                }
            }

            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Create New Branch..."), false, () =>
            {
                GitCreateBranchWindow.Open(currentBranch, ForceRefresh);
            });
            menu.AddItem(new GUIContent("Open Git Integration Window"), false, () =>
            {
                GitIntegrationWindow.ShowWindow();
            });

            menu.ShowAsContext();
        }
#endif
    }
}
