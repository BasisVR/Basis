using Basis.Scripts.Device_Management.Devices;
using UnityEngine;
namespace Basis.Scripts.BasisSdk.Interactions
{
    [Tooltip("Both of the above are relative to object transforms, objects with larger colliders may have issues")]
    [System.Serializable]
    public struct BasisInteractInput
    {
        [HideInInspector]
        [field: System.NonSerialized]
        [SerializeReference]
        public BasisInput input;
        [SerializeReference]
        public BasisInteractableObject lastTarget;
        [SerializeField]
        public bool HasvalidRay;
        [System.NonSerialized]
        public bool wasGripDown;
        [System.NonSerialized]
        public bool wasTriggerDown;
        [System.NonSerialized]
        public bool suppressGrabUntilRelease;
        [System.NonSerialized]
        public bool gripSpent;
        [System.NonSerialized]
        public BasisTargetFocus focus;
        [System.NonSerialized]
        public BasisInteractPointer pointer;
        [System.NonSerialized]
        public BasisInteractReach targetReach;
        [System.NonSerialized]
        public Vector3 targetPoint;
        [System.NonSerialized]
        public bool wasSqueezing;
        [System.NonSerialized]
        public float squeezeTime;
        [System.NonSerialized]
        public float gripPressTime;
        [System.NonSerialized]
        public float triggerPressTime;
        [System.NonSerialized]
        public bool pressSpent;

        public bool IsInput(BasisInput IsInputInput)
        {
            return input.UniqueDeviceIdentifier == IsInputInput.UniqueDeviceIdentifier;
        }
    }
}
