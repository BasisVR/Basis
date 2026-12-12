using Unity.Scripting.LifecycleManagement;
using Basis.IK;
using Basis.Scripts.Common;
using Basis.Scripts.Drivers;
using Basis.Scripts.TransformBinders.BoneControl;
using UnityEngine;
using static Basis.Scripts.Avatar.BasisAvatarIKStageCalibration;
namespace Basis.Scripts.Debugging
{
    [AutoStaticsCleanup]
    public static partial class BasisHintOffsetGizmos
    {
        public static bool Show;
        private const int RoleCount = 5;
        private const float RawSphereSize = 0.06f;
        private const float BiasedSphereSize = 0.06f;
        private const float AxisLength = 0.06f;
        private const float LineWidth = 0.003f;
        private const float LabelScale = 0.02f;
        private static readonly Color RawColor = new Color(1f, 1f, 0f, 0.9f);
        private static readonly Color BiasedColor = new Color(0f, 1f, 1f, 0.9f);
        private static readonly Color OffsetLineColor = new Color(1f, 0.25f, 0.25f, 0.95f);
        private static readonly Color XAxisColor = new Color(1f, 0.2f, 0.2f, 0.9f);
        private static readonly Color YAxisColor = new Color(0.2f, 1f, 0.2f, 0.9f);
        private static readonly Color ZAxisColor = new Color(0.2f, 0.4f, 1f, 0.9f);
        [NoAutoStaticsCleanup] private static readonly BasisBoneTrackedRole[] Roles =
        {
            BasisBoneTrackedRole.Chest,
            BasisBoneTrackedRole.LeftLowerArm,
            BasisBoneTrackedRole.RightLowerArm,
            BasisBoneTrackedRole.LeftLowerLeg,
            BasisBoneTrackedRole.RightLowerLeg,
        };
        [NoAutoStaticsCleanup] private static readonly int[] rawSphere = NewIds();
        [NoAutoStaticsCleanup] private static readonly int[] biasedSphere = NewIds();
        [NoAutoStaticsCleanup] private static readonly int[] offsetLine = NewIds();
        [NoAutoStaticsCleanup] private static readonly int[] axisX = NewIds();
        [NoAutoStaticsCleanup] private static readonly int[] axisY = NewIds();
        [NoAutoStaticsCleanup] private static readonly int[] axisZ = NewIds();
        [NoAutoStaticsCleanup] private static readonly int[] labelGizmoIds = NewIds();
        [NoAutoStaticsCleanup] private static readonly bool[] slotVisible = new bool[RoleCount];
        private static bool createdGizmos, registered;
        public static void Tick(bool shouldShow, bool showLabels, Vector3 cameraPos)
        {
            EnsureMasterToggleHook();

            if (!shouldShow)
            {
                HideAll();
                return;
            }
            EnsureCreated();

            float labelScale = LabelScale * Mathf.Max(0.01f, BasisHeightDriver.ScaledToMatchValue);

            for (int i = 0; i < RoleCount; i++)
            {
                BasisLocalBoneControl control = ControlForSlot(i);
                if (control == null || !BasisHintBiasStore.TryGet(Roles[i], out Vector3 localOffset))
                {
                    SetSlotVisible(i, false);
                    DestroyLabel(i);
                    continue;
                }

                Vector3 rawPos = control.OutgoingWorldData.position;
                Quaternion rawRot = control.OutgoingWorldData.rotation;
                Vector3 biasedPos = rawPos + rawRot * localOffset;

                BasisGizmoManager.UpdateSphereGizmo(rawSphere[i], rawPos, Vector3.one * RawSphereSize);
                BasisGizmoManager.UpdateSphereGizmo(biasedSphere[i], biasedPos, Vector3.one * BiasedSphereSize);
                BasisGizmoManager.UpdateLineGizmo(offsetLine[i], rawPos, biasedPos);
                BasisGizmoManager.UpdateLineGizmo(axisX[i], rawPos, rawPos + rawRot * Vector3.right * AxisLength);
                BasisGizmoManager.UpdateLineGizmo(axisY[i], rawPos, rawPos + rawRot * Vector3.up * AxisLength);
                BasisGizmoManager.UpdateLineGizmo(axisZ[i], rawPos, rawPos + rawRot * Vector3.forward * AxisLength);
                SetSlotVisible(i, true);

                if (showLabels)
                {
                    string text = $"{Roles[i]}\n|offset|={localOffset.magnitude:F3}m";
                    Vector3 labelPos = rawPos + Vector3.up * (RawSphereSize * 2.5f);
                    if (labelGizmoIds[i] <= 0)
                    {
                        BasisGizmoManager.CreateTextGizmo($"HintLabel_{Roles[i]}", out labelGizmoIds[i], labelPos, text, Color.white);
                    }
                    Quaternion rot = BasisGizmoManager.BillboardRotation(labelPos, cameraPos);
                    BasisGizmoManager.UpdateTextGizmo(labelGizmoIds[i], labelPos, rot, labelScale, text, Color.white);
                    BasisGizmoManager.SetGizmoActive(labelGizmoIds[i], true);
                }
                else
                {
                    DestroyLabel(i);
                }
            }
        }
        public static void Shutdown()
        {
            if (!createdGizmos)
            {
                return;
            }
            for (int i = 0; i < RoleCount; i++)
            {
                BasisGizmoManager.DestroyGizmo(rawSphere[i]);
                BasisGizmoManager.DestroyGizmo(biasedSphere[i]);
                BasisGizmoManager.DestroyGizmo(offsetLine[i]);
                BasisGizmoManager.DestroyGizmo(axisX[i]);
                BasisGizmoManager.DestroyGizmo(axisY[i]);
                BasisGizmoManager.DestroyGizmo(axisZ[i]);
                DestroyLabel(i);
            }
            ResetState();
        }
        private static BasisLocalBoneControl ControlForSlot(int i)
        {
            switch (i)
            {
                case 0: return BasisLocalBoneDriver.ChestControl;
                case 1: return BasisLocalBoneDriver.LeftLowerArmControl;
                case 2: return BasisLocalBoneDriver.RightLowerArmControl;
                case 3: return BasisLocalBoneDriver.LeftLowerLegControl;
                case 4: return BasisLocalBoneDriver.RightLowerLegControl;
                default: return null;
            }
        }
        private static void EnsureCreated()
        {
            if (createdGizmos)
            {
                return;
            }
            for (int i = 0; i < RoleCount; i++)
            {
                string role = Roles[i].ToString();
                BasisGizmoManager.CreateSphereGizmo($"HintRaw_{role}", out rawSphere[i], Vector3.zero, RawSphereSize, RawColor);
                BasisGizmoManager.CreateSphereGizmo($"HintBiased_{role}", out biasedSphere[i], Vector3.zero, BiasedSphereSize, BiasedColor);
                BasisGizmoManager.CreateLineGizmo($"HintOffset_{role}", out offsetLine[i], Vector3.zero, Vector3.zero, LineWidth, OffsetLineColor);
                BasisGizmoManager.CreateLineGizmo($"HintAxisX_{role}", out axisX[i], Vector3.zero, Vector3.zero, LineWidth, XAxisColor);
                BasisGizmoManager.CreateLineGizmo($"HintAxisY_{role}", out axisY[i], Vector3.zero, Vector3.zero, LineWidth, YAxisColor);
                BasisGizmoManager.CreateLineGizmo($"HintAxisZ_{role}", out axisZ[i], Vector3.zero, Vector3.zero, LineWidth, ZAxisColor);
                BasisGizmoManager.SetGizmoActive(rawSphere[i], false);
                BasisGizmoManager.SetGizmoActive(biasedSphere[i], false);
                BasisGizmoManager.SetGizmoActive(offsetLine[i], false);
                BasisGizmoManager.SetGizmoActive(axisX[i], false);
                BasisGizmoManager.SetGizmoActive(axisY[i], false);
                BasisGizmoManager.SetGizmoActive(axisZ[i], false);
                slotVisible[i] = false;
            }
            createdGizmos = true;
        }
        private static void SetSlotVisible(int i, bool active)
        {
            if (!createdGizmos || slotVisible[i] == active)
            {
                return;
            }
            BasisGizmoManager.SetGizmoActive(rawSphere[i], active);
            BasisGizmoManager.SetGizmoActive(biasedSphere[i], active);
            BasisGizmoManager.SetGizmoActive(offsetLine[i], active);
            BasisGizmoManager.SetGizmoActive(axisX[i], active);
            BasisGizmoManager.SetGizmoActive(axisY[i], active);
            BasisGizmoManager.SetGizmoActive(axisZ[i], active);
            slotVisible[i] = active;
        }
        private static void HideAll()
        {
            if (!createdGizmos)
            {
                return;
            }
            for (int i = 0; i < RoleCount; i++)
            {
                SetSlotVisible(i, false);
                DestroyLabel(i);
            }
        }
        private static void DestroyLabel(int i)
        {
            if (labelGizmoIds[i] > 0)
            {
                BasisGizmoManager.DestroyGizmo(labelGizmoIds[i]);
                labelGizmoIds[i] = -1;
            }
        }
        private static void EnsureMasterToggleHook()
        {
            if (registered)
            {
                return;
            }
            BasisGizmoManager.OnUseGizmosChanged += OnMasterToggleChanged;
            registered = true;
        }
        private static void OnMasterToggleChanged(bool state)
        {
            if (!state)
            {
                ResetState();
            }
        }
        private static void ResetState()
        {
            for (int i = 0; i < RoleCount; i++)
            {
                rawSphere[i] = -1;
                biasedSphere[i] = -1;
                offsetLine[i] = -1;
                axisX[i] = -1;
                axisY[i] = -1;
                axisZ[i] = -1;
                labelGizmoIds[i] = -1;
                slotVisible[i] = false;
            }
            createdGizmos = false;
        }
        private static int[] NewIds()
        {
            int[] ids = new int[RoleCount];
            for (int i = 0; i < RoleCount; i++)
            {
                ids[i] = -1;
            }
            return ids;
        }
    }
}
