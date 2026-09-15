using System;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace RexTools.Editor.Core
{
    /// <summary>
    /// A dedicated Shader field component that accepts both Shader assets and Material assets.
    /// When a Material is assigned or dropped, it automatically extracts the Material's shader.
    /// </summary>
    public class RexShaderField : VisualElement
    {
        private readonly ObjectField _field;
        private Shader _shader;
        private Material _sourceMaterial;

        public Shader Value
        {
            get => _shader;
            set => SetShader(value, notify: true);
        }

        public Material SourceMaterial => _sourceMaterial;

        public ObjectField Field => _field;

        public event Action<Shader> OnValueChanged;

        public RexShaderField(string label = null, ObjectField existingField = null)
        {
            AddToClassList("rex-shader-field");
            style.flexGrow = 1;
            style.flexShrink = 1;
            style.minWidth = 0;

            if (existingField != null)
            {
                _field = existingField;
            }
            else
            {
                _field = new ObjectField(label);
                _field.AddToClassList("rex-field-flex");
                hierarchy.Add(_field);
            }

            _field.objectType = typeof(Shader);

            // Intercept drag and drop to accept Material assets as well as Shaders
            _field.RegisterCallback<DragUpdatedEvent>(OnDragUpdated, TrickleDown.TrickleDown);
            _field.RegisterCallback<DragPerformEvent>(OnDragPerform, TrickleDown.TrickleDown);

            // Also register on this element if existingField is inside
            RegisterCallback<DragUpdatedEvent>(OnDragUpdated, TrickleDown.TrickleDown);
            RegisterCallback<DragPerformEvent>(OnDragPerform, TrickleDown.TrickleDown);

            _field.RegisterValueChangedCallback(evt =>
            {
                if (evt.newValue is Shader shader)
                {
                    if (_shader != shader)
                    {
                        _shader = shader;
                        _sourceMaterial = null;
                        OnValueChanged?.Invoke(_shader);
                    }
                }
                else if (evt.newValue is Material mat)
                {
                    _sourceMaterial = mat;
                    SetShader(mat != null ? mat.shader : null, notify: true);
                }
                else if (evt.newValue == null)
                {
                    if (_shader != null)
                    {
                        _shader = null;
                        _sourceMaterial = null;
                        OnValueChanged?.Invoke(null);
                    }
                }
            });
        }

        public void SetValueWithoutNotify(Shader shader)
        {
            _shader = shader;
            _sourceMaterial = null;
            _field.SetValueWithoutNotify(shader);
        }

        public void SetValueWithoutNotify(Material material)
        {
            _sourceMaterial = material;
            _shader = material != null ? material.shader : null;
            _field.SetValueWithoutNotify(_shader);
        }

        private void SetShader(Shader shader, bool notify)
        {
            bool changed = _shader != shader;
            _shader = shader;
            _field.value = shader;

            if (changed && notify)
            {
                OnValueChanged?.Invoke(_shader);
            }
        }

        private void OnDragUpdated(DragUpdatedEvent evt)
        {
            if (DragAndDrop.objectReferences != null && DragAndDrop.objectReferences.Any(obj => obj is Material || obj is Shader))
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                evt.StopPropagation();
            }
        }

        private void OnDragPerform(DragPerformEvent evt)
        {
            if (DragAndDrop.objectReferences == null) return;

            var obj = DragAndDrop.objectReferences.FirstOrDefault(o => o is Material || o is Shader);
            if (obj != null)
            {
                DragAndDrop.AcceptDrag();
                if (obj is Material mat)
                {
                    _sourceMaterial = mat;
                    SetShader(mat.shader, notify: true);
                }
                else if (obj is Shader shader)
                {
                    _sourceMaterial = null;
                    SetShader(shader, notify: true);
                }
                evt.StopPropagation();
            }
        }

        /// <summary>
        /// Cleans shader property descriptions by stripping custom drawer directives,
        /// foldouts, and bracketed tags like [_CELPRIMARYMODE_STEPS], [FOLDOUT(...)], etc.
        /// </summary>
        public static string CleanPropertyDescription(string desc, string propName = null)
        {
            if (string.IsNullOrWhiteSpace(desc))
            {
                return !string.IsNullOrEmpty(propName)
                    ? ObjectNames.NicifyVariableName(propName.TrimStart('_'))
                    : "";
            }

            string cleaned = desc.Trim();

            // Repeatedly strip leading bracketed expressions: [ ... ]
            while (cleaned.StartsWith("["))
            {
                int depth = 0;
                int closeIndex = -1;
                for (int i = 0; i < cleaned.Length; i++)
                {
                    if (cleaned[i] == '[') depth++;
                    else if (cleaned[i] == ']')
                    {
                        depth--;
                        if (depth == 0)
                        {
                            closeIndex = i;
                            break;
                        }
                    }
                }

                if (closeIndex != -1)
                {
                    // If the entire string is just one [Name] with no extra tags, e.g. [Albedo],
                    // and extracting inside would yield a clean name:
                    if (closeIndex == cleaned.Length - 1 &&
                        !cleaned.Contains("(") && !cleaned.Contains("{") &&
                        !cleaned.StartsWith("[_") &&
                        !cleaned.StartsWith("[FOLDOUT", StringComparison.OrdinalIgnoreCase) &&
                        !cleaned.StartsWith("[HEADER", StringComparison.OrdinalIgnoreCase) &&
                        !cleaned.StartsWith("[SPACE", StringComparison.OrdinalIgnoreCase) &&
                        !cleaned.StartsWith("[TOOLTIP", StringComparison.OrdinalIgnoreCase))
                    {
                        cleaned = cleaned.Substring(1, closeIndex - 1).Trim();
                        break;
                    }

                    cleaned = cleaned.Substring(closeIndex + 1).Trim();
                }
                else
                {
                    break;
                }
            }

            // Also strip trailing bracketed directive tags like [LAST_PROP] or [END_FOLDOUT]
            while (cleaned.EndsWith("]"))
            {
                int lastOpen = cleaned.LastIndexOf('[');
                if (lastOpen != -1)
                {
                    string inside = cleaned.Substring(lastOpen + 1, cleaned.Length - lastOpen - 2).Trim();
                    if (inside.StartsWith("_") ||
                        inside.StartsWith("LAST_", StringComparison.OrdinalIgnoreCase) ||
                        inside.StartsWith("FOLDOUT", StringComparison.OrdinalIgnoreCase) ||
                        inside.StartsWith("END", StringComparison.OrdinalIgnoreCase) ||
                        inside.All(c => char.IsUpper(c) || char.IsDigit(c) || c == '_'))
                    {
                        cleaned = cleaned.Substring(0, lastOpen).Trim();
                        continue;
                    }
                }
                break;
            }

            // Clean any leftover double spaces
            cleaned = System.Text.RegularExpressions.Regex.Replace(cleaned, @"\s+", " ").Trim();

            // If empty or no letters/digits remain, fallback to nicified property name
            if (string.IsNullOrWhiteSpace(cleaned) || cleaned.All(c => !char.IsLetterOrDigit(c)))
            {
                if (!string.IsNullOrEmpty(propName))
                {
                    return ObjectNames.NicifyVariableName(propName.TrimStart('_'));
                }
            }

            return cleaned;
        }
    }
}
