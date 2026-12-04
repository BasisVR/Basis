using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using Basis;
using Basis.Scripts.Networking.Behaviour;
using Basis.Shims;
using Cilbox;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Basis.Tests.Sync
{
    public sealed class BasisCilboxNetworkOverrideTests
    {
        private sealed class GenericNetworkScript : BasisNetworkBehaviour { }
        private sealed class DirectNetworkFieldScript : BasisNetworkBehaviour
        {
            public bool ReadsInheritedState()
            {
                return HasNetworkID && IsOwnedLocallyOnServer && CurrentOwnerId != 0;
            }
        }

        private sealed class DirectNetworkScriptUsingNativeShim : BasisNetworkBehaviour
        {
            public BasisNetworkShim Shim;

            public bool ReadsShimState()
            {
                return Shim != null &&
                       Shim.HasNetworkID &&
                       Shim.IsOwnedLocallyOnServer &&
                       Shim.CurrentOwnerId != 0;
            }
        }

        private sealed class AvatarNetworkScript : BasisNetworkAvatarBehaviour { }

        private GameObject root;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Cilbox network override tests");
        }

        [TearDown]
        public void TearDown()
        {
            if (root != null)
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void NativeAdapters_HaveMonoScriptsForPrefabSerialization()
        {
            var generic = root.AddComponent<BasisNetworkCilboxBehaviour>();
            var avatar = root.AddComponent<BasisNetworkAvatarCilboxBehaviour>();
            Assert.AreEqual(typeof(BasisNetworkCilboxBehaviour), UnityEditor.MonoScript.FromMonoBehaviour(generic)?.GetClass());
            Assert.AreEqual(typeof(BasisNetworkAvatarCilboxBehaviour), UnityEditor.MonoScript.FromMonoBehaviour(avatar)?.GetClass());
        }

        [Test]
        public void Interpreter_PreservesThisThroughHelper_AndRedirectsItsNetworkingMethods()
        {
            var probe = new SerializedTypeDescriptor { assemblyName = "Assembly-CSharp", typeName = "NetworkThisProbe" };
            SerializedTypeDescriptor network = SerializedTypeDescriptorBuilder.FromNativeType(typeof(BasisNetworkBehaviour));
            var identity = new SerializedMethod
            {
                methodName = "Identity", fullSignature = "BasisNetworkBehaviour Identity()", maxStack = 1, isVoid = false,
                body = new byte[] { 0x02, 0x2a }, // return this;
                locals = Array.Empty<SerializedField>(), parameters = Array.Empty<SerializedField>(),
                exceptionHandlers = Array.Empty<SerializedExceptionHandler>(),
            };
            var readOwner = new SerializedMethod
            {
                methodName = "ReadOwner", fullSignature = "Boolean ReadOwner()", maxStack = 1, isVoid = false,
                body = new byte[] { 0x02, 0x28, 1, 0, 0, 0, 0x6f, 2, 0, 0, 0, 0x2a }, // return Identity().IsLocalOwner();
                locals = Array.Empty<SerializedField>(), parameters = Array.Empty<SerializedField>(),
                exceptionHandlers = Array.Empty<SerializedExceptionHandler>(),
            };
            var assembly = new SerializedAssembly
            {
                classes = new[]
                {
                    new SerializedClass
                    {
                        className = probe.typeName, staticFields = Array.Empty<SerializedField>(),
                        instanceFields = Array.Empty<SerializedField>(), baseClassNames = Array.Empty<string>(),
                        methods = new[] { identity, readOwner },
                    },
                },
                metadata = new[]
                {
                    new SerializedMetadataToken
                    {
                        metaTokenIndex = 1, metaTokenType = (byte)MetaTokenType.mtMethod,
                        typeDescriptor = probe, name = identity.methodName, methodFullSignature = identity.fullSignature,
                        methodAssembly = "Assembly-CSharp", methodParameters = Array.Empty<SerializedTypeDescriptor>(),
                        methodGenericArguments = Array.Empty<SerializedTypeDescriptor>(),
                    },
                    new SerializedMetadataToken
                    {
                        metaTokenIndex = 2, metaTokenType = (byte)MetaTokenType.mtMethod,
                        typeDescriptor = network, name = nameof(BasisNetworkBehaviour.IsLocalOwner), methodFullSignature = "Boolean IsLocalOwner()",
                        methodAssembly = typeof(BasisNetworkBehaviour).Assembly.GetName().Name,
                        methodParameters = Array.Empty<SerializedTypeDescriptor>(), methodGenericArguments = Array.Empty<SerializedTypeDescriptor>(),
                    },
                },
                enums = Array.Empty<SerializedEnum>(),
            };
            var box = root.AddComponent<CilboxSceneBasis>();
            box.assemblyData = assembly.SerializeString();
            box.BoxInitialize();
            var proxy = root.AddComponent<CilboxProxy>();
            proxy.box = box;
            proxy.className = probe.typeName;
            proxy.cls = box.GetClass(probe.typeName);
            proxy.fields = Array.Empty<StackElement>();
            var bridge = root.AddComponent<BasisNetworkCilboxBehaviour>();
            bridge.Bind(proxy);
            bridge.HasNetworkID = true;
            bridge.IsOwnedLocallyOnServer = true;

            Assert.AreSame(proxy, proxy.cls.methods[proxy.cls.methodNameToIndex[identity.methodName]].Interpret(proxy, Array.Empty<object>()));
            CilboxMethod read = proxy.cls.methods[proxy.cls.methodNameToIndex[readOwner.methodName]];
            Assert.AreEqual(true, read.Interpret(proxy, Array.Empty<object>()));
            bridge.IsOwnedLocallyOnServer = false;
            Assert.AreEqual(false, read.Interpret(proxy, Array.Empty<object>()));
        }

        [Test]
        public void SceneAndPropBoxes_OverrideGenericNetworkBehaviour()
        {
            var scene = root.AddComponent<CilboxSceneBasis>();
            AssertGenericOverride(scene);
            UnityEngine.Object.DestroyImmediate(scene);

            AssertGenericOverride(root.AddComponent<CilboxPropBasis>());
        }

        [Test]
        public void AvatarBox_UsesAvatarHostButKeepsGenericMetadataOverrideCompatible()
        {
            var box = root.AddComponent<CilboxAvatarBasis>();

            Assert.IsTrue(
                box.GetTypeOverride(typeof(BasisNetworkAvatarBehaviour).FullName, out Type avatarReplacement));
            Assert.AreEqual(typeof(BasisNetworkAvatarCilboxBehaviour), avatarReplacement);
            Assert.IsTrue(typeof(BasisNetworkAvatarBehaviour).IsAssignableFrom(avatarReplacement));

            Assert.IsTrue(
                box.GetTypeOverride(typeof(BasisNetworkBehaviour).FullName, out Type genericReplacement));
            Assert.AreEqual(typeof(BasisNetworkCilboxBehaviour), genericReplacement);
            Assert.IsTrue(typeof(BasisNetworkBehaviour).IsAssignableFrom(genericReplacement));
        }

        [Test]
        public void AvatarContentPolice_AllowsOnlyAvatarCilboxNetworkHost()
        {
            const string path = "Packages/com.basis.sdk/Settings/AvatarContentPoliceSelector.asset";
            string asset = File.ReadAllText(path);

            StringAssert.Contains("Basis.Shims.BasisNetworkAvatarCilboxBehaviour", asset);
            StringAssert.DoesNotContain("Basis.Shims.BasisNetworkCilboxBehaviour", asset);
        }

        [Test]
        public void AvatarBox_RedirectsGenericNetworkSendReceiveSurfaceToAvatarHost()
        {
            var box = root.AddComponent<CilboxAvatarBasis>();

            AssertAvatarGenericRedirect(
                box,
                "SendCustomNetworkEvent",
                new[]
                {
                    typeof(byte[]),
                    typeof(Basis.Network.Core.DeliveryMethod),
                    typeof(ushort[]),
                },
                nameof(BasisCilboxNetworkRedirect.AvatarGenericSendCustomNetworkEvent));

            AssertAvatarGenericRedirect(
                box,
                "OnNetworkMessage",
                new[]
                {
                    typeof(ushort),
                    typeof(byte[]),
                    typeof(Basis.Network.Core.DeliveryMethod),
                },
                nameof(BasisCilboxNetworkRedirect.AvatarGenericMessageCallbackNoop));

            AssertAvatarGenericRedirect(
                box,
                "get_NetworkID",
                Type.EmptyTypes,
                nameof(BasisCilboxNetworkRedirect.AvatarGenericGetNetworkID));
        }

        [Test]
        public void LegacyNetworkShimFields_RemainAllowedWhileNewUnsafeFieldsStayBlocked()
        {
            var sceneBox = root.AddComponent<CilboxSceneBasis>();
            Assert.IsTrue(
                sceneBox.GetTypeOverride(typeof(BasisNetworkBehaviour).FullName, out Type sceneReplacement));

            Assert.IsTrue(sceneBox.CheckFieldAllowed(sceneReplacement.FullName, nameof(BasisNetworkBehaviour.HasNetworkID)));
            Assert.IsTrue(sceneBox.CheckFieldAllowed(sceneReplacement.FullName, nameof(BasisNetworkBehaviour.IsOwnedLocallyOnServer)));
            Assert.IsTrue(sceneBox.CheckFieldAllowed(sceneReplacement.FullName, nameof(BasisNetworkBehaviour.CurrentOwnerId)));
            Assert.IsFalse(sceneBox.CheckFieldAllowed(sceneReplacement.FullName, nameof(BasisNetworkBehaviour.IsOwnedLocallyOnClient)));
            Assert.IsFalse(sceneBox.CheckFieldAllowed(sceneReplacement.FullName, nameof(BasisNetworkBehaviour.currentOwnedPlayer)));

            UnityEngine.Object.DestroyImmediate(sceneBox);
            var avatarBox = root.AddComponent<CilboxAvatarBasis>();
            Assert.IsTrue(
                avatarBox.GetTypeOverride(typeof(BasisNetworkBehaviour).FullName, out Type avatarGenericReplacement));
            Assert.AreEqual(typeof(BasisNetworkCilboxBehaviour), avatarGenericReplacement);
            Assert.IsTrue(avatarBox.CheckFieldAllowed(avatarGenericReplacement.FullName, nameof(BasisNetworkBehaviour.HasNetworkID)));
            Assert.IsTrue(avatarBox.CheckFieldAllowed(avatarGenericReplacement.FullName, nameof(BasisNetworkBehaviour.IsOwnedLocallyOnServer)));
            Assert.IsTrue(avatarBox.CheckFieldAllowed(avatarGenericReplacement.FullName, nameof(BasisNetworkBehaviour.CurrentOwnerId)));

            BasisNetworkShim shim = root.AddComponent<BasisNetworkShim>();
            shim.HasNetworkID = true;
            shim.IsOwnedLocallyOnServer = true;
            shim.CurrentOwnerId = 42;

            FieldInfo field = avatarGenericReplacement.GetField(
                nameof(BasisNetworkBehaviour.HasNetworkID),
                BindingFlags.Public | BindingFlags.Instance);
            Assert.IsNotNull(field);
            Assert.AreEqual(true, field.GetValue(shim));

            Assert.IsTrue(BasisCilboxNetworkRedirect.IsLocalOwner(shim));
            Assert.IsTrue(BasisCilboxNetworkRedirect.AvatarGenericIsLocalOwner(shim));
            Assert.AreEqual(shim.NetworkID, BasisCilboxNetworkRedirect.GetNetworkID(shim));
            Assert.AreEqual(shim.NetworkID, BasisCilboxNetworkRedirect.AvatarGenericGetNetworkID(shim));

            Assert.IsTrue(
                avatarBox.GetTypeOverride(typeof(BasisNetworkAvatarBehaviour).FullName, out Type avatarReplacement));
            Assert.IsFalse(avatarBox.CheckFieldAllowed(avatarReplacement.FullName, nameof(BasisNetworkAvatarBehaviour.NetworkedPlayer)));
            Assert.IsFalse(avatarBox.CheckFieldAllowed(
                typeof(Basis.Scripts.Behaviour.BasisAvatarMonoBehaviour).FullName,
                nameof(Basis.Scripts.Behaviour.BasisAvatarMonoBehaviour.MessageIndex)));
        }

        [Test]
        public void BuildHook_RejectsDirectInheritedNetworkStateFieldAccess()
        {
            CilboxProxy proxy = root.AddComponent<CilboxProxy>();
            proxy.className = typeof(DirectNetworkFieldScript).FullName;

            TargetInvocationException exception = Assert.Throws<TargetInvocationException>(
                () => InvokeAttachNetworkBridges(root));
            Assert.IsInstanceOf<InvalidOperationException>(exception.InnerException);
            StringAssert.Contains(nameof(BasisNetworkBehaviour.HasNetworkID), exception.InnerException.Message);
            StringAssert.Contains(nameof(BasisNetworkBehaviour.IsOwnedLocallyOnServer), exception.InnerException.Message);
            StringAssert.Contains(nameof(BasisNetworkBehaviour.CurrentOwnerId), exception.InnerException.Message);
        }

        [Test]
        public void BuildHook_AllowsLegacyFieldsWhenReceiverIsNativeNetworkShim()
        {
            CilboxProxy proxy = root.AddComponent<CilboxProxy>();
            proxy.className = typeof(DirectNetworkScriptUsingNativeShim).FullName;

            Assert.DoesNotThrow(() => InvokeAttachNetworkBridges(root));

            BasisNetworkCilboxBehaviour[] bridges =
                root.GetComponents<BasisNetworkCilboxBehaviour>();
            Assert.AreEqual(1, bridges.Length);
            Assert.AreSame(proxy, bridges[0].Target);
        }

        [Test]
        public void BuildHook_AttachesMatchingBridgePerProxy_WithoutDuplicates()
        {
            CilboxProxy genericProxy = root.AddComponent<CilboxProxy>();
            genericProxy.className = typeof(GenericNetworkScript).FullName;

            GameObject avatarObject = new GameObject("Avatar proxy");
            avatarObject.transform.SetParent(root.transform, false);
            CilboxProxy avatarProxy = avatarObject.AddComponent<CilboxProxy>();
            avatarProxy.className = typeof(AvatarNetworkScript).FullName;

            InvokeAttachNetworkBridges(root);
            InvokeAttachNetworkBridges(root);

            BasisNetworkCilboxBehaviour[] genericBridges =
                root.GetComponents<BasisNetworkCilboxBehaviour>();
            BasisNetworkAvatarCilboxBehaviour[] avatarBridges =
                avatarObject.GetComponents<BasisNetworkAvatarCilboxBehaviour>();

            Assert.AreEqual(1, genericBridges.Length);
            Assert.AreSame(genericProxy, genericBridges[0].Target);
            Assert.AreEqual(1, avatarBridges.Length);
            Assert.AreSame(avatarProxy, avatarBridges[0].Target);

            Assert.IsInstanceOf<BasisNetworkBehaviour>(genericBridges[0]);
            Assert.IsInstanceOf<BasisNetworkAvatarBehaviour>(avatarBridges[0]);
        }

        [Test]
        public void BuildHook_GenericNetworkScriptInAvatarBox_UsesAvatarBridgeOnly()
        {
            var avatarBox = root.AddComponent<CilboxAvatarBasis>();
            CilboxProxy proxy = root.AddComponent<CilboxProxy>();
            proxy.box = avatarBox;
            proxy.className = typeof(GenericNetworkScript).FullName;

            BasisNetworkCilboxBehaviour staleGeneric =
                root.AddComponent<BasisNetworkCilboxBehaviour>();
            staleGeneric.Bind(proxy);

            InvokeAttachNetworkBridges(root);
            InvokeAttachNetworkBridges(root);

            Assert.AreEqual(0, root.GetComponents<BasisNetworkCilboxBehaviour>().Length);

            BasisNetworkAvatarCilboxBehaviour[] avatarBridges =
                root.GetComponents<BasisNetworkAvatarCilboxBehaviour>();
            Assert.AreEqual(1, avatarBridges.Length);
            Assert.AreSame(proxy, avatarBridges[0].Target);
            Assert.IsTrue(avatarBridges[0].UsesGenericNetworkBehaviourApi);
        }

        [Test]
        public void NormalRedirect_ResolvesCilboxProxyToItsBoundNetworkHost()
        {
            CilboxProxy proxy = root.AddComponent<CilboxProxy>();
            BasisNetworkCilboxBehaviour bridge = root.AddComponent<BasisNetworkCilboxBehaviour>();
            bridge.Bind(proxy);

            Assert.AreEqual(bridge.NetworkID, BasisCilboxNetworkRedirect.GetNetworkID(proxy));
            Assert.AreEqual(bridge.IsLocalOwner(), BasisCilboxNetworkRedirect.IsLocalOwner(proxy));
        }

        [Test]
        public void UnboundNormalRedirect_DegradesToSafeDefaults()
        {
            CilboxProxy proxy = root.AddComponent<CilboxProxy>();

            LogAssert.Expect(
                LogType.Error,
                new Regex(Regex.Escape("[BasisCilboxNetwork] No BasisNetworkCilboxBehaviour is bound to this interpreted networking instance; the operation was ignored.")));

            Assert.AreEqual(0, BasisCilboxNetworkRedirect.GetNetworkID(proxy));
            Assert.IsFalse(BasisCilboxNetworkRedirect.IsLocalOwner(proxy));
            Assert.DoesNotThrow(() => BasisCilboxNetworkRedirect.SendCustomNetworkEvent(
                proxy, null, Basis.Network.Core.DeliveryMethod.Unreliable, null));
            Assert.IsFalse(BasisCilboxNetworkRedirect.TakeOwnershipAsync(proxy, 1).Result.Success);
            Assert.IsFalse(BasisCilboxNetworkRedirect.RequestWhoIsOwnershipAsync(proxy, 1).Result.Success);
        }

        [Test]
        public void UnboundAvatarRedirect_DropsSendWithoutThrowing()
        {
            CilboxProxy proxy = root.AddComponent<CilboxProxy>();

            LogAssert.Expect(
                LogType.Error,
                new Regex(Regex.Escape("[BasisCilboxNetwork] No BasisNetworkAvatarCilboxBehaviour is bound to this interpreted networking instance; the operation was ignored.")));

            Assert.DoesNotThrow(() => BasisCilboxNetworkRedirect.NetworkMessageSend(
                proxy, null, Basis.Network.Core.DeliveryMethod.Unreliable, null));
            Assert.DoesNotThrow(() => BasisCilboxNetworkRedirect.NetworkMessageSendDirect(
                proxy, null, Basis.Network.Core.DeliveryMethod.Unreliable, null, true));
        }

        [Test]
        public void Dispatch_DropsDisabledProxyBeforeMethodLookup()
        {
            CilboxProxy proxy = root.AddComponent<CilboxProxy>();
            proxy.disabled = true;
            proxy.enabled = false;
            proxy.cls = new CilboxClass
            {
                methodNameToIndex = null,
                methods = null,
            };

            Assert.DoesNotThrow(() => InvokeDispatch(proxy, "OnNetworkMessage", null));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Dispatch_LogsArityMismatchAndDoesNotInterpret()
        {
            CilboxProxy proxy = root.AddComponent<CilboxProxy>();
            proxy.className = "TestNetworkScript";
            proxy.cls = new CilboxClass
            {
                methodNameToIndex = new System.Collections.Generic.Dictionary<string, uint>
                {
                    ["OnNetworkMessage"] = 0,
                },
                methods = new[]
                {
                    new CilboxMethod
                    {
                        methodName = "OnNetworkMessage",
                        signatureParameters = new[] { "sender" },
                        isStatic = false,
                    },
                },
            };

            LogAssert.Expect(
                LogType.Error,
                new Regex(Regex.Escape("[BasisCilboxNetwork] TestNetworkScript.OnNetworkMessage expected 1 arguments, got 0.")));

            InvokeDispatch(proxy, "OnNetworkMessage", null);
        }

        private static void AssertGenericOverride(Cilbox.Cilbox box)
        {
            Assert.IsTrue(
                box.GetTypeOverride(typeof(BasisNetworkBehaviour).FullName, out Type replacement));
            Assert.AreEqual(typeof(BasisNetworkCilboxBehaviour), replacement);
            Assert.IsTrue(typeof(BasisNetworkBehaviour).IsAssignableFrom(replacement));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RepeatedNetworkCallbacksAndHostLookup_DoNotAllocate(bool avatar)
        {
            var descriptor = new SerializedTypeDescriptor { assemblyName = "Assembly-CSharp", typeName = "NetworkAllocationProbe" };
            var parameters = new[]
            {
                new SerializedField { name = "sender", type = SerializedTypeDescriptorBuilder.FromNativeType(typeof(ushort)) },
                new SerializedField { name = "buffer", type = SerializedTypeDescriptorBuilder.FromNativeType(typeof(byte[])) },
                new SerializedField { name = "delivery", type = SerializedTypeDescriptorBuilder.FromNativeType(typeof(Basis.Network.Core.DeliveryMethod)) },
            };
            string callback = avatar ? "OnNetworkMessageReceived" : "OnNetworkMessage";
            var assembly = new SerializedAssembly
            {
                classes = new[]
                {
                    new SerializedClass
                    {
                        className = descriptor.typeName, staticFields = Array.Empty<SerializedField>(),
                        instanceFields = Array.Empty<SerializedField>(), baseClassNames = Array.Empty<string>(),
                        methods = new[]
                        {
                            new SerializedMethod
                            {
                                methodName = callback, fullSignature = "Void " + callback + "(UInt16, Byte[], DeliveryMethod)",
                                maxStack = 1, isVoid = true, body = new byte[] { 0x2a },
                                locals = Array.Empty<SerializedField>(), parameters = parameters,
                                exceptionHandlers = Array.Empty<SerializedExceptionHandler>(),
                            },
                        },
                    },
                },
                metadata = Array.Empty<SerializedMetadataToken>(), enums = Array.Empty<SerializedEnum>(),
            };
            var box = root.AddComponent<CilboxSceneBasis>();
            box.assemblyData = assembly.SerializeString();
            box.BoxInitialize();
            var proxy = root.AddComponent<CilboxProxy>();
            proxy.box = box;
            proxy.className = descriptor.typeName;
            proxy.cls = box.GetClass(descriptor.typeName);
            proxy.fields = Array.Empty<StackElement>();
            var normal = avatar ? null : root.AddComponent<BasisNetworkCilboxBehaviour>();
            var avatarHost = avatar ? root.AddComponent<BasisNetworkAvatarCilboxBehaviour>() : null;
            if (avatar) avatarHost.Bind(proxy);
            else normal.Bind(proxy);
            byte[] payload = { 1 };
            Action<ushort> invoke = sender =>
            {
                if (avatar)
                {
                    avatarHost.OnNetworkMessageReceived(sender, payload, Basis.Network.Core.DeliveryMethod.Sequenced);
                    BasisCilboxNetworkRedirect.AvatarGenericGetNetworkID(proxy);
                }
                else
                {
                    normal.OnNetworkMessage(sender, payload, Basis.Network.Core.DeliveryMethod.Sequenced);
                    BasisCilboxNetworkRedirect.GetNetworkID(proxy);
                }
            };
            invoke(0); // Initialize the interpreter's pool and callback lookup.
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (ushort i = 0; i < 1024; i++) invoke(i);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0, allocated, "Adapter callbacks and cached host lookup must not allocate per packet.");
            Assert.IsFalse(proxy.disabled);
        }

        private static void AssertAvatarGenericRedirect(
            CilboxAvatarBasis box,
            string methodName,
            Type[] parameters,
            string expectedRedirect)
        {
            // These unit tests resolve native signatures without loading a serialized
            // assembly. Supply the empty interpreted-type table normally built at load.
            box.classes ??= new Dictionary<string, int>();
            var descriptors = new SerializedTypeDescriptor[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                descriptors[i] = SerializedTypeDescriptorBuilder.FromNativeType(parameters[i]);
            }

            Assert.IsTrue(
                box.CheckMethodAllowed(
                    out MethodInfo redirect,
                    typeof(BasisNetworkCilboxBehaviour),
                    methodName,
                    descriptors,
                    Array.Empty<SerializedTypeDescriptor>(),
                    string.Empty));
            Assert.IsNotNull(redirect);
            Assert.AreEqual(expectedRedirect, redirect.Name);
        }

        private static void InvokeAttachNetworkBridges(GameObject contentRoot)
        {
            MethodInfo method = typeof(BasisCilboxBuildHook).GetMethod(
                "AttachNetworkBridges",
                BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(method);
            method.Invoke(null, new object[] { contentRoot });
        }

        private static void InvokeDispatch(CilboxProxy proxy, string methodName, object[] arguments)
        {
            Type dispatchType = typeof(BasisNetworkCilboxBehaviour).Assembly.GetType(
                "Basis.Shims.BasisCilboxNetworkDispatch");
            Assert.IsNotNull(dispatchType);

            MethodInfo method = dispatchType.GetMethod(
                "Invoke",
                BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(method);

            method.Invoke(null, new object[] { proxy, methodName, arguments });
        }
    }
}
