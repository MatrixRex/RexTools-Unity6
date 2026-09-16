using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace RexTools.Editor.Core
{
    /// <summary>
    /// Reusable modern search bar component with search icon, placeholder text, clear button, and standard 26px height.
    /// </summary>
    public class RexSearchBar : VisualElement
    {
        private readonly TextField textField;
        private readonly Label placeholderLabel;
        private readonly Button clearBtn;
        private readonly Label iconLabel;

        public event Action<string> OnValueChanged;

        public string Value
        {
            get => textField?.value ?? string.Empty;
            set
            {
                if (textField != null)
                {
                    textField.value = value;
                    UpdateState(value);
                }
            }
        }

        public string Placeholder
        {
            get => placeholderLabel?.text ?? string.Empty;
            set
            {
                if (placeholderLabel != null)
                    placeholderLabel.text = value;
            }
        }

        public RexSearchBar(string placeholder = "Search...")
        {
            AddToClassList("rex-search-bar");

            iconLabel = new Label("🔍");
            iconLabel.AddToClassList("rex-search-bar__icon");
            Add(iconLabel);

            var inputContainer = new VisualElement();
            inputContainer.AddToClassList("rex-search-bar__input-container");

            placeholderLabel = new Label(placeholder);
            placeholderLabel.AddToClassList("rex-search-bar__placeholder");
            placeholderLabel.pickingMode = PickingMode.Ignore;
            inputContainer.Add(placeholderLabel);

            textField = new TextField();
            textField.AddToClassList("rex-search-bar__input");
            textField.RegisterValueChangedCallback(evt =>
            {
                UpdateState(evt.newValue);
                OnValueChanged?.Invoke(evt.newValue);
            });

            textField.RegisterCallback<FocusInEvent>(_ =>
            {
                if (placeholderLabel != null)
                    placeholderLabel.style.display = DisplayStyle.None;
                AddToClassList("rex-search-bar--focused");
            });

            textField.RegisterCallback<FocusOutEvent>(_ =>
            {
                if (placeholderLabel != null && string.IsNullOrEmpty(textField.value))
                {
                    placeholderLabel.style.display = DisplayStyle.Flex;
                }
                RemoveFromClassList("rex-search-bar--focused");
            });

            inputContainer.Add(textField);
            Add(inputContainer);

            clearBtn = new Button(Clear) { text = "✕" };
            clearBtn.AddToClassList("rex-search-bar__clear-btn");
            clearBtn.style.display = DisplayStyle.None;
            Add(clearBtn);

            UpdateState(textField.value);
        }

        public void Clear()
        {
            if (textField != null)
            {
                textField.value = string.Empty;
                UpdateState(string.Empty);
                OnValueChanged?.Invoke(string.Empty);
            }
        }

        public void FocusInput()
        {
            textField?.Focus();
        }

        private void UpdateState(string currentVal)
        {
            bool hasText = !string.IsNullOrEmpty(currentVal);
            if (placeholderLabel != null)
            {
                placeholderLabel.style.display = hasText ? DisplayStyle.None : DisplayStyle.Flex;
            }
            if (clearBtn != null)
            {
                clearBtn.style.display = hasText ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }
    }
}
