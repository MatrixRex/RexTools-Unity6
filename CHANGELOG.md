# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]


## [0.9.1] - 2026-11-25

### Fixed
- Prefab Replacer: toggling **Match Local Transform** / **Match Global Transform** no longer throws a `NullReferenceException`, and the other option now unchecks as intended.
- Prefab Replacer: **Match Global Transform** no longer gives replacements the wrong scale under a scaled parent.
- Prefab Replacer: replacements for root objects are now created in the original object's scene instead of the active scene.

## [0.9.0] - 2026-11-25

### Added
- Visual Focus: Added `Visual Focus`, a replacement for Unity's Frame Selected (**F**) in the Scene View and Hierarchy that frames what the selection actually renders, including all visible children, instead of just the root. UI, hidden objects and hidden layers are ignored, and the default framing is used when nothing visible is found. The **Fill** amount (default 0.7 = 70% of the Scene View) is set in `Preferences > Rex Tools > Visual Focus` (`Tools > Rex Tools > Visual Focus`).
- **Prefab Placer:** added **Span** snap mode for long objects (logs, planks, fences, pipes). Instead of projecting from the pivot, the object is laid along its long axis (the longest axis of its object-space bounds, whatever its direction) and the surface is probed straight down at 11 points along it. Like a rigid rod under gravity, it rests on the highest supports under its center of mass (upper convex hull of the height profile), so it pitches along slopes, bridges dips, balances on ridges and overhangs cliff edges instead of sinking into them. Works for Ctrl placement and Grab (G), always rests the bottom of the object's bounds on the surface so its thickness sits above it whatever the pivot (Anchor is ignored, Offset still applies), and draws its bottom line, the support points it rests on and every probe (red where a probe finds no surface). Included in the `C` cycle and the overlay Snap button (`4:Spn`).
- **Prefab Placer:** press `C` in the Scene View to cycle Snap Mode (Off, Surface Normal, Upright, Y Plane, Span); the new mode is shown briefly as a Scene View notification. Rebindable in Edit > Shortcuts.
- **Prefab Placer:** X/Y/Z constrained Grab / Rotate / Scale now follow the Scene View's native Global / Local pivot rotation toggle (previously always global; scale was always local).
- Project Scanner: Added `Project Scanner` tool (`Tools > Rex Tools > Project Scanner`) that scans a folder for models and/or prefabs and reports polycount per object: the vertex and triangle counts of every MeshFilter and SkinnedMeshRenderer in an asset are combined into one row, with a per-mesh breakdown on hover.
- Project Scanner: Added a **Max Vertices** budget that flags over-limit objects live (no rescan), filter tabs (All, Over Limit, Within), name search, sortable Name / Meshes / Verts / Tris columns, an optional **LOD0 Only** mode that ignores LOD1+ meshes of LOD Groups, and a **Select Over Limit** action that selects the offending assets in the Project view.

### Changed
- **Prefab Placer:** the Scene View overlay is now a compact horizontal toolbar (like Unity's own tool overlay). Settings are toggle/cycle text buttons in a horizontal row with details in tooltips; Offset / Rotate Step / Scale Step sit in a collapsible values section.

### Fixed
- Scene Pack / Texture Repacker: fixed `CS0619` compile errors on newer Unity 6 versions (e.g. 6000.6), where `GetInstanceID()` and `EditorUtility.InstanceIDToObject` are obsolete errors. `ScenePackEditor.OnOpenAsset` takes an `EntityId` on `UNITY_6000_3_OR_NEWER` and keeps the `int` form before that; the Texture Repacker pixel cache is keyed by the texture itself, so it needs no ID API on any version (`TextureRepackerUtils.RemoveFromCache(int)` is removed; use `RemoveFromCache(Texture2D)`).


## [0.8.0] - 2026-09-28

### Added
- Prefab Placer: Added `Prefab Placer` Scene View tool (`Tools > Rex Tools > Prefab Placer`) with a UI Toolkit Scene View overlay (Enabled, Snap Mode, Anchor, Offset, Grab Mode, Keep Rotation, Random Rotate, World Y, Rotate/Scale Step) persisted through `RexProjectPrefs`.
- Prefab Placer: Added Ctrl place mode with a live mesh preview at the cursor for the selected prefab. A Project prefab keeps its own rotation/scale; a Scene prefab instance keeps its current rotation/scale and parent. Ctrl + Left-click places (undoable) and selects the new instance, Ctrl + Right-click deletes the hovered prefab instance (highlighted red, undoable).
- Prefab Placer: Added collider-less surface snapping (`SurfaceRaycaster.cs`) using GPU picking plus mesh ray intersection, with terrain heightmap, collider and bounds fallbacks. Snap modes: Off (horizontal/camera plane), Surface Normal, Upright, Y Plane (grab slides on the horizontal plane at the object's previous Y; hold Shift while grabbing to use it from any mode); anchors: Pivot or Bounds Bottom.
- Prefab Placer: Added Blender-style modal G (grab), R (rotate) and S (scale) for selected scene objects with X/Y/Z axis constraints, a **Grab Mode** (Cursor: snap to the surface under the cursor; Offset: keep the grab offset and sample the surface at the object's screen position), a **Keep Rotation** grab toggle (surface alignment layers over the existing rotation instead of resetting it), a **Random Rotate** toggle (random spin per grab and per placement, previewed before placing, around world up or the object's up axis per World Y, in Rotate Step increments), a **World Y** toggle (Rotate spins around world up instead of the view axis), Ctrl stepping, LMB/Enter confirm, RMB/Esc cancel, single-step undo, and a Scene View status HUD. Shortcuts use custom shortcut contexts (active only while the tool is enabled) and are rebindable under `Edit > Shortcuts > Rex Tools`.


## [0.7.0] - 2026-09-24

### Added
- Image Resizer: Added `Image Resizer` tool (`Tools > Rex Tools > Image Resizer`) to analyze texture folders, compare physical disk resolutions against `TextureImporter.maxTextureSize` (or active platform overrides), and downscale oversized master image files on disk via GPU.
- Image Resizer: Added fast zero-allocation binary image header parser (`ImageHeaderReader.cs`) extracting dimensions in microseconds for PNG, JPEG, TGA, BMP, and PSD files.
- Image Resizer: Added `ImageResizerCore.cs` handling recursive folder scanning, aspect-ratio preserved downsampling, optional power-of-two rounding, sRGB/Linear color space fidelity (protecting normal maps), and format encoding (PNG, JPG, TGA, EXR).
- Image Resizer: Added automatic safety backups preserving directory structure in `TextureBackups/` before files are overwritten.
- Image Resizer: Added UI Toolkit window (`ImageResizerWindow.cs`, `.uxml`, `.uss`) adhering to 3-Tier Anti-Squash Architecture and standard layout alignment, featuring real-time `RexSearchBar` filtering, filter tabs (All, Oversized, Optimal), disk savings metrics, and single-click asset pinging in the Project view.

## [0.6.6] - 2026-09-24

### Fixed
- Git Integration: Resolved "unsupported methods" main toolbar injection warning and element hiding in Unity 6000.3+ (Unity 6.3) by adopting the official `UnityEditor.Toolbars.MainToolbar` and `[MainToolbarElement]` API with native button, context menu, and state refreshing.
- Git Integration: Preserved full backward compatibility for Unity versions prior to 6000.3 using conditional compilation (`UNITY_6000_3_OR_NEWER`) and legacy playmode zone injection fallback.


## [0.6.5] - 2026-09-22

### Added
- Git Integration: Relocated repository-level actions (Fetch, Pull, Push) directly into the top Repository Status box, ensuring they remain visible and accessible across all tabs (Changes, History, Branches).
- Git Integration: Added branch merging support with dedicated "Merge" buttons beside each non-current local and remote branch row in the Branches tab.
- Git Integration: Added modal dialog `GitMergeWindow` (`GitMergeWindow.cs` & `.uxml`) with real-time incoming commit preview, commit count, fast-forward capability badges, pre-merge remote fetch option, merge strategy selection (Default, No Fast-Forward, Squash), and working tree auto-stash protection.
- Git Integration: Added automatic pre-merge fetching to pull latest remote commits before executing the merge.
- Git Integration: Added comprehensive merge conflict handling in `GitIntegrationWindow` with an interactive conflict banner showing conflicted file count, "Abort Merge" (`git merge --abort`), "Complete Merge" (`git commit --no-edit`), and batch "Resolve All (Ours)" / "Resolve All (Theirs)" shortcuts.
- Git Integration: Added conflict status badges (`[!C]`), visual "Resolve ▾" buttons, and right-click context menus on conflicted files in both hierarchical tree and flat list views with actions (*Resolve with Ours*, *Resolve with Theirs*, *Mark as Resolved*, and *Open in External Editor*).
- Git Integration: Added `GitRunner` merge automation methods (`IsMergeInProgressAsync`, `GetMergeHeadInfoAsync`, `GetConflictedFilesAsync`, `GetIncomingCommitCountAsync`, `GetIncomingCommitsPreviewAsync`, `CanFastForwardAsync`, `FetchBranchAsync`, `MergeBranchAsync`, `AbortMergeAsync`, `ContinueMergeAsync`, `ResolveConflictWithOursAsync`, `ResolveConflictWithTheirsAsync`, `MarkConflictResolvedAsync`, `ResolveAllConflictsAsync`).
- Git Integration: Added project window focusing and pinging when clicking a file in the changed files list (both hierarchical tree and flat list views), automatically verifying file existence on disk, resolving package/asset paths, and bringing the Project window into focus.
- Styles: Added standardized form and modal dialog classes (`.rex-modal-root`, `.rex-modal-header`, `.rex-modal-content-scroll`, `.rex-no-squash`, `.rex-form-field`, `.rex-form-toggle`, `.rex-form-label`, `.rex-modal-btn-row`, `.rex-modal-cancel-btn`, `.rex-modal-submit-btn`) in `RexToolsStyles.uss` to enforce pixel-perfect control alignment and non-squashing responsive vertical scrolling.
- Architecture: Added mandatory Window & Form Layout Alignment and 3-Tier Anti-Squash Architecture rules in `AGENTS.md`, `design.md`, `docs/ui-toolkit-guide.md` (Section 13), and `.agent/rules/window-layout-alignment.md` to prevent future misaligned controls, staggered labels, and collapsed content areas during window resizing.

### Changed
- Git Integration: Converted bottom Operations box into a dedicated Commit and Staging section, hiding it cleanly when inspecting History or Branches tabs.
- Git Integration: Redesigned `GitMergeWindow` source commit display into a clean, multi-line card separating commit SHA, incoming count badge, full message, and author/date metadata across distinct lines for effortless readability.
- Git Integration: Standardized `GitMergeWindow` on default Git merge (fast-forward if possible, otherwise 3-way merge commit), removing the manual Strategy dropdown for a streamlined, clutter-free workflow.
- Git Integration: Made pre-merge remote fetching automatic by default in the background and removed the manual fetch toggle from the merge dialog.
- Git Integration: Upgraded merge auto-stash in `GitRunner` to utilize Git's native `--autostash` flag directly in `git merge`, performing atomic stash/merge/pop operations and eliminating race conditions with Unity's background package manager resolver modifying `packages-lock.json` between commands.

### Fixed
- Git Integration: Fixed window resizing squashing the commit message area and dialog settings by wrapping content in a dedicated vertical ScrollView (`.rex-modal-content-scroll`) with non-shrinking cards (`.rex-no-squash`), maintaining all heights, paddings, margins, and gaps while enabling automatic vertical scrolling when the window size is small.
- Git Integration: Fixed layout and control alignment in `GitMergeWindow` (`GitMergeWindow.uxml` and `GitIntegrationStyles.uss`), synchronizing label widths to 110px, zeroing toggle input margins, organizing merge options logically, and adding descriptive tooltips.
- Git Integration: Fixed target branch label in `GitMergeWindow` displaying `"--"` instead of the actual branch name by ensuring `SetTargetBranch` updates before and during initialization.


## [0.6.4] - 2026-09-16

### Added
- Git Integration: Added modern GPU-accelerated vector graph visualizer (`GitGraphCell`) for the History tab with multi-color branch tracks and circular commit nodes using `Painter2D`.
- Core: Added reusable `RexSearchBar` component (`Editor/Core/RexSearchBar.cs`) with integrated search icon, clear button, and reactive change callbacks.
- Git Integration: Added dedicated "Branches" tab (`Changes`, `History`, `Branches`) in `GitIntegrationWindow` with real-time `RexSearchBar` filtering, local branch badges (Current, Upstream, Unpublished), switch buttons, safe branch deletion with unmerged warnings, and remote tracking branch checkout.
- Git Integration: Added modal dialog `GitCreateBranchWindow` (`GitCreateBranchWindow.cs` & `.uxml`) with real-time Git ref-format validation, base branch dropdown, aligned form layout, and optional immediate checkout.
- Git Integration: Added right-click context menu on `GitToolbarExtender` playmode toolbar indicator for fast branch switching and branch creation without opening the main window.
- Git Integration: Enabled new branch pushing by detecting when a local branch has no upstream tracking branch on the remote, prompting a confirmation dialog to publish and track the branch (`git push --set-upstream <remote> <branch>`), and providing a fallback prompt if a standard push fails with a missing upstream error.
- Git Integration: Added `GitRunner.GetAllBranchesDetailedAsync()`, `GitRunner.GetLocalBranchesDetailedAsync()`, `GitRunner.GetRemoteBranchesAsync()`, `GitRunner.SwitchBranchAsync()`, `GitRunner.CreateBranchAsync()`, `GitRunner.DeleteBranchAsync()`, and `GitRunner.ValidateBranchName()`.
- Git Integration: Added accurate status messaging (`Branch not published to remote`) and Push button badge notification when active on an unpublished branch.

### Changed
- Git Integration: Streamlined Repository Status section to be pure informational, removing redundant New Branch and branch switcher buttons in favor of the dedicated Branches tab.
- Git Integration: Pinned the active current branch to the top of the local branch list in the Branches tab.
- Git Integration: Implemented instant cache rendering when switching to the Branches tab to eliminate switching latency.

### Fixed
- Git Integration: Fixed diagonal graph line breaks across merge and branch commits in the History tab by properly handling lane transitions vs. pass-through columns with 0px offset discrepancy.
- Git Integration: Synchronized History column widths dynamically so commit SHAs, messages, and dates remain perfectly aligned regardless of branch count.
- Git Integration: Fixed missing glyph tofu square (`□`) by removing unsupported emoji from the repository branch status label.
- Git Integration: Fixed `Unable to load the icon: 'd_CollabPull'` and `d_CollabPush` console errors by using universal built-in editor icons and safe texture querying.
- Git Integration: Fixed form element and button alignment in `GitCreateBranchWindow`.
- Core / Scene Pack / Texture Repacker: Fixed compile errors (`CS0246`) by restoring standard `instanceID` / `GetInstanceID()` / `InstanceIDToObject` usages in `ScenePackEditor`, `TextureRepackerUtils`, and `TexturePackSeparator`.


## [0.6.3] - 2026-09-15

### Fixed
- Core: Fixed Unity 6 compiler compatibility across internal editor utilities.


## [0.6.2] - 2026-09-15

### Added
- Batch Material Editor: Added 'Copy to All' icon button beside the remove button on material rows in the Editor tab to copy the selected affected property field to all other materials in the PropertyGroup (if supported by their shaders).
- Core: Added reusable `RexMaterialList` component (`RexTools.Editor.Core`) featuring header action buttons ("GET SELECTION", "CLEAR", "ALL", "NONE"), item count badges, drag-and-drop support for Materials, GameObjects, Prefabs, and Folders (with recursive renderer shared material extraction), item selection toggles, pingable material names, and individual deletion.
- Batch Material Editor: Reused `RexMaterialList` in the Scanner tab with multi-select support, allowing users to drag and drop Prefabs, 3D models, folders, or materials directly to extract all materials and create PropertyGroups.
- Core: Added reusable `RexShaderField` component supporting both Shader and Material drag-and-drop, automatically extracting `mat.shader` when a Material is assigned.
- Batch Material Processor: Integrated `RexShaderField` so users can drop Material assets directly into the Shader field.
- Batch Material Processor: Added enable toggles in front of each map row in Suffix Rules to skip unneeded texture searches during processing.
- Batch Material Processor: Added shared field toggle buttons with dynamic dropdown selectors allowing maps to bind directly to other enabled map textures instead of searching disk.
- Core / Batch Material Processor: Added shader property description cleaning (`RexShaderField.CleanPropertyDescription`) to automatically strip custom drawer directives, foldouts, and bracketed tags (e.g. `[FOLDOUT(...)]`, `[_CELPRIMARYMODE_STEPS]`) and display clean, human-readable map names.
- Batch Material Processor: Overhauled texture matching engine with intelligent material prefix/suffix variant stripping (`M_`, `MAT_`, `MI_`, `_mat`, etc.), texture prefix stripping (`T_`, `TEX_`), token boundary detection for short single-letter suffixes (`_d`, `_n`, `_m`, `_r`, `_ao`) preventing false word endings, resolution/UDIM metadata stripping (`1k`, `2k`, `4k`, `1024`, `2048`, `4096`, `1001`), folder pack matching (`Folder/BaseColor.png`), and prioritized compound exact scoring.
- Batch Material Processor: Added universal divider and token boundary support (handling underscores `_`, hyphens `-`, dots `.`, spaces, CamelCase, and number transitions like `mat1color`) along with smart numeric index matching (`mat_1` matches `mat_1_color` as exact compound, gracefully matches `mat_color`, and rejects mismatching indexes like `mat_2_color`).
- Batch Material Processor: Expanded default texture suffix rules to support Specular (`_specular, _spec, _s, _specgloss`), Opacity/Alpha (`_opacity, _alpha, _transparency, _opac, _a`), and ARM packed maps (`_arm`). Expanded supported texture formats to include `.hdr`, `.exr`, `.webp`, `.psd`, `.tif`, and `.tiff`.

### Changed
- Batch Material Processor: Refactored material list area to use the modular `RexMaterialList` component, gaining support for prefab and folder drag-and-drop.
- Batch Material Processor: Renamed folder label from "Folder:" to "Texture Folder:" and aligned label widths.

### Fixed
- Batch Material Editor: Fixed PropertyGroup name field losing focus after typing a single character by preventing inspector updates from clearing the UI while editing.
- Batch Material Editor: Fixed Property Type enum field in Editor tab not immediately activating corresponding value fields (`ColorField`, `FloatField`, `Vector4Field`, `ObjectField`) upon changing the enum in the window without needing to re-toggle in the Inspector.


## [0.6.1] - 2026-09-10

### Added
- Workflows: Added feature branch & completion workflow (`.agent/workflows/feature-workflow.md`) and updated `AGENTS.md` to prevent developing directly on `main` and enforce user confirmation before merging, branch clearing, or version bumping.
- Core (RexProjectPrefs): Added persistent per-project tool option and active tab saving stored in `UserSettings/RexToolsSettings.json`. All tools (Quick Shot, Texture Repacker, Unused Assets Finder, Prefab Replacer, Batch Material Processor, Batch Material Editor, Palette Texture Modifier, Git Integration, and Animation Event Copier) now restore their last configured options and active tabs upon reopening without dirtying Git.
- Git Integration: Added Project window context menu items (`Commit Selected` and `Commit Selected with Dependencies`) to quickly open the Git window with selected files, folders, and asset dependencies ready for staging and commit.
- Palette Texture Modifier: Added Auto Save mode (`Auto Save Texture on Change / Undo`) to automatically overwrite texture assets on disk on color/grid modifications and Undo/Redo operations. Added "Reset Grid Colors" and "Reset Selected" buttons to restore cells to their original texture colors.
- Palette Texture Modifier: New tool for editing low-resolution palette textures (16x16, 32x32, 64x64) with interactive grid canvas (`PaletteCanvasElement`), custom cell segmentation, live Color Picker and Hex editing, cell merging and splitting, full Undo/Redo integration, and PNG asset file overwriting.

### Changed
- Git Integration: Changed default file staging state from "Selected All" to "Unselected All" when opening the Git window normally.

### Optimized
- Palette Texture Modifier: Optimized Auto Save with instant in-memory canvas rendering (0ms UI lag during live color slider dragging) and debounced 350ms disk writes/asset reimports via `EditorApplication.update` loop.
- ShaderGraph Tools: Gated background `OnEditorUpdate` execution in `ShaderGraphSearchExtension`, `ShaderGraphOutputPreviewExtension`, `ShaderGraphOrganizerExtension`, and `ShaderGraphCustomFunctionSyncExtension` to only run when a Shader Graph window is focused (`EditorWindow.focusedWindow`), eliminating per-frame `Resources.FindObjectsOfTypeAll` heap scans and GC overhead when working elsewhere in Unity Editor.


## [0.6.0] - 2026-07-14

### Added
- ShaderGraph Organizer: Added "Auto Align Inputs" context menu action when right-clicking a node, which aligns connected input nodes horizontally, distributes them vertically, centers the stack relative to the target node, and updates the graph selection.
- ShaderGraph Output Preview: Added a context menu option to preview any output slot of a selected node by connecting it directly to the master stack's Base Color (Unlit) or Emission (Lit) input blocks, with automatic validation, conflicting connection cleanup, full undo support, and a `Restore Connection` action to revert the preview and restore original inputs.
- ShaderGraph Custom Function Sync: Added a context menu action `Rex Tools/Sync Ports from HLSL` to automatically synchronize and generate input/output slots for `CustomFunctionNode` based on an HLSL file signature, preserving existing connections.
- Git Integration: Hierarchical collapsible folder tree view as the default view, and list view on a separate tab (using `RexTabGroup`).
- Git Integration: Bulk directory operations where checking/unchecking a folder checkbox recursively updates all files/folders nested inside it.
- Git Integration: Added 'Expand All' and 'Collapse All' buttons to quickly expand or collapse all directory nodes in the tree view.
- Git Integration: Optimized UI rebuilding and tab switching performance using a dual ScrollView layout (`treeViewScroll` and `listViewScroll`), in-place checkbox syncing, in-place folder expand/collapse updates, and a local icon cache (`iconCache`) to bypass slow disk checks and `AssetDatabase` queries.
- Git Integration: Added an animated loading state showing a spinner directly in the changed files list and status bar when refreshing Git status, preventing the appearance of a frozen UI.
- Git Integration: Added visual notification badges (red dots) on the Changes and History tabs to indicate local modifications and unpushed/unpulled commits.
- Git Integration: Upgraded Fetch, Pull, and Push action buttons to feature built-in Unity version control icons and styled them matching the rex-button design system.
- Git Integration: Added notification badges (dots) over the Pull and Push buttons that automatically appear when there are incoming changes (behind > 0) or outgoing changes (ahead > 0).
- Scene Pack: A custom asset type that represents a list of SceneAssets with custom icon support, allowing users to open all configured scenes at once by double-clicking the asset or using the 'Open Scene Pack' buttons in its custom inspector UI.
- Core: Added a "clear" button component to `RexTextureField` slots that appears when a texture is bound, enabling fast clearing with mouse propagation prevention to avoid opening Unity's object selector.
- Core: `RexTexturePreview` — reusable styled texture preview component featuring an image container and a maximize button to view the texture full-size.
- Texture Repacker: Unified all preview areas (combined preview in PACK, mixed preview in MIX, and channel extraction previews in UNPACK) to use the new `RexTexturePreview` component.
- Texture Repacker: Refactored the UNPACK channel layout to use a 2x2 grid of slot boxes matching the PACK tab, rendering real-time greyscale channel previews with custom suffix inputs, invert toggle buttons, maximize buttons, header checkboxes, and card opacity fading when disabled.
- Core: `RexTextureField` — reusable styled drag-and-drop field for Texture2D assets with support for object pickers, custom color previewing, action events, and multi-line instruction labels ("or click to select").
- Core: Path validation support to `RexFolderSelector` with a `required` parameter/property, empty path border highlight, and a required tip label below the input.
- Quick Shot: Refactored window layout to use a ScrollView for settings, keeping the header, help box, and capture button fixed.
- Quick Shot: Enabled the header help button and added a quick start guide help box explaining tool parameters (Export Path, Capture Mode, Render Scale, Transparent BG, and Post Operations).
- RexToolsStyles: Added `.rex-button` and `.rex-toggle-btn` classes as standard button styling and toggle button styling.
- Quick Shot: Auto Copy setting to automatically copy captured screenshots to the system clipboard (supported on Windows and macOS).
- Core: `RexSlider` — reusable custom slider with configurable snap increment, tick marks, draggable thumb, editable value field, and reset button.
- Core: `RexButton` — reusable button component with label/icon modes, toggle support, hover/press states, and click flash.
- Quick Shot: Refactored render scale slider to use `RexSlider` with 0.25 snap increment.
- Quick Shot: Refactored post-operation toggle buttons (Auto Open, Auto Copy) to use `RexButton`.
- RexSlider reset button now uses `RexButton` with `d_Refresh` icon.
- Core: `RexActionButton` — large action button with custom tint color, hover/press states, click flash, disabled dimming, icon support.
- Quick Shot: Refactored capture button to use `RexActionButton`.
- Git Integration: A background-threaded Git status and management window (stage, commit, push, pull, fetch).
- Git Integration: Interactive branch and remote status label injected directly into the editor play control toolbar.
- Batch Material Processor: A standalone tool for batch setting material shaders and auto-assigning texture maps from a selected directory using customizable suffix rules and dry-run preview.

### Changed
- Git Integration: Optimized checkbox selection/deselection performance by migrating to a bottom-up linear-time O(N) tree sync, optimizing ancestor state checks, and introducing a nested updating state counter to prevent event callback recursion, keeping checkmark updates visual-only in-memory and eliminating UI freezes.
- Git Integration: Removed the repository path display label from the header status box to keep the layout minimal and clean.
- Git Integration: Refactored `GitIntegrationWindow.cs` to separate non-UI Git operations, path parsing, and file deletions into `GitRunner.cs`, reducing the window's size by ~32% and consolidating business logic.
- Git Integration: Migrated the layout of `GitIntegrationWindow.cs` to `GitIntegrationWindow.uxml` and separated all C# inline styles into a dedicated `GitIntegrationStyles.uss` stylesheet, reducing the C# file size by an additional 128 lines (~42% reduction overall).
- Git Integration: Removed horizontal scrollability on the changed files ScrollView to prevent hijacking mouse vertical scrolling, and added ellipsis truncation (`...`) to file path labels.
- Git Integration: Removed the individual row discard (delete) buttons in the changed files list, relying instead on the global "DISCARD SELECTED" button.
- Git Integration: Skip folder entries and list all changed files recursively (using `--untracked-files=all` status mode) while automatically staging, committing, and discarding parent folder `.meta` files to match standard Git client behavior.
- Git Integration: Display generic asset type icons (script, prefab, folder, material, etc.) next to the changed file status prefixes.
- Git Integration: Select the clicked asset in the Project window (in addition to highlighting/pinging it) when clicking a path in the changed files list.
- Git Integration: Hide `.meta` files from the changed files list UI while automatically staging, committing, and discarding them alongside their corresponding source assets.
- Git Integration: Wrapped repository status and changed files foldout in a ScrollView while pinning the operations panel to the bottom of the window (fixed) to prevent UI overflow in smaller editor windows.
- Texture Repacker: Replaced the standard Unity `Toggle` for channel inverting on the PACK tab with the custom toggle `RexButton` component matching the UNPACK tab.
- Texture Repacker: Wrapped the PACK tab channel grid inside a new container titled `"PACK SETTINGS"` to match the container hierarchy and styling of the UNPACK tab.
- Core: Updated `RexTexturePreview` to feature a 1px border, 4px rounded corners, and render the drop component's background color when empty.
- Texture Repacker: Added context-specific placeholder messages ("packed texture preview", "mixed texture preview", "channel preview") to empty preview components and dynamically hide their maximize buttons when no texture is bound.
- Texture Repacker: Refactored the UI to reuse custom `RexSlider`, `RexButton` (for preview modes, channel swizzling, VAL toggles, and mix selectors), and `RexActionButton` components (featuring tab-specific background tints for PACK, UNPACK, and MIX operations), and cleaned up C# inline style properties to use standard USS layout classes.
- Texture Repacker: Adjusted output settings rows in PACK, UNPACK, and MIX tabs to use a compact 50px fixed-width left column for "Name:" and "Path:" labels, allowing text fields and folder selectors to expand and fill the remaining space.
- Texture Repacker: Split channel slots in the PACK tab into distinct **Texture** and **Value** modes, showing only the relevant controls (drop zone, swizzle row, and invert toggle for Texture mode; value slider for Value mode) to simplify the workflow and reduce visual clutter.
- Texture Repacker: Made output folder paths required across PACK, UNPACK, and MIX tabs, defaulting the initial path to "Assets" while auto-detecting and filling the dropped asset's directory path, prompting validation errors, and blocking execution with dialogs if an operation is run with an empty folder path.
- Texture Repacker: Centered the Invert toggle and positioned its label and checkbox closer together inside the PACK slots to improve alignment and layout.
- Texture Repacker: Adjusted the UNPACK mode channel extraction row layout to place checkboxes first, followed by the channel names, and introduced toggle buttons to invert individual channels during unpacking.
- Texture Repacker: Fixed full-size preview maximize button missing/unsupported Unicode icon by replacing it with a styled Image element rendering Unity's built-in "d_Profiler.Open" icon and added a tooltip.
- Animation Event Copier: Refactored the auto-match and copy buttons to use the custom `RexButton` and `RexActionButton` C# components.
- Animation Event Copier: Displays validation warnings within the window if the source or target object does not contain any animation clips or is not a valid model asset (FBX).
- RexSlider: Added 3px left and right padding to improve horizontal spacing.
- Quick Shot: Refactored the export path section to use the custom `RexFoldout` component and standard button/toggle styles for the control row.
- Batch Material Editor: Removed the focus button from the scanner list; the ObjectFields are now interactive and can be clicked to ping/focus the material in the Project window, while remaining read-only.
- Unused Assets Finder: Refactored the subfolders tree view section to use the custom `RexFoldout` component with a scrollable list area inside, wrapped the screen content in a main ScrollView, wrapped the tab results inside a scrollarea with a max-height limit, refactored the scan and delete-all buttons to use the custom `RexActionButton` component, and moved the delete-all button (renamed to "DELETE SELECTED") to the bottom of the window as a full-width sticky action button.
- Unused Assets Finder: Consolidated the legacy IMGUI implementation and the UI Toolkit implementation into a single `UnusedAssetsFinder.cs` file.

### Fixed
- Git Integration: Fixed an `InvalidOperationException` on `TaskCompletionSource` during background process execution by switching to `TrySetResult`, registering active Git processes for termination on assembly reload (`AssemblyReloadEvents.beforeAssemblyReload`), and suppressing completion/callback delegation during domain reloads.
- USS: Resolved unknown USS property warnings (`text-transform`, `gap`, `user-select`, `pointer-events`) and cursor warnings by using margin-based spacing and Unity-supported cursors.
- Core: Fixed unused field/variable warnings in `AnimationEventCopierWindow` and `ShaderGraphSearchExtension`.
- Unused Assets Finder: Replaced obsolete `FindObjectsOfType` calls with `FindObjectsByType`.
- Scene Pack: Fixed layout alignment by adding padding to prevent the list foldout arrow from going out of bounds.

## [0.5.0] - 2026-03-03

### Added
- Texture Repacker: New **Mix** tab for blending textures with modes (Multiply, Add, Screen, etc.).
- Texture Repacker: High-resolution **Live Preview** window for inspecting details at original size.
- ShaderGraph Search: Connection-based node navigator with back/forward traversal and branch memory.

### Fixed
- Texture Repacker: Fixed UI clipping issues and improved field scaling in smaller windows.
- RexToolsStyles: Enhanced responsive layout constraints for multi-column tool grids.

## [0.4.0] - 2026-02-23

### Added
- Quick Shot: High-resolution screenshot utility for Scene and Game views.

## [0.3.0] - 2026-02-23

### Added
- ShaderGraph Organizer: Align context menu (Left, Right, Up, Down) for aligning selected nodes in the ShaderGraph editor.
- ShaderGraph Organizer: Distribute context menu (Horizontal, Vertical) for evenly spacing selected nodes.

## [0.2.0] - 2026-01-27

### Added
- Unused Assets Finder: New UI Toolkit implementation.
- Unused Assets Finder: Collapsible subfolder tree view for recursive asset scans.
- RexToolsStyles: Added new utility classes (`.rex-row`, `.rex-result-item`, `.rex-hidden`) for standardized layouts.

### Changed


### Fixed


## [0.1.0] - 2026-01-25

### Added
- Texture Repacker: A comprehensive tool for RGBA channel packing and unpacking.
- Reusable USS design system for RexTools editor extensions.
- Branded header and interactive help system for tools.

## [0.0.1] - 2026-01-25

### Added

- Initial project setup.
- Initial RexTools utility implementation.
- ShaderGraph Search extension for searching nodes in ShaderGraph.
- New `.agent` workflows for automated documentation and changelog management.
- Standardized `README.md` structure for tool guides.
