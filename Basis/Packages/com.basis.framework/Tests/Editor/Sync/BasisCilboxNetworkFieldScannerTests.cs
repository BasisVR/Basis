using System;
using System.Reflection;
using Basis;
using Basis.Shims;
using NUnit.Framework;

namespace Basis.Tests.Sync
{
    public sealed class BasisCilboxNetworkFieldScannerTests
    {
        private sealed class DirectField : BasisNetworkBehaviour
        {
            public bool Read() => HasNetworkID;
        }

        private sealed class BaseParameter : BasisNetworkBehaviour
        {
            public bool Read() => ReadState(this);
            private static bool ReadState(BasisNetworkBehaviour target) => target.HasNetworkID;
        }

        private sealed class BaseReturn : BasisNetworkBehaviour
        {
            private BasisNetworkBehaviour Self() => this;
            public bool Read() => Self().HasNetworkID;
        }

        private abstract class Intermediate : BasisNetworkBehaviour
        {
            public bool ReadState() => HasNetworkID;
        }

        private sealed class InheritedHelper : Intermediate
        {
            public bool Read() => ReadState();
        }

        private static class Helper
        {
            public static bool ReadState(BasisNetworkBehaviour target) => target.HasNetworkID;
            public static BasisNetworkBehaviour Identity(BasisNetworkBehaviour target) => target;
            public static BasisNetworkBehaviour RecursiveIdentity(BasisNetworkBehaviour target, int count)
                => count > 0 ? RecursiveIdentity(target, count - 1) : target;
            public static void Consume(BasisNetworkBehaviour target) { }
            public static BasisNetworkBehaviour[] ArrayOf(BasisNetworkBehaviour target) => new[] { target };
        }

        private sealed class ExternalHelper : BasisNetworkBehaviour
        {
            public bool Read() => Helper.ReadState(this);
        }

        private sealed class ArrayAlias : BasisNetworkBehaviour
        {
            public bool Read()
            {
                var targets = new BasisNetworkBehaviour[] { this };
                return targets[0].HasNetworkID;
            }
        }

        private sealed class RecursiveHelper : BasisNetworkBehaviour
        {
            public bool Read() => Helper.RecursiveIdentity(this, 3).HasNetworkID;
        }

        private sealed class NativeHelper : BasisNetworkBehaviour
        {
            public BasisNetworkShim Shim;
            public bool Read() => Helper.ReadState(Shim);
        }

        private sealed class NativeArray : BasisNetworkBehaviour
        {
            public BasisNetworkShim Shim;
            public bool Read()
            {
                var targets = new BasisNetworkBehaviour[] { Shim };
                return targets[0].HasNetworkID;
            }
        }

        private sealed class SafeBranch : BasisNetworkBehaviour
        {
            public BasisNetworkShim Shim;
            public bool Read(bool flag)
            {
                BasisNetworkBehaviour target = Shim;
                if (flag)
                {
                    target = this;
                    Helper.Consume(target);
                    return false;
                }
                return target.HasNetworkID;
            }
        }

        private sealed class SharedHelper : BasisNetworkBehaviour
        {
            public BasisNetworkShim Shim;
            public bool Read()
            {
                // A summary for Identity(this) must not taint Identity(Shim).
                Helper.Consume(Helper.Identity(this));
                return Helper.Identity(Shim).HasNetworkID;
            }
        }

        private sealed class ConditionalAlias : BasisNetworkBehaviour
        {
            public BasisNetworkShim Shim;
            public bool Read(bool flag) => (flag ? (BasisNetworkBehaviour)this : Shim).HasNetworkID;
        }

        private sealed class LoopAlias : BasisNetworkBehaviour
        {
            public BasisNetworkShim Shim;
            public bool Read(int count)
            {
                BasisNetworkBehaviour target = Shim;
                while (count-- > 0) target = this;
                return target.HasNetworkID;
            }
        }

        private sealed class SupportedThisMethods : BasisNetworkBehaviour
        {
            private SupportedThisMethods Self() => this;
            public bool Read() => Self().IsLocalOwner();
        }

        private sealed class SharedArrayHelper : BasisNetworkBehaviour
        {
            public BasisNetworkShim Shim;
            public bool Read()
            {
                Helper.Consume(Helper.ArrayOf(this)[0]);
                return Helper.ArrayOf(Shim)[0].HasNetworkID;
            }
        }

        private sealed class NativeRecursiveHelper : BasisNetworkBehaviour
        {
            public BasisNetworkShim Shim;
            public bool Read() => Helper.RecursiveIdentity(Shim, 3).HasNetworkID;
        }

        private sealed class SafeFinally : BasisNetworkBehaviour
        {
            public BasisNetworkShim Shim;
            public bool Read()
            {
                BasisNetworkBehaviour target = this;
                try { Helper.Consume(target); }
                finally { target = Shim; }
                return target.HasNetworkID;
            }
        }

        private abstract class VirtualHelperBase : BasisNetworkBehaviour
        {
            protected abstract BasisNetworkBehaviour Self();
            public bool Read() => Self().HasNetworkID;
        }

        private sealed class VirtualHelper : VirtualHelperBase
        {
            protected override BasisNetworkBehaviour Self() => this;
        }

        [TestCase(typeof(DirectField))]
        [TestCase(typeof(BaseParameter))]
        [TestCase(typeof(BaseReturn))]
        [TestCase(typeof(InheritedHelper))]
        [TestCase(typeof(ExternalHelper))]
        [TestCase(typeof(ArrayAlias))]
        [TestCase(typeof(RecursiveHelper))]
        [TestCase(typeof(ConditionalAlias))]
        [TestCase(typeof(LoopAlias))]
        [TestCase(typeof(VirtualHelper))]
        public void RejectsInheritedStateFieldsOnInterpretedReceivers(Type script)
        {
            Assert.IsTrue(Scan(script, out string fields));
            StringAssert.Contains(nameof(BasisNetworkBehaviour.HasNetworkID), fields);
        }

        [TestCase(typeof(NativeHelper))]
        [TestCase(typeof(NativeArray))]
        [TestCase(typeof(SafeBranch))]
        [TestCase(typeof(SharedHelper))]
        [TestCase(typeof(SupportedThisMethods))]
        [TestCase(typeof(SharedArrayHelper))]
        [TestCase(typeof(NativeRecursiveHelper))]
        [TestCase(typeof(SafeFinally))]
        public void AllowsNativeStateReadsAndSupportedUsesOfThis(Type script)
        {
            Assert.IsFalse(Scan(script, out string fields), fields);
            Assert.IsNull(fields);
        }

        private static bool Scan(Type script, out string fields)
        {
            Type scanner = typeof(BasisCilboxBuildHook).Assembly.GetType("Basis.Shims.Editor.BasisCilboxScriptScanner");
            Assert.IsNotNull(scanner);
            MethodInfo method = scanner.GetMethod("UsesUnsupportedInheritedNetworkStateField", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(method);
            var arguments = new object[] { script, null };
            bool result = (bool)method.Invoke(null, arguments);
            fields = (string)arguments[1];
            return result;
        }
    }
}
