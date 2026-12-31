using System.Runtime.InteropServices;
using Unity.Mathematics;
using UnityEngine;

namespace Basis.Scripts.UI.NamePlate
{
    /// <summary>What a plate is to show. Written when it changes; how it gets there is <see cref="BasisNamePlateMotion"/>'s.</summary>
    public struct BasisNamePlateState
    {
        public double TalkTime;
        /// <summary>Linear, and in w how much of it the ring shows while nothing is said.</summary>
        public float4 RestTint;
        public float3 TalkTint;
        public float NameHalfWidth;
        public float VoiceLevel;
        /// <summary>0 to 1, or less than 0 with nothing loading.</summary>
        public float Progress;
        /// <summary>A plate that was not on screen under this number starts out in its state.</summary>
        public int Showing;
        public byte PointedAt;
        /// <summary>Has a chat bubble, so it stays in view as far as somebody talking does.</summary>
        public byte Chatting;
    }

    /// <summary>The plate as the shader reads it. Column by column the same as Look in BasisNamePlatePanel.shader.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct BasisNamePlateLook
    {
        public float4 Tint;
        public float4 Name;
        public float4 Extra;
    }

    /// <summary>Where a plate is on the way to its state.</summary>
    public struct BasisNamePlateMotion
    {
        private const float HoldLit = 0.4f, FadeLit = 0.3f;
        private const float RatePart = 13f, RateLit = 28f, RateLevelUp = 30f, RateLevelDown = 11f;
        /// <summary>Levels arrive over 60 dB, and speech keeps to the upper part of them.</summary>
        private const float QuietLevel = 0.38f, LoudLevel = 0.82f;

        private int showing;
        private float pointedAt, lit, level;
        private float4 tint;

        /// <summary>How long after the last word the plate still moves.</summary>
        public const float TalkTail = HoldLit + FadeLit + 0.6f;

        public void Advance(in BasisNamePlateState state, double now, float deltaTime, bool reducedMotion, ref BasisNamePlateLook look)
        {
            bool jump = showing != state.Showing;
            showing = state.Showing;

            float quiet = (float)math.min(now - state.TalkTime, 1000.0);
            float litTarget = 1f - math.saturate((quiet - HoldLit) / FadeLit);
            float levelTarget = quiet < HoldLit ? math.saturate((state.VoiceLevel - QuietLevel) / (LoudLevel - QuietLevel)) : 0f;

            pointedAt = Toward(pointedAt, state.PointedAt != 0, jump ? 1f : Share(RatePart, deltaTime));
            lit = math.lerp(lit, litTarget, jump ? 1f : Share(RateLit, deltaTime));
            level = math.lerp(level, levelTarget, jump ? 1f : Share(levelTarget > level ? RateLevelUp : RateLevelDown, deltaTime));
            float4 tintTarget = math.lerp(state.RestTint, new float4(state.TalkTint, 1f), lit);
            tint = math.lerp(tint, tintTarget, jump ? 1f : Share(RateLit, deltaTime));

            look.Tint = tint;
            look.Name = new float4(state.NameHalfWidth, level, state.Progress < 0f ? 0f : 1f + math.saturate(state.Progress), lit);
            look.Extra = new float4(pointedAt, 0f, 0f, 0f);
        }

        private static float Share(float rate, float deltaTime) => 1f - math.exp(-rate * deltaTime);

        private static float Toward(float value, bool on, float share)
        {
            float target = on ? 1f : 0f;
            value = math.lerp(value, target, share);
            return math.abs(value - target) < 0.004f ? target : value;
        }
    }

    /// <summary>The size of a plate, in plate units. BasisNamePlatePanel.shader has the same number.</summary>
    public static class BasisNamePlateLayout
    {
        public const float Padding = 3.7f;

        public static float HalfWidth(in BasisNamePlateState state) => state.NameHalfWidth + Padding;
    }

    /// <summary>A plate drawn by its own renderer: the player's own, one on a camera, or any of them where the shared mesh cannot be used.</summary>
    internal sealed class BasisNamePlateSingle
    {
        private static readonly int LookAId = Shader.PropertyToID("_PlateLookA"), LookBId = Shader.PropertyToID("_PlateLookB"),
            LookCId = Shader.PropertyToID("_PlateLookC"), OpacityId = Shader.PropertyToID("_PlateOpacity"),
            PullId = Shader.PropertyToID("_PlatePull");

        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private BasisNamePlateMotion motion;
        private BasisNamePlateLook look;

        public BasisNamePlateState State = new BasisNamePlateState
        {
            TalkTime = double.NegativeInfinity,
            Progress = -1f,
            Showing = 1,
        };

        public void Present(MeshRenderer renderer, double now, float deltaTime, float opacity, float depthPull)
        {
            motion.Advance(State, now, deltaTime, BasisUI.Styling.UiLook.ReducedMotion, ref look);
            block.SetVector(LookAId, look.Tint);
            block.SetVector(LookBId, look.Name);
            block.SetVector(LookCId, look.Extra);
            block.SetFloat(OpacityId, opacity);
            block.SetFloat(PullId, depthPull);
            renderer.SetPropertyBlock(block);
        }

        public static void SetBubble(MaterialPropertyBlock block, Vector2 halfSize, float radius, bool typing)
        {
            block.SetVector(LookBId, new Vector4(halfSize.x, halfSize.y, Mathf.Min(radius, Mathf.Min(halfSize.x, halfSize.y)), typing ? 1f : 0f));
        }

        /// <summary>Lettering in the air: no shadows, no probes, no motion vectors.</summary>
        public static void QuietRenderer(MeshRenderer renderer)
        {
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }

        public static void SetOpacity(MaterialPropertyBlock block, float opacity) => block.SetFloat(OpacityId, opacity);
    }
}
