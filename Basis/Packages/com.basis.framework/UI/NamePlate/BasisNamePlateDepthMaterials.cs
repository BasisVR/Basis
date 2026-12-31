using Unity.Scripting.LifecycleManagement;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Basis.Scripts.UI.NamePlate
{
    /// <summary>The nameplate shaders for things with a renderer of their own, which the shared mesh does not draw.</summary>
    [AutoStaticsCleanup]
    public static partial class BasisNamePlateDepthMaterials
    {
        public const string ObjectKeyword = "BASIS_NAMEPLATE_OBJECT";
        public const string GpuKeyword = "BASIS_NAMEPLATE_GPU";
        public const string PanelShaderName = "Basis/NamePlate/Panel";
        public const string TextShaderName = "Basis/NamePlate/Text";
        public static float PullUnits = 50f;
        private static readonly int DepthPullId = Shader.PropertyToID("_BasisNamePlateDepthPull");
        private static float appliedPull = float.NaN;
        // By atlas, as TMP destroys and remakes the materials it has for fallback fonts.
        private static readonly Dictionary<Texture, Material> texts = new();
        private static Material panel;
        private static Shader textShader;

        /// <summary>One for every capsule and bubble; what sets them apart is in their property blocks.</summary>
        public static Material Panel => panel;

        public static void UpdateDepthPull(float plateWorldScale)
        {
            float pull = PullUnits * plateWorldScale;
            if (pull == appliedPull) return;
            appliedPull = pull;
            Shader.SetGlobalFloat(DepthPullId, pull);
        }

        public static void Prepare(Shader panelShader)
        {
            if (panel != null || panelShader == null) return;
            panel = CreatePanel(panelShader, ObjectKeyword);
        }

        public static Material CreatePanel(Shader shader, string keyword)
        {
            Material material = new Material(shader) { name = "NamePlatePanel (runtime)" };
            material.DisableKeyword(keyword == ObjectKeyword ? GpuKeyword : ObjectKeyword);
            material.EnableKeyword(keyword);
            return material;
        }

        public static Material Text(Material source)
        {
            if (source == null || IsDepthMaterial(source)) return source;
            if (texts.TryGetValue(source.mainTexture, out Material existing) && existing != null) return existing;
            if (textShader == null) textShader = Shader.Find(TextShaderName);
            if (textShader == null) return source;
            Material created = CreateText(textShader, source);
            texts[source.mainTexture] = created;
            return created;
        }

        public static void Apply(TMP_Text text)
        {
            if (text == null) return;
            Material current = text.fontSharedMaterial;
            Material depth = Text(current);
            if (depth != current) text.fontSharedMaterial = depth;
        }

        public static bool IsDepthMaterial(Material material) => material != null && material.IsKeywordEnabled(ObjectKeyword);

        public static Material CreateText(Shader shader, Material source)
        {
            Material material = new Material(source) { name = source.name + " (Plate Depth)" };
            material.shader = shader;
            material.EnableKeyword(ObjectKeyword);
            return material;
        }

        public static void Dispose()
        {
            foreach (Material material in texts.Values)
            {
                if (material != null) Object.Destroy(material);
            }
            texts.Clear();
            if (panel != null) Object.Destroy(panel);
            panel = null;
            appliedPull = float.NaN;
        }
    }
}
