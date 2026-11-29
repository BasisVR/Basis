using System.Collections.Generic;
using Basis.Editor.Localization;
using Basis.Scripts.BasisSdk.Helpers.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using static BasisAvatarValidator;

[CustomEditor(typeof(BasisProp))]
public class BasisPropSDKInspector : Editor
{
    public VisualTreeAsset visualTree;
    public BasisProp BasisProp;
    [System.NonSerialized] public VisualElement rootElement;
    [System.NonSerialized] public VisualElement uiElementsRoot;
    private Label resultLabel;
    public BasisAssetBundleObject assetBundleObject;
    [System.NonSerialized] public BasisPropValidator BasisPropValidator;

    public void OnEnable()
    {
        visualTree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(BasisSDKConstants.PropuxmlPath);
        BasisProp = (BasisProp)target;
    }

    public void OnDisable()
    {
        if (BasisPropValidator != null)
        {
            BasisPropValidator.OnDestroy();
        }
    }

    public override VisualElement CreateInspectorGUI()
    {
        BasisProp = (BasisProp)target;
        rootElement = new VisualElement();

        if (visualTree != null)
        {
            uiElementsRoot = visualTree.CloneTree();
            BasisEditorLocalization.LocalizeTree(uiElementsRoot, "sdk.uxml.prop.");
            rootElement.Add(uiElementsRoot);

            BasisPropValidator = new BasisPropValidator(BasisProp, rootElement);

            // Documentation button
            Button docButton = BasisSDKCommonInspector.DocumentationButton(rootElement, BasisEditorLocalization.Get("sdk.prop.documentation.button"));
            docButton.clicked += delegate
            {
                if (EditorUtility.DisplayDialog(
                        BasisEditorLocalization.Get("sdk.common.dialog.openDocumentation.title"),
                        BasisEditorLocalization.Get("sdk.common.dialog.openDocumentation.body"),
                        BasisEditorLocalization.Get("sdk.common.dialog.yes"),
                        BasisEditorLocalization.Get("sdk.common.dialog.no")))
                {
                    Application.OpenURL(BasisSDKConstants.PropDocumentationURL);
                }
            };
            rootElement.Add(docButton);

            // Name and description fields
            TextField PropNameField = uiElementsRoot.Q<TextField>(BasisSDKConstants.PropName);
            TextField PropDescriptionField = uiElementsRoot.Q<TextField>(BasisSDKConstants.PropDescription);

            PropNameField.value = BasisProp.BasisBundleDescription.AssetBundleName;
            PropDescriptionField.value = BasisProp.BasisBundleDescription.AssetBundleDescription;

            PropNameField.RegisterCallback<ChangeEvent<string>>(PropNameChanged);
            PropDescriptionField.RegisterCallback<ChangeEvent<string>>(PropDescriptionChanged);

            // Icon field, plus the capture buttons that fill it in. Bound to the serialized
            // property rather than written by hand so both routes land on the undo stack.
            ObjectField PropIconField = uiElementsRoot.Q<ObjectField>(BasisSDKConstants.PropIcon);
            PropIconField.objectType = typeof(Texture2D);
            PropIconField.allowSceneObjects = true;
            BasisSDKCommonInspector.CreateIconTools(
                PropIconField,
                serializedObject,
                BasisProp,
                BasisEditorLocalization.Get("sdk.prop.icon.generate"),
                BasisEditorLocalization.Get("sdk.prop.icon.generate.tooltip"),
                () => BasisIconCapture.CaptureGameObject(BasisProp.gameObject, BasisIconCapture.PropYaw, BasisIconCapture.PropPitch));
            BasisSDKCommonInspector.CreateAuthorshipFoldout(BasisSDKCommonInspector.ResolveDescriptionContainer(uiElementsRoot), serializedObject);

            // Parented into the UXML blocks so they pick up that styling rather than trailing off
            // the end of the inspector: what the prop is goes under Settings, how it is published
            // goes in the build blocks above the build button, each its own collapsible section.
            VisualElement settingsContainer = BasisSDKCommonInspector.ResolveSettingsContainer(uiElementsRoot);
            BasisSDKCommonInspector.CreatePropSpawnFoldout(settingsContainer, BasisProp);

            BasisSDKCommonInspector.CreateBuildTargetOptions(BasisSDKCommonInspector.ResolveBuildTargetsContainer(uiElementsRoot));
            BasisSDKCommonInspector.CreateBuildOptionsDropdown(BasisSDKCommonInspector.ResolveBuildContainer(uiElementsRoot), serializedObject);

            BasisSDKCommonInspector.CreateContentTagsFoldout(BasisSDKCommonInspector.ResolveContentTagsContainer(uiElementsRoot), BasisProp);
            BasisSDKCommonInspector.CreateContentGroupIdFoldout(BasisSDKCommonInspector.ResolveContentTagsContainer(uiElementsRoot), BasisProp);

            BasisAssetBundleObject assetBundleObject = AssetDatabase.LoadAssetAtPath<BasisAssetBundleObject>(BasisAssetBundleObject.AssetBundleObject);
            Button BuildButton = BasisHelpersGizmo.Button(uiElementsRoot, BasisSDKConstants.BuildButton);
            BasisSDKCommonInspector.StyleBuildButton(BuildButton);
            BasisSDKCommonInspector.CreateStatsButton(BuildButton, BasisProp);
            BuildButton.clicked += () => Build(BuildButton, assetBundleObject.selectedTargets, BasisProp.BasisBundleDescription.AssetBundleIcon);
        }
        else
        {
            Debug.LogError("VisualTree is null. Make sure the UXML file is assigned correctly.");
        }

            // Surface what the load-time pass will strip or rewrite, while the author can
            // still do something about it — enforcement itself is runtime-only.
            rootElement.Add(BasisContentPolicePreflight.CreateSection(
                BasisProp != null ? BasisProp.gameObject : null,
                BundledContentHolder.Selector.Prop));
        return rootElement;
    }

    private void PropNameChanged(ChangeEvent<string> evt)
    {
        BasisProp.BasisBundleDescription.AssetBundleName = evt.newValue;
        EditorUtility.SetDirty(BasisProp);
    }

    private void PropDescriptionChanged(ChangeEvent<string> evt)
    {
        BasisProp.BasisBundleDescription.AssetBundleDescription = evt.newValue;
        EditorUtility.SetDirty(BasisProp);
    }

    private async void Build(Button buildButton, List<BuildTarget> targets, Texture2D Image)
    {
        if (targets == null || targets.Count == 0)
        {
            Debug.LogError("No build targets selected.");
            return;
        }

        if (BasisPropValidator.ValidateProp(out List<BasisValidationIssue> errors, out List<BasisValidationIssue> suggestions, out List<string> passes))
        {
            if (Image == null)
            {
                Image = AssetPreview.GetAssetPreview(BasisProp.gameObject);
            }
            string ImageBytes = null;
            if (Image != null)
            {
                ImageBytes = BasisTextureCompression.ToPngBytes(Image);
            }
            Debug.Log($"Building Prop Bundles for: {string.Join(", ", targets.ConvertAll(t => BasisSDKConstants.targetDisplayNames[t]))}");
            (bool success, string message) = await BasisBundleBuild.GameObjectBundleBuild(ImageBytes, BasisProp, targets, BasisProp.UseCustomPassword, BasisProp.UserSelectedPassword);
            EditorUtility.ClearProgressBar();
            ClearResultLabel();

            resultLabel = new Label
            {
                style = { fontSize = 14 }
            };

            if (success)
            {
                resultLabel.text = BasisEditorLocalization.Get("sdk.common.build.success");
                resultLabel.style.backgroundColor = Color.green;
                resultLabel.style.color = Color.black;
            }
            else
            {
                resultLabel.text = BasisEditorLocalization.Get("sdk.common.build.failed", message);
                resultLabel.style.backgroundColor = Color.red;
                resultLabel.style.color = Color.black;
            }

            uiElementsRoot.Add(resultLabel);
        }
        else
        {
            if (!EditorUtility.DisplayDialog(
                    BasisEditorLocalization.Get("sdk.prop.buildError.title"),
                    BasisEditorLocalization.Get("sdk.prop.buildError.body", string.Join("\n", errors.ConvertAll(e => e.Message))),
                    BasisEditorLocalization.Get("sdk.common.dialog.ok"),
                    BasisEditorLocalization.Get("sdk.common.dialog.openDocumentation")))
            {
                Application.OpenURL(BasisSDKConstants.PropDocumentationURL);
            }
        }
    }

    private void ClearResultLabel()
    {
        if (resultLabel != null)
        {
            uiElementsRoot.Remove(resultLabel);
            resultLabel = null;
        }
    }

}
