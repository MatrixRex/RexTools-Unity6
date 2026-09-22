# RexTools — AGENTS.md

**Unity 6 UPM package** (6000.0). Not a Unity project — root `package.json` is the manifest. Install via UPM git URL.

## Tool entry points

All tools open via `Tools/Rex Tools/<Tool Name>` (see `readme.md` for full list). Presets via `Assets/Create/RexTools/Internal/`. `[InitializeOnLoad]` shader graph tools activate automatically.

## Architecture

- **Two assemblies:** `Editor/RexTools.Editor.asmdef` (Editor-only, references URP + ShaderGraph) and `Runtime/RexTools.Runtime.asmdef` (standalone)
- **UI must use UI Toolkit** (UXML + USS). Reuse `.rex-*` classes from `Editor/RexToolsStyles.uss`. Follow layout patterns in `design.md` and C# styling rules in [ui-toolkit-guide.md](file:///p:/Personal/00%20Unity/03%20RexTools/RexTools/RexTools-Unity6/docs/ui-toolkit-guide.md) — do not use IMGUI for new work
- **Conditional:** `REX_URP` is defined when URP is present; guard URP-only post-processing with `#if REX_URP`
- **ShaderGraph tools** (`ShaderGraphSearch`, `ShaderGraphOrganizer`) use `[InitializeOnLoad]` + reflection on internal `Unity.ShaderGraph.Editor` types
- **Preset save/load:** Use `RexPresetManager.CreatePresetButtons()` / `SavePreset()` / `ShowPresetSelector()` from `Editor/Core/RexPresetManager.cs`
- **Icons:** 1x in `Editor/Icons/{Name}.png`, 2x in `Editor/Icons/{Name}@2x.png`
- **Namespaces** follow folder paths (e.g. `RexTools.BatchMaterialEditor.Editor.Tabs`, `RexTools.AutoLODSetup.Editor`)
- **Architecture files:** Smaller, utility-focused tools can remain single-file. However, larger/complex tools should split visual layout (.uxml), styling (.uss), and code-behind (.cs) to improve readability and support future feature expansions.
- **Window & Form Layout Alignment & Anti-Squash (MANDATORY):** All windows, popups, and modal dialogs must follow the alignment and anti-squash rules in `design.md`, `docs/ui-toolkit-guide.md` section 13, and `.agent/rules/window-layout-alignment.md`.
  1. **Label Width:** All form labels (`.unity-base-field__label`, `.unity-toggle__label`, and descriptor labels like `.rex-form-label`) within a section/window must share the exact same width (`110px`, `min-width: 110px`, `max-width: 110px`, `margin-right: 6px`, `flex-shrink: 0`).
  2. **Toggle Alignment:** All `Toggle` fields must reset input margins (`.unity-toggle__input { margin-left: 0; padding-left: 0; }`) so checkmarks align perfectly with dropdowns/inputs. Keep toggle labels concise (1-2 words) so they do not wrap/clip; place long descriptions in `tooltip`.
  3. **3-Tier Anti-Squash Architecture:** Never allow windows to squash content, message boxes, heights, paddings, or margins when resized. Always structure dialogs into 3 distinct tiers:
     - **Tier 1 (Header):** Fixed top header (`.rex-header-row.rex-modal-header` with `flex-shrink: 0;`).
     - **Tier 2 (Scrollable Housing Container):** Central content MUST be housed inside `<ui:ScrollView mode="Vertical" class="rex-modal-content-scroll">` (`flex-grow: 1; flex-shrink: 1; min-height: 0;`). All boxes (`.rex-box`), form fields, toggles, and cards housed inside this container have `flex-shrink: 0` (or use `.rex-no-squash`), guaranteeing full height, padding, margin, and gap preservation with automatic vertical scrolling when the window is resized small.
     - **Tier 3 (Footer Actions):** Fixed bottom action row (`.rex-modal-btn-row` with `flex-shrink: 0;`: Cancel `flex-grow: 1; height: 32px;`, Primary action `flex-grow: 2; height: 32px;`).
  4. **Dialog Sizing:** Root element must use `.rex-root-padding.rex-modal-root` (`flex-grow: 1; height: 100%; justify-content: space-between;`). Always set sensible `minSize` and `maxSize` in C# (e.g. `minSize = new Vector2(380, 260)`).
  5. **Reusable Classes:** Always use `.rex-modal-root`, `.rex-modal-header`, `.rex-modal-content-scroll`, `.rex-no-squash`, `.rex-form-field`, `.rex-form-toggle`, `.rex-form-label`, `.rex-modal-btn-row`, `.rex-modal-cancel-btn`, and `.rex-modal-submit-btn` from `Editor/RexToolsStyles.uss`.

## Commands

No test, lint, typecheck, or build tooling exists. No CI/CD. No pre-commit hooks.

## Workflow conventions

- **Feature Branching:** Never work directly on `main` when developing a new feature. Always create and work in a temporary feature branch (e.g. `feature/<name>`). When work is finished, explicitly ask the user for confirmation to merge into `main` and/or bump the version. Do not commit, merge, clear the branch, or bump version without explicit user confirmation. If user agrees to both, do both; if user agrees to none, do none. Follow `.agent/workflows/feature-workflow.md`.
- **Commits:** `feat(tool-name): description` (conventional commits). Do NOT automatically stage or commit to Git after each task is done. ONLY stage and commit when the user explicitly asks for it. When doing so, always stage and commit corresponding Unity `.meta` files alongside any new/modified assets or scripts.
- **Execution:** Task execution must always happen inline in the current session. Do not prompt or ask the user to choose between subagent-driven and inline execution.
- **Changelog:** Add entries under `[Unreleased]` in `CHANGELOG.md`. See `.agent/workflows/changelog.md`
- **Documentation:** After shipping a tool, update `readme.md` and `CHANGELOG.md`. See `.agent/workflows/document-tool.md`
- **Release:** When prompted with `release` (or `release major`, `release minor`, `release patch`), follow `.agent/workflows/release.md`. Check current version in `package.json`, bump version according to SemVer, update `package.json`, stamp `CHANGELOG.md` (convert `## [Unreleased]` to `## [X.Y.Z] - YYYY-MM-DD` and insert a new empty `## [Unreleased]`), verify and update `readme.md` for any new/updated tools or features, automatically stage and commit the release with `chore(release): v<NEW_VERSION>` (including any modified `.meta` files), and output release summary.

