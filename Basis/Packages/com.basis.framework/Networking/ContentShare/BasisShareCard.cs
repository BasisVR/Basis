using Unity.Scripting.LifecycleManagement;
using Basis.BasisUI;
using Basis.BasisUI.Styling;
using Basis.Scripts.Audio;
using Basis.Scripts.Drivers;
using Basis.Scripts.Settings;
using Basis.Scripts.UI;
using System;
using System.Collections.Generic;
using UnityEngine;
using Motion = BasisShareCardMotion;

/// <summary>
/// The card of a share: how it looks, and how it appears, waits and leaves. Which way it does that is
/// drawn from the id of the share, so everyone sees the same without anything being sent.
/// </summary>
[AutoStaticsCleanup]
public partial class BasisShareCard : MonoBehaviour
{
    public Transform Mount, Model;
    public MeshRenderer Face, Writing, Bits, Bubble;
    public AudioSource Voice;
    [Tooltip("The card borrows the moving background of the menu from this.")]
    public Material MenuLook;
    public Material Letters, Sheet;
    public Font Font;
    [Tooltip("In the order of BasisShareCardMotion.Set.")]
    public Mesh[] Shapes;
    [Tooltip("In the order of BasisShareCardMotion.Spawn.")]
    public AudioClip[] SpawnSounds;
    [Tooltip("In the order of BasisShareCardMotion.Despawn.")]
    public AudioClip[] DespawnSounds;

    public static float LookDistance = 4f, LookAngle = 9f, SteepestPitch = 32f, Pitched = 0.6f, VoiceVolume = 0.5f;
    private const float LongestStep = 1f / 30f, LettersSeconds = 0.41f, PictureSeconds = 0.3f, SoundGap = 0.08f;
    private static readonly int openId = Shader.PropertyToID("_Open"), popId = Shader.PropertyToID("_Pop"), shownId = Shader.PropertyToID("_Shown"), moveId = Shader.PropertyToID("_Move"), fromId = Shader.PropertyToID("_From"), ringId = Shader.PropertyToID("_Ring"), liftId = Shader.PropertyToID("_Lift"), bubbleId = Shader.PropertyToID("_Bubble"), tintId = Shader.PropertyToID("_Tint"), focusId = Shader.PropertyToID("_Focus"), clockId = Shader.PropertyToID("_Clock"), pictureId = Shader.PropertyToID("_Picture"), cropId = Shader.PropertyToID("_Crop"), picturedId = Shader.PropertyToID("_Pictured");
    private static readonly List<BasisShareCard> cards = new();
    private static float lastSound = float.NegativeInfinity;

    private Material face;
    private MaterialPropertyBlock block;
    private MeshFilter thrown;
    private Motion.Set shapes = (Motion.Set)(-1);
    private Motion.Spawn spawn;
    private Motion.Despawn despawn;
    private Vector4 lastOpen, lastPop;
    private int share;
    private float seed, age, left = -1f, leaves, focus, lastFocus = -1f, written, pictured, lastPictured = -1f;
    private bool started, hasPicture, lettersPlain;
    private Action arrived, gone;

    /// <summary>Set while someone points at the card.</summary>
    [NonSerialized] public bool Pointed;
    public bool Leaving => left >= 0f;
    public bool Arrived => age >= Motion.SpawnSeconds * 0.5f;

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        face = new Material(Face.sharedMaterial);
        Face.sharedMaterial = face;
        ApplyMenuLook();
        writing = new Mesh { name = "Share Card Writing" };
        if (Writing.TryGetComponent(out MeshFilter letters)) letters.sharedMesh = writing;
        Bits.TryGetComponent(out thrown);
        Hide();
    }

    private void OnEnable()
    {
        cards.Add(this);
        BasisSettingsSystem.OnSettingsFinishedChanges += ApplyMenuLook;
        BasisLocalization.OnLanguageChanged += Describe;
    }

    private void OnDisable()
    {
        cards.Remove(this);
        BasisSettingsSystem.OnSettingsFinishedChanges -= ApplyMenuLook;
        BasisLocalization.OnLanguageChanged -= Describe;
    }

    private void OnDestroy()
    {
        Destroy(face);
        Destroy(writing);
        ForgetPicture();
    }

    private void ApplyMenuLook() => BasisUIBackgroundCustomization.CopyLook(MenuLook, face);

    private void Hide()
    {
        Model.localScale = Vector3.one * 1e-4f;
        Face.enabled = Writing.enabled = Bits.enabled = Bubble.enabled = false;
    }

    /// <summary>Begins to appear, in the way the id of the share picks, and calls back once it can be used.</summary>
    public void Appear(string id, Action usable)
    {
        arrived = usable;
        share = Motion.ShareOf(id);
        spawn = UiLook.ReducedMotion ? Motion.Spawn.Stretch : Motion.SpawnOf(share);
        despawn = UiLook.ReducedMotion ? Motion.Despawn.Shrink : Motion.DespawnOf(share);
        seed = (share & 1023) / 1024f * 7f;
        age = 0f;
        started = true;
        Sing(SpawnSounds[(int)spawn]);
    }

    /// <summary>Begins to leave, and calls back once nothing of it is left to see or to hear.</summary>
    public void Leave(Action done)
    {
        if (Leaving) return;
        gone = done;
        left = 0f;
        leaves = Motion.DespawnSeconds;
        if (Sing(DespawnSounds[(int)despawn])) leaves = Mathf.Max(leaves, DespawnSounds[(int)despawn].length);
    }

    // When many come or go at once, as on joining a server, only the first is heard.
    private bool Sing(AudioClip clip)
    {
        if (clip == null || Time.unscaledTime - lastSound < SoundGap) return false;
        lastSound = Time.unscaledTime;
        if (Voice.outputAudioMixerGroup == null) Voice.outputAudioMixerGroup = BasisUISounds.MenuGroup();
        Voice.pitch = UnityEngine.Random.Range(0.96f, 1.04f);
        Voice.volume = Voice.outputAudioMixerGroup != null ? VoiceVolume : VoiceVolume * SMModuleAudio.ActiveMenusVolume;
        Voice.PlayOneShot(clip);
        return true;
    }

    internal static void Simulate(float deltaTime)
    {
        if (cards.Count == 0) return;
        bool seen = BasisLocalCameraDriver.HasInstance;
        Vector3 eye = BasisLocalCameraDriver.Position, gaze = seen ? BasisLocalCameraDriver.Forward() : Vector3.forward;
        for (int i = cards.Count - 1; i >= 0; i--)
        {
            BasisShareCard card = cards[i];
            if (card == null)
            {
                cards.RemoveAt(i);
                continue;
            }
            try
            {
                card.Step(deltaTime, seen, eye, gaze);
            }
            catch (Exception ex)
            {
                BasisDebug.LogError($"Share card could not be shown: {ex}", BasisDebug.LogTag.Networking);
                card.enabled = false;
                if (card.Leaving) card.gone?.Invoke();
            }
        }
    }

    private void Step(float deltaTime, bool seen, Vector3 eye, Vector3 gaze)
    {
        if (!started) return;
        bool comes = age < Motion.SpawnSeconds;
        age += comes ? Mathf.Min(deltaTime, LongestStep) : deltaTime;
        written += deltaTime;
        if (arrived != null && Arrived)
        {
            if (!Leaving) arrived();
            arrived = null;
        }
        if (Leaving)
        {
            left += deltaTime;
            if (left >= leaves)
            {
                started = false;
                gone?.Invoke();
                return;
            }
        }
        else if (!comes && !Face.isVisible) return;

        if (seen) TurnTo(eye, gaze, deltaTime);
        if (hasPicture) pictured = Mathf.Min(pictured + deltaTime / PictureSeconds, 1f);
        Show(PoseNow());
    }

    private void TurnTo(Vector3 eye, Vector3 gaze, float deltaTime)
    {
        Vector3 to = Mount.position - eye;
        float flat = new Vector2(to.x, to.z).magnitude;
        if (flat > 0.05f) Mount.rotation = Quaternion.Euler(Mathf.Clamp(-Mathf.Atan2(to.y, flat) * Mathf.Rad2Deg * Pitched, -SteepestPitch, SteepestPitch), Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, 0f);
        bool looked = Pointed || to.sqrMagnitude < LookDistance * LookDistance && Vector3.Angle(gaze, to) < LookAngle;
        focus = Mathf.Lerp(focus, looked && !Leaving ? 1f : 0f, 1f - Mathf.Exp(-7f * deltaTime));
        if (focus < 0.002f) focus = 0f;
    }

    private Motion.Pose PoseNow()
    {
        Motion.Pose waits = UiLook.ReducedMotion ? Motion.Pose.Rest : Motion.Rotate(share, age, seed, focus);
        if (Leaving)
        {
            if (left >= Motion.DespawnSeconds) return new Motion.Pose();
            return Motion.Over(Motion.Leave(despawn, left), waits, 1f - Mathf.Clamp01(left / 0.15f));
        }
        if (age < Motion.SpawnSeconds) return Motion.Over(Motion.Appear(spawn, age), waits, Mathf.SmoothStep(0f, 1f, (age - 0.6f) / 0.6f));
        return waits;
    }

    private void Show(in Motion.Pose p)
    {
        Model.SetLocalPositionAndRotation(p.At, Quaternion.Euler(p.Turn));
        Model.localScale = Vector3.Max(p.Size, Vector3.one * 1e-4f);
        bool visible = p.Size.x > 1e-3f && p.Size.y > 1e-3f;
        float shown = Mathf.Min(p.Letters, Mathf.Clamp01(written / LettersSeconds));
        Face.enabled = visible;
        Writing.enabled = visible && shown > 0f;
        ShowFace(p);
        ShowWriting(shown);
        ShowBits(p);
        ShowBubble(p);
    }

    private void ShowFace(in Motion.Pose p)
    {
        Vector4 open = new Vector4(p.Open.x, p.Open.y, p.Flash, p.Shine), pop = new Vector4(p.Window, p.Icon, 0f, 0f);
        if (open != lastOpen) face.SetVector(openId, lastOpen = open);
        if (pop != lastPop) face.SetVector(popId, lastPop = pop);
        if (focus != lastFocus) face.SetFloat(focusId, lastFocus = focus);
        if (pictured != lastPictured) face.SetFloat(picturedId, lastPictured = pictured);
    }

    private void ShowWriting(float shown)
    {
        bool plain = shown >= 1f;
        if (plain && lettersPlain || !Writing.enabled) return;
        lettersPlain = plain;
        block.Clear();
        block.SetFloat(shownId, shown);
        Writing.SetPropertyBlock(plain ? null : block);
    }

    private void ShowBits(in Motion.Pose p)
    {
        Bits.enabled = p.Move.z > 0f || p.Ring.w > 0f;
        if (!Bits.enabled) return;
        if (shapes != p.Shapes) thrown.sharedMesh = Shapes[(int)(shapes = p.Shapes)];
        block.Clear();
        block.SetColor(tintId, tint);
        block.SetFloat(clockId, age);
        block.SetVector(moveId, p.Move);
        block.SetVector(fromId, p.From);
        block.SetVector(ringId, p.Ring);
        block.SetVector(liftId, p.Lift);
        if (shapes == Motion.Set.Crumbs && hasPicture)
        {
            block.SetTexture(pictureId, face.GetTexture(pictureId));
            block.SetVector(cropId, face.GetVector(cropId));
            block.SetFloat(picturedId, pictured);
        }
        Bits.SetPropertyBlock(block);
    }

    private void ShowBubble(in Motion.Pose p)
    {
        Bubble.enabled = p.Bubble.x > 0f;
        if (!Bubble.enabled) return;
        block.Clear();
        block.SetColor(tintId, tint);
        block.SetFloat(clockId, age);
        block.SetVector(bubbleId, p.Bubble);
        Bubble.SetPropertyBlock(block);
    }
}
