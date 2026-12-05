using System.Collections;
using HVR.Freehand.Internal;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace HVR.Freehand.Tests
{
    // The packets of the other players' menus: a change of the hovered item alone is the one byte at MenuHoverAt (so PacketHover can stand for the whole menu), and PacketHover moves the hover of a shown menu.
    public class GhostPacketTests
    {
        private MenuHarness _m;

        [TearDown]
        public void TearDown()
        {
            LogAssert.ignoreFailingMessages = true;
            _m?.Dispose();
            _m = null;
        }

        [UnityTest]
        public IEnumerator AHoverChange_IsOnlyTheHoverByte_AndPacketHoverMovesTheHover()
        {
            yield return MenuHarness.Create(false, m => _m = m);
            yield return _m.Open(MenuHarness.Right);
            HVR.Freehand.Internal.FreehandMenuCore menu = _m.Menu;
            int hand = MenuHarness.Right;

            menu._hands[hand].Hover = 2;
            byte[] a = menu._mirror.BuildMenuPacket(hand, true);
            menu._hands[hand].Hover = -1;
            byte[] b = menu._mirror.BuildMenuPacket(hand, true);
            Assert.AreEqual(a.Length, b.Length);
            Assert.AreEqual(3, a[FreehandPacket.MenuHoverAt]);
            Assert.AreEqual(0, b[FreehandPacket.MenuHoverAt]);
            for (int i = 0; i < a.Length; i++)
            {
                if (i != FreehandPacket.MenuHoverAt) Assert.AreEqual(a[i], b[i], "byte " + i + " differs");
            }

            menu._mirror.OnNetMessageTest(77, b);
            int ghost = menu._ghostView._ghosts.Find(77 * 2 + hand);
            Assert.GreaterOrEqual(ghost, 0, "the menu is shown");
            Assert.AreEqual(-1, menu._ghostView._ghosts.State[ghost].Hover);
            menu._mirror.OnNetMessageTest(77, new byte[] { FreehandPacket.PacketHover, (byte)hand, 3 });
            Assert.AreEqual(2, menu._ghostView._ghosts.State[ghost].Hover);
            menu._ghostView.FreeGhost(ghost);
        }

        [UnityTest]
        public IEnumerator TheCursorIsSent_AndTheOthersGlideToIt()
        {
            yield return MenuHarness.Create(false, m => _m = m);
            yield return _m.Open(MenuHarness.Right);
            yield return _m.AimAtSlot(MenuHarness.Right, 1);
            HVR.Freehand.Internal.FreehandMenuCore menu = _m.Menu;
            int hand = MenuHarness.Right;
            menu._mirror.OnNetMessageTest(77, menu._mirror.BuildMenuPacket(hand, true));
            int ghost = menu._ghostView._ghosts.Find(77 * 2 + hand);
            Assert.GreaterOrEqual(ghost, 0, "the menu is shown");
            FreehandGhostState state = menu._ghostView._ghosts.State[ghost];
            Assert.AreEqual(0f, state.CursorSize, "no cursor until it is said");

            byte[] packet = new byte[FreehandPacket.CursorBytes];
            menu._mirror.WriteCursorPacket(hand, packet);
            Assert.AreEqual(FreehandPacket.PacketCursor, packet[0]);
            Assert.Greater(packet[2], 0, "the cursor is shown");
            menu._mirror.OnNetMessageTest(77, packet);
            Assert.IsTrue(menu._view.Cursor(hand, out UnityEngine.Vector3 mine, out _));
            UnityEngine.Vector3 theirs = state.Start + state.MenuRot * state.CursorTo * state.MScale;
            Assert.Less(UnityEngine.Vector3.Distance(mine, theirs), 0.002f, "at the same place");
            Assert.AreEqual(state.CursorTo, state.CursorFrom, "a cursor that appears is there at once");
            yield return _m.Frames(2);
            UnityEngine.Transform dot = menu.menuDotsRoot.parent.Find("MenuGhostDot" + ghost);
            Assert.IsNotNull(dot);
            Assert.IsTrue(dot.gameObject.activeSelf, "and drawn");
            UnityEngine.Vector3 centre = state.Start + state.Normal * state.Radius;
            Assert.Less(UnityEngine.Vector3.Angle(dot.forward, dot.position - centre), 0.1f, "lying on the sphere of that menu");
            Assert.AreEqual((dot.position - centre).magnitude, dot.localScale.z, 1e-4f);

            // moved: it glides there over CursorSeconds
            UnityEngine.Vector3 from = state.CursorTo, to = from + new UnityEngine.Vector3(0.1f, 0f, 0f);
            menu._ghostView._ghosts.ApplyCursor(77 * 2 + hand, 1f, to, 10f);
            Assert.AreEqual(from.x + 0.05f, state.CursorNow(10f + FreehandPacket.CursorSeconds * 0.5f).x, 1e-4f);
            Assert.AreEqual(to.x, state.CursorNow(10f + FreehandPacket.CursorSeconds * 3f).x, 1e-4f);

            // gone
            byte[] none = { FreehandPacket.PacketCursor, (byte)hand, 0, 0, 0, 0, 0, 0, 0 };
            menu._mirror.OnNetMessageTest(77, none);
            yield return _m.Frames(2);
            Assert.IsFalse(dot.gameObject.activeSelf);
            menu._ghostView.FreeGhost(ghost);
        }

        // A settled menu (not drawn again) still follows a new hover and a change of this player's language.
        [UnityTest]
        public IEnumerator ASettledMenu_FollowsAHoverAndTheLanguage()
        {
            yield return MenuHarness.Create(false, m => _m = m);
            yield return _m.Open(MenuHarness.Right);
            yield return _m.ClickLabel("Options", MenuHarness.Right);
            HVR.Freehand.Internal.FreehandMenuCore menu = _m.Menu;
            int hand = MenuHarness.Right;
            menu._hands[hand].Hover = -1;
            menu._mirror.OnNetMessageTest(77, menu._mirror.BuildMenuPacket(hand, true));
            int ghost = menu._ghostView._ghosts.Find(77 * 2 + hand);
            float until = UnityEngine.Time.time + FreehandGhostView.GhostSettleSeconds + 0.3f;
            while (UnityEngine.Time.time < until) yield return _m.Frames(1);   // (drawn every frame, then settled)
            string before = GhostTexts(menu, ghost);
            StringAssert.Contains("Options", before);

            menu._mirror.OnNetMessageTest(77, new byte[] { FreehandPacket.PacketHover, (byte)hand, 2 });
            yield return _m.Frames(20);
            Assert.Greater(menu._ghostView._ghosts.Anim[ghost * FreehandNetSlots.Slots + 1], 0.5f, "the hovered item grows");

            global::Basis.BasisUI.BasisLocalization.LoadLanguage("ja");   // (the framework's language: the menu follows it)
            yield return _m.Frames(2);
            string after = GhostTexts(menu, ghost);
            global::Basis.BasisUI.BasisLocalization.LoadLanguage("en");
            Assert.AreNotEqual(before, after, "written again in the new language");
            menu._ghostView.FreeGhost(ghost);
        }

        private static string GhostTexts(HVR.Freehand.Internal.FreehandMenuCore menu, int ghost)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = ghost * FreehandSlots.Slots * 2; i < (ghost + 1) * FreehandSlots.Slots * 2; i++)
            {
                TMPro.TextMeshPro t = menu._ghostView._ghostText[i];
                if (t != null && t.gameObject.activeSelf) sb.Append(t.text).Append('|');
            }
            return sb.ToString();
        }
    }
}
