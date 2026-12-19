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
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal static class BasisCilboxNetworkDispatch
    {
        private sealed class Binding
        {
            public BasisNetworkCilboxBehaviour Normal;
            public BasisNetworkAvatarCilboxBehaviour Avatar;
            public CilboxClass Class;
            public readonly Dictionary<(string, int), CilboxMethod> Methods = new Dictionary<(string, int), CilboxMethod>(32);
            public readonly object[] One = new object[1];
            public readonly object[] Three = new object[3];
            public Binding() { }
        }

        private static readonly ConditionalWeakTable<CilboxProxy, Binding> Bindings = new ConditionalWeakTable<CilboxProxy, Binding>();
        private static readonly ConditionalWeakTable<CilboxProxy, Binding>.CreateValueCallback NewBinding = CreateBinding;
        // Box the finite ushort domain once at adapter initialization, not once per message.
        private static readonly object[] SenderIds = CreateSenderIds();
        private static readonly Dictionary<DeliveryMethod, object> DeliveryMethods = CreateDeliveryMethods();
        private static readonly object True = true, False = false;

        private static Binding CreateBinding(CilboxProxy proxy) => new Binding();

        private static object[] CreateSenderIds()
        {
            var values = new object[ushort.MaxValue + 1];
            int count = values.Length;
            for (int i = 0; i < count; i++) values[i] = (ushort)i;
            return values;
        }

        private static Dictionary<DeliveryMethod, object> CreateDeliveryMethods()
        {
            var values = new Dictionary<DeliveryMethod, object>();
            foreach (DeliveryMethod value in Enum.GetValues(typeof(DeliveryMethod))) values.Add(value, value);
            return values;
        }

        public static void Register(CilboxProxy proxy, BasisNetworkCilboxBehaviour host)
        {
            if (proxy != null) Bindings.GetValue(proxy, NewBinding).Normal = host;
        }

        public static void Register(CilboxProxy proxy, BasisNetworkAvatarCilboxBehaviour host)
        {
            if (proxy != null) Bindings.GetValue(proxy, NewBinding).Avatar = host;
        }

        public static void Unregister(CilboxProxy proxy, Component host)
        {
            if (proxy == null || !Bindings.TryGetValue(proxy, out Binding binding)) return;
            if (binding.Normal == host) binding.Normal = null;
            if (binding.Avatar == host) binding.Avatar = null;
        }

        public static bool TryNormal(CilboxProxy proxy, out BasisNetworkCilboxBehaviour host)
        {
            host = proxy != null && Bindings.TryGetValue(proxy, out Binding binding) ? binding.Normal : null;
            return host != null && host.Target == proxy;
        }

        public static bool TryAvatar(CilboxProxy proxy, out BasisNetworkAvatarCilboxBehaviour host)
        {
            host = proxy != null && Bindings.TryGetValue(proxy, out Binding binding) ? binding.Avatar : null;
            return host != null && host.Target == proxy;
        }

        private static CilboxMethod Method(CilboxProxy proxy, string name, int arity, out Binding binding)
        {
            binding = null;
            if (proxy == null || proxy.disabled || !proxy.enabled) return null;
            proxy.RuntimeProxyLoad();
            CilboxClass cls = proxy.cls;
            if (cls == null || cls.methodNameToIndex == null) return null;
            binding = Bindings.GetValue(proxy, NewBinding);
            if (binding.Class != cls)
            {
                binding.Class = cls;
                binding.Methods.Clear();
            }
            var key = (name, arity);
            if (binding.Methods.TryGetValue(key, out CilboxMethod method)) return method;
            if (cls.methodNameToIndex.TryGetValue(name, out uint index))
            {
                method = cls.methods[index];
                if (method != null && !method.isStatic)
                {
                    int expected = method.signatureParameters?.Length ?? 0;
                    if (expected != arity)
                    {
#if UNITY_EDITOR
                        BasisDebug.LogError($"[BasisCilboxNetwork] {proxy.className}.{name} expected {expected} arguments, got {arity}.", proxy, BasisDebug.LogTag.Networking);
#endif
                        method = null;
                    }
                }
                else method = null;
            }
            binding.Methods[key] = method;
            return method;
        }

        public static void Invoke(CilboxProxy proxy, string methodName, object[] arguments = null)
        {
            CilboxMethod method = Method(proxy, methodName, arguments?.Length ?? 0, out _);
            if (method != null) Interpret(proxy, method, arguments);
        }

        public static void InvokeOne(CilboxProxy proxy, string methodName, object argument)
        {
            CilboxMethod method = Method(proxy, methodName, 1, out Binding binding);
            if (method == null) return;
            binding.One[0] = argument;
            // Interpret copies the arguments to its pooled stack before executing script code,
            // so synchronous reentrant callbacks can reuse this buffer safely.
            try { Interpret(proxy, method, binding.One); }
            finally { binding.One[0] = null; }
        }

        public static void InvokeBool(CilboxProxy proxy, string methodName, bool argument)
            => InvokeOne(proxy, methodName, argument ? True : False);

        public static void InvokeMessage(CilboxProxy proxy, string methodName, ushort sender, byte[] buffer, DeliveryMethod delivery)
        {
            CilboxMethod method = Method(proxy, methodName, 3, out Binding binding);
            if (method == null || !DeliveryMethods.TryGetValue(delivery, out object boxedDelivery)) return;
            object[] arguments = binding.Three;
            arguments[0] = SenderIds[sender];
            arguments[1] = buffer;
            arguments[2] = boxedDelivery;
            try { Interpret(proxy, method, arguments); }
            finally { Array.Clear(arguments, 0, 3); }
        }

        private static void Interpret(CilboxProxy proxy, CilboxMethod method, object[] arguments)
        {
            try { method.Interpret(proxy, arguments); }
            catch (Exception exception)
            {
                _ = exception;
#if UNITY_EDITOR
                BasisDebug.LogError(exception, BasisDebug.LogTag.Networking);
#endif
                // Cilbox disables an interpreted proxy when its callback fails. Keep one bad
                // content script from aborting the rest of the framework's network tick.
            }
        }
    }

    /// <summary>
    /// Rewrites native calls whose receiver is an interpreted CilboxProxy to the native
    /// networking companion generated for that proxy. The source script still targets the
    /// ordinary Basis networking API.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class BasisCilboxNetworkRedirect
    {
        internal static MethodInfo ResolveNormal(
            CilboxUsage usage,
            string name,
            SerializedTypeDescriptor[] parameters)
        {
            string redirectName = name switch
            {
                ".ctor" => nameof(NormalConstructor),
                "Start" => nameof(NormalLifecycleNoop),
                "OnDestroy" => nameof(NormalLifecycleNoop),
                "OnNetworkReady" => nameof(NormalCallbackNoop),
                "OnServerOwnershipDestroyed" => nameof(NormalCallbackNoop),
                "OnOwnershipTransfer" => nameof(NormalOwnershipCallbackNoop),
                "OnNetworkMessage" => nameof(NormalMessageCallbackNoop),
                "OnDirectNetworkMessage" => nameof(NormalMessageCallbackNoop),
                "OnPlayerLeft" => nameof(NormalPlayerCallbackNoop),
                "OnPlayerJoined" => nameof(NormalPlayerCallbackNoop),
                "get_NetworkID" => nameof(GetNetworkID),
                "IsLocalOwner" => nameof(IsLocalOwner),
                "SendCustomNetworkEvent" => nameof(SendCustomNetworkEvent),
                "SendCustomNetworkEventDirect" => nameof(SendCustomNetworkEventDirect),
                "SendCustomEventDelayedSeconds" => nameof(SendCustomEventDelayedSeconds),
                "SendCustomEventDelayedFrames" => nameof(SendCustomEventDelayedFrames),
                "TakeOwnership" => nameof(TakeOwnership),
                "TakeOwnershipAsync" => nameof(TakeOwnershipAsync),
                "RequestWhoIsOwnershipAsync" => nameof(RequestWhoIsOwnershipAsync),
                _ => null,
            };

            return Resolve(usage, redirectName, parameters);
        }

        internal static MethodInfo ResolveAvatar(
            CilboxUsage usage,
            string name,
            SerializedTypeDescriptor[] parameters)
        {
            string redirectName = name switch
            {
                ".ctor" => nameof(AvatarConstructor),

                // Native BasisNetworkAvatarBehaviour API.
                "OnNetworkReady" => parameters != null && parameters.Length == 0
                    ? nameof(AvatarGenericCallbackNoop)
                    : nameof(AvatarReadyCallbackNoop),
                "OnNetworkTerminated" => nameof(AvatarReadyCallbackNoop),
                "OnNetworkMessageReceived" => nameof(AvatarMessageCallbackNoop),
                "OnDirectNetworkMessageReceived" => nameof(AvatarMessageCallbackNoop),
                "OnNetworkMessageServerReductionSystem" => nameof(AvatarReductionCallbackNoop),
                "NetworkMessageSend" => nameof(NetworkMessageSend),
                "NetworkMessageSendDirect" => nameof(NetworkMessageSendDirect),
                "ServerReductionSystemMessageSend" => nameof(ServerReductionSystemMessageSend),

                // BasisNetworkBehaviour source API translated onto avatar MessageIndex routing.
                "Start" => nameof(AvatarGenericLifecycleNoop),
                "OnDestroy" => nameof(AvatarGenericLifecycleNoop),
                "OnServerOwnershipDestroyed" => nameof(AvatarGenericCallbackNoop),
                "OnOwnershipTransfer" => nameof(AvatarGenericOwnershipCallbackNoop),
                "OnNetworkMessage" => nameof(AvatarGenericMessageCallbackNoop),
                "OnDirectNetworkMessage" => nameof(AvatarGenericMessageCallbackNoop),
                "OnPlayerLeft" => nameof(AvatarGenericPlayerCallbackNoop),
                "OnPlayerJoined" => nameof(AvatarGenericPlayerCallbackNoop),
                "get_NetworkID" => nameof(AvatarGenericGetNetworkID),
                "IsLocalOwner" => nameof(AvatarGenericIsLocalOwner),
                "SendCustomNetworkEvent" => nameof(AvatarGenericSendCustomNetworkEvent),
                "SendCustomNetworkEventDirect" => nameof(AvatarGenericSendCustomNetworkEventDirect),
                "SendCustomEventDelayedSeconds" => nameof(AvatarGenericSendCustomEventDelayedSeconds),
                "SendCustomEventDelayedFrames" => nameof(AvatarGenericSendCustomEventDelayedFrames),
                "TakeOwnership" => nameof(AvatarGenericTakeOwnership),
                "TakeOwnershipAsync" => nameof(AvatarGenericTakeOwnershipAsync),
                "RequestWhoIsOwnershipAsync" => nameof(AvatarGenericRequestWhoIsOwnershipAsync),
                _ => null,
            };

            return Resolve(usage, redirectName, parameters);
        }

        private static MethodInfo Resolve(
            CilboxUsage usage,
            string redirectName,
            SerializedTypeDescriptor[] parameters)
        {
            if (usage == null || redirectName == null)
            {
                return null;
            }

            Type[] sourceParameters = usage.DescriptorsToArrayOfNativeTypes(
                parameters ?? Array.Empty<SerializedTypeDescriptor>());
            if (sourceParameters == null)
            {
                return null;
            }

            Type[] redirectParameters = new Type[sourceParameters.Length + 1];
            redirectParameters[0] = typeof(object);
            Array.Copy(sourceParameters, 0, redirectParameters, 1, sourceParameters.Length);

            return typeof(BasisCilboxNetworkRedirect).GetMethod(
                redirectName,
                BindingFlags.Public | BindingFlags.Static,
                null,
                redirectParameters,
                null);
        }

        public static void NormalConstructor(object self) { }
        public static void NormalLifecycleNoop(object self) { }
        public static void NormalCallbackNoop(object self) { }
        public static void NormalOwnershipCallbackNoop(object self, BasisNetworkPlayer player) { }
        public static void NormalMessageCallbackNoop(object self, ushort playerId, byte[] buffer, DeliveryMethod deliveryMethod) { }
        public static void NormalPlayerCallbackNoop(object self, BasisNetworkPlayer player) { }

        public static ushort GetNetworkID(object self)
        {
            return TryResolveNormalHost(self, out Basis.BasisNetworkBehaviour host)
                ? host.NetworkID
                : (ushort)0;
        }

        public static bool IsLocalOwner(object self)
        {
            return TryResolveNormalHost(self, out Basis.BasisNetworkBehaviour host) &&
                   host.IsLocalOwner();
        }

        public static void SendCustomNetworkEvent(
            object self,
            byte[] buffer,
            DeliveryMethod deliveryMethod,
            ushort[] recipients)
        {
            if (TryResolveNormalHost(self, out Basis.BasisNetworkBehaviour host))
            {
                host.SendCustomNetworkEvent(buffer, deliveryMethod, recipients);
            }
        }

        public static void SendCustomNetworkEventDirect(
            object self,
            byte[] buffer,
            DeliveryMethod deliveryMethod,
            ushort[] recipients,
            bool allowServerFallback)
        {
            if (TryResolveNormalHost(self, out Basis.BasisNetworkBehaviour host))
            {
                host.SendCustomNetworkEventDirect(
                    buffer, deliveryMethod, recipients, allowServerFallback);
            }
        }

        public static void SendCustomEventDelayedSeconds(
            object self,
            Action callback,
            float delaySeconds,
            EventTiming timing)
        {
            if (TryResolveNormalHost(self, out Basis.BasisNetworkBehaviour host))
            {
                host.SendCustomEventDelayedSeconds(callback, delaySeconds, timing);
            }
        }

        public static void SendCustomEventDelayedFrames(
            object self,
            Action callback,
            int delayFrames,
            EventTiming timing)
        {
            if (TryResolveNormalHost(self, out Basis.BasisNetworkBehaviour host))
            {
                host.SendCustomEventDelayedFrames(callback, delayFrames, timing);
            }
        }

        public static void TakeOwnership(object self)
        {
            if (TryResolveNormalHost(self, out Basis.BasisNetworkBehaviour host))
            {
                host.TakeOwnership();
            }
        }

        public static Task<BasisOwnershipResult> TakeOwnershipAsync(object self, int timeout)
        {
            return TryResolveNormalHost(self, out Basis.BasisNetworkBehaviour host)
                ? host.TakeOwnershipAsync(timeout)
                : Task.FromResult(BasisOwnershipResult.Failed);
        }

        public static Task<BasisOwnershipResult> RequestWhoIsOwnershipAsync(object self, int timeout)
        {
            return TryResolveNormalHost(self, out Basis.BasisNetworkBehaviour host)
                ? host.RequestWhoIsOwnershipAsync(timeout)
                : Task.FromResult(BasisOwnershipResult.Failed);
        }

        public static void AvatarConstructor(object self) { }
        public static void AvatarGenericLifecycleNoop(object self) { }
        public static void AvatarGenericCallbackNoop(object self) { }
        public static void AvatarReadyCallbackNoop(object self, bool locallyOwned) { }
        public static void AvatarGenericOwnershipCallbackNoop(object self, BasisNetworkPlayer player) { }
        public static void AvatarGenericMessageCallbackNoop(
            object self,
            ushort remoteUser,
            byte[] buffer,
            DeliveryMethod deliveryMethod) { }
        public static void AvatarGenericPlayerCallbackNoop(object self, BasisNetworkPlayer player) { }
        public static void AvatarMessageCallbackNoop(
            object self,
            ushort remoteUser,
            byte[] buffer,
            DeliveryMethod deliveryMethod) { }
        public static void AvatarReductionCallbackNoop(object self, byte[] buffer) { }

        public static ushort AvatarGenericGetNetworkID(object self)
        {
            if (self is Basis.BasisNetworkBehaviour native)
            {
                return native.NetworkID;
            }

            return TryResolveAvatarHost(self, out BasisNetworkAvatarCilboxBehaviour host)
                ? host.GenericNetworkId()
                : (ushort)0;
        }

        public static bool AvatarGenericIsLocalOwner(object self)
        {
            if (self is Basis.BasisNetworkBehaviour native)
            {
                return native.IsLocalOwner();
            }

            return TryResolveAvatarHost(self, out BasisNetworkAvatarCilboxBehaviour host) &&
                   host.IsGenericLocalOwner();
        }

        public static void AvatarGenericSendCustomNetworkEvent(
            object self,
            byte[] buffer,
            DeliveryMethod deliveryMethod,
            ushort[] recipients)
        {
            if (self is Basis.BasisNetworkBehaviour native)
            {
                native.SendCustomNetworkEvent(buffer, deliveryMethod, recipients);
                return;
            }

            if (TryResolveAvatarHost(self, out BasisNetworkAvatarCilboxBehaviour host))
            {
                host.NetworkMessageSend(buffer, deliveryMethod, recipients);
            }
        }

        public static void AvatarGenericSendCustomNetworkEventDirect(
            object self,
            byte[] buffer,
            DeliveryMethod deliveryMethod,
            ushort[] recipients,
            bool allowServerFallback)
        {
            if (self is Basis.BasisNetworkBehaviour native)
            {
                native.SendCustomNetworkEventDirect(
                    buffer, deliveryMethod, recipients, allowServerFallback);
                return;
            }

            if (TryResolveAvatarHost(self, out BasisNetworkAvatarCilboxBehaviour host))
            {
                host.NetworkMessageSendDirect(buffer, deliveryMethod, recipients, allowServerFallback);
            }
        }

        public static void AvatarGenericSendCustomEventDelayedSeconds(
            object self,
            Action callback,
            float delaySeconds,
            EventTiming timing)
        {
            if (self is Basis.BasisNetworkBehaviour native)
            {
                native.SendCustomEventDelayedSeconds(callback, delaySeconds, timing);
                return;
            }

            if (TryResolveAvatarHost(self, out BasisNetworkAvatarCilboxBehaviour host))
            {
                host.GenericSendCustomEventDelayedSeconds(callback, delaySeconds, timing);
            }
        }

        public static void AvatarGenericSendCustomEventDelayedFrames(
            object self,
            Action callback,
            int delayFrames,
            EventTiming timing)
        {
            if (self is Basis.BasisNetworkBehaviour native)
            {
                native.SendCustomEventDelayedFrames(callback, delayFrames, timing);
                return;
            }

            if (TryResolveAvatarHost(self, out BasisNetworkAvatarCilboxBehaviour host))
            {
                host.GenericSendCustomEventDelayedFrames(callback, delayFrames, timing);
            }
        }

        public static void AvatarGenericTakeOwnership(object self)
        {
            if (self is Basis.BasisNetworkBehaviour native)
            {
                native.TakeOwnership();
                return;
            }

            if (TryResolveAvatarHost(self, out BasisNetworkAvatarCilboxBehaviour host))
            {
                _ = host.GenericTakeOwnershipAsync();
            }
        }

        public static Task<BasisOwnershipResult> AvatarGenericTakeOwnershipAsync(object self, int timeout)
        {
            if (self is Basis.BasisNetworkBehaviour native)
            {
                return native.TakeOwnershipAsync(timeout);
            }

            return TryResolveAvatarHost(self, out BasisNetworkAvatarCilboxBehaviour host)
                ? host.GenericTakeOwnershipAsync()
                : Task.FromResult(BasisOwnershipResult.Failed);
        }

        public static Task<BasisOwnershipResult> AvatarGenericRequestWhoIsOwnershipAsync(object self, int timeout)
        {
            if (self is Basis.BasisNetworkBehaviour native)
            {
                return native.RequestWhoIsOwnershipAsync(timeout);
            }

            return TryResolveAvatarHost(self, out BasisNetworkAvatarCilboxBehaviour host)
                ? host.GenericRequestOwnershipAsync()
                : Task.FromResult(BasisOwnershipResult.Failed);
        }

        public static void NetworkMessageSend(
            object self,
            byte[] buffer,
            DeliveryMethod deliveryMethod,
            ushort[] recipients)
        {
            if (TryResolveAvatarHost(self, out BasisNetworkAvatarCilboxBehaviour host))
            {
                host.NetworkMessageSend(buffer, deliveryMethod, recipients);
            }
        }

        public static void NetworkMessageSend(object self, DeliveryMethod deliveryMethod)
        {
            if (TryResolveAvatarHost(self, out BasisNetworkAvatarCilboxBehaviour host))
            {
                host.NetworkMessageSend(deliveryMethod);
            }
        }

        public static void NetworkMessageSendDirect(
            object self,
            byte[] buffer,
            DeliveryMethod deliveryMethod,
            ushort[] recipients,
            bool allowServerFallback)
        {
            if (TryResolveAvatarHost(self, out BasisNetworkAvatarCilboxBehaviour host))
            {
                host.NetworkMessageSendDirect(
                    buffer, deliveryMethod, recipients, allowServerFallback);
            }
        }

        public static void ServerReductionSystemMessageSend(object self, byte[] buffer)
        {
            if (TryResolveAvatarHost(self, out BasisNetworkAvatarCilboxBehaviour host))
            {
                host.ServerReductionSystemMessageSend(buffer);
            }
        }

        private static readonly ConditionalWeakTable<object, HashSet<string>> MissingHostLogs =
            new ConditionalWeakTable<object, HashSet<string>>();
        private static readonly object MissingHostLogLock = new object();

        private static bool TryResolveNormalHost(object self, out Basis.BasisNetworkBehaviour host)
        {
            // Legacy Cilbox content can hold a real BasisNetworkShim/native
            // BasisNetworkBehaviour reference. Preserve its original behavior instead of
            // forcing it through the generated Cilbox companion.
            if (self is Basis.BasisNetworkBehaviour native)
            {
                host = native;
                return true;
            }

            if (self is CilboxProxy proxy)
            {
                if (BasisCilboxNetworkDispatch.TryNormal(proxy, out BasisNetworkCilboxBehaviour bound))
                {
                    host = bound;
                    return true;
                }
            }

            host = null;
            LogMissingHostOnce(self, nameof(BasisNetworkCilboxBehaviour));
            return false;
        }

        private static bool TryResolveAvatarHost(object self, out BasisNetworkAvatarCilboxBehaviour host)
        {
            if (self is BasisNetworkAvatarCilboxBehaviour direct)
            {
                host = direct;
                return true;
            }

            if (self is CilboxProxy proxy)
            {
                if (BasisCilboxNetworkDispatch.TryAvatar(proxy, out BasisNetworkAvatarCilboxBehaviour bound))
                {
                    host = bound;
                    return true;
                }
            }

            host = null;
            LogMissingHostOnce(self, nameof(BasisNetworkAvatarCilboxBehaviour));
            return false;
        }

        private static void LogMissingHostOnce(object self, string hostType)
        {
#if UNITY_EDITOR
            if (self != null)
            {
                lock (MissingHostLogLock)
                {
                    HashSet<string> logged = MissingHostLogs.GetOrCreateValue(self);
                    if (!logged.Add(hostType))
                    {
                        return;
                    }
                }
            }

            BasisDebug.LogError(
                $"[BasisCilboxNetwork] No {hostType} is bound to this interpreted networking instance; the operation was ignored.",
                self as UnityEngine.Object, BasisDebug.LogTag.Networking);
#endif
        }
    }
}
