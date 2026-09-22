# Window & Form Layout Alignment and Anti-Squash Rules

All new and modified windows, popups, modal dialogs, and settings panels in RexTools MUST adhere to these layout, alignment, and anti-squash standards. Never produce ad-hoc, misaligned, or squashing layouts.

---

## 1. Root Container & 3-Tier Anti-Squash Architecture

In Unity UI Toolkit, flex children default to `flex-shrink: 1`. When a window or dialog is resized or docked smaller than its content, Unity will compress or squash internal elements, labels, cards, text fields, padding, and margins unless a scrollable housing container is used with non-shrinking children.

Every window, modal popup, and dialog MUST use the **3-Tier Anti-Squash Architecture**:

```
[ Root: .rex-root-padding.rex-modal-root (flex-grow: 1; height: 100%; justify-content: space-between;) ]
  ├── 1. Fixed Header: .rex-header-row.rex-modal-header (flex-shrink: 0;)
  ├── 2. Scrollable Housing Container: <ui:ScrollView mode="Vertical" class="rex-modal-content-scroll">
  │        (flex-grow: 1; flex-shrink: 1; min-height: 0;)
  │        └── Housed Content (.rex-box, cards, fields) with flex-shrink: 0;
  └── 3. Fixed Bottom Action Row: .rex-modal-btn-row (flex-shrink: 0;)
           ├── Cancel: .rex-modal-cancel-btn (flex-grow: 1; height: 32px;)
           └── Submit: .rex-modal-submit-btn (flex-grow: 2; height: 32px;)
```

### Key Anti-Squash Rules:
1. **Never place form boxes directly under the root** if there is a fixed header and footer. They MUST be placed inside `<ui:ScrollView mode="Vertical" class="rex-modal-content-scroll">`.
2. **Children inside `.rex-modal-content-scroll` automatically inherit `flex-shrink: 0`** via `RexToolsStyles.uss` (`.rex-box`, `.rex-form-field`, `.rex-form-toggle`, `.rex-row`, `.unity-base-field`, `.unity-toggle`, and `.rex-no-squash`).
3. For custom elements (e.g. commit cards, custom panels, info banners), explicitly add the `.rex-no-squash` class so their height, margin, and padding are 100% preserved.
4. When the window height is constrained, the central `ScrollView` smoothly displays a vertical scrollbar instead of compressing any UI element.

---

## 2. Standard Label Alignment

- All form labels in a box or section MUST share the exact same width and right margin.
- Standard label width is **`110px`**:
  ```css
  .rex-form-field > .unity-base-field__label,
  .rex-form-toggle > .unity-toggle__label,
  .rex-form-label {
      width: 110px;
      min-width: 110px;
      max-width: 110px;
      margin-right: 6px;
      -unity-font-style: normal;
      font-size: 11px;
      color: rgb(180, 180, 180);
      -unity-text-align: middle-left;
      flex-shrink: 0;
  }
  ```
- Any static label in a row (e.g. `Target branch:`, `Merge into:`) must use matching label width (`.rex-form-label` or width 110px + margin-right 6px) so that the right-side control/badge aligns exactly with input fields.

---

## 3. Toggles & Checkmarks

- Unity's default `.unity-toggle__input` adds left margin/padding that throws off alignment.
- Always reset toggle input margins:
  ```css
  .rex-form-toggle > .unity-toggle__input {
      margin-left: 0;
      padding-left: 0;
  }
  ```
- **Concise Toggle Labels**: Because the label column is 110px wide, toggle labels MUST be short and concise (e.g., `Fetch Remote`, `Auto-Stash`, `Recursive Search`). Do not put whole sentences in the label — put explanations in the `tooltip` attribute.

---

## 4. Modal Dialog Action Buttons

- Bottom button rows must use `.rex-modal-btn-row` (or `.rex-row` with `margin-top: 12px; margin-bottom: 0; align-items: center; flex-shrink: 0;`).
- Cancel button: `.rex-modal-cancel-btn` (`flex-grow: 1; height: 32px; margin-right: 4px; margin-top: 0; margin-bottom: 0; font-size: 11px; -unity-font-style: bold;`).
- Primary action button: `.rex-modal-submit-btn` (`flex-grow: 2; height: 32px; margin-left: 4px; margin-top: 0; margin-bottom: 0; font-size: 11px;`).

---

## 5. Reusable Classes in `RexToolsStyles.uss`

Always use the built-in classes from `Editor/RexToolsStyles.uss` instead of writing custom styles from scratch:
- `.rex-modal-root`
- `.rex-modal-header`
- `.rex-modal-content-scroll`
- `.rex-no-squash`
- `.rex-form-field`
- `.rex-form-toggle`
- `.rex-form-label`
- `.rex-modal-btn-row`
- `.rex-modal-cancel-btn`
- `.rex-modal-submit-btn`

---

## 6. Standard Modal UXML Template

```xml
<ui:UXML xmlns:ui="UnityEngine.UIElements" xmlns:uie="UnityEditor.UIElements">
    <ui:VisualElement class="rex-root-padding rex-modal-root">
        <!-- 1. Fixed Header -->
        <ui:VisualElement class="rex-header-row rex-modal-header">
            <ui:VisualElement class="rex-header-stack">
                <ui:Label text="REXTOOLS" class="rex-brand-label" />
                <ui:Label text="Dialog Title" class="rex-tool-title" />
            </ui:VisualElement>
        </ui:VisualElement>

        <!-- 2. Scrollable Housing Container (Anti-Squash) -->
        <ui:ScrollView mode="Vertical" class="rex-modal-content-scroll">
            <ui:VisualElement class="rex-box rex-no-squash" style="margin-top: 6px; margin-bottom: 2px;">
                <ui:Label text="CONFIGURATION" class="rex-section-label" />

                <!-- Static descriptor row -->
                <ui:VisualElement class="rex-row" style="margin-bottom: 8px;">
                    <ui:Label text="Target:" class="rex-form-label" />
                    <ui:Label text="main" style="-unity-font-style: bold; color: rgb(102, 230, 130);" />
                </ui:VisualElement>

                <!-- Input fields -->
                <ui:TextField name="name-field" label="Name" class="rex-form-field" />
                <ui:DropdownField name="type-field" label="Type" class="rex-form-field" />

                <!-- Toggles -->
                <ui:Toggle name="option-toggle" label="Auto-Stash" value="true" class="rex-form-toggle" tooltip="Extended description in tooltip." />

                <ui:Label name="error-label" text="" style="color: rgb(255, 100, 100); font-size: 10px; margin-top: 4px;" class="rex-hidden" />
            </ui:VisualElement>
        </ui:ScrollView>

        <!-- 3. Fixed Action Buttons -->
        <ui:VisualElement class="rex-row rex-modal-btn-row">
            <ui:Button name="cancel-btn" text="CANCEL" class="rex-button rex-modal-cancel-btn" />
            <ui:Button name="submit-btn" text="CONFIRM" class="rex-action-button rex-action-button--pack rex-modal-submit-btn" />
        </ui:VisualElement>
    </ui:VisualElement>
</ui:UXML>
```
