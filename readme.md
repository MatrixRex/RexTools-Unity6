# RexTools

A collection of professional utility tools for Unity 6.

## 🛠️ Tools

### 🔍 ShaderGraph Search
Adds a powerful search bar to the ShaderGraph editor, inspired by IDE-style navigation. It allows you to quickly find and jump to any node, group, or blackboard variable within your graph.

*   **Usage**: 
    1.  Open any ShaderGraph.
    2.  Use the search bar located in the top-right of the toolbar.
    3.  Type a node name or type (e.g., "Add", "Texture", "Variable").
    4.  Select a result from the dropdown to frame it instantly.
    5.  Use the **Up/Down** buttons to cycle through multiple instances of the same node type.

### 🔗 ShaderGraph Node Navigator
A connection-aware navigation system for ShaderGraph. It allows you to traverse through node inputs and outputs connections.

*   **Usage**:
    1.  Select any node in the ShaderGraph.
    2.  Use the **Back/Forward** buttons in the toolbar to navigate through connected nodes.
    3.  Use the **Next/Previous Connection** (Up/Down) buttons to cycle through multiple nodes connected to the same port.
    4.  The branch selector shows your current position in the connection list (e.g., `(2/5)`).

### 📐 ShaderGraph Organizer
Adds alignment and distribution tools to the ShaderGraph editor context menu. Quickly organize selected nodes to clean up your graph layout.

*   **Usage**:
    1.  Open any ShaderGraph.
    2.  Select 2 or more nodes in the graph.
    3.  Right-click to open the context menu.
    4.  **Align**: Choose **Left**, **Right**, **Up**, or **Down** to snap nodes to a common edge.
    5.  **Distribute**: Choose **Horizontal** or **Vertical** to evenly space nodes with a consistent gap.
    6.  **Auto Align Inputs**: Right-click over any node with connected inputs. Select **Auto Align Inputs** to align the connected nodes horizontally, distribute them vertically with a consistent gap, and center the entire stack relative to the target node.


### ⚡ ShaderGraph Custom Function Sync
Automatically synchronizes and generates input and output ports (slots) for a `CustomFunctionNode` in the ShaderGraph editor based on the signature of its referenced HLSL file, preserving existing connections.

*   **Usage**:
    1.  Open any ShaderGraph.
    2.  Create a **Custom Function** node and set its type to **File**.
    3.  Assign your `.hlsl` source file to the node and set the **Name** of the function.
    4.  Right-click the selected Custom Function node to open the context menu.
    5.  Select **Rex Tools > Sync Ports from HLSL**.
    6.  The input and output ports will automatically populate based on the HLSL function parameters, maintaining any existing connections for matching ports.

### 👁️ ShaderGraph Output Preview
Adds a contextual menu action to preview any output slot of a selected node by connecting it directly to the Master Stack's **Emission** block (if a Lit shader) or **Base Color** block (if an Unlit shader). It automatically handles conflicting connection cleanup and updates the graph immediately.

*   **Usage**:
    1.  Open any ShaderGraph.
    2.  Select any node that has output ports.
    3.  Right-click the selected node to open the context menu.
    4.  Navigate to **Rex Tools > Preview Output** and select the specific output slot you want to preview.
    5.  The connection will automatically draw from that slot to the appropriate Master Stack input block for instant previewing.

### 📸 Quick Shot
A high-resolution screenshot utility that allows you to capture the Scene view or Game view with custom scaling and transparency.

*   **Usage**:
    1.  Go to `Tools > Rex Tools > Quick Shot`.
    2.  Set the **EXPORT PATH** where you want to save your screenshots.
    3.  Choose between **Scene** or **Game** mode.
    4.  (Game Mode Only) Adjust **Render Scale** for higher resolution or toggle **Transparent BG**.
    5.  Click **CAPTURE SCREENSHOT**.

### 🧹 Unused Assets Finder
Scans your project for assets that are not referenced in any scene or by other assets, helping you identify and remove redundant files to keep your project clean.

*   **Usage**:
    1.  Go to `Tools > Rex Tools > Unused Assets Finder`.
    2.  Set the **Folder** path (default is `Assets`).
    3.  Toggle **Recursive Search** to scan subdirectories.
    4.  Click **FIND UNUSED ASSETS**.
    5.  Browse results categorized by **Textures**, **Prefabs**, **Models**, and **Other**.
    6.  Click an asset name to ping it in the project, or use the **Trash Icon** to delete it.
    


### 🖼️ Texture Repacker
A utility for packing multiple textures into individual RGBA channels or extracting existing channels into separate images.

*   **Usage**:
    1.  Go to `Tools > Rex Tools > Texture Repacker`.
    2.  **PACK**: Drag up to 4 textures into the RGBA slots. Swizzle channels using the (R\|G\|B\|A) buttons, or use the **VAL** override for constant values.
    3.  **UNPACK**: Drag a source texture to extract its channels. Choose which channels to extract and set custom suffixes.
    4.  **MIX**: Combine a **Base** and **Layer** texture using blend modes (Multiply, Overlay, Soft Light, etc.). Customize channels and opacity for each layer.
    5.  **PREVIEW**: Use the **⛶ Maximize** button on any tab to open a high-resolution, original-size preview window for detailed inspection.
    6.  Set the **Output Name** and **Path**, then click the action button to save your PNG.




### 🐙 Git Integration
A lightweight, background-threaded Git client built directly into the Unity Editor. It displays your current branch directly on the Unity play control strip and lets you stage, commit, fetch, pull, and push without leaving Unity. It supports a hierarchical **Tree View** for grouping changed files by project folders, alongside a flat **List View** option. Features a dedicated **Branches** tab with fast search filtering, active branch pinning, and branch management, plus a GPU-accelerated vector commit graph in the **History** tab. Project window context menu integration allows instant staging of selected assets, folders, and recursive asset dependencies. Visual notification badges (red dots) and built-in icons highlight pending actions (modified files, unpushed commits, and remote updates to pull).

*   **Usage**:
    1.  Look at the Unity play controls bar to see the current active branch (e.g., `Git: main`). Left-click to open the full window, or right-click to access the quick branch switcher and "+ Create New Branch..." menu.
    2.  Open via the toolbar indicator or `Tools > Rex Tools > Git Integration`.
    3.  View your current active branch, synchronization status (Ahead / Behind / Unpublished), and use repo action buttons (**Fetch**, **Pull**, and **Push**) located directly in the Repository Status box to sync with remote tracking branches from any tab.
    4.  Navigate to the **Branches** tab to search and filter branches via `RexSearchBar`, view current branch status (pinned at the top), click `+ New Branch` to create and optionally checkout a new branch, switch branches, delete local branches (with unmerged safeguards), checkout remote branches, or click **Merge** beside any branch to merge it into the current branch.
    5.  The **Merge Branch** window provides a live preview of incoming commits, shows fast-forward capability badges, supports auto-stashing dirty working tree changes, and automatically fetches latest remote commits before merging.
    6.  When merge conflicts occur, an interactive **Merge In Progress** banner appears with unresolved conflict counts, quick **Resolve All (Ours)** and **Resolve All (Theirs)** shortcuts, an **Abort Merge** safe escape hatch, and **Complete Merge**. Conflicted files are highlighted with `[!C]` badges and include inline **Resolve ▾** menus and right-click context options.
    7.  Navigate to the **History** tab to inspect commit logs with a GPU-accelerated multi-colored branch graph, circular commit nodes, relative dates, and one-click SHA clipboard copying.
    8.  Right-click any file or folder in the Project view and choose **Commit Selected** or **Commit Selected with Dependencies** to automatically open the Git Integration window with those assets and their dependencies checked.
    9.  The changed files list defaults to the **Tree View** tab, showing modified files grouped under their parent folders. Collapse/expand folders using their arrows.
    10. Use the **Expand All** and **Collapse All** buttons to quickly manage the folder tree view.
    11. Checking/unchecking folder checkboxes recursively updates all files and subfolders nested inside.
    12. Toggle to the **List View** tab to view files in a flat list layout.
    13. In the bottom **Commit** box, enter a commit message and click **COMMIT SELECTED** to stage and commit checked files, or click **DISCARD SELECTED** to discard their local changes.

### 🎨 Batch Material Processor
A utility for bulk-assigning texture maps to multiple materials at once. It automatically finds texture files inside a directory using intelligent suffix and token boundary matching, supports drag-and-drop for materials, prefabs, 3D models, and folders, allows binding textures directly or sharing maps between slots, provides a dry-run preview, and applies the target shader and matched textures in one click.

*   **Usage**:
    1.  Go to `Tools > Rex Tools > Batch Material Processor`.
    2.  Populate materials via **GET SELECTION**, or drag-and-drop Materials, Prefabs, 3D Models, or Project Folders directly into the material list.
    3.  Select the target **Shader** (drop either a Shader or a Material asset into the field to automatically extract its shader).
    4.  Set the **Texture Folder** path (drag-and-drop is supported) and choose whether to search recursively.
    5.  In the **Suffixes** tab, review or edit suffix patterns, toggle individual maps on/off to skip unnecessary disk searches, or use the link button to share/bind maps directly to other texture slots.
    6.  Click **PROCESS MATCHES** to perform a dry run. The window switches to the **Preview** tab showing matched textures.
    7.  Toggle off individual properties/materials to exclude them, or select a custom override texture from the asset picker.
    8.  Click **APPLY** to set the target shader and textures on all materials.

### 🧪 Batch Material Editor
A multi-tab workstation for batch scanning, editing, replacing, and converting materials across open scenes and project assets.

*   **Usage**:
    1.  Go to `Tools > Rex Tools > Batch Material Editor`.
    2.  **Scanner**: Drag-and-drop Prefabs, 3D Models, Folders, or Materials, or click **SCAN SCENE MATERIALS** to gather materials. Filter with checkboxes or bulk actions (**ALL** / **NONE**) and click **Create PropertyGroup from Selection** to edit them.
    3.  **Editor**: Group materials into named PropertyGroups with synchronized property overrides (Color, Float, Vector, Texture). Use the **Copy to All** icon button to duplicate property selections across all materials in the group if supported by their shaders.
    4.  **Replacer**: Bulk replace material assignments across scene objects and project prefabs in **Search** or **Manual** mode.
    5.  **Converter**: Batch convert materials to a new shader with automated property mapping and preset management.

### 📦 Scene Pack
A custom asset type that represents a grouped list of scene assets. Double-clicking a Scene Pack asset or using its custom inspector UI lets you quickly load multiple scenes into the Unity Editor at once.

*   **Usage**:
    1.  Right-click in the Project window and select `Create > Rex Tools > Scene Pack` to create a new Scene Pack asset.
    2.  Select the created asset, and configure your list of scene assets in the inspector.
    3.  Double-click the Scene Pack asset (or select it and click **OPEN SCENE PACK (REPLACE)** in its inspector) to load the first scene as Single (replacing the active scenes) and all other scenes additively.
    4.  Alternatively, click **OPEN SCENE PACK (ADDITIVE)** to load all scenes additively, keeping your currently active scenes open.

### 🎨 Palette Texture Modifier
A dedicated editor for single-color palette textures (16x16, 32x32, 64x64). Segments textures into an interactive color grid canvas, supporting cell selection, color picker editing, cell merging, cell splitting, Auto Save mode on change/undo, Reset to original colors, full Undo/Redo, and PNG asset overwriting.

*   **Usage**:
    1.  Go to `Tools > Rex Tools > Palette Texture Modifier`.
    2.  Assign a target palette texture to the **PALETTE TEXTURE** slot.
    3.  Set grid dimensions or pick a preset size (**4x4**, **8x8**, **16x16**, **32x32**, or **Auto Detect**), then click **INITIALIZE GRID FROM TEXTURE**.
    4.  Click or drag-select cells on the interactive canvas (Shift-click to multi-select, Alt-click for eyedropper sampling).
    5.  Alter cell colors using the **Color Picker** or **Hex** input field.
    6.  Combine contiguous cell selections using **Merge Selected**, or restore merged cells using **Split Cell**.
    7.  Toggle **Auto Save Texture on Change / Undo** to automatically overwrite the target texture file on disk whenever modifications or Undo/Redo operations occur.
    8.  Use **Reset Grid Colors** or **Reset Selected** to revert cells back to their original texture colors.
    9.  Click **SAVE & OVERWRITE** to manually update the original PNG asset file on disk, or **Save As Copy...** to export to a new PNG file.

### 🎞️ Animation Event Copier
Copies animation events from the clips of one model (FBX) to the clips of another, so you don't have to recreate them by hand.

*   **Usage**:
    1.  Go to `Tools > Rex Tools > Animation Event Copier`.
    2.  Assign the **Source FBX** (has the events) and the **Target FBX** (receives them).
    3.  Under **Clip Mapping**, pick a source clip for each target clip, or **None** to leave it alone. Clips with identical names are matched automatically; **AUTO-MATCH BY NAME** restores those matches.
    4.  Click **COPY ANIMATION EVENTS**. A mapped source clip's events replace the target clip's events, and the target model is reimported. Source clips with no events change nothing.

### 🔁 Prefab Replacer
Replaces objects in the scene with prefabs, pairing them by name and keeping each object's parent and transform.

*   **Usage**:
    1.  Go to `Tools > Rex Tools > Prefab Replacer`.
    2.  Set the **Replacement Folder** that **Find Similar** searches for prefabs.
    3.  Fill **Originals** (scene objects) and **Replacements** (prefabs) with **Get Selected**, or use **Find Similar** on one list to match names against the other.
    4.  Choose **Match Local Transform** or **Match Global Transform**.
    5.  Click **REPLACE ALL**. Each original is replaced by the prefab whose name shares the longest beginning with its own; originals with no match are left alone. The replacement can be undone.

### 🗜️ Image Resizer
A batch image optimization system that scans folders, inspects the physical resolutions of texture files on disk, compares them against the `Max Size` defined in their Unity Texture Import Settings (or platform overrides), and downscales the actual source files on disk to match. This eliminates wasted repository storage, Git LFS bandwidth, and import overhead without affecting in-game visual fidelity.

*   **Usage**:
    1.  Go to `Tools > Rex Tools > Image Resizer`.
    2.  Select or drag-and-drop a **Folder** to scan.
    3.  Configure options: toggle **Subfolders**, **Backup** (safely keeps master files in `TextureBackups/`), **Enforce POT** (Power of Two rounding), and choose whether to check against **Default Max Size** or **Active Platform Override**.
    4.  Click **SCAN FOLDER**.
    5.  Review the scan summary, potential disk space savings, and categorized tabs (**All**, **Oversized**, **Optimal**).
    6.  Select the desired items (oversized images are automatically pre-selected). Click on file names to focus them in the Project view.
    7.  Click **RESIZE SELECTED** to batch process and downscale the physical files on disk via GPU.

### 📊 Project Scanner
Scans a folder for models and prefabs and reports their polycount per object. Instead of listing individual meshes, every mesh in an asset's hierarchy is combined, so you see the total vertex and triangle count of each model or prefab and which ones exceed your vertex budget.

*   **Usage**:
    1.  Go to `Tools > Rex Tools > Project Scanner`.
    2.  Select or drag-and-drop a **Folder** to scan.
    3.  Choose **Asset Types** (Models, Prefabs, or both), set **Max Vertices**, and toggle **Subfolders** and **LOD0 Only** (ignore LOD1+ meshes of LOD Groups).
    4.  Click **SCAN FOLDER**.
    5.  Review the summary and the **All**, **Over Limit** and **Within** tabs. Click column headers to sort; hover the **Meshes** count for a per-mesh breakdown. Changing **Max Vertices** updates the results without rescanning.
    6.  Click a name to focus it in the Project view, or **SELECT OVER LIMIT** to select every object over budget.

### 🧱 Prefab Placer
A Scene View placement tool that snaps prefabs onto any rendered surface (no colliders required) with a live preview, plus Blender-style **G / R / S** modal move, rotate and scale.

*   **Usage**:
    1.  Go to `Tools > Rex Tools > Prefab Placer` to enable the tool and show its Scene View overlay, a compact horizontal toolbar. Click its buttons to toggle or cycle settings (hover for details); **Val** expands the Offset, Rotate Step and Scale Step fields.
    2.  Pick a **Snap Mode**: **Off** (ignore surfaces, move on a plane), **Surface Normal** (tilt to the surface), **Upright** (sit on the surface, stay level), **Y Plane** (no surface snapping; grab slides on the horizontal plane at the object's previous Y), or **Span** (for long objects like logs, planks and fences: the object is laid along the longest axis of its object-space bounds, the surface is probed straight down at points along it, and the bottom of its bounds rests on the highest supports like a real rigid object (whatever the pivot), so it tilts across slopes and steps, bridges dips and overhangs cliff edges instead of balancing on its pivot). Choose the **Anchor** (**Pivot** or **Bounds Bottom**) and an optional **Offset**. Press **C** in the Scene View to cycle the Snap Mode.
    3.  Select a prefab in the **Project** window (keeps the prefab's own rotation/scale) or a prefab instance in the **Scene** (keeps that instance's current rotation/scale and parent).
    4.  Hold **Ctrl** over the Scene View to see a preview at the cursor. **Ctrl + Left-click** places it and selects the new instance (so the next placement keeps its rotation/scale); **Ctrl + Right-click** deletes the prefab instance highlighted in red.
    5.  With scene objects selected, press **G** (grab), **R** (rotate) or **S** (scale) and move the mouse. Press **X / Y / Z** to constrain an axis (following the Scene View's **Global / Local** toggle), hold **Ctrl** to step, hold **Shift** while grabbing to slide on the Y plane from any snap mode, **Left-click / Enter** to confirm, **Right-click / Esc** to cancel. Grab snaps to surfaces using the current Snap Mode: **Grab Mode = Cursor** snaps the object to the surface under the cursor, **Offset** keeps its original offset from the cursor and snaps to the surface under the object's own screen position. Turn on **Keep Rotation** to keep the object's existing rotation while grabbing (surface alignment is applied on top instead of resetting it). Turn on **Random Rotate** to give each grabbed and placed object a random spin (the placement preview shows it before you click) (around world up when **World Y** is on, otherwise its own up axis, in multiples of **Rotate Step**). Rotate spins around the view axis by default, or around the world up axis when **World Y** is on.
    6.  Turn **Enabled** off to restore Unity's default keys (e.g. R = Scale tool). Keys can be rebound in `Edit > Shortcuts > Rex Tools`.


### 🎯 Visual Focus
Replaces Unity's **Frame Selected** (F) with framing based on what you can see. The Scene View camera fits every visible renderer and terrain under the selection, not just the root object.

*   **Usage**:
    1.  Select one or more objects in the Scene View or Hierarchy and press **F**. The view keeps its angle and fits their visuals.
    2.  UI, disabled or hidden objects and hidden layers are ignored. If nothing visible is found (empty object, UI only), Unity's default framing is used.
    3.  Open `Tools > Rex Tools > Visual Focus` (or `Preferences > Rex Tools > Visual Focus`) to set **Fill**, the share of the view the visuals cover (default 0.7), or to turn the tool off.
    4.  The key can be rebound in `Edit > Shortcuts > Rex Tools`.


---

## 🚀 Getting Started
To install RexTools in your Unity project:

1. Open the **Unity Package Manager** (`Window > Package Manager`).
2. Click the **+** button in the top-left corner.
3. Select **Add package from git URL...**.
4. Paste the following URL:
   `https://github.com/MatrixRex/RexTools-Unity6.git`
5. Click **Add**.

## 📜 License
MIT
