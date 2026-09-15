using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using RexTools.Editor.Core;

namespace RexTools.BatchMaterialProcessor.Editor
{
    public class BatchMaterialProcessorWindow : EditorWindow
    {
        private BatchMaterialProcessorSettings settings;
        
        private RexHelpBox helpBox;
        private bool showHelp = false;
        
        private ScrollView materialsScroll;
        private RexShaderField shaderField;
        private RexFolderSelector folderSelector;
        private Toggle recursiveToggle;
        
        private RexTabGroup tabGroup;
        private VisualElement paneSuffixes;
        private VisualElement panePreview;
        
        private ScrollView suffixesScroll;
        private ScrollView previewScroll;
        
        private Button btnProcess;
        private Button btnApply;

        [MenuItem("Tools/Rex Tools/Batch Material Processor")]
        public static void ShowWindow()
        {
            var wnd = GetWindow<BatchMaterialProcessorWindow>();
            wnd.titleContent = new GUIContent("Batch Material Processor");
            wnd.minSize = new Vector2(400, 600);
        }

        private void OnDisable()
        {
            if (settings != null)
            {
                RexProjectPrefs.SetString("BatchMaterialProcessor", "SearchFolderPath", settings.searchFolderPath);
                RexProjectPrefs.SetBool("BatchMaterialProcessor", "RecursiveSearch", settings.recursiveSearch);
                RexProjectPrefs.SetObject("BatchMaterialProcessor", "TargetShader", settings.targetShader);
            }
        }

        public void CreateGUI()
        {
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<BatchMaterialProcessorSettings>();
                settings.name = "BatchMaterialProcessorSettings_Runtime";
            }
            settings.searchFolderPath = RexProjectPrefs.GetString("BatchMaterialProcessor", "SearchFolderPath", "Assets");
            settings.recursiveSearch = RexProjectPrefs.GetBool("BatchMaterialProcessor", "RecursiveSearch", false);
            var savedShader = RexProjectPrefs.GetObject<Shader>("BatchMaterialProcessor", "TargetShader");
            if (savedShader != null)
            {
                settings.targetShader = savedShader;
            }

            if (settings.materials == null) settings.materials = new List<Material>();
            if (settings.suffixMappings == null) settings.suffixMappings = new List<SuffixMapping>();
            if (settings.matchResults == null) settings.matchResults = new List<MaterialMatchResult>();

            VisualElement root = rootVisualElement;
            
            // Load UXML
            string windowPath = "Editor/Batch Material Processor/BatchMaterialProcessorWindow.uxml";
            string fullPath = "Assets/" + windowPath;
            if (AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(fullPath) == null)
            {
                fullPath = "Packages/com.matrixrex.rextools/" + windowPath;
            }

            // Force Unity to import the asset so that it isn't empty or stale in the AssetDatabase
            AssetDatabase.ImportAsset(fullPath);

            var visualTree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(fullPath);
            if (visualTree != null)
            {
                visualTree.CloneTree(root);
            }
            else
            {
                root.Add(new Label("Could not load BatchMaterialProcessorWindow.uxml"));
                return;
            }

            // Load Stylesheet
            string[] possibleStyles = {
                "Packages/com.matrixrex.rextools/Editor/RexToolsStyles.uss",
                "Assets/Editor/RexToolsStyles.uss"
            };
            StyleSheet styleSheet = null;
            foreach (var path in possibleStyles)
            {
                styleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(path);
                if (styleSheet != null) break;
            }
            if (styleSheet != null) root.styleSheets.Add(styleSheet);

            // Bind UI Elements
            // --- BRANDED HEADER & HELP BOX ---
            var helpBoxContainer = root.Q<VisualElement>("help-box-container");
            if (helpBoxContainer != null)
            {
                helpBox = new RexHelpBox(
                    "Add materials using selection or drag-and-drop.",
                    "Set a target Shader and search folder path.",
                    "Edit suffix rules under Suffixes tab.",
                    "Click PROCESS MATCHES to dry-run, then check the Preview tab.",
                    "Click APPLY to convert materials and assign textures."
                );
                helpBoxContainer.Add(helpBox);
            }

            var headerContainer = root.Q<VisualElement>("header-container");
            if (headerContainer != null)
            {
                var header = new RexHeader("Batch Material Processor", showHelpButton: true);
                header.OnHelpClicked += () => {
                    showHelp = !showHelp;
                    helpBox?.ToggleVisibility();
                    header.SetHelpButtonActive(showHelp);
                };
                headerContainer.Add(header);
            }

            // Preset Setup
            var presetContainer = root.Q<VisualElement>("preset-btn-container");
            if (presetContainer != null)
            {
                var presetBtn = RexPresetManager.CreatePresetIconButton(settings);
                presetContainer.Add(presetBtn);
            }

            // Material list
            materialsScroll = root.Q<ScrollView>("materials-scroll");
            var btnGetSelection = root.Q<Button>("btn-get-selection");
            if (btnGetSelection != null) btnGetSelection.clicked += GetSelection;
            var btnClearMats = root.Q<Button>("btn-clear-mats");
            if (btnClearMats != null)
            {
                btnClearMats.clicked += () => {
                    settings.materials.Clear();
                    settings.matchResults.Clear();
                    EditorUtility.SetDirty(settings);
                    RefreshMaterialsUI();
                    RefreshPreviewTab();
                };
            }

            // Drag and drop to materials list
            if (materialsScroll != null)
            {
                materialsScroll.RegisterCallback<DragUpdatedEvent>(e => DragAndDrop.visualMode = DragAndDropVisualMode.Copy);
                materialsScroll.RegisterCallback<DragPerformEvent>(e => {
                    DragAndDrop.AcceptDrag();
                    foreach (var obj in DragAndDrop.objectReferences)
                    {
                        if (obj is Material mat && !settings.materials.Contains(mat))
                        {
                            settings.materials.Add(mat);
                        }
                        else if (obj is GameObject go)
                        {
                            var renderers = go.GetComponentsInChildren<Renderer>(true);
                            foreach (var r in renderers)
                            {
                                foreach (var sm in r.sharedMaterials)
                                {
                                    if (sm != null && !settings.materials.Contains(sm))
                                        settings.materials.Add(sm);
                                }
                            }
                        }
                    }
                    EditorUtility.SetDirty(settings);
                    RefreshMaterialsUI();
                });
            }

            // Settings properties
            var rawShaderField = root.Q<ObjectField>("shader-field");
            if (rawShaderField != null)
            {
                shaderField = new RexShaderField(existingField: rawShaderField);
                shaderField.SetValueWithoutNotify(settings.targetShader);
                shaderField.OnValueChanged += shader => {
                    settings.targetShader = shader;
                    RexProjectPrefs.SetObject("BatchMaterialProcessor", "TargetShader", settings.targetShader);
                    EditorUtility.SetDirty(settings);
                    LoadSuffixMappings();
                };
            }

            var selectorContainer = root.Q<VisualElement>("folder-selector-container");
            if (selectorContainer != null)
            {
                folderSelector = new RexFolderSelector();
                folderSelector.SetPathWithoutNotify(settings.searchFolderPath);
                folderSelector.OnValueChanged += path => {
                    settings.searchFolderPath = path;
                    RexProjectPrefs.SetString("BatchMaterialProcessor", "SearchFolderPath", settings.searchFolderPath);
                    EditorUtility.SetDirty(settings);
                };
                selectorContainer.Add(folderSelector);
            }

            recursiveToggle = root.Q<Toggle>("recursive-toggle");
            if (recursiveToggle != null)
            {
                recursiveToggle.value = settings.recursiveSearch;
                recursiveToggle.RegisterValueChangedCallback(evt => {
                    settings.recursiveSearch = evt.newValue;
                    RexProjectPrefs.SetBool("BatchMaterialProcessor", "RecursiveSearch", settings.recursiveSearch);
                    EditorUtility.SetDirty(settings);
                });
            }

            // Tabs
            paneSuffixes = root.Q<VisualElement>("pane-suffixes");
            panePreview = root.Q<VisualElement>("pane-preview");

            var tabsContainer = root.Q<VisualElement>("tabs-container");
            if (tabsContainer != null)
            {
                tabGroup = new RexTabGroup(new string[] { "Suffixes", "Preview" });
                tabGroup.style.height = 24;
                tabGroup.style.marginBottom = 4;
                tabGroup.OnTabChanged += index => {
                    RexProjectPrefs.SetInt("BatchMaterialProcessor", "CurrentTabIndex", index);
                    SwitchTab(index == 0);
                };
                tabsContainer.Add(tabGroup);
            }

            suffixesScroll = root.Q<ScrollView>("suffixes-scroll");
            previewScroll = root.Q<ScrollView>("preview-scroll");

            btnProcess = root.Q<Button>("btn-process");
            if (btnProcess != null) btnProcess.clicked += RunProcess;

            btnApply = root.Q<Button>("btn-apply");
            if (btnApply != null)
            {
                btnApply.clicked += ApplyChanges;
                btnApply.SetEnabled(settings.matchResults.Count > 0);
            }

            // Initial Draws
            RefreshMaterialsUI();
            if (settings.targetShader != null && settings.suffixMappings.Count == 0)
            {
                LoadSuffixMappings();
            }
            else
            {
                RefreshSuffixMappingsUI();
            }
            RefreshPreviewTab();

            int savedTab = RexProjectPrefs.GetInt("BatchMaterialProcessor", "CurrentTabIndex", 0);
            SwitchTab(savedTab == 0);
        }

        private void OnInspectorUpdate()
        {
            if (settings != null)
            {
                if (settings.materials == null) settings.materials = new List<Material>();
                if (settings.suffixMappings == null) settings.suffixMappings = new List<SuffixMapping>();
                if (settings.matchResults == null) settings.matchResults = new List<MaterialMatchResult>();

                // Sync values if settings changed via Preset selection
                if (shaderField != null && shaderField.Value != settings.targetShader)
                {
                    shaderField.SetValueWithoutNotify(settings.targetShader);
                    LoadSuffixMappings();
                }
                if (folderSelector != null && folderSelector.PathValue != settings.searchFolderPath)
                {
                    folderSelector.SetPathWithoutNotify(settings.searchFolderPath);
                }
                if (recursiveToggle != null && recursiveToggle.value != settings.recursiveSearch)
                {
                    recursiveToggle.value = settings.recursiveSearch;
                }
            }
        }

        private void SwitchTab(bool toSuffixes)
        {
            paneSuffixes.style.display = toSuffixes ? DisplayStyle.Flex : DisplayStyle.None;
            panePreview.style.display = toSuffixes ? DisplayStyle.None : DisplayStyle.Flex;

            tabGroup?.SetSelectedTabWithoutNotify(toSuffixes ? 0 : 1);
        }

        private void GetSelection()
        {
            foreach (var obj in Selection.objects)
            {
                if (obj is Material mat && !settings.materials.Contains(mat))
                {
                    settings.materials.Add(mat);
                }
            }

            foreach (var go in Selection.gameObjects)
            {
                var renderers = go.GetComponentsInChildren<Renderer>(true);
                foreach (var r in renderers)
                {
                    foreach (var sm in r.sharedMaterials)
                    {
                        if (sm != null && !settings.materials.Contains(sm))
                            settings.materials.Add(sm);
                    }
                }
            }

            EditorUtility.SetDirty(settings);
            RefreshMaterialsUI();
        }

        private void RefreshMaterialsUI()
        {
            if (materialsScroll == null) return;
            if (settings == null || settings.materials == null) return;

            materialsScroll.Clear();
            if (settings.materials.Count == 0)
            {
                var label = new Label("Drag materials here or click GET FROM SELECTION");
                label.style.color = new Color(0.5f, 0.5f, 0.5f);
                label.style.fontSize = 10f;
                label.style.unityTextAlign = TextAnchor.MiddleCenter;
                label.style.marginTop = 10f;
                materialsScroll.Add(label);
                return;
            }

            for (int i = 0; i < settings.materials.Count; i++)
            {
                var mat = settings.materials[i];
                if (mat == null) continue;

                var row = new VisualElement();
                row.AddToClassList("rex-result-item");

                var matLabel = new Label(mat.name);
                matLabel.style.fontSize = 10f;
                matLabel.style.flexGrow = 1;
                matLabel.style.flexShrink = 1;
                matLabel.style.minWidth = 0;
                row.Add(matLabel);

                var deleteBtn = new Button(() => {
                    settings.materials.Remove(mat);
                    settings.matchResults.RemoveAll(r => r.material == mat);
                    EditorUtility.SetDirty(settings);
                    RefreshMaterialsUI();
                    RefreshPreviewTab();
                });
                deleteBtn.AddToClassList("rex-result-delete-btn");
                deleteBtn.tooltip = "Remove from list";

                var trashIcon = new VisualElement();
                trashIcon.AddToClassList("rex-result-delete-icon");
                deleteBtn.Add(trashIcon);
                row.Add(deleteBtn);

                materialsScroll.Add(row);
            }
        }

        private void LoadSuffixMappings()
        {
            settings.suffixMappings.Clear();
            if (settings.targetShader == null)
            {
                RefreshSuffixMappingsUI();
                return;
            }

            int propCount = ShaderUtil.GetPropertyCount(settings.targetShader);
            for (int i = 0; i < propCount; i++)
            {
                if (ShaderUtil.IsShaderPropertyHidden(settings.targetShader, i)) continue;

                var type = ShaderUtil.GetPropertyType(settings.targetShader, i);
                if (type != ShaderUtil.ShaderPropertyType.TexEnv) continue;

                string name = ShaderUtil.GetPropertyName(settings.targetShader, i);
                string desc = RexShaderField.CleanPropertyDescription(ShaderUtil.GetPropertyDescription(settings.targetShader, i), name);

                string defaultSuffixes = "";
                string normName = name.ToLowerInvariant();
                string normDesc = desc.ToLowerInvariant();

                if (normName.Contains("albedo") || normName.Contains("basecolor") || normName.Contains("maintex") || normName.Contains("color") || normName.Contains("diffuse") ||
                    normDesc.Contains("albedo") || normDesc.Contains("base color") || normDesc.Contains("color") || normDesc.Contains("diffuse"))
                {
                    defaultSuffixes = "_albedo, _basecolor, _base_color, _diffuse, _diff, _color, _col, _alb, _d, albedotransparency";
                }
                else if (normName.Contains("bump") || normName.Contains("normal") || normDesc.Contains("normal") || normDesc.Contains("bump"))
                {
                    defaultSuffixes = "_normal, _norm, _nor, _nrm, _n, _bump, _normalmap, _dx, _gl";
                }
                else if (normName.Contains("metallic") || normDesc.Contains("metallic") || normName.Contains("metal"))
                {
                    defaultSuffixes = "_metallic, _metal, _metalness, _m, _met, _mtl, _mrao, _mask, _orma";
                }
                else if (normName.Contains("roughness") || normDesc.Contains("roughness") || normName.Contains("rough") || normName.Contains("gloss") || normDesc.Contains("gloss") || normName.Contains("smooth") || normDesc.Contains("smooth"))
                {
                    defaultSuffixes = "_roughness, _rough, _rgh, _r, _rog, _gloss, _glossiness, _smoothness";
                }
                else if (normName.Contains("occlusion") || normName.Contains("ao") || normDesc.Contains("occlusion") || normDesc.Contains("ao"))
                {
                    defaultSuffixes = "_occlusion, _ao, _occ, _ambientocclusion, _ambient_occlusion, _mixed_ao, _arm";
                }
                else if (normName.Contains("emission") || normDesc.Contains("emission") || normDesc.Contains("emit") || normName.Contains("emissive") || normDesc.Contains("emissive"))
                {
                    defaultSuffixes = "_emission, _emissive, _emit, _e";
                }
                else if (normName.Contains("spec") || normDesc.Contains("spec"))
                {
                    defaultSuffixes = "_specular, _spec, _s, _specgloss";
                }
                else if (normName.Contains("alpha") || normName.Contains("opacity") || normName.Contains("transpar") || normDesc.Contains("alpha") || normDesc.Contains("opacity"))
                {
                    defaultSuffixes = "_opacity, _alpha, _transparency, _opac, _a";
                }
                else if (normName.Contains("mask") || normDesc.Contains("mask"))
                {
                    defaultSuffixes = "_mask, _maskmap, _mrao, _orma, _arm";
                }
                else if (normName.Contains("height") || normName.Contains("parallax") || normDesc.Contains("height") || normDesc.Contains("displacement") || normDesc.Contains("parallax") || normName.Contains("disp"))
                {
                    defaultSuffixes = "_height, _h, _displacement, _disp, _parallax";
                }
                else
                {
                    defaultSuffixes = "_" + name.TrimStart('_').ToLowerInvariant();
                }

                settings.suffixMappings.Add(new SuffixMapping
                {
                    isEnabled = true,
                    isShared = false,
                    sharedSourcePropertyName = "",
                    propertyName = name,
                    propertyDescription = desc,
                    suffixes = defaultSuffixes
                });
            }
            EditorUtility.SetDirty(settings);
            RefreshSuffixMappingsUI();
        }

        private void RefreshSuffixMappingsUI()
        {
            if (suffixesScroll == null) return;
            if (settings == null || settings.suffixMappings == null) return;

            suffixesScroll.Clear();
            if (settings.suffixMappings.Count == 0)
            {
                var label = new Label("Select a Shader with texture properties to show suffix rules.");
                label.AddToClassList("rex-empty-label");
                suffixesScroll.Add(label);
                return;
            }

            var dropdownRefreshers = new List<Action>();

            foreach (var mapping in settings.suffixMappings)
            {
                mapping.propertyDescription = RexShaderField.CleanPropertyDescription(mapping.propertyDescription, mapping.propertyName);

                var row = new VisualElement();
                row.AddToClassList("rex-row-cols-2");
                row.style.marginBottom = 6;

                // Left Column: [Enable Toggle] [Property Label]
                var leftCol = new VisualElement();
                leftCol.AddToClassList("rex-col-left");
                leftCol.style.flexDirection = FlexDirection.Row;
                leftCol.style.alignItems = Align.Center;

                var enableToggle = new Toggle();
                enableToggle.value = mapping.isEnabled;
                enableToggle.style.marginRight = 6;
                enableToggle.tooltip = "Enable or disable this map from processing";
                leftCol.Add(enableToggle);

                var propLabel = new Label($"{mapping.propertyDescription} ({mapping.propertyName})");
                propLabel.style.fontSize = 10f;
                propLabel.style.flexGrow = 1;
                propLabel.style.flexShrink = 1;
                propLabel.style.minWidth = 0;
                leftCol.Add(propLabel);

                row.Add(leftCol);

                // Right Column: [Shared Toggle] [Suffixes TextField / Source Dropdown]
                var rightCol = new VisualElement();
                rightCol.AddToClassList("rex-col-right");
                rightCol.style.flexDirection = FlexDirection.Row;
                rightCol.style.alignItems = Align.Center;

                var sharedBtn = new RexButton("Shared", isToggle: true, defaultActive: mapping.isShared);
                sharedBtn.style.marginRight = 6;
                sharedBtn.style.height = 19;
                sharedBtn.style.fontSize = 10;
                sharedBtn.tooltip = "Shared field: when active, gets texture from another enabled map instead of searching";
                rightCol.Add(sharedBtn);

                var txt = new TextField();
                txt.style.flexGrow = 1;
                txt.style.flexShrink = 1;
                txt.style.minWidth = 0;
                txt.value = mapping.suffixes;
                txt.RegisterValueChangedCallback(evt => {
                    mapping.suffixes = evt.newValue;
                    EditorUtility.SetDirty(settings);
                });
                rightCol.Add(txt);

                var dropdown = new DropdownField();
                dropdown.style.flexGrow = 1;
                dropdown.style.flexShrink = 1;
                dropdown.style.minWidth = 0;
                rightCol.Add(dropdown);

                void UpdateSharedVisibility()
                {
                    txt.style.display = mapping.isShared ? DisplayStyle.None : DisplayStyle.Flex;
                    dropdown.style.display = mapping.isShared ? DisplayStyle.Flex : DisplayStyle.None;
                }

                void UpdateRowEnabledState()
                {
                    float opacity = mapping.isEnabled ? 1f : 0.45f;
                    propLabel.style.opacity = opacity;
                    sharedBtn.style.opacity = opacity;
                    txt.style.opacity = opacity;
                    dropdown.style.opacity = opacity;

                    sharedBtn.SetEnabled(mapping.isEnabled);
                    txt.SetEnabled(mapping.isEnabled);
                    dropdown.SetEnabled(mapping.isEnabled && mapping.isShared);
                }

                void RefreshDropdownChoices()
                {
                    var otherFields = settings.suffixMappings
                        .Where(m => m.isEnabled && m != mapping)
                        .ToList();

                    var choices = new List<string>();
                    var propNameToDisplay = new Dictionary<string, string>();
                    var displayToPropName = new Dictionary<string, string>();

                    foreach (var of in otherFields)
                    {
                        of.propertyDescription = RexShaderField.CleanPropertyDescription(of.propertyDescription, of.propertyName);
                        string display = $"{of.propertyDescription} ({of.propertyName})";
                        choices.Add(display);
                        propNameToDisplay[of.propertyName] = display;
                        displayToPropName[display] = of.propertyName;
                    }

                    if (choices.Count == 0)
                    {
                        choices.Add("(No other enabled fields)");
                        dropdown.choices = choices;
                        dropdown.SetValueWithoutNotify("(No other enabled fields)");
                        dropdown.SetEnabled(false);
                    }
                    else
                    {
                        dropdown.choices = choices;
                        dropdown.SetEnabled(mapping.isEnabled && mapping.isShared);

                        if (!string.IsNullOrEmpty(mapping.sharedSourcePropertyName) &&
                            propNameToDisplay.TryGetValue(mapping.sharedSourcePropertyName, out var currentDisplay))
                        {
                            dropdown.SetValueWithoutNotify(currentDisplay);
                        }
                        else
                        {
                            dropdown.SetValueWithoutNotify(choices[0]);
                            mapping.sharedSourcePropertyName = displayToPropName[choices[0]];
                            EditorUtility.SetDirty(settings);
                        }
                    }
                }

                dropdown.RegisterValueChangedCallback(evt => {
                    if (evt.newValue != null && evt.newValue != "(No other enabled fields)")
                    {
                        var target = settings.suffixMappings.FirstOrDefault(m => $"{m.propertyDescription} ({m.propertyName})" == evt.newValue);
                        if (target != null)
                        {
                            mapping.sharedSourcePropertyName = target.propertyName;
                            EditorUtility.SetDirty(settings);
                        }
                    }
                });

                sharedBtn.OnToggleChanged += active => {
                    mapping.isShared = active;
                    UpdateSharedVisibility();
                    UpdateRowEnabledState();
                    EditorUtility.SetDirty(settings);
                    foreach (var refresher in dropdownRefreshers) refresher();
                };

                enableToggle.RegisterValueChangedCallback(evt => {
                    mapping.isEnabled = evt.newValue;
                    UpdateRowEnabledState();
                    EditorUtility.SetDirty(settings);
                    foreach (var refresher in dropdownRefreshers) refresher();
                });

                dropdownRefreshers.Add(RefreshDropdownChoices);

                UpdateSharedVisibility();
                UpdateRowEnabledState();

                row.Add(rightCol);
                suffixesScroll.Add(row);
            }

            foreach (var refresher in dropdownRefreshers)
            {
                refresher();
            }
        }

        private static string Normalize(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            return input.ToLowerInvariant()
                        .Replace(" ", "")
                        .Replace("_", "")
                        .Replace("-", "")
                        .Replace(".", "")
                        .Replace("(", "")
                        .Replace(")", "");
        }

        private static readonly Regex TokenRegex = new Regex(
            @"\p{Lu}+(?=\p{Lu}\p{Ll})|\p{Lu}?\p{Ll}+|\p{Nd}+[kK]?|\p{Lu}+",
            RegexOptions.Compiled);

        private static List<string> Tokenize(string input)
        {
            var tokens = new List<string>();
            if (string.IsNullOrEmpty(input)) return tokens;

            var matches = TokenRegex.Matches(input);
            for (int i = 0; i < matches.Count; i++)
            {
                var val = matches[i].Value;
                if (!string.IsNullOrEmpty(val))
                {
                    tokens.Add(val);
                }
            }
            return tokens;
        }

        private static bool IsNumericIndex(string token)
        {
            if (string.IsNullOrEmpty(token)) return false;
            return token.Length <= 3 && token.All(char.IsDigit);
        }

        private static bool IsMetadataToken(string token)
        {
            if (string.IsNullOrEmpty(token)) return false;
            string t = token.ToLowerInvariant();
            if (t == "1k" || t == "2k" || t == "4k" || t == "8k" || t == "16k" ||
                t == "512" || t == "1024" || t == "2048" || t == "4096" || t == "8192" ||
                t == "uhd" || t == "hd" || t == "raw" || t.StartsWith("lod"))
            {
                return true;
            }
            if (t.Length == 4 && int.TryParse(t, out int udim) && udim >= 1001 && udim <= 1999)
            {
                return true;
            }
            return false;
        }

        private class MaterialInfo
        {
            public Material material;
            public string rawName;
            public string normFull;
            public string normBase; // Base name without trailing numeric index or prefix
            public string indexToken; // e.g. "1" or "01" if present
            public List<string> variants = new List<string>();
        }

        private static MaterialInfo ParseMaterialInfo(Material mat)
        {
            if (mat == null) return null;
            string raw = mat.name.Replace(" (Instance)", "").Trim();
            var tokens = Tokenize(raw);

            var info = new MaterialInfo
            {
                material = mat,
                rawName = raw,
                normFull = Normalize(raw)
            };

            var strippedTokens = new List<string>(tokens);
            // Strip prefixes: "m", "mi", or "mat"/"material" if more descriptive text follows
            if (strippedTokens.Count > 1)
            {
                string first = strippedTokens[0].ToLowerInvariant();
                if (first == "m" || first == "mi")
                {
                    strippedTokens.RemoveAt(0);
                }
                else if ((first == "mat" || first == "material") && strippedTokens.Count > 2)
                {
                    // Only strip "mat_" / "material_" if there is still a descriptive name remaining
                    // e.g. "mat_wood_01" -> "wood", "01"
                    // but NOT "mat_1" -> keeps "mat", "1" so "mat" remains base name
                    strippedTokens.RemoveAt(0);
                }
            }

            // Check trailing numeric index token (e.g. "1", "01", "2")
            if (strippedTokens.Count > 1 && IsNumericIndex(strippedTokens[strippedTokens.Count - 1]))
            {
                info.indexToken = strippedTokens[strippedTokens.Count - 1];
                var baseTokens = strippedTokens.Take(strippedTokens.Count - 1).ToList();
                info.normBase = Normalize(string.Join("", baseTokens));
            }
            else
            {
                info.normBase = Normalize(string.Join("", strippedTokens));
            }

            var variantSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(info.normFull)) variantSet.Add(info.normFull);
            if (!string.IsNullOrEmpty(info.normBase)) variantSet.Add(info.normBase);

            string strippedAll = Normalize(string.Join("", strippedTokens));
            if (!string.IsNullOrEmpty(strippedAll)) variantSet.Add(strippedAll);

            // Strip material suffixes: _mat, _material, _m
            string s = raw;
            string[] matSuffixes = { "_mat", "_material", "_m", "-mat", "-material", ".mat", ".material" };
            foreach (var suf in matSuffixes)
            {
                if (s.EndsWith(suf, StringComparison.OrdinalIgnoreCase))
                {
                    s = s.Substring(0, s.Length - suf.Length);
                    string n = Normalize(s);
                    if (!string.IsNullOrEmpty(n)) variantSet.Add(n);
                    break;
                }
            }

            info.variants = variantSet.OrderByDescending(v => v.Length).ToList();
            return info;
        }

        private class TextureCandidate
        {
            public string fullPath;
            public string filename;
            public string normFull;
            public string normStripped;
            public string normStrippedWithoutMetadata;
            public string normDir;
            public List<string> tokens;
            public List<string> nonMetaTokens;
            public string indexToken; // e.g. "1" or "01" if present
        }

        private static TextureCandidate CreateTextureCandidate(string path)
        {
            string fn = Path.GetFileNameWithoutExtension(path);
            string dir = "";
            try
            {
                var dirInfo = new DirectoryInfo(Path.GetDirectoryName(path));
                if (dirInfo != null) dir = dirInfo.Name;
            }
            catch { }

            var tokens = Tokenize(fn);

            // Strip common texture prefixes from tokens: "t", "tex", "texture"
            var strippedTokens = new List<string>(tokens);
            if (strippedTokens.Count > 1)
            {
                string first = strippedTokens[0].ToLowerInvariant();
                if (first == "t" || first == "tex" || first == "texture")
                {
                    strippedTokens.RemoveAt(0);
                }
            }

            var nonMetaTokens = strippedTokens.Where(t => !IsMetadataToken(t)).ToList();

            // Look for a numeric index token in nonMetaTokens (middle or end)
            string indexToken = nonMetaTokens.FirstOrDefault(t => IsNumericIndex(t));

            string strippedFn = string.Join("", strippedTokens);
            string strippedWithoutMeta = string.Join("", nonMetaTokens);

            return new TextureCandidate
            {
                fullPath = path,
                filename = fn,
                normFull = Normalize(fn),
                normStripped = Normalize(strippedFn),
                normStrippedWithoutMetadata = Normalize(strippedWithoutMeta),
                normDir = Normalize(dir),
                tokens = tokens,
                nonMetaTokens = nonMetaTokens,
                indexToken = indexToken
            };
        }

        private static int EvaluateTextureMatch(TextureCandidate tex, MaterialInfo matInfo, List<string> suffixes, out int matchedSuffixLength)
        {
            matchedSuffixLength = 0;
            int bestCandidateScore = 0;

            bool hasMatIndex = !string.IsNullOrEmpty(matInfo.indexToken);
            bool hasTexIndex = !string.IsNullOrEmpty(tex.indexToken);

            // Strict Index Rejection:
            // If BOTH the material and texture have an explicit numeric index (e.g. mat_1 and mat_2_color),
            // and the indexes differ, then this candidate belongs to a different material variant!
            if (hasMatIndex && hasTexIndex && !string.Equals(matInfo.indexToken, tex.indexToken, StringComparison.OrdinalIgnoreCase))
            {
                return 0;
            }

            foreach (var rawSuffix in suffixes)
            {
                string suffix = rawSuffix.Trim();
                if (string.IsNullOrEmpty(suffix)) continue;

                string cleanSuffix = suffix.TrimStart('_', '-', '.', ' ').ToLowerInvariant();
                string normSuffix = Normalize(suffix);
                if (string.IsNullOrEmpty(normSuffix)) continue;

                int suffixScore = 0;

                // 1. Delimited match at end of filename (underscore, hyphen, dot, space)
                if (tex.filename.EndsWith("_" + cleanSuffix, StringComparison.OrdinalIgnoreCase) ||
                    tex.filename.EndsWith("-" + cleanSuffix, StringComparison.OrdinalIgnoreCase) ||
                    tex.filename.EndsWith("." + cleanSuffix, StringComparison.OrdinalIgnoreCase) ||
                    tex.filename.EndsWith(" " + cleanSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    suffixScore = 65 + cleanSuffix.Length * 2;
                }
                // 2. Last non-metadata token matches suffix (e.g. "mat_1_color", "mat1Color", "mat-1-color")
                else if (tex.nonMetaTokens.Count > 0 &&
                         string.Equals(tex.nonMetaTokens[tex.nonMetaTokens.Count - 1], cleanSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    suffixScore = 60 + cleanSuffix.Length * 2;
                }
                // 2b. Penultimate token matches suffix when last token is an index or metadata
                // e.g. "mat_color_1" (index at end) or "mat_1_color_4k" (metadata at end)
                else if (tex.tokens.Count > 1 &&
                         string.Equals(tex.tokens[tex.tokens.Count - 2], cleanSuffix, StringComparison.OrdinalIgnoreCase) &&
                         (IsMetadataToken(tex.tokens[tex.tokens.Count - 1]) || IsNumericIndex(tex.tokens[tex.tokens.Count - 1])))
                {
                    suffixScore = 58 + cleanSuffix.Length * 2;
                }
                // 3. Token match anywhere in tokens
                else if (tex.tokens.Any(t => string.Equals(t, cleanSuffix, StringComparison.OrdinalIgnoreCase)))
                {
                    suffixScore = 40 + cleanSuffix.Length * 2;
                }
                // 4. Normalized suffix matching for suffixes >= 3 chars
                else if (normSuffix.Length >= 3)
                {
                    if (tex.normStripped.EndsWith(normSuffix) ||
                        (!string.IsNullOrEmpty(tex.normStrippedWithoutMetadata) && tex.normStrippedWithoutMetadata.EndsWith(normSuffix)))
                    {
                        suffixScore = 45 + cleanSuffix.Length * 2;
                    }
                    else if (tex.normStripped.Contains(normSuffix))
                    {
                        suffixScore = 30 + cleanSuffix.Length * 2;
                    }
                }

                if (suffixScore == 0) continue; // Did not match this map suffix

                // Material Correlation
                int matScore = 0;
                bool isCompoundExact = false;

                // Exact compound match on full material name:
                // e.g. "mat_1" (full = "mat1") + "color" == "mat1color"
                if (tex.normStripped == matInfo.normFull + normSuffix ||
                    tex.normFull == matInfo.normFull + normSuffix ||
                    (!string.IsNullOrEmpty(tex.normStrippedWithoutMetadata) && tex.normStrippedWithoutMetadata == matInfo.normFull + normSuffix))
                {
                    matScore = 120;
                    isCompoundExact = true;
                }
                // Exact compound match on base material name (e.g. material is "mat_1", base is "mat", texture is "mat_color"):
                else if (!string.IsNullOrEmpty(matInfo.normBase) &&
                         (tex.normStripped == matInfo.normBase + normSuffix ||
                          tex.normFull == matInfo.normBase + normSuffix ||
                          (!string.IsNullOrEmpty(tex.normStrippedWithoutMetadata) && tex.normStrippedWithoutMetadata == matInfo.normBase + normSuffix)))
                {
                    matScore = hasMatIndex ? 110 : 120;
                    isCompoundExact = true;
                }
                // Folder pack exact match (e.g. Textures/mat_1/BaseColor.png or Textures/mat/color.png)
                else if (!string.IsNullOrEmpty(tex.normDir) &&
                         (tex.normDir == matInfo.normFull || (!string.IsNullOrEmpty(matInfo.normBase) && tex.normDir == matInfo.normBase)) &&
                         (tex.normStripped == normSuffix || (!string.IsNullOrEmpty(tex.normStrippedWithoutMetadata) && tex.normStrippedWithoutMetadata == normSuffix)))
                {
                    matScore = 120;
                    isCompoundExact = true;
                }
                else
                {
                    // Variant and prefix matching
                    foreach (var matVar in matInfo.variants)
                    {
                        if (tex.normStripped.StartsWith(matVar) || tex.normFull.StartsWith(matVar))
                        {
                            matScore = Math.Max(matScore, 100);
                        }
                        else if (!string.IsNullOrEmpty(tex.normDir) && (tex.normDir == matVar || tex.normDir.StartsWith(matVar)))
                        {
                            matScore = Math.Max(matScore, 90);
                        }
                        else if (tex.normStripped.Contains(matVar) || tex.normFull.Contains(matVar))
                        {
                            matScore = Math.Max(matScore, 70);
                        }
                        else if (!string.IsNullOrEmpty(tex.normDir) && tex.normDir.Contains(matVar))
                        {
                            matScore = Math.Max(matScore, 50);
                        }
                    }
                }

                if (matScore == 0) continue; // No correlation to material

                int score = matScore * 10 + suffixScore;
                if (isCompoundExact) score += 500;

                // Priority bonus if both material and texture share the same exact index
                if (hasMatIndex && hasTexIndex && string.Equals(matInfo.indexToken, tex.indexToken, StringComparison.OrdinalIgnoreCase))
                {
                    score += 100;
                }

                if (score > bestCandidateScore)
                {
                    bestCandidateScore = score;
                    matchedSuffixLength = cleanSuffix.Length;
                }
            }

            return bestCandidateScore;
        }

        private void RunProcess()
        {
            if (settings.targetShader == null)
            {
                EditorUtility.DisplayDialog("Error", "Please assign a target shader.", "OK");
                return;
            }

            if (string.IsNullOrEmpty(settings.searchFolderPath) || !Directory.Exists(settings.searchFolderPath))
            {
                EditorUtility.DisplayDialog("Error", "Please specify a valid texture search folder.", "OK");
                return;
            }

            var searchOption = settings.recursiveSearch ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            var textureExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
                ".png", ".jpg", ".jpeg", ".tga", ".bmp", ".psd", ".tif", ".tiff", ".exr", ".hdr", ".webp"
            };

            var allTexturePaths = Directory.GetFiles(settings.searchFolderPath, "*.*", searchOption)
                .Where(f => textureExtensions.Contains(Path.GetExtension(f)))
                .Select(f => f.Replace("\\", "/"))
                .ToList();

            // Pre-parse candidates for fast matching across all materials
            var candidates = allTexturePaths.Select(CreateTextureCandidate).ToList();

            settings.matchResults.Clear();

            foreach (var mat in settings.materials)
            {
                if (mat == null) continue;

                var result = new MaterialMatchResult { material = mat };
                var matInfo = ParseMaterialInfo(mat);
                if (matInfo == null) continue;

                // Pass 1: Search textures for enabled, non-shared mappings
                foreach (var mapping in settings.suffixMappings)
                {
                    if (!mapping.isEnabled) continue;

                    var entry = new PropertyMatchEntry
                    {
                        propertyName = mapping.propertyName,
                        propertyDescription = RexShaderField.CleanPropertyDescription(mapping.propertyDescription, mapping.propertyName),
                        isSelected = true
                    };

                    if (!mapping.isShared)
                    {
                        var suffixes = mapping.suffixes.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                            .Select(s => s.Trim())
                            .Where(s => !string.IsNullOrEmpty(s))
                            .ToList();

                        string bestMatchPath = null;
                        int bestScore = 0;
                        int bestSuffixLen = 0;
                        int bestFileLen = int.MaxValue;

                        foreach (var candidate in candidates)
                        {
                            int score = EvaluateTextureMatch(candidate, matInfo, suffixes, out int matchedSuffixLen);
                            if (score <= 0) continue;

                            if (score > bestScore)
                            {
                                bestScore = score;
                                bestMatchPath = candidate.fullPath;
                                bestSuffixLen = matchedSuffixLen;
                                bestFileLen = candidate.filename.Length;
                            }
                            else if (score == bestScore)
                            {
                                // Prefer longer matching suffix (e.g. "_basecolor" over "_col")
                                if (matchedSuffixLen > bestSuffixLen)
                                {
                                    bestScore = score;
                                    bestMatchPath = candidate.fullPath;
                                    bestSuffixLen = matchedSuffixLen;
                                    bestFileLen = candidate.filename.Length;
                                }
                                // Prefer shorter filename (avoids "_copy" or backup files)
                                else if (matchedSuffixLen == bestSuffixLen && candidate.filename.Length < bestFileLen)
                                {
                                    bestMatchPath = candidate.fullPath;
                                    bestFileLen = candidate.filename.Length;
                                }
                            }
                        }

                        if (!string.IsNullOrEmpty(bestMatchPath))
                        {
                            entry.matchedTexture = AssetDatabase.LoadAssetAtPath<Texture>(bestMatchPath);
                        }
                    }

                    result.propertyMatches.Add(entry);
                }

                // Pass 2: Resolve shared mappings from their bound target property
                foreach (var mapping in settings.suffixMappings)
                {
                    if (!mapping.isEnabled || !mapping.isShared) continue;

                    var entry = result.propertyMatches.FirstOrDefault(p => p.propertyName == mapping.propertyName);
                    if (entry == null) continue;

                    if (!string.IsNullOrEmpty(mapping.sharedSourcePropertyName))
                    {
                        var targetEntry = result.propertyMatches.FirstOrDefault(p => p.propertyName == mapping.sharedSourcePropertyName);
                        if (targetEntry != null)
                        {
                            entry.matchedTexture = targetEntry.overrideTexture != null ? targetEntry.overrideTexture : targetEntry.matchedTexture;
                        }
                    }
                }

                settings.matchResults.Add(result);
            }

            EditorUtility.SetDirty(settings);
            btnApply.SetEnabled(settings.matchResults.Count > 0);
            SwitchTab(false); // Switch to preview tab
            RefreshPreviewTab();
        }

        private void RefreshPreviewTab()
        {
            if (previewScroll == null) return;
            if (settings == null || settings.matchResults == null) return;

            previewScroll.Clear();
            if (settings.matchResults.Count == 0)
            {
                var label = new Label("No matches processed. Configure settings and click PROCESS MATCHES.");
                label.AddToClassList("rex-empty-label");
                previewScroll.Add(label);
                return;
            }

            foreach (var result in settings.matchResults)
            {
                if (result.material == null) continue;

                var foldout = new RexFoldout(result.material.name, result.propertyMatches.Count, result.isExpanded);
                foldout.OnValueChanged += (expanded) => {
                    result.isExpanded = expanded;
                    EditorUtility.SetDirty(settings);
                };

                foreach (var match in result.propertyMatches)
                {
                    var row = new VisualElement();
                    row.AddToClassList("rex-row-cols-2");
                    row.style.marginBottom = 4;

                    var leftCol = new VisualElement();
                    leftCol.AddToClassList("rex-col-left");
                    leftCol.style.flexDirection = FlexDirection.Row;
                    leftCol.style.alignItems = Align.Center;

                    var toggle = new Toggle();
                    toggle.value = match.isSelected;
                    toggle.style.marginRight = 4;
                    toggle.RegisterValueChangedCallback(evt => {
                        match.isSelected = evt.newValue;
                        EditorUtility.SetDirty(settings);
                    });
                    leftCol.Add(toggle);

                    match.propertyDescription = RexShaderField.CleanPropertyDescription(match.propertyDescription, match.propertyName);
                    var propLabel = new Label($"{match.propertyDescription} ({match.propertyName})");
                    propLabel.style.fontSize = 9f;
                    propLabel.style.flexGrow = 1;
                    propLabel.style.flexShrink = 1;
                    propLabel.style.minWidth = 0;
                    leftCol.Add(propLabel);
                    
                    row.Add(leftCol);

                    var texField = new ObjectField();
                    texField.AddToClassList("rex-col-right");
                    texField.objectType = typeof(Texture);
                    texField.value = match.overrideTexture != null ? match.overrideTexture : match.matchedTexture;
                    texField.RegisterValueChangedCallback(evt => {
                        match.overrideTexture = evt.newValue as Texture;
                        EditorUtility.SetDirty(settings);
                    });
                    row.Add(texField);

                    foldout.Add(row);
                }

                previewScroll.Add(foldout);
            }
        }

        private void ApplyChanges()
        {
            if (settings.matchResults.Count == 0)
            {
                EditorUtility.DisplayDialog("Error", "Please process matches first.", "OK");
                return;
            }

            if (!EditorUtility.DisplayDialog("Confirm Apply", $"Apply shader '{settings.targetShader.name}' and matched textures to {settings.matchResults.Count} materials?", "Apply", "Cancel"))
            {
                return;
            }

            Undo.RecordObjects(settings.matchResults.Select(r => r.material).ToArray(), "Batch Material Texture Processor");

            int appliedCount = 0;
            foreach (var result in settings.matchResults)
            {
                if (result.material == null) continue;

                result.material.shader = settings.targetShader;

                foreach (var match in result.propertyMatches)
                {
                    if (!match.isSelected) continue;

                    Texture texToAssign = match.overrideTexture != null ? match.overrideTexture : match.matchedTexture;
                    if (texToAssign != null)
                    {
                        result.material.SetTexture(match.propertyName, texToAssign);
                    }
                }
                EditorUtility.SetDirty(result.material);
                appliedCount++;
            }

            AssetDatabase.SaveAssets();
            EditorUtility.DisplayDialog("Success", $"Successfully updated {appliedCount} materials.", "OK");
        }
    }
}
