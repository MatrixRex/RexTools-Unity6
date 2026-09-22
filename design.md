# RexTools Design Guidelines

All UI tools and Editor extensions within RexTools should adhere to these visual and structural guidelines to maintain a cohesive, professional look.

## Core Principles
- **UI Toolkit Preferred**: All new tools should be built using Unity's UI Toolkit (UXML/USS) rather than IMGUI whenever possible.
- **Shared Stylesheet**: Always link and utilize `RexToolsStyles.uss` to apply standard styles.

## Visual Elements & Classes

### 1. Root & Typography
- **Root Padding (`.rex-root-padding`)**: Add 12px padding to the main root container.
- **Header (`.rex-header`)**: Use for main tool titles. Bold, 16px, color `#66CCFF`.
- **Tool Title (`.rex-tool-title`)**: Standard title, bold, 14px, color `#CCC`.

### 2. Containers
- **Boxes (`.rex-box`)**: Group related controls inside these dark, translucent containers (`rgba(51, 51, 51, 0.4)` background, `#222` border, 4px border radius).
- **Section Labels (`.rex-section-label`)**: Use inside `.rex-box` for grouping titles. Bold, 10px, uppercase, color `#888`.
- **Rows (`.rex-row`)**: For horizontally aligned items. It automatically applies `align-items: center` and margin spacing.

### 3. Buttons & Actions
- **Primary Action Buttons (`.rex-action-button`)**: Use for the main execution task at the bottom of a tool. Height 50px, bold 14px text.
  - Modifier `.rex-action-button--pack`: Blue highlight background (`#3380FF`).
  - Modifier `.rex-action-button--unpack`: Green highlight background (`#33B373`).
- **Icon Buttons (`.rex-icon-button`)**: 24x24 square buttons with `#282828` background, turning blue (`#4D99FF`) on hover. Use inside lists or for small actions (add/remove/help).
- **Small Selectors (`.rex-button-small`)**: For toggleable options or compact buttons. Turns blue when active (`.rex-button-small--active`).

### 4. Interactive Fields & States
- **Drag & Drop Field (`.rex-drag-drop-field`)**: For custom drag-and-drop areas. Uses a `#1a1a1a` border and dark background. Modifier `.rex-drag-drop-field--active` turns the border blue.
- **Hidden Elements (`.rex-hidden`)**: Use to quickly toggle visibility via `display: none`.

### 5. Help Integration
- **Help Button (`.rex-help-btn`)**: Placed in the `.rex-header-row`, usually aligned to the right. Use the modifier `.rex-help-btn--active` when toggled on to highlight it.
- **Help Box (`.rex-help-box`)**: A designated container for instructions. It should generally have `.rex-box` and start with `.rex-hidden`. Toggle `.rex-hidden` via script when the help button is pressed. Use `.rex-help-text-title` and `.rex-help-text-item` for text inside it.

## Standard Window Layout Structure
Whenever creating a new window or modifying an existing one, you MUST follow this standardized layout hierarchy to keep UI consistent and responsive on smaller windows:

1. **Header (Fixed)**: Pinned at the top of the root. Contains the brand title and the help button.
2. **Help Box (Fixed)**: Positioned directly under the header. Toggles visibility but stays fixed at the top layout.
3. **ScrollView (Scrollable)**: A vertical scroll area that consumes all remaining vertical space (`flex-grow: 1; margin-top: 4px; margin-bottom: 4px;`).
4. **Content Area (Scrollable)**: All setting panels, lists, foldouts, and input fields must be placed inside the ScrollView so they scroll when window height is constrained.
5. **Primary Actions (Fixed, Optional)**: Large execution buttons (e.g. `RexActionButton`) should be placed at the bottom of the window root (outside the ScrollView) so they remain fixed and always accessible.

### General Layout Structure (Example)
```xml
<ui:UXML xmlns:ui="UnityEngine.UIElements" xmlns:uie="UnityEditor.UIElements">
    <ui:VisualElement class="rex-root-padding" style="flex-grow: 1;">
        <!-- 1. Header (Fixed) -->
        <ui:VisualElement class="rex-header-row">
            <ui:VisualElement class="rex-header-stack">
                <ui:Label text="REXTOOLS" class="rex-brand-label" />
                <ui:Label text="Tool Name" class="rex-tool-title" />
            </ui:VisualElement>
            <ui:Button name="help-btn" class="rex-help-btn" />
        </ui:VisualElement>

        <!-- 2. Help Box (Fixed) -->
        <ui:VisualElement name="help-box" class="rex-help-box rex-box rex-hidden">
            <ui:Label text="HOW TO USE:" class="rex-help-text-title" />
            <ui:Label text="• Follow these steps..." class="rex-help-text-item" />
        </ui:VisualElement>

        <!-- 3. ScrollView (Scrollable) -->
        <ui:ScrollView mode="Vertical" style="flex-grow: 1; margin-top: 4px; margin-bottom: 4px;">
            <!-- 4. Content Area (Scrollable) -->
            <ui:VisualElement class="rex-box">
                <ui:Label text="SECTION TITLE" class="rex-section-label" />
                <ui:VisualElement class="rex-row">
                    <!-- Controls go here -->
                </ui:VisualElement>
            </ui:VisualElement>
        </ui:ScrollView>

        <!-- 5. Primary Action (Fixed, Optional) -->
        <ui:Button text="EXECUTE" class="rex-action-button rex-action-button--pack" />
    </ui:VisualElement>
</ui:UXML>
```

## Standard Modal Dialog & Popup Layout Structure (MANDATORY)

For utility popups, modal confirmation/creation windows, and dialogs, you MUST adhere to the **3-Tier Anti-Squash Architecture**:
1. **Root**: Use `class="rex-root-padding rex-modal-root"` (`flex-grow: 1; height: 100%; justify-content: space-between;`).
2. **Header (Fixed)**: Place at top: `.rex-header-row.rex-modal-header` with `flex-shrink: 0;`.
3. **Scrollable Housing Container (Anti-Squash)**: All settings cards, boxes, and form fields MUST be housed inside `<ui:ScrollView mode="Vertical" class="rex-modal-content-scroll">` (`flex-grow: 1; flex-shrink: 1; min-height: 0;`). Children inside automatically inherit `flex-shrink: 0` (or explicitly use `.rex-no-squash`), preventing cards, inputs, margins, and paddings from ever collapsing or squashing when resized small.
4. **Field Label Width**: Enforce uniform fixed width (`110px`, `min-width: 110px`, `max-width: 110px`, `margin-right: 6px`) across all labels (`.rex-form-field > .unity-base-field__label`, `.rex-form-toggle > .unity-toggle__label`, `.rex-form-label`).
5. **Toggle Checkmark Alignment**: Use `.rex-form-toggle > .unity-toggle__input { margin-left: 0; padding-left: 0; }` so checkboxes align with text and dropdown fields. Keep toggle labels concise (1-2 words) to avoid wrapping; place descriptions in `tooltip`.
6. **Action Buttons (Fixed)**: Place in bottom `.rex-modal-btn-row` (`flex-shrink: 0;`). Cancel button: `.rex-modal-cancel-btn` (`flex-grow: 1; height: 32px;`), Submit button: `.rex-modal-submit-btn` (`flex-grow: 2; height: 32px;`).

