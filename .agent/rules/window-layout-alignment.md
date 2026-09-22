# Window & Form Layout Alignment Rules

All new and modified windows, popups, modal dialogs, and settings panels in RexTools MUST adhere to these layout and alignment standards. Never produce ad-hoc, misaligned layouts.

## 1. Root Container
- Always apply `.rex-root-padding` (12px padding).
- For modal dialogs and utility popups, apply `.rex-modal-root` (or `style="flex-grow: 1; justify-content: space-between;"`).
- Wrap form content in a top container, and action buttons in a bottom container.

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
- Any static label in a row (e.g. `Target branch:`, `Shader:`) must use matching label width (`.rex-form-label` or width 110px + margin-right 6px) so that the right-side control/badge aligns exactly with input fields.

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

## 4. Modal Dialog Action Buttons
- Bottom button rows must use `.rex-modal-btn-row` (or `.rex-row` with `margin-top: 12px; margin-bottom: 0; align-items: center;`).
- Cancel button: `.rex-modal-cancel-btn` (`flex-grow: 1; height: 32px; margin-right: 4px; margin-top: 0; margin-bottom: 0; font-size: 11px; -unity-font-style: bold;`).
- Primary action button: `.rex-modal-submit-btn` (`flex-grow: 2; height: 32px; margin-left: 4px; margin-top: 0; margin-bottom: 0; font-size: 11px;`).

## 5. Reusable Classes in `RexToolsStyles.uss`
Always use the built-in classes from `Editor/RexToolsStyles.uss` instead of writing custom styles from scratch:
- `.rex-modal-root`
- `.rex-form-field`
- `.rex-form-toggle`
- `.rex-form-label`
- `.rex-modal-btn-row`
- `.rex-modal-cancel-btn`
- `.rex-modal-submit-btn`
