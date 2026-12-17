using Basis.BasisUI;
using Basis.Scripts.BasisSdk.Players;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.AddressableAssets;
namespace Basis.Scripts.Drivers
{
    [AutoStaticsCleanup]
    public static partial class BasisLocomotionStyles
    {
        public static readonly string[] Addresses = new string[] { BasisLocalAvatarDriver.Locomotion, "Locomotion.Feminine" };
        static RuntimeAnimatorController[] sLoaded = new RuntimeAnimatorController[2];
        public static RuntimeAnimatorController Load(bool feminine)
        {
            int index = feminine ? 1 : 0;
            if (sLoaded[index] == null)
            {
                sLoaded[index] = Addressables.LoadAssetAsync<RuntimeAnimatorController>(Addresses[index]).WaitForCompletion();
            }
            if (sLoaded[index] == null && feminine)
            {
                BasisDebug.LogError("Feminine locomotion failed to load, using the default.", BasisDebug.LogTag.Avatar);
                return Load(false);
            }
            return sLoaded[index];
        }
        public static bool IsStyleController(RuntimeAnimatorController controller)
        {
            if (controller == null)
            {
                return false;
            }
            for (int Index = 0; Index < sLoaded.Length; Index++)
            {
                if (ReferenceEquals(sLoaded[Index], controller))
                {
                    return true;
                }
            }
            return false;
        }
        public static void ApplyToLocalPlayer()
        {
            BasisLocalPlayer player = BasisLocalPlayer.Instance;
            if (player == null || player.BasisAvatar == null || player.BasisAvatar.Animator == null)
            {
                return;
            }
            RuntimeAnimatorController wanted = Load(BasisSettingsDefaults.FeminineLocomotion.RawValue);
            if (wanted == null)
            {
                return;
            }
            if (BasisLocalAvatarDriver.SavedruntimeAnimatorController != null)
            {
                if (IsStyleController(BasisLocalAvatarDriver.SavedruntimeAnimatorController) && !ReferenceEquals(BasisLocalAvatarDriver.SavedruntimeAnimatorController, wanted))
                {
                    BasisLocalAvatarDriver.SavedruntimeAnimatorController = wanted;
                    BasisLocomotionPoseSystem.NotifyStockControllerAssigned(wanted);
                    player.LocalRigDriver.LocomotionPose.OnRigBuilt();
                }
                return;
            }
            Animator animator = player.BasisAvatar.Animator;
            RuntimeAnimatorController current = animator.runtimeAnimatorController;
            if (ReferenceEquals(current, wanted) || !IsStyleController(current))
            {
                return;
            }
            animator.runtimeAnimatorController = wanted;
            BasisLocomotionPoseSystem.NotifyStockControllerAssigned(wanted);
            player.LocalRigDriver.LocomotionPose.OnRigBuilt();
            player.LocalAnimatorDriver.ResyncAfterControllerChange();
        }
    }
}
