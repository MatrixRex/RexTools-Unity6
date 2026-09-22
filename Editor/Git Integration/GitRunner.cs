using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace RexTools.GitIntegration.Editor
{
    /// <summary>
    /// Represents information about a local or remote Git branch.
    /// </summary>
    public class GitBranchInfo
    {
        public string Name { get; set; }
        public bool IsCurrent { get; set; }
        public string Upstream { get; set; }
        public bool HasUpstream => !string.IsNullOrEmpty(Upstream);
        public bool IsRemote { get; set; }
        public int Ahead { get; set; }
        public int Behind { get; set; }
    }

    /// <summary>
    /// Git merge strategy options.
    /// </summary>
    public enum GitMergeStrategy
    {
        Default,        // Standard merge (fast-forward if possible)
        NoFastForward,  // --no-ff (always create a merge commit)
        Squash          // --squash (combine commits into working tree)
    }

    /// <summary>
    /// Result outcome of a Git merge attempt.
    /// </summary>
    public enum GitMergeResult
    {
        Success,
        FastForward,
        AlreadyUpToDate,
        Conflicts,
        Failed
    }

    /// <summary>
    /// Options for configuring a Git merge operation.
    /// </summary>
    public class GitMergeOptions
    {
        public bool FetchBeforeMerge { get; set; } = true;
        public GitMergeStrategy Strategy { get; set; } = GitMergeStrategy.Default;
        public bool AutoStash { get; set; } = true;
        public string CommitMessage { get; set; }
    }

    /// <summary>
    /// Static helper class for detecting Git repositories and running Git commands asynchronously.
    /// </summary>
    [InitializeOnLoad]
    public static class GitRunner
    {
        private static string cachedRepoPath;
        private static readonly List<Process> runningProcesses = new List<Process>();
        private static volatile bool isAssemblyReloading = false;

        static GitRunner()
        {
            AssemblyReloadEvents.beforeAssemblyReload += CleanupRunningProcesses;
        }

        private static void CleanupRunningProcesses()
        {
            isAssemblyReloading = true;
            lock (runningProcesses)
            {
                foreach (var process in runningProcesses)
                {
                    try
                    {
                        if (!process.HasExited)
                        {
                            process.Kill();
                        }
                    }
                    catch { }
                    finally
                    {
                        try { process.Dispose(); } catch { }
                    }
                }
                runningProcesses.Clear();
            }
        }

        /// <summary>
        /// Gets or sets whether a Git network command (fetch, pull, push) is currently executing.
        /// </summary>
        public static bool IsRunningNetworkCommand { get; set; }

        /// <summary>
        /// Finds the closest Git repository root by searching upward from the current project directory.
        /// </summary>
        public static string FindRepositoryRoot()
        {
            if (!string.IsNullOrEmpty(cachedRepoPath)) return cachedRepoPath;

            string currentDir = Directory.GetCurrentDirectory();
            while (!string.IsNullOrEmpty(currentDir))
            {
                if (Directory.Exists(Path.Combine(currentDir, ".git")))
                {
                    cachedRepoPath = currentDir.Replace("\\", "/");
                    return cachedRepoPath;
                }
                var parent = Directory.GetParent(currentDir);
                currentDir = parent != null ? parent.FullName : null;
            }
            return null;
        }

        /// <summary>
        /// Checks if a Git repository root has been detected.
        /// </summary>
        public static bool HasGitRepository()
        {
            return !string.IsNullOrEmpty(FindRepositoryRoot());
        }

        /// <summary>
        /// Executes a Git command asynchronously on a background thread.
        /// Outputs are marshalled back to the main thread via EditorApplication.delayCall.
        /// </summary>
        public static Task<int> RunCommandAsync(string args, Action<string> onOutputLine, Action<string> onErrorLine = null)
        {
            var tcs = new TaskCompletionSource<int>();
            string repoRoot = FindRepositoryRoot();

            if (string.IsNullOrEmpty(repoRoot))
            {
                onErrorLine?.Invoke("Error: No Git repository root found.");
                tcs.TrySetResult(-1);
                return tcs.Task;
            }

            Task.Run(() =>
            {
                Process process = null;
                try
                {
                    var startInfo = new ProcessStartInfo
                    {
                        FileName = "git",
                        Arguments = args,
                        WorkingDirectory = repoRoot,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };

                    if (isAssemblyReloading)
                    {
                        tcs.TrySetResult(-1);
                        return;
                    }

                    process = new Process { StartInfo = startInfo };
                    
                    process.OutputDataReceived += (s, e) =>
                    {
                        if (isAssemblyReloading) return;
                        if (e.Data != null)
                        {
                            string data = e.Data;
                            EditorApplication.delayCall += () =>
                            {
                                if (isAssemblyReloading) return;
                                onOutputLine?.Invoke(data);
                            };
                        }
                    };

                    process.ErrorDataReceived += (s, e) =>
                    {
                        if (isAssemblyReloading) return;
                        if (e.Data != null)
                        {
                            string data = e.Data;
                            EditorApplication.delayCall += () =>
                            {
                                if (isAssemblyReloading) return;
                                (onErrorLine ?? onOutputLine)?.Invoke(data);
                            };
                        }
                    };

                    lock (runningProcesses)
                    {
                        if (isAssemblyReloading)
                        {
                            tcs.TrySetResult(-1);
                            return;
                        }
                        runningProcesses.Add(process);
                    }

                    if (!process.Start())
                    {
                        lock (runningProcesses)
                        {
                            runningProcesses.Remove(process);
                        }
                        if (isAssemblyReloading) return;
                        EditorApplication.delayCall += () =>
                        {
                            if (isAssemblyReloading) return;
                            (onErrorLine ?? onOutputLine)?.Invoke("Failed to start process 'git'.");
                        };
                        tcs.TrySetResult(-1);
                        return;
                    }

                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();

                    process.WaitForExit();
                    int exitCode = process.ExitCode;

                    lock (runningProcesses)
                    {
                        runningProcesses.Remove(process);
                    }
                    process.Close();

                    if (isAssemblyReloading) return;
                    EditorApplication.delayCall += () =>
                    {
                        if (isAssemblyReloading) return;
                        tcs.TrySetResult(exitCode);
                    };
                }
                catch (Exception ex)
                {
                    if (process != null)
                    {
                        lock (runningProcesses)
                        {
                            runningProcesses.Remove(process);
                        }
                    }

                    string msg = ex.Message;
                    if (isAssemblyReloading) return;
                    EditorApplication.delayCall += () =>
                    {
                        if (isAssemblyReloading) return;
                        (onErrorLine ?? onOutputLine)?.Invoke($"Exception executing git: {msg}");
                        tcs.TrySetResult(-1);
                    };
                }
            });

            return tcs.Task;
        }

        /// <summary>
        /// Retrieves the current active branch name asynchronously.
        /// </summary>
        public static async Task<string> GetCurrentBranchAsync()
        {
            if (!HasGitRepository()) return "None";
            string branch = "";
            await RunCommandAsync("branch --show-current", line => branch = line.Trim());
            return string.IsNullOrEmpty(branch) ? "Unknown" : branch;
        }

        /// <summary>
        /// Checks whether the active branch has a tracking upstream branch configured.
        /// </summary>
        public static async Task<bool> HasUpstreamBranchAsync()
        {
            if (!HasGitRepository()) return false;
            int exitCode = await RunCommandAsync("rev-parse --verify --quiet \"@{u}\"", null, null);
            return exitCode == 0;
        }

        /// <summary>
        /// Retrieves both local and remote branch information in a single git command execution for optimal performance.
        /// </summary>
        public static async Task<(List<GitBranchInfo> localBranches, List<string> remoteBranches)> GetAllBranchesDetailedAsync()
        {
            var localBranches = new List<GitBranchInfo>();
            var remoteBranches = new List<string>();
            if (!HasGitRepository()) return (localBranches, remoteBranches);

            await RunCommandAsync("branch -a --format=\"%(refname)|%(refname:short)|%(HEAD)|%(upstream:short)\"", line =>
            {
                if (string.IsNullOrWhiteSpace(line)) return;
                var parts = line.Split('|');
                if (parts.Length == 0) return;

                string fullRef = parts[0].Trim();
                string shortRef = parts.Length > 1 ? parts[1].Trim() : fullRef;
                bool isHead = parts.Length > 2 && parts[2].Trim() == "*";
                string upstream = parts.Length > 3 ? parts[3].Trim() : "";

                if (fullRef.StartsWith("refs/heads/"))
                {
                    localBranches.Add(new GitBranchInfo
                    {
                        Name = shortRef,
                        IsCurrent = isHead,
                        Upstream = upstream,
                        IsRemote = false
                    });
                }
                else if (fullRef.StartsWith("refs/remotes/"))
                {
                    if (!fullRef.EndsWith("/HEAD", StringComparison.OrdinalIgnoreCase) && shortRef.Contains("/"))
                    {
                        remoteBranches.Add(shortRef);
                    }
                }
            });

            return (localBranches, remoteBranches);
        }

        /// <summary>
        /// Retrieves detailed information for all local branches.
        /// </summary>
        public static async Task<List<GitBranchInfo>> GetLocalBranchesDetailedAsync()
        {
            var branches = new List<GitBranchInfo>();
            if (!HasGitRepository()) return branches;

            await RunCommandAsync("branch --format=\"%(refname:short)|%(HEAD)|%(upstream:short)\"", line =>
            {
                if (string.IsNullOrWhiteSpace(line)) return;
                var parts = line.Split('|');
                if (parts.Length >= 1)
                {
                    string name = parts[0].Trim();
                    bool isHead = parts.Length > 1 && parts[1].Trim() == "*";
                    string upstream = parts.Length > 2 ? parts[2].Trim() : "";

                    branches.Add(new GitBranchInfo
                    {
                        Name = name,
                        IsCurrent = isHead,
                        Upstream = upstream,
                        IsRemote = false
                    });
                }
            });

            return branches;
        }

        /// <summary>
        /// Retrieves the list of remote branch names (excluding remote HEAD pointers).
        /// </summary>
        public static async Task<List<string>> GetRemoteBranchesAsync()
        {
            var branches = new List<string>();
            if (!HasGitRepository()) return branches;

            await RunCommandAsync("branch -r --format=\"%(refname:short)\"", line =>
            {
                if (string.IsNullOrWhiteSpace(line)) return;
                string trimmed = line.Trim();
                // Filter out pointer refs like origin/HEAD and bare remote names
                if (!trimmed.EndsWith("/HEAD", StringComparison.OrdinalIgnoreCase) && trimmed.Contains("/"))
                {
                    branches.Add(trimmed);
                }
            });

            return branches;
        }

        /// <summary>
        /// Switches to an existing local branch, or checks out a tracking local branch for a remote branch.
        /// </summary>
        public static async Task<(bool success, string errorOutput)> SwitchBranchAsync(string branchName, Action<string> onOutput = null, Action<string> onError = null)
        {
            if (!HasGitRepository()) return (false, "No Git repository found.");

            string error = "";
            void HandleError(string err)
            {
                if (!string.IsNullOrEmpty(err))
                {
                    error += (string.IsNullOrEmpty(error) ? "" : "\n") + err;
                }
                onError?.Invoke(err);
            }

            int exitCode;
            // Check if branchName is a remote branch reference (e.g. origin/feature-abc)
            if (branchName.Contains("/"))
            {
                // Check if local branch of the same name already exists
                string localName = branchName.Substring(branchName.IndexOf('/') + 1);
                var localBranches = await GetLocalBranchesDetailedAsync();
                bool localExists = localBranches.Any(b => b.Name.Equals(localName, StringComparison.OrdinalIgnoreCase));

                if (localExists)
                {
                    exitCode = await RunCommandAsync($"checkout \"{localName}\"", onOutput, HandleError);
                }
                else
                {
                    exitCode = await RunCommandAsync($"checkout --track \"{branchName}\"", onOutput, HandleError);
                }
            }
            else
            {
                exitCode = await RunCommandAsync($"checkout \"{branchName}\"", onOutput, HandleError);
            }

            return (exitCode == 0, error);
        }

        /// <summary>
        /// Creates a new branch from a base branch (or current HEAD) with an option to check it out.
        /// </summary>
        public static async Task<(bool success, string errorOutput)> CreateBranchAsync(string newBranchName, string baseBranch = null, bool checkout = true, Action<string> onOutput = null, Action<string> onError = null)
        {
            if (!HasGitRepository()) return (false, "No Git repository found.");

            string error = "";
            void HandleError(string err)
            {
                if (!string.IsNullOrEmpty(err))
                {
                    error += (string.IsNullOrEmpty(error) ? "" : "\n") + err;
                }
                onError?.Invoke(err);
            }

            string cmd;
            if (checkout)
            {
                cmd = string.IsNullOrEmpty(baseBranch)
                    ? $"checkout -b \"{newBranchName}\""
                    : $"checkout -b \"{newBranchName}\" \"{baseBranch}\"";
            }
            else
            {
                cmd = string.IsNullOrEmpty(baseBranch)
                    ? $"branch \"{newBranchName}\""
                    : $"branch \"{newBranchName}\" \"{baseBranch}\"";
            }

            int exitCode = await RunCommandAsync(cmd, onOutput, HandleError);
            return (exitCode == 0, error);
        }

        /// <summary>
        /// Deletes a local branch.
        /// </summary>
        public static async Task<(bool success, string errorOutput)> DeleteBranchAsync(string branchName, bool force = false, Action<string> onOutput = null, Action<string> onError = null)
        {
            if (!HasGitRepository()) return (false, "No Git repository found.");

            string error = "";
            void HandleError(string err)
            {
                if (!string.IsNullOrEmpty(err))
                {
                    error += (string.IsNullOrEmpty(error) ? "" : "\n") + err;
                }
                onError?.Invoke(err);
            }

            string flag = force ? "-D" : "-d";
            int exitCode = await RunCommandAsync($"branch {flag} \"{branchName}\"", onOutput, HandleError);
            return (exitCode == 0, error);
        }

        /// <summary>
        /// Validates a branch name according to Git ref-format rules and checks against existing local branches.
        /// </summary>
        public static bool ValidateBranchName(string branchName, IEnumerable<string> existingBranches, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(branchName))
            {
                error = "Branch name cannot be empty.";
                return false;
            }

            branchName = branchName.Trim();

            if (branchName.StartsWith(".") || branchName.StartsWith("/"))
            {
                error = "Branch name cannot start with '.' or '/'.";
                return false;
            }

            if (branchName.EndsWith(".") || branchName.EndsWith("/") || branchName.EndsWith(".lock"))
            {
                error = "Branch name cannot end with '.', '/', or '.lock'.";
                return false;
            }

            if (branchName.Contains("..") || branchName.Contains("@{"))
            {
                error = "Branch name cannot contain '..' or '@{'.";
                return false;
            }

            char[] invalidChars = { ' ', '~', '^', ':', '?', '*', '[', '\\' };
            foreach (char c in invalidChars)
            {
                if (branchName.Contains(c))
                {
                    error = $"Branch name cannot contain '{c}'.";
                    return false;
                }
            }

            if (existingBranches != null && existingBranches.Any(b => b.Equals(branchName, StringComparison.OrdinalIgnoreCase)))
            {
                error = $"A branch named '{branchName}' already exists.";
                return false;
            }

            return true;
        }

        /// <summary>
        /// Retrieves the list of configured remote repository names.
        /// </summary>
        public static async Task<List<string>> GetRemotesAsync()
        {
            var remotes = new List<string>();
            if (!HasGitRepository()) return remotes;
            await RunCommandAsync("remote", line =>
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    remotes.Add(line.Trim());
                }
            });
            return remotes;
        }

        /// <summary>
        /// Retrieves the default remote name (prefers 'origin', or the first configured remote).
        /// </summary>
        public static async Task<string> GetDefaultRemoteAsync()
        {
            var remotes = await GetRemotesAsync();
            if (remotes.Contains("origin")) return "origin";
            return remotes.Count > 0 ? remotes[0] : null;
        }

        /// <summary>
        /// Retrieves the count of commits ahead/behind the remote branch.
        /// If the branch has no upstream tracking branch, ahead returns unpushed local commits and behind returns 0.
        /// </summary>
        public static async Task<(int ahead, int behind)> GetSyncCountsAsync()
        {
            if (!HasGitRepository()) return (0, 0);

            bool hasUpstream = await HasUpstreamBranchAsync();
            if (!hasUpstream)
            {
                int unpushed = 0;
                var remotes = await GetRemotesAsync();
                if (remotes.Count > 0)
                {
                    await RunCommandAsync("rev-list --count HEAD --not --remotes", line =>
                    {
                        if (int.TryParse(line.Trim(), out int count))
                        {
                            unpushed = count;
                        }
                    });
                }
                else
                {
                    await RunCommandAsync("rev-list --count HEAD", line =>
                    {
                        if (int.TryParse(line.Trim(), out int count))
                        {
                            unpushed = count;
                        }
                    });
                }
                return (unpushed, 0);
            }

            string resultLine = "";
            
            // Runs rev-list to get left-right count (ahead tab behind) against the upstream @{u}
            await RunCommandAsync("rev-list --left-right --count HEAD...@{u}", line => resultLine = line.Trim());
            
            if (string.IsNullOrEmpty(resultLine)) return (0, 0);
            
            var parts = resultLine.Split(new[] { '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && int.TryParse(parts[0], out int ahead) && int.TryParse(parts[1], out int behind))
            {
                return (ahead, behind);
            }
            return (0, 0);
        }

        /// <summary>
        /// Gets the count of files modified (local uncommitted changes).
        /// </summary>
        public static async Task<int> GetModifiedFilesCountAsync()
        {
            if (!HasGitRepository()) return 0;
            int count = 0;
            await RunCommandAsync("status --porcelain -u", line =>
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    count++;
                }
            });
            return count;
        }

        /// <summary>
        /// Gets the list of raw porcelain git status lines representing modified/untracked files.
        /// </summary>
        public static async Task<System.Collections.Generic.List<string>> GetChangedFilesAsync()
        {
            var list = new System.Collections.Generic.List<string>();
            if (!HasGitRepository()) return list;

            await RunCommandAsync("status --porcelain -u", line =>
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    list.Add(line.Trim());
                }
            });
            return list;
        }

        /// <summary>
        /// Unquotes a file path if it starts and ends with double quotes.
        /// </summary>
        public static string UnquotePath(string p)
        {
            if (string.IsNullOrEmpty(p)) return string.Empty;
            p = p.Trim();
            if (p.StartsWith("\"") && p.EndsWith("\"") && p.Length >= 2)
            {
                p = p.Substring(1, p.Length - 2);
            }
            return p.Trim();
        }

        /// <summary>
        /// Extracts the clean file path from a git status porcelain line.
        /// </summary>
        public static string GetFilePathFromLine(string fileLine)
        {
            if (fileLine.Length < 3) return string.Empty;
            string prefix = fileLine.Substring(0, 2);
            string path = fileLine.Substring(2).Trim();
            
            path = UnquotePath(path);
            string cleanPath = path;
            if (prefix.Contains("R")) // Renamed "old -> new"
            {
                int arrow = path.IndexOf("->");
                if (arrow != -1)
                {
                    cleanPath = path.Substring(arrow + 2).Trim();
                    cleanPath = UnquotePath(cleanPath);
                }
            }
            return cleanPath;
        }

        /// <summary>
        /// Extracts all paths (e.g. old and new for a rename) from a git status porcelain line.
        /// </summary>
        public static List<string> GetPathsFromLine(string fileLine)
        {
            var paths = new List<string>();
            if (fileLine.Length < 3) return paths;
            string prefix = fileLine.Substring(0, 2);
            string path = fileLine.Substring(2).Trim();
            
            path = UnquotePath(path);
            if (prefix.Contains("R")) // Renamed "old -> new"
            {
                int arrow = path.IndexOf("->");
                if (arrow != -1)
                {
                    string oldPath = path.Substring(0, arrow).Trim();
                    string newPath = path.Substring(arrow + 2).Trim();
                    paths.Add(UnquotePath(oldPath));
                    paths.Add(UnquotePath(newPath));
                }
                else
                {
                    paths.Add(path);
                }
            }
            else
            {
                paths.Add(path);
            }
            return paths;
        }

        /// <summary>
        /// Checks if the path refers to a directory.
        /// </summary>
        public static bool IsDirectoryPath(string basePath)
        {
            string repoRoot = FindRepositoryRoot();
            string fullPath = Path.Combine(repoRoot, basePath).Replace("\\", "/");
            if (Directory.Exists(fullPath)) return true;

            if (basePath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) || 
                basePath.StartsWith("Packages/", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrEmpty(Path.GetExtension(basePath)))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Gets all parent directory paths for a given path, up to Assets or Packages.
        /// </summary>
        public static List<string> GetParentDirectories(string path)
        {
            var parents = new List<string>();
            string dir = Path.GetDirectoryName(path);
            while (!string.IsNullOrEmpty(dir))
            {
                dir = dir.Replace("\\", "/");
                if (dir == "Assets" || dir == "Packages" || dir == "") break;
                parents.Add(dir);
                dir = Path.GetDirectoryName(dir);
            }
            return parents;
        }

        /// <summary>
        /// Deletes a file or directory from disk, using AssetDatabase if it's within the project.
        /// </summary>
        public static void DeleteFileOrDirectory(string path)
        {
            string repoRoot = FindRepositoryRoot();
            string fullPath = Path.Combine(repoRoot, path).Replace("\\", "/");
            
            string projectRoot = Directory.GetCurrentDirectory().Replace("\\", "/");
            if (fullPath.StartsWith(projectRoot, StringComparison.OrdinalIgnoreCase))
            {
                string relativeAssetPath = fullPath.Substring(projectRoot.Length).TrimStart('/');
                if (relativeAssetPath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) || 
                    relativeAssetPath.StartsWith("Packages/", StringComparison.OrdinalIgnoreCase))
                {
                    if (AssetDatabase.DeleteAsset(relativeAssetPath))
                    {
                        return;
                    }
                }
            }

            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
                if (File.Exists(fullPath + ".meta"))
                {
                    File.Delete(fullPath + ".meta");
                }
            }
            else if (Directory.Exists(fullPath))
            {
                Directory.Delete(fullPath, true);
                if (File.Exists(fullPath + ".meta"))
                {
                    File.Delete(fullPath + ".meta");
                }
            }
        }

        /// <summary>
        /// Filters and deduplicates git status porcelain lines.
        /// </summary>
        public static List<string> FilterAndDeduplicateChangedFiles(List<string> rawLines)
        {
            var cleanPathsSeen = new HashSet<string>();
            var filtered = new List<string>();

            foreach (var line in rawLines)
            {
                if (line.Length < 3) continue;
                string cleanPath = GetFilePathFromLine(line);
                if (string.IsNullOrEmpty(cleanPath)) continue;

                if (cleanPath.EndsWith("/") || cleanPath.EndsWith("\\")) continue;

                string baseCleanPath = cleanPath;
                if (cleanPath.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                {
                    baseCleanPath = cleanPath.Substring(0, cleanPath.Length - 5);
                }

                if (IsDirectoryPath(baseCleanPath)) continue;

                if (!cleanPathsSeen.Contains(baseCleanPath))
                {
                    cleanPathsSeen.Add(baseCleanPath);
                    
                    if (cleanPath.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                    {
                        string prefix = line.Substring(0, 2);
                        filtered.Add($"{prefix} {baseCleanPath}");
                    }
                    else
                    {
                        filtered.Add(line);
                    }
                }
            }

            return filtered;
        }

        /// <summary>
        /// Discards changes for a specific clean path.
        /// </summary>
        private static async Task DiscardChangesForCleanPathAsync(string cleanPath, List<string> rawChangedFileLines)
        {
            var rawLinesToDiscard = new List<string>();
            foreach (var rawLine in rawChangedFileLines)
            {
                string rawCleanPath = GetFilePathFromLine(rawLine);
                string baseCleanPath = rawCleanPath;
                if (rawCleanPath.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                {
                    baseCleanPath = rawCleanPath.Substring(0, rawCleanPath.Length - 5);
                }

                if (baseCleanPath == cleanPath)
                {
                    rawLinesToDiscard.Add(rawLine);
                }
            }

            var parents = GetParentDirectories(cleanPath);
            foreach (var parent in parents)
            {
                string parentMeta = parent + ".meta";
                
                bool isParentMetaChanged = false;
                string parentMetaRawLine = null;
                foreach (var rawLine in rawChangedFileLines)
                {
                    string rawCleanPath = GetFilePathFromLine(rawLine);
                    if (rawCleanPath == parentMeta)
                    {
                        isParentMetaChanged = true;
                        parentMetaRawLine = rawLine;
                        break;
                    }
                }

                if (isParentMetaChanged)
                {
                    bool hasOtherChanges = false;
                    foreach (var rawLine in rawChangedFileLines)
                    {
                        string rawCleanPath = GetFilePathFromLine(rawLine);
                        
                        string baseClean = rawCleanPath;
                        if (rawCleanPath.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                        {
                            baseClean = rawCleanPath.Substring(0, rawCleanPath.Length - 5);
                        }
                        if (baseClean == cleanPath) continue;

                        if (baseClean == parent || baseClean.StartsWith(parent + "/", StringComparison.OrdinalIgnoreCase))
                        {
                            string ext = Path.GetExtension(baseClean);
                            if (string.IsNullOrEmpty(ext)) continue;
                            
                            hasOtherChanges = true;
                            break;
                        }
                    }

                    if (!hasOtherChanges && parentMetaRawLine != null)
                    {
                        rawLinesToDiscard.Add(parentMetaRawLine);
                    }
                }
            }

            foreach (var fileLine in rawLinesToDiscard)
            {
                string prefix = fileLine.Substring(0, 2);
                var paths = GetPathsFromLine(fileLine);
                foreach (var path in paths)
                {
                    if (prefix.Contains("?"))
                    {
                        DeleteFileOrDirectory(path);
                    }
                    else
                    {
                        await RunCommandAsync($"reset HEAD -- \"{path}\"", null, null);
                        int exitCode = await RunCommandAsync($"checkout HEAD -- \"{path}\"", null, null);
                        if (exitCode != 0)
                        {
                            DeleteFileOrDirectory(path);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Discards changes for a collection of selected clean paths.
        /// </summary>
        public static async Task DiscardChangesAsync(IEnumerable<string> selectedCleanPaths, List<string> rawChangedFileLines)
        {
            foreach (var cleanPath in selectedCleanPaths)
            {
                await DiscardChangesForCleanPathAsync(cleanPath, rawChangedFileLines);
            }
        }

        /// <summary>
        /// Stages and commits changes for selected paths with the given message.
        /// </summary>
        public static async Task<bool> CommitChangesAsync(
            IEnumerable<string> selectedCleanPaths, 
            List<string> rawChangedFileLines, 
            string commitMessage, 
            Action<string> onOutput, 
            Action<string> onError)
        {
            onOutput?.Invoke("> git reset");
            await RunCommandAsync("reset", onOutput, onError);

            var pathsToStage = new List<string>();
            var selectedSet = new HashSet<string>(selectedCleanPaths);
            foreach (var rawLine in rawChangedFileLines)
            {
                string rawCleanPath = GetFilePathFromLine(rawLine);
                string baseCleanPath = rawCleanPath;
                if (rawCleanPath.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                {
                    baseCleanPath = rawCleanPath.Substring(0, rawCleanPath.Length - 5);
                }

                if (selectedSet.Contains(baseCleanPath))
                {
                    pathsToStage.AddRange(GetPathsFromLine(rawLine));
                }
            }

            var parentMetasToStage = new HashSet<string>();
            foreach (var path in pathsToStage)
            {
                var parents = GetParentDirectories(path);
                foreach (var parent in parents)
                {
                    string parentMeta = parent + ".meta";
                    foreach (var rawLine in rawChangedFileLines)
                    {
                        string rawCleanPath = GetFilePathFromLine(rawLine);
                        if (rawCleanPath == parentMeta)
                        {
                            parentMetasToStage.Add(parentMeta);
                            break;
                        }
                    }
                }
            }
            pathsToStage.AddRange(parentMetasToStage);

            if (pathsToStage.Count == 0)
            {
                onError?.Invoke("Error: No files selected to commit.");
                return false;
            }

            string addArgs = "add -- " + string.Join(" ", pathsToStage.Select(p => $"\"{p}\""));
            onOutput?.Invoke($"> git {addArgs}");
            int addExit = await RunCommandAsync(addArgs, onOutput, onError);
            
            if (addExit == 0)
            {
                string escapedMessage = commitMessage.Replace("\"", "\\\"");
                onOutput?.Invoke($"> git commit -m \"{escapedMessage}\"");
                int commitExit = await RunCommandAsync($"commit -m \"{escapedMessage}\"", onOutput, onError);
                
                if (commitExit == 0)
                {
                    onOutput?.Invoke("Commit successful.");
                    return true;
                }
                else
                {
                    onError?.Invoke($"Commit failed with exit code {commitExit}");
                    return false;
                }
            }
            else
            {
                onError?.Invoke($"Stage failed with exit code {addExit}");
                return false;
            }
        }

        /// <summary>
        /// Retrieves the commit history log with graph characters and metadata.
        /// </summary>
        public static Task<List<string>> GetCommitHistoryAsync(int skip, int limit)
        {
            var list = new List<string>();
            if (!HasGitRepository()) return Task.FromResult(list);
            
            return RunCommandAsync($"log --graph --pretty=format:\"%h%x09%s%x09%an%x09%ad\" --date=relative --skip={skip} -n {limit}",
                line =>
                {
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        list.Add(line);
                    }
                }).ContinueWith(t => list);
        }

        /// <summary>
        /// Checks whether a merge is currently in progress (e.g. paused due to conflicts).
        /// </summary>
        public static async Task<bool> IsMergeInProgressAsync()
        {
            if (!HasGitRepository()) return false;
            int exitCode = await RunCommandAsync("rev-parse -q --verify MERGE_HEAD", null, null);
            return exitCode == 0;
        }

        /// <summary>
        /// Retrieves information about the commit/branch currently being merged.
        /// </summary>
        public static async Task<string> GetMergeHeadInfoAsync()
        {
            if (!HasGitRepository()) return "";
            string repoRoot = FindRepositoryRoot();
            if (string.IsNullOrEmpty(repoRoot)) return "";

            string mergeMsgPath = Path.Combine(repoRoot, ".git", "MERGE_MSG");
            if (File.Exists(mergeMsgPath))
            {
                try
                {
                    string firstLine = File.ReadLines(mergeMsgPath).FirstOrDefault() ?? "";
                    if (!string.IsNullOrWhiteSpace(firstLine))
                    {
                        return firstLine.Trim();
                    }
                }
                catch { }
            }

            string sha = "";
            await RunCommandAsync("rev-parse -q --short MERGE_HEAD", line => sha = line.Trim(), null);
            return string.IsNullOrEmpty(sha) ? "Unknown" : $"commit {sha}";
        }

        /// <summary>
        /// Retrieves the list of clean file paths currently having unresolved merge conflicts.
        /// </summary>
        public static async Task<List<string>> GetConflictedFilesAsync()
        {
            var list = new List<string>();
            if (!HasGitRepository()) return list;

            await RunCommandAsync("diff --name-only --diff-filter=U", line =>
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    list.Add(UnquotePath(line.Trim()).Replace("\\", "/"));
                }
            }, null);

            return list;
        }

        /// <summary>
        /// Counts incoming commits from the source branch that are not in current HEAD.
        /// </summary>
        public static async Task<int> GetIncomingCommitCountAsync(string sourceBranch)
        {
            if (!HasGitRepository() || string.IsNullOrEmpty(sourceBranch)) return 0;
            int count = 0;
            await RunCommandAsync($"rev-list --count HEAD..\"{sourceBranch}\"", line =>
            {
                if (int.TryParse(line.Trim(), out int val))
                {
                    count = val;
                }
            }, null);
            return count;
        }

        /// <summary>
        /// Retrieves short one-line summaries of incoming commits from the source branch.
        /// </summary>
        public static async Task<List<string>> GetIncomingCommitsPreviewAsync(string sourceBranch, int maxCount = 5)
        {
            var list = new List<string>();
            if (!HasGitRepository() || string.IsNullOrEmpty(sourceBranch)) return list;
            await RunCommandAsync($"log --oneline -n {maxCount} HEAD..\"{sourceBranch}\"", line =>
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    list.Add(line.Trim());
                }
            }, null);
            return list;
        }

        /// <summary>
        /// Retrieves the latest commit information (SHA and message) for a given branch or ref.
        /// </summary>
        public static async Task<string> GetLatestCommitSummaryAsync(string branchOrRef)
        {
            if (!HasGitRepository() || string.IsNullOrEmpty(branchOrRef)) return "";
            string commitInfo = "";
            await RunCommandAsync($"log -1 --format=\"%h - %s\" \"{branchOrRef}\"", line =>
            {
                if (!string.IsNullOrWhiteSpace(line) && string.IsNullOrEmpty(commitInfo))
                {
                    commitInfo = line.Trim();
                }
            }, null);
            return commitInfo;
        }

        /// <summary>
        /// Retrieves detailed commit information (hash, subject, author, relativeDate) for a branch or ref.
        /// </summary>
        public static async Task<(string hash, string subject, string author, string relativeDate)> GetLatestCommitDetailAsync(string branchOrRef)
        {
            if (!HasGitRepository() || string.IsNullOrEmpty(branchOrRef)) return ("", "", "", "");
            string outputLine = "";
            await RunCommandAsync($"log -1 --format=\"%h%x09%s%x09%an%x09%cr\" \"{branchOrRef}\"", line =>
            {
                if (!string.IsNullOrWhiteSpace(line) && string.IsNullOrEmpty(outputLine))
                {
                    outputLine = line.Trim();
                }
            }, null);

            if (string.IsNullOrEmpty(outputLine)) return ("", "", "", "");
            string[] parts = outputLine.Split('\t');
            string hash = parts.Length > 0 ? parts[0] : "";
            string subject = parts.Length > 1 ? parts[1] : "";
            string author = parts.Length > 2 ? parts[2] : "";
            string relativeDate = parts.Length > 3 ? parts[3] : "";
            return (hash, subject, author, relativeDate);
        }

        /// <summary>
        /// Checks whether the target branch can be fast-forward merged into current HEAD.
        /// </summary>
        public static async Task<bool> CanFastForwardAsync(string sourceBranch)
        {
            if (!HasGitRepository() || string.IsNullOrEmpty(sourceBranch)) return false;
            int exitCode = await RunCommandAsync($"merge-base --is-ancestor HEAD \"{sourceBranch}\"", null, null);
            return exitCode == 0;
        }

        /// <summary>
        /// Fetches updates for a specific branch or the default remote repository.
        /// </summary>
        public static async Task<(bool success, string errorOutput)> FetchBranchAsync(string branchName = null, Action<string> onOutput = null, Action<string> onError = null)
        {
            if (!HasGitRepository()) return (false, "No Git repository found.");
            string error = "";
            void HandleError(string err)
            {
                if (!string.IsNullOrEmpty(err))
                {
                    error += (string.IsNullOrEmpty(error) ? "" : "\n") + err;
                }
                onError?.Invoke(err);
            }

            string cmd = "fetch";
            if (!string.IsNullOrEmpty(branchName))
            {
                if (branchName.Contains("/"))
                {
                    int slash = branchName.IndexOf('/');
                    string remote = branchName.Substring(0, slash);
                    string remoteBranch = branchName.Substring(slash + 1);
                    cmd = $"fetch {remote} \"{remoteBranch}\"";
                }
                else
                {
                    var localBranches = await GetLocalBranchesDetailedAsync();
                    var bInfo = localBranches.FirstOrDefault(b => b.Name.Equals(branchName, StringComparison.OrdinalIgnoreCase));
                    if (bInfo != null && bInfo.HasUpstream && bInfo.Upstream.Contains("/"))
                    {
                        int slash = bInfo.Upstream.IndexOf('/');
                        string remote = bInfo.Upstream.Substring(0, slash);
                        string remoteBranch = bInfo.Upstream.Substring(slash + 1);
                        cmd = $"fetch {remote} \"{remoteBranch}\"";
                    }
                    else
                    {
                        cmd = "fetch";
                    }
                }
            }

            int exitCode = await RunCommandAsync(cmd, onOutput, HandleError);
            return (exitCode == 0, error);
        }

        /// <summary>
        /// Executes a Git merge of sourceBranch into current HEAD with support for pre-fetch, strategy, and auto-stash.
        /// </summary>
        public static async Task<(GitMergeResult result, string message)> MergeBranchAsync(
            string branchName, 
            GitMergeOptions options, 
            Action<string> onOutput = null, 
            Action<string> onError = null)
        {
            if (!HasGitRepository()) return (GitMergeResult.Failed, "No Git repository found.");
            if (options == null) options = new GitMergeOptions();

            // 1. Fetch latest if requested
            if (options.FetchBeforeMerge)
            {
                onOutput?.Invoke($"> Fetching latest updates for '{branchName}'...");
                var (fetchSuccess, fetchErr) = await FetchBranchAsync(branchName, onOutput, onError);
                if (!fetchSuccess)
                {
                    onOutput?.Invoke($"Warning: Fetch returned warnings or failed ({fetchErr}). Continuing merge with available refs.");
                }
            }

            // 2. Check for uncommitted working tree changes
            int modifiedCount = await GetModifiedFilesCountAsync();
            bool didStash = false;
            if (modifiedCount > 0)
            {
                if (options.AutoStash)
                {
                    onOutput?.Invoke("> Stashing uncommitted local changes before merge...");
                    int stashExit = await RunCommandAsync("stash push -m \"RexTools auto-stash before merge\"", onOutput, onError);
                    if (stashExit != 0)
                    {
                        return (GitMergeResult.Failed, "Failed to auto-stash uncommitted local changes.");
                    }
                    didStash = true;
                }
                else
                {
                    return (GitMergeResult.Failed, "Working tree has uncommitted local changes. Please commit or stash them before merging.");
                }
            }

            // 3. Build merge arguments
            string mergeArgs = "merge";
            if (options.Strategy == GitMergeStrategy.NoFastForward)
            {
                mergeArgs += " --no-ff";
            }
            else if (options.Strategy == GitMergeStrategy.Squash)
            {
                mergeArgs += " --squash";
            }

            if (!string.IsNullOrEmpty(options.CommitMessage))
            {
                string escapedMsg = options.CommitMessage.Replace("\"", "\\\"");
                mergeArgs += $" -m \"{escapedMsg}\"";
            }

            mergeArgs += $" \"{branchName}\"";

            onOutput?.Invoke($"> git {mergeArgs}");
            var outputLines = new List<string>();
            int exitCode = await RunCommandAsync(mergeArgs,
                line => { onOutput?.Invoke(line); outputLines.Add(line); },
                line => { onError?.Invoke(line); outputLines.Add(line); }
            );

            // 4. Check for merge conflicts
            bool hasConflicts = await IsMergeInProgressAsync();
            if (hasConflicts)
            {
                string stashNote = didStash 
                    ? "\n(Note: Your local changes are safely stored in Git stash. They can be popped after conflicts are resolved.)" 
                    : "";
                return (GitMergeResult.Conflicts, $"Merge conflict detected while merging '{branchName}'. Please resolve the conflicts and complete the merge.{stashNote}");
            }

            // 5. Restore stash if merge succeeded without conflict
            if (didStash)
            {
                onOutput?.Invoke("> Restoring stashed local changes...");
                int popExit = await RunCommandAsync("stash pop", onOutput, onError);
                if (popExit != 0)
                {
                    onOutput?.Invoke("Warning: Could not automatically pop stash cleanly. Your stash remains preserved in 'git stash list'.");
                }
            }

            if (exitCode == 0)
            {
                bool alreadyUpToDate = outputLines.Any(l => l.IndexOf("Already up to date", StringComparison.OrdinalIgnoreCase) >= 0);
                if (alreadyUpToDate)
                {
                    return (GitMergeResult.AlreadyUpToDate, $"Already up to date with '{branchName}'.");
                }

                bool fastForward = outputLines.Any(l => l.IndexOf("Fast-forward", StringComparison.OrdinalIgnoreCase) >= 0);
                if (fastForward)
                {
                    return (GitMergeResult.FastForward, $"Fast-forward merge of '{branchName}' completed successfully.");
                }

                return (GitMergeResult.Success, $"Successfully merged '{branchName}'.");
            }

            string errSummary = outputLines.Count > 0 ? string.Join("\n", outputLines.TakeLast(5)) : "Merge command failed.";
            return (GitMergeResult.Failed, errSummary);
        }

        /// <summary>
        /// Aborts an in-progress merge and restores the pre-merge state.
        /// </summary>
        public static async Task<(bool success, string errorOutput)> AbortMergeAsync(Action<string> onOutput = null, Action<string> onError = null)
        {
            if (!HasGitRepository()) return (false, "No Git repository found.");
            string error = "";
            void HandleError(string err)
            {
                if (!string.IsNullOrEmpty(err))
                {
                    error += (string.IsNullOrEmpty(error) ? "" : "\n") + err;
                }
                onError?.Invoke(err);
            }

            onOutput?.Invoke("> git merge --abort");
            int exitCode = await RunCommandAsync("merge --abort", onOutput, HandleError);
            return (exitCode == 0, error);
        }

        /// <summary>
        /// Completes an in-progress merge after all conflicts have been resolved.
        /// </summary>
        public static async Task<(bool success, string errorOutput)> ContinueMergeAsync(string commitMessage = null, Action<string> onOutput = null, Action<string> onError = null)
        {
            if (!HasGitRepository()) return (false, "No Git repository found.");
            
            var conflicts = await GetConflictedFilesAsync();
            if (conflicts.Count > 0)
            {
                return (false, $"Cannot complete merge: {conflicts.Count} file(s) still have unresolved conflicts.");
            }

            string error = "";
            void HandleError(string err)
            {
                if (!string.IsNullOrEmpty(err))
                {
                    error += (string.IsNullOrEmpty(error) ? "" : "\n") + err;
                }
                onError?.Invoke(err);
            }

            string cmd = string.IsNullOrEmpty(commitMessage)
                ? "commit --no-edit"
                : $"commit -m \"{commitMessage.Replace("\"", "\\\"")}\"";

            onOutput?.Invoke($"> git {cmd}");
            int exitCode = await RunCommandAsync(cmd, onOutput, HandleError);
            return (exitCode == 0, error);
        }

        /// <summary>
        /// Resolves a conflicting file by checking out 'ours' (current branch version) and staging it.
        /// </summary>
        public static async Task<bool> ResolveConflictWithOursAsync(string cleanPath)
        {
            if (!HasGitRepository() || string.IsNullOrEmpty(cleanPath)) return false;
            string repoRoot = FindRepositoryRoot();
            var paths = new List<string> { cleanPath };
            if (!cleanPath.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
            {
                string metaPath = Path.Combine(repoRoot, cleanPath + ".meta");
                if (File.Exists(metaPath)) paths.Add(cleanPath + ".meta");
            }

            foreach (var p in paths)
            {
                await RunCommandAsync($"checkout --ours -- \"{p}\"", null, null);
                await RunCommandAsync($"add -- \"{p}\"", null, null);
            }
            return true;
        }

        /// <summary>
        /// Resolves a conflicting file by checking out 'theirs' (incoming branch version) and staging it.
        /// </summary>
        public static async Task<bool> ResolveConflictWithTheirsAsync(string cleanPath)
        {
            if (!HasGitRepository() || string.IsNullOrEmpty(cleanPath)) return false;
            string repoRoot = FindRepositoryRoot();
            var paths = new List<string> { cleanPath };
            if (!cleanPath.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
            {
                string metaPath = Path.Combine(repoRoot, cleanPath + ".meta");
                if (File.Exists(metaPath)) paths.Add(cleanPath + ".meta");
            }

            foreach (var p in paths)
            {
                await RunCommandAsync($"checkout --theirs -- \"{p}\"", null, null);
                await RunCommandAsync($"add -- \"{p}\"", null, null);
            }
            return true;
        }

        /// <summary>
        /// Marks a conflicting file as resolved by staging it.
        /// </summary>
        public static async Task<bool> MarkConflictResolvedAsync(string cleanPath)
        {
            if (!HasGitRepository() || string.IsNullOrEmpty(cleanPath)) return false;
            string repoRoot = FindRepositoryRoot();
            var paths = new List<string> { cleanPath };
            if (!cleanPath.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
            {
                string metaPath = Path.Combine(repoRoot, cleanPath + ".meta");
                if (File.Exists(metaPath)) paths.Add(cleanPath + ".meta");
            }

            foreach (var p in paths)
            {
                await RunCommandAsync($"add -- \"{p}\"", null, null);
            }
            return true;
        }

        /// <summary>
        /// Resolves all currently conflicted files using either 'ours' or 'theirs'.
        /// </summary>
        public static async Task<bool> ResolveAllConflictsAsync(bool useOurs)
        {
            var conflicts = await GetConflictedFilesAsync();
            foreach (var file in conflicts)
            {
                if (useOurs)
                    await ResolveConflictWithOursAsync(file);
                else
                    await ResolveConflictWithTheirsAsync(file);
            }
            return true;
        }
    }
}
