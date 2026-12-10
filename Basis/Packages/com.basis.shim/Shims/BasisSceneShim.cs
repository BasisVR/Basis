using System;
using Basis.Scripts.BasisSdk;
using Cilbox;

namespace Basis.Shims
{
	public static class BasisSceneShim
	{
		public static bool KeepMainScene(object self, bool respawn) => CilboxMainScene.Keep(self, respawn);
		public static void ReleaseMainScene(object self) => CilboxMainScene.Release(self);
		public static bool IsMainScene(object self) => CilboxMainScene.IsMain(self);
		public static bool IsMainSceneKept() => BasisSceneFactory.HeldMainScene != null;
	}
}

namespace Cilbox
{
	internal static class CilboxMainScene
	{
		private static bool Caller(object self, out CilboxProxy proxy, out CilboxSceneBasis box, out BasisScene scene)
		{
			proxy = self as CilboxProxy;
			box = proxy != null ? proxy.box as CilboxSceneBasis : null;
			scene = null;
			if (box == null || box.disabled || proxy.disabled)
			{
				return false;
			}
			return BasisScene.SceneTraversalFindBasisScene(proxy.gameObject.scene, out scene);
		}
		internal static bool Keep(object self, bool respawn)
		{
			if (!Caller(self, out CilboxProxy proxy, out CilboxSceneBasis box, out BasisScene scene) || box.interpreterAccountingDepth == 0)
			{
				return false;
			}
			Func<bool> stillValid = () => proxy != null && !proxy.disabled && proxy.box == box && !box.disabled;
			return BasisSceneFactory.HoldMainScene(scene, stillValid, respawn);
		}
		internal static void Release(object self)
		{
			if (!Caller(self, out _, out CilboxSceneBasis box, out BasisScene scene) || box.interpreterAccountingDepth == 0)
			{
				return;
			}
			BasisSceneFactory.ReleaseMainScene(scene);
		}
		internal static bool IsMain(object self)
		{
			return Caller(self, out _, out _, out BasisScene scene) && scene == BasisSceneFactory.BasisScene;
		}
	}
}
