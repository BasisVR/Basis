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
    /// Native networking host for a cilboxed script that was authored against
    /// <see cref="Basis.BasisNetworkBehaviour"/>.
    /// </summary>
    public sealed class BasisNetworkCilboxBehaviour : Basis.BasisNetworkBehaviour
    {
        [SerializeField] private CilboxProxy target;

        public CilboxProxy Target => target;

        public void Bind(CilboxProxy proxy)
        {
            BasisCilboxNetworkDispatch.Unregister(target, this);
            target = proxy;
            BasisCilboxNetworkDispatch.Register(target, this);
        }

        private void Awake()
        {
            BasisCilboxNetworkDispatch.Register(target, this);
        }

        public override void OnDestroy()
        {
            BasisCilboxNetworkDispatch.Unregister(target, this);
            base.OnDestroy();
        }

        public override void OnNetworkReady()
        {
            BasisCilboxNetworkDispatch.Invoke(target, nameof(OnNetworkReady));
        }

        public override void OnServerOwnershipDestroyed()
        {
            BasisCilboxNetworkDispatch.Invoke(target, nameof(OnServerOwnershipDestroyed));
        }

        public override void OnOwnershipTransfer(BasisNetworkPlayer newOwner)
        {
            BasisCilboxNetworkDispatch.InvokeOne(target, nameof(OnOwnershipTransfer), newOwner);
        }

        public override void OnNetworkMessage(ushort playerId, byte[] buffer, DeliveryMethod deliveryMethod)
        {
            BasisCilboxNetworkDispatch.InvokeMessage(
                target,
                nameof(OnNetworkMessage),
                playerId, buffer, deliveryMethod);
        }

        public override void OnDirectNetworkMessage(ushort playerId, byte[] buffer, DeliveryMethod deliveryMethod)
        {
            BasisCilboxNetworkDispatch.InvokeMessage(
                target,
                nameof(OnDirectNetworkMessage),
                playerId, buffer, deliveryMethod);
        }

        public override void OnPlayerLeft(BasisNetworkPlayer player)
        {
            BasisCilboxNetworkDispatch.InvokeOne(target, nameof(OnPlayerLeft), player);
        }

        public override void OnPlayerJoined(BasisNetworkPlayer player)
        {
            BasisCilboxNetworkDispatch.InvokeOne(target, nameof(OnPlayerJoined), player);
        }
    }

}
