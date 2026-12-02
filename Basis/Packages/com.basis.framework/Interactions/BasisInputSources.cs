using System;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.TransformBinders.BoneControl;
namespace Basis.Scripts.BasisSdk.Interactions
{
    [Serializable]
    public struct BasisInputSources
    {
        public BasisInputWrapper desktopCenterEye, leftHand, rightHand;

        private BasisInputWrapper[] primary; // scratch array to avoid alloc on ToArray
        public BasisInputWrapper[] extras;

        public BasisInputSources(uint extrasCount)
        {
            desktopCenterEye = default;
            leftHand = default;
            rightHand = default;
            extras = new BasisInputWrapper[extrasCount];
            primary = new BasisInputWrapper[3];
        }

        private static bool IsInfluencing(BasisInteractInputState state)
        {
            return state == BasisInteractInputState.Hovering || state == BasisInteractInputState.Interacting;
        }

        public readonly bool AnyInfluencing(bool skipExtras = true)
        {
            bool influencing = IsInfluencing(desktopCenterEye.GetState()) ||
                            IsInfluencing(leftHand.GetState()) ||
                            IsInfluencing(rightHand.GetState());
            if (!skipExtras && !influencing && extras != null)
            {
                for (int i = 0; i < extras.Length; i++)
                {
                    if (IsInfluencing(extras[i].GetState()))
                    {
                        influencing = true;
                        break;
                    }
                }
            }
            return influencing;
        }

        public readonly bool AnyInteracting(bool skipExtras = true)
        {
            bool interacting = desktopCenterEye.GetState() == BasisInteractInputState.Interacting ||
                            leftHand.GetState() == BasisInteractInputState.Interacting ||
                            rightHand.GetState() == BasisInteractInputState.Interacting;
            if (!skipExtras && !interacting && extras != null)
            {
                for (int i = 0; i < extras.Length; i++)
                {
                    if (extras[i].GetState() == BasisInteractInputState.Interacting)
                    {
                        interacting = true;
                        break;
                    }
                }
            }
            return interacting;
        }

        public readonly void ForEachWithState(Action<BasisInput> func, BasisInteractInputState state, bool skipExtras = true)
        {
            if (desktopCenterEye.GetState() == state)
                func(desktopCenterEye.Source);

            if (leftHand.GetState() == state)
                func(leftHand.Source);

            if (rightHand.GetState() == state)
                func(rightHand.Source);

            if (!skipExtras && extras != null)
            {
                for (int i = 0; i < extras.Length; i++)
                {
                    if (extras[i].GetState() == state)
                        func(extras[i].Source);
                }
            }

        }

        public readonly BasisInputWrapper? FindExcludeExtras(BasisInput input)
        {
            if (input == null)
                return null;
            // done this way to avoid the array GC alloc
            var inUDI = input.UniqueDeviceIdentifier;
            if (desktopCenterEye.GetState() != BasisInteractInputState.NotAdded && desktopCenterEye.Source.UniqueDeviceIdentifier == inUDI)
            {
                return desktopCenterEye;
            }
            else if (leftHand.GetState() != BasisInteractInputState.NotAdded && leftHand.Source.UniqueDeviceIdentifier == inUDI)
            {
                return leftHand;
            }
            else if (rightHand.GetState() != BasisInteractInputState.NotAdded && rightHand.Source.UniqueDeviceIdentifier == inUDI)
            {
                return rightHand;
            }

            return null;
        }


        public readonly bool IsInputAdded(BasisInput input, bool skipExtras = true)
        {
            if (input == null)
            {
             //   BasisDebug.Log("IsInputAdded failed: input was null");
                return false;
            }

            string inUDI = input.UniqueDeviceIdentifier;

            // Left hand
            if (leftHand.GetState() != BasisInteractInputState.NotAdded &&
                leftHand.Source.UniqueDeviceIdentifier == inUDI)
            {
               // BasisDebug.Log("IsInputAdded: matched left hand");
                return true;
            }

            // Right hand
            if (rightHand.GetState() != BasisInteractInputState.NotAdded &&
                rightHand.Source.UniqueDeviceIdentifier == inUDI)
            {
              //  BasisDebug.Log("IsInputAdded: matched right hand");
                return true;
            }

            // Desktop center eye
            if (desktopCenterEye.GetState() != BasisInteractInputState.NotAdded &&
                desktopCenterEye.Source.UniqueDeviceIdentifier == inUDI)
            {
              //  BasisDebug.Log("IsInputAdded: matched desktop center eye");
                return true;
            }

            // Extras
            if (!skipExtras && extras != null)
            {
                foreach (var x in extras)
                {
                    if (x.GetState() != BasisInteractInputState.NotAdded &&
                        x.Source.UniqueDeviceIdentifier == inUDI)
                    {
                     //   BasisDebug.Log($"IsInputAdded: matched extra input '{x.Source.UniqueDeviceIdentifier}'");
                        return true;
                    }
                }
            }

            // BasisDebug.Log($"IsInputAdded failed: no match for UDI '{inUDI}'");
            return false;
        }

        public readonly BasisInputWrapper[] ToArray()
        {
            BasisInputWrapper[] scratch = primary ?? new BasisInputWrapper[3];
            scratch[0] = desktopCenterEye;
            scratch[1] = leftHand;
            scratch[2] = rightHand;

            if (extras != null && extras.Length != 0)
            {
                BasisInputWrapper[] all = new BasisInputWrapper[3 + extras.Length];
                all[0] = desktopCenterEye;
                all[1] = leftHand;
                all[2] = rightHand;
                Array.Copy(extras, 0, all, 3, extras.Length);
                return all;
            }
            return scratch;
        }

        public static bool IsInteractionRole(BasisBoneTrackedRole role)
        {
            return role == BasisBoneTrackedRole.CenterEye
                || role == BasisBoneTrackedRole.LeftHand
                || role == BasisBoneTrackedRole.RightHand;
        }

        public bool SetInputByRole(BasisInput input, BasisInteractInputState state)
        {
            var created = BasisInputWrapper.TryNewTracking(input, state, out BasisInputWrapper wrapper);
            if (!created)
            {
              //this is totally ok.  BasisDebug.LogError("Unable to Create [TryNewTracking]", BasisDebug.LogTag.Device);
                return false;
            }

            switch (wrapper.Role)
            {
                case BasisBoneTrackedRole.CenterEye:
                    desktopCenterEye = wrapper;
                    return true;
                case BasisBoneTrackedRole.LeftHand:
                    leftHand = wrapper;
                    return true;
                case BasisBoneTrackedRole.RightHand:
                    rightHand = wrapper;
                    return true;
                default:
                    return false;
            }
        }
        public readonly bool TryGetByRole(BasisBoneTrackedRole role, out BasisInputWrapper input)
        {
            input = default;
            switch (role)
            {
                case BasisBoneTrackedRole.CenterEye:
                    input = desktopCenterEye;
                    return true;
                case BasisBoneTrackedRole.LeftHand:
                    input = leftHand;
                    return true;
                case BasisBoneTrackedRole.RightHand:
                    input = rightHand;
                    return true;
                default:
                    BasisDebug.Log("Unable to Try Get Role, will attempt again on calibration", BasisDebug.LogTag.Device);
                    return false;
            }
        }

        public bool ChangeStateByRole(BasisBoneTrackedRole role, BasisInteractInputState newState)
        {
            switch (role)
            {
                case BasisBoneTrackedRole.CenterEye:
                    return desktopCenterEye.TrySetState(newState);
                case BasisBoneTrackedRole.LeftHand:
                    return leftHand.TrySetState(newState);
                case BasisBoneTrackedRole.RightHand:
                    return rightHand.TrySetState(newState);
                default:
                    return false;
            }
        }

        public bool RemoveByRole(BasisBoneTrackedRole role)
        {
            switch (role)
            {
                case BasisBoneTrackedRole.CenterEye:
                    desktopCenterEye = default;
                    return true;
                case BasisBoneTrackedRole.LeftHand:
                    leftHand = default;
                    return true;
                case BasisBoneTrackedRole.RightHand:
                    rightHand = default;
                    return true;
                default:
                    return false;
            }
        }
    }
}
