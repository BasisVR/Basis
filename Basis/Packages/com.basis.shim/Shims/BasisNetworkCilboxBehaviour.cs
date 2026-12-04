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
            target = proxy;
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
            BasisCilboxNetworkDispatch.Invoke(target, nameof(OnOwnershipTransfer), new object[] { newOwner });
        }

        public override void OnNetworkMessage(ushort playerId, byte[] buffer, DeliveryMethod deliveryMethod)
        {
            BasisCilboxNetworkDispatch.Invoke(
                target,
                nameof(OnNetworkMessage),
                new object[] { playerId, buffer, deliveryMethod });
        }

        public override void OnDirectNetworkMessage(ushort playerId, byte[] buffer, DeliveryMethod deliveryMethod)
        {
            BasisCilboxNetworkDispatch.Invoke(
                target,
                nameof(OnDirectNetworkMessage),
                new object[] { playerId, buffer, deliveryMethod });
        }

        public override void OnPlayerLeft(BasisNetworkPlayer player)
        {
            BasisCilboxNetworkDispatch.Invoke(target, nameof(OnPlayerLeft), new object[] { player });
        }

        public override void OnPlayerJoined(BasisNetworkPlayer player)
        {
            BasisCilboxNetworkDispatch.Invoke(target, nameof(OnPlayerJoined), new object[] { player });
        }
    }

}
