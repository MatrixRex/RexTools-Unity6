using UnityEditor.UIElements;
using UnityEngine.UIElements;
using RexTools.Editor.Core;

namespace RexTools.BatchMaterialEditor.Editor.Tabs
{
    public class ScannerUI
    {
        public VisualElement Root { get; private set; }
        public Button BtnScan { get; private set; }
        public Button BtnCreateGroupFromSelection { get; private set; }
        public RexMaterialList MaterialList { get; private set; }
        public Label InfoLabel { get; private set; }

        public ScannerUI(VisualElement container)
        {
            // Load UXML
            string uxmlPath = "Editor/Batch Material Editor/Tabs/Scanner/ScannerTab.uxml";
            string fullPath = "Assets/" + uxmlPath;
            var visualTree = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(fullPath);
            
            if (visualTree == null)
            {
                fullPath = "Packages/com.matrixrex.rextools/" + uxmlPath;
                visualTree = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(fullPath);
            }

            if (visualTree != null)
            {
                Root = visualTree.CloneTree().Q<VisualElement>("scanner-tab-root");
                BtnScan = Root.Q<Button>("btn-scan");
                BtnCreateGroupFromSelection = Root.Q<Button>("btn-create-group");
                InfoLabel = Root.Q<Label>("scanner-info");

                var listContainer = Root.Q<VisualElement>("material-list-container");
                MaterialList = new RexMaterialList("SCANNED & DROPPED MATERIALS", enableSelection: true)
                {
                    EmptyText = "Drop prefabs or materials here, or click SCAN SCENE MATERIALS"
                };

                if (listContainer != null)
                {
                    listContainer.Add(MaterialList);
                }
                else
                {
                    Root.Add(MaterialList);
                }
            }
            else
            {
                Root = new VisualElement();
                Root.Add(new Label("Could not load ScannerTab.uxml"));
                BtnScan = new Button();
                BtnCreateGroupFromSelection = new Button();
                InfoLabel = new Label();
                MaterialList = new RexMaterialList("SCANNED & DROPPED MATERIALS", enableSelection: true);
                Root.Add(MaterialList);
            }

            container.Add(Root);
        }
    }
}
