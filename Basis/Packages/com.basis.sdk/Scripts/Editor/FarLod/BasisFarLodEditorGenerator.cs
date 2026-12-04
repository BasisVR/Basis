using System.Collections.Generic;
using Basis.Editor.Localization;
using Basis.Scripts.BasisSdk;
using UnityEditor;
using UnityEngine;

public static class BasisFarLodEditorGenerator
{
    public const string TposeControllerPath = "Packages/com.basis.sdk/Animator/Animated TPose.controller";

    public static RuntimeAnimatorController LoadTposeController()
    {
        RuntimeAnimatorController tpose = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(TposeControllerPath);
        if (tpose != null)
        {
            return tpose;
        }
        string[] guids = AssetDatabase.FindAssets("\"Animated TPose\" t:RuntimeAnimatorController");
        for (int i = 0; i < guids.Length; i++)
        {
            RuntimeAnimatorController candidate = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(AssetDatabase.GUIDToAssetPath(guids[i]));
            if (candidate != null)
            {
                return candidate;
            }
        }
        return null;
    }

    public static BasisFarLodGenerator.GenerationContext CreateContext()
    {
        return new BasisFarLodGenerator.GenerationContext
        {
            TposeController = LoadTposeController(),
            Progress = (label, progress) => EditorUtility.DisplayProgressBar(BasisEditorLocalization.Get("sdk.farLod.stage.title"), label, progress),
            Localize = BasisEditorLocalization.Get,
            Compress = (texture, format) =>
            {
                EditorUtility.CompressTexture(texture, format, TextureCompressionQuality.Normal);
                return true;
            },
            Unwrap = (mesh, packMargin) =>
            {
                UnwrapParam.SetDefaults(out UnwrapParam unwrapParam);
                unwrapParam.hardAngle = 180f;
                unwrapParam.angleError = 0.25f;
                unwrapParam.areaError = 0.35f;
                unwrapParam.packMargin = packMargin;
                Unwrapping.GenerateSecondaryUVSet(mesh, unwrapParam);
            },
        };
    }

    public static string GenerateBase64(BasisAvatar avatar)
    {
        try
        {
            return BasisFarLodGenerator.GenerateBase64(avatar, CreateContext());
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    public static BasisFarLodPayload Generate(BasisAvatar avatar)
    {
        try
        {
            return BasisFarLodGenerator.Generate(avatar, CreateContext());
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    public static Dictionary<HumanBodyBones, Quaternion> CaptureActualTposeLocals(Animator animator)
    {
        return BasisFarLodGenerator.CaptureActualTposeLocals(animator, LoadTposeController());
    }
}
