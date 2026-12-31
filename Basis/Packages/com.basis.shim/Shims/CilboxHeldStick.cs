using System.Collections.Generic;
using Basis.BasisUI;
using Basis.Scripts.BasisSdk;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.TransformBinders.BoneControl;
using Basis.Shims;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Cilbox
{
	/// <summary>
	/// Something held at a distance is moved with the stick of the hand that holds it, unless its own script uses that stick. A script that
	/// reads it is noticed here, and the stick is left to it for the rest of the hold.
	/// </summary>
	[AutoStaticsCleanup]
	internal static partial class CilboxHeldStick
	{
		private static BasisPickupInteractable[] held = new BasisPickupInteractable[2];
		private static List<CilboxProxy>[] scripts = new List<CilboxProxy>[] { new List<CilboxProxy>(), new List<CilboxProxy>() };
		private static readonly List<CilboxProxy> found = new List<CilboxProxy>();

		/// <summary>A script running now reads the stick. The call does not say which one, only its box shows.</summary>
		internal static void Read(BasisControllerHand hand)
		{
			if (!IsWanted(hand)) return;
			foreach (CilboxProxy script in scripts[(int)hand])
			{
				if (script == null || !(script.box is CilboxBasisCommon box) || box == null || box.interpreterAccountingDepth == 0) continue;
				held[(int)hand].LeaveStickToScript();
				return;
			}
		}

		internal static void Read(BasisControllerHand hand, CilboxProxy reader)
		{
			if (IsWanted(hand) && scripts[(int)hand].Contains(reader)) held[(int)hand].LeaveStickToScript();
		}

		private static bool IsWanted(BasisControllerHand hand)
		{
			if (hand < BasisControllerHand.Left || hand > BasisControllerHand.Right) return false;
			BasisPickupInteractable holds = BasisPanelJoystickBind.Held(hand == BasisControllerHand.Left ? BasisBoneTrackedRole.LeftHand : BasisBoneTrackedRole.RightHand).Holder;
			ref BasisPickupInteractable known = ref held[(int)hand];
			if (ReferenceEquals(known, holds)) return holds != null;
			known = holds;
			scripts[(int)hand].Clear();
			if (holds == null) return false;
			Collect(holds.gameObject, scripts[(int)hand]);
			return true;
		}

		/// <summary>The scripts of the whole prop, or those on the object itself, above it and below it in a world.</summary>
		private static void Collect(GameObject holds, List<CilboxProxy> into)
		{
			GameObject root = holds;
			if (BasisContent.TryResolve(holds, out BasisContentBase content) && !(content is BasisScene)) root = content.gameObject;
			else
			{
				holds.GetComponentsInParent(true, found);
				into.AddRange(found);
			}
			root.GetComponentsInChildren(true, found);
			into.AddRange(found);
			found.Clear();
		}
	}
}
