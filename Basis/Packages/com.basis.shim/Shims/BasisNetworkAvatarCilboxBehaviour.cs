using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Basis.Network.Core;
using Basis.Scripts.Networking.Behaviour;
using Basis.Scripts.Networking.NetworkedAvatar;
using Cilbox;
using UnityEngine;
using static BasisNetworkCommon;

namespace Basis.Shims
{
    /// <summary>
    /// Native avatar-channel host for a cilboxed script authored against
    /// <see cref="BasisNetworkAvatarBehaviour"/>. This remains a real avatar network
    /// behaviour so BasisNetworkPlayer assigns its MessageIndex and player mapping normally.
    /// </summary>
    public sealed class BasisNetworkAvatarCilboxBehaviour : BasisNetworkAvatarBehaviour
    {
        [SerializeField] private CilboxProxy target;
        [SerializeField] private bool useGenericNetworkBehaviourApi;

        public CilboxProxy Target => target;
        public bool UsesGenericNetworkBehaviourApi => useGenericNetworkBehaviourApi;

        public void Bind(CilboxProxy proxy, bool genericNetworkBehaviourApi = false)
        {
            BasisCilboxNetworkDispatch.Unregister(target, this);
            target = proxy;
            BasisCilboxNetworkDispatch.Register(target, this);
            useGenericNetworkBehaviourApi = genericNetworkBehaviourApi;
        }

        private void Awake()
        {
            BasisCilboxNetworkDispatch.Register(target, this);
        }

        private void Start()
        {
            if (!useGenericNetworkBehaviourApi)
            {
                return;
            }

            BasisNetworkPlayer.OnPlayerJoined += OnGenericPlayerJoined;
            BasisNetworkPlayer.OnPlayerLeft += OnGenericPlayerLeft;
        }

        private void OnDestroy()
        {
            BasisCilboxNetworkDispatch.Unregister(target, this);
            if (!useGenericNetworkBehaviourApi)
            {
                return;
            }

            BasisNetworkPlayer.OnPlayerJoined -= OnGenericPlayerJoined;
            BasisNetworkPlayer.OnPlayerLeft -= OnGenericPlayerLeft;
        }

        public override void OnNetworkReady(bool isLocallyOwned)
        {
            if (useGenericNetworkBehaviourApi)
            {
                BasisCilboxNetworkDispatch.Invoke(target, "OnNetworkReady");
            }
            else
            {
                BasisCilboxNetworkDispatch.InvokeBool(target, nameof(OnNetworkReady), isLocallyOwned);
            }
        }

        public override void OnNetworkTerminated(bool wasLocallyOwned)
        {
            if (!useGenericNetworkBehaviourApi)
            {
                BasisCilboxNetworkDispatch.InvokeBool(target, nameof(OnNetworkTerminated), wasLocallyOwned);
            }
        }

        public override void OnNetworkMessageReceived(ushort remoteUser, byte[] buffer, DeliveryMethod deliveryMethod)
        {
            BasisCilboxNetworkDispatch.InvokeMessage(
                target,
                useGenericNetworkBehaviourApi ? "OnNetworkMessage" : nameof(OnNetworkMessageReceived),
                remoteUser, buffer, deliveryMethod);
        }

        public override void OnDirectNetworkMessageReceived(ushort remoteUser, byte[] buffer, DeliveryMethod deliveryMethod)
        {
            BasisCilboxNetworkDispatch.InvokeMessage(
                target,
                useGenericNetworkBehaviourApi ? "OnDirectNetworkMessage" : nameof(OnDirectNetworkMessageReceived),
                remoteUser, buffer, deliveryMethod);
        }

        public override void OnNetworkMessageServerReductionSystem(byte[] buffer)
        {
            if (!useGenericNetworkBehaviourApi)
            {
                BasisCilboxNetworkDispatch.InvokeOne(
                    target,
                    nameof(OnNetworkMessageServerReductionSystem),
                    buffer);
            }
        }

        internal bool IsGenericLocalOwner()
        {
            return NetworkedPlayer != null && NetworkedPlayer.IsLocal;
        }

        internal ushort GenericNetworkId()
        {
            return MessageIndex;
        }

        internal Task<BasisOwnershipResult> GenericTakeOwnershipAsync()
        {
            if (NetworkedPlayer != null && NetworkedPlayer.IsLocal)
            {
                return Task.FromResult(new BasisOwnershipResult(true, NetworkedPlayer.playerId));
            }

            return Task.FromResult(BasisOwnershipResult.Failed);
        }

        internal Task<BasisOwnershipResult> GenericRequestOwnershipAsync()
        {
            return NetworkedPlayer != null
                ? Task.FromResult(new BasisOwnershipResult(true, NetworkedPlayer.playerId))
                : Task.FromResult(BasisOwnershipResult.Failed);
        }

        internal void GenericSendCustomEventDelayedSeconds(Action callback, float delaySeconds, EventTiming timing)
        {
            StartCoroutine(InvokeGenericActionAfterSeconds(callback, delaySeconds, timing));
        }

        internal void GenericSendCustomEventDelayedFrames(Action callback, int delayFrames, EventTiming timing)
        {
            StartCoroutine(InvokeGenericActionAfterFrames(callback, delayFrames, timing));
        }

        private readonly WaitForFixedUpdate fixedYield = new WaitForFixedUpdate();
        private readonly WaitForEndOfFrame lateYield = new WaitForEndOfFrame();

        private IEnumerator InvokeGenericActionAfterSeconds(Action callback, float delaySeconds, EventTiming timing)
        {
            switch (timing)
            {
                case EventTiming.FixedUpdate:
                    float fixedElapsed = 0f;
                    while (fixedElapsed < delaySeconds)
                    {
                        yield return fixedYield;
                        fixedElapsed += Time.fixedDeltaTime;
                    }
                    break;
                case EventTiming.LateUpdate:
                    float lateElapsed = 0f;
                    while (lateElapsed < delaySeconds)
                    {
                        yield return lateYield;
                        lateElapsed += Time.deltaTime;
                    }
                    break;
                default:
                    yield return new WaitForSeconds(delaySeconds);
                    break;
            }

            callback?.Invoke();
        }

        private IEnumerator InvokeGenericActionAfterFrames(Action callback, int delayFrames, EventTiming timing)
        {
            for (int index = 0; index < delayFrames; index++)
            {
                switch (timing)
                {
                    case EventTiming.FixedUpdate:
                        yield return fixedYield;
                        break;
                    case EventTiming.LateUpdate:
                        yield return lateYield;
                        break;
                    default:
                        yield return null;
                        break;
                }
            }

            callback?.Invoke();
        }

        private void OnGenericPlayerJoined(BasisNetworkPlayer player)
        {
            BasisCilboxNetworkDispatch.InvokeOne(target, "OnPlayerJoined", player);
        }

        private void OnGenericPlayerLeft(BasisNetworkPlayer player)
        {
            BasisCilboxNetworkDispatch.InvokeOne(target, "OnPlayerLeft", player);
        }
    }

}
