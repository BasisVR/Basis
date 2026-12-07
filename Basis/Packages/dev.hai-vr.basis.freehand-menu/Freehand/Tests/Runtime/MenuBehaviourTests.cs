using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.TransformBinders.BoneControl;
using HVR.Freehand.Internal;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace HVR.Freehand.Tests
{
    // Behaviour of the menu as the player sees it, in VR and on desktop (see MenuHarness). Written before the restructure of FreehandMenu: they must pass before and after it.
    // Golden pictures (Picture_*) record every visible object of the menu; see Golden for how to update them after an intended change.
    public class MenuBehaviourTests
    {
        private const int R = MenuHarness.Right;
        private const int L = MenuHarness.Left;
        private const string Uuid = "7d3c1f0a-5b2e-4c8d-9e6f-1a2b3c4d5e6f";
        private static readonly string[] MainItems = { "Avatar", "Options", "Favourites", "Tracking" };

        private readonly List<string> _ours = new List<string>();
        private MenuHarness _m;

        [SetUp]
        public void SetUp()
        {
            _ours.Clear();
            LogAssert.ignoreFailingMessages = true;
            Application.logMessageReceived += OnLog;
        }

        [TearDown]
        public void TearDown()
        {
            LogAssert.ignoreFailingMessages = true;
            Application.logMessageReceived -= OnLog;
            _m?.Dispose();
            _m = null;
            Assert.IsEmpty(_ours, "errors of the Freehand package:\n" + string.Join("\n---\n", _ours));
        }

        private void OnLog(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            if ((message + stack).Contains("HVR.Freehand") || (message + stack).Contains("FreehandMenu")) _ours.Add(type + ": " + message + "\n" + stack);
        }

        private IEnumerator Start(bool desktop)
        {
            LogAssert.ignoreFailingMessages = true;
            yield return MenuHarness.Create(desktop, m => _m = m);
        }

        private string Shown(int h = R) => "\nShown:\n" + _m.Describe(h);

        // Goes back to the main menu with the first breadcrumb (Home).
        private IEnumerator Home(int h = R)
        {
            if (_m.Find(h, 55) != null) yield return _m.ClickSlot(55, h);
            Assert.AreEqual("Freehand menu", _m.Title(h), "back on the main menu" + Shown(h));
        }

        // The value of the settings row whose label is `label`.
        private string RowValue(string label, int h = R)
        {
            MenuHarness.Shown row = _m.FindLabel(h, label);
            Assert.IsNotNull(row, "no row \"" + label + "\"" + Shown(h));
            return _m.Value(h, row.Slot);
        }

        // ================================================================== the public API of the shim must not change

        [Test]
        public void PublicApi_IsUnchanged()
        {
            Golden.Check("public-api", PublicApi());
        }

        private static string PublicApi()
        {
            const BindingFlags all = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            StringBuilder sb = new StringBuilder();
            IEnumerable<System.Type> types = typeof(BasisFreehandMenuShim).Assembly.GetExportedTypes().OrderBy(t => t.FullName, System.StringComparer.Ordinal);
            foreach (System.Type t in types)
            {
                string kind = t.IsEnum ? "enum" : t.IsInterface ? "interface" : t.IsValueType ? "struct" : (t.IsAbstract && t.IsSealed ? "static class" : (t.IsSealed ? "sealed class" : "class"));
                sb.Append(kind).Append(' ').Append(t.FullName);
                if (t.BaseType != null && t.BaseType != typeof(object) && t.BaseType != typeof(System.Enum) && t.BaseType != typeof(System.ValueType)) sb.Append(" : ").Append(TypeName(t.BaseType));
                foreach (System.Type i in t.GetInterfaces().OrderBy(i => i.FullName, System.StringComparer.Ordinal)) sb.Append(", ").Append(TypeName(i));
                sb.Append('\n');
                List<string> members = new List<string>();
                if (t.IsEnum)
                {
                    sb.Append("  underlying ").Append(TypeName(System.Enum.GetUnderlyingType(t))).Append(t.GetCustomAttributes(typeof(System.FlagsAttribute), false).Length > 0 ? " [Flags]" : "").Append('\n');
                    foreach (string n in System.Enum.GetNames(t)) members.Add("  " + n + " = " + System.Convert.ToInt64(System.Enum.Parse(t, n)));
                }
                else
                {
                    foreach (MemberInfo mi in t.GetMembers(all))
                    {
                        switch (mi)
                        {
                            case FieldInfo f: members.Add("  field " + (f.IsStatic ? "static " : "") + (f.IsLiteral ? "const " : f.IsInitOnly ? "readonly " : "") + TypeName(f.FieldType) + " " + f.Name + (f.IsLiteral ? " = " + f.GetRawConstantValue() : "")); break;
                            case PropertyInfo p:
                                MethodInfo g = p.GetGetMethod(), s = p.GetSetMethod();
                                ParameterInfo[] ix = p.GetIndexParameters();
                                members.Add("  property " + ((g ?? s).IsStatic ? "static " : "") + TypeName(p.PropertyType) + " " + p.Name + (ix.Length > 0 ? Params(ix) : "") + " {" + (g != null ? " get;" : "") + (s != null ? " set;" : "") + " }"); break;
                            case EventInfo e: members.Add("  event " + TypeName(e.EventHandlerType) + " " + e.Name); break;
                            case ConstructorInfo c: members.Add("  ctor" + Params(c.GetParameters())); break;
                            case MethodInfo m when !m.IsSpecialName: members.Add("  method " + (m.IsStatic ? "static " : "") + (m.IsVirtual && !m.IsFinal ? "virtual " : "") + TypeName(m.ReturnType) + " " + m.Name + Params(m.GetParameters())); break;
                        }
                    }
                }
                members.Sort(System.StringComparer.Ordinal);
                foreach (string m in members) sb.Append(m).Append('\n');
            }
            return sb.ToString();
        }

        private static string Params(ParameterInfo[] ps)
        {
            return "(" + string.Join(", ", ps.Select(p => (p.IsOut ? "out " : p.ParameterType.IsByRef ? "ref " : "") + TypeName(p.ParameterType.IsByRef ? p.ParameterType.GetElementType() : p.ParameterType) + " " + p.Name + (p.HasDefaultValue ? " = " + (p.DefaultValue ?? "null") : ""))) + ")";
        }

        private static string TypeName(System.Type t)
        {
            if (t.IsArray) return TypeName(t.GetElementType()) + "[]";
            if (!t.IsGenericType) return t.FullName ?? t.Name;
            string n = t.GetGenericTypeDefinition().FullName;
            n = n.Substring(0, n.IndexOf('`'));
            return n + "<" + string.Join(", ", t.GetGenericArguments().Select(TypeName)) + ">";
        }

        // ================================================================== opening, closing, navigating

        [UnityTest]
        public IEnumerator Vr_OpenRightHand_ShowsTheMainMenu()
        {
            yield return Start(false);
            Assert.IsFalse(_m.IsOpen(R), "closed at first");
            yield return _m.Open(R);
            CollectionAssert.AreEqual(MainItems, _m.ItemLabels(R), Shown());
            Assert.AreEqual("Freehand menu", _m.Title(R));
            Assert.IsFalse(_m.IsOpen(L), "the other hand's menu stays closed");
            Assert.IsNull(_m.Label(R, MenuHarness.SlotBack), "no Back on the main menu");
            yield return _m.Close(R);
            Assert.IsFalse(_m.IsOpen(R), "closed again" + Shown());
        }

        [UnityTest]
        public IEnumerator Desktop_R_ShowsTheMainMenu()
        {
            yield return Start(true);
            yield return _m.Open();
            CollectionAssert.AreEqual(MainItems, _m.ItemLabels(R), Shown());
            yield return _m.Close();
            Assert.IsFalse(_m.IsOpen(R));
        }

        [UnityTest]
        public IEnumerator Vr_OptionsAndBack()
        {
            yield return Start(false);
            yield return _m.Open(R);
            yield return _m.ClickLabel("Options");
            Assert.AreEqual("Back", _m.Label(R, MenuHarness.SlotBack), Shown());
            Assert.AreEqual("Options", _m.Title(R));
            yield return _m.ClickSlot(MenuHarness.SlotBack);
            CollectionAssert.AreEqual(MainItems, _m.ItemLabels(R), Shown());
        }

        [UnityTest]
        public IEnumerator Desktop_OptionsAndBack()
        {
            yield return Start(true);
            yield return _m.Open();
            yield return _m.ClickLabel("Options");
            Assert.AreEqual("Options", _m.Title(R), Shown());
            yield return _m.ClickSlot(MenuHarness.SlotBack);
            CollectionAssert.AreEqual(MainItems, _m.ItemLabels(R));
        }

        [UnityTest]
        public IEnumerator Vr_TheTwoHandsHaveTheirOwnMenus()
        {
            yield return Start(false);
            yield return _m.Open(L);
            yield return _m.Open(R);
            yield return _m.ClickLabel("Options", L);
            Assert.AreEqual("Options", _m.Title(L), Shown(L));
            Assert.AreEqual("Freehand menu", _m.Title(R), "the right hand's menu did not move" + Shown(R));
        }

        // Frames (the menu only ticks in them) until a bit more than the hold time has passed.
        private IEnumerator LongPress()
        {
            float until = Time.unscaledTime + FreehandMainMenuHold.HoldSeconds + 0.4f;
            while (Time.unscaledTime < until) yield return _m.Frames(1);
        }

        // ---- desktop: field of view ----

        [UnityTest]
        public IEnumerator Desktop_TheMenuCoversTheSameScreenSpace_AtAnyFieldOfView()
        {
            yield return Start(true);
            yield return _m.Open(R);
            float referenceScale = _m.Menu._hands[R].MScale;
            Vector2 reference = OnScreen();
            foreach (float fov in new[] { 40f, 110f, 75f })
            {
                _m.Camera.fieldOfView = fov;   // while the menu is open
                yield return _m.Frames(2);
                Assert.AreEqual(referenceScale * FreehandLayoutEngine.DesktopFovScale(fov), _m.Menu._hands[R].MScale, 1e-5f);
                Assert.Less(Vector2.Distance(reference, OnScreen()), 0.5f, "pixels, at " + fov);
            }
        }

        // Where a point of the menu's plane, 0.1 to the right of and above its start at menu scale 1, is on the screen, in pixels from the start.
        private Vector2 OnScreen()
        {
            var state = _m.Menu._hands[R];
            Vector3 offset = state.MenuRot * new Vector3(0.1f, 0.1f, 0f) * state.MScale;
            return _m.Camera.WorldToScreenPoint(state.Start + offset) - _m.Camera.WorldToScreenPoint(state.Start);
        }

        // ---- how the menu is opened (FreehandOpenSettings: only in Basis' Settings) ----

        [UnityTest]
        public IEnumerator Vr_ALeftStickThatDoesNotOpen_StillClosesTheMenuItOpened()
        {
            yield return Start(false);
            yield return _m.Open(L);
            Assert.IsTrue(_m.IsOpen(L));
            _m.Menu._settings._open.LeftStick = false;
            yield return _m.Close(L);
            Assert.IsFalse(_m.IsOpen(L), "the left stick closes what it opened");
            yield return _m.Open(L);
            Assert.IsFalse(_m.IsOpen(L), "and does not open it again while it is off");
        }

        [UnityTest]
        public IEnumerator Vr_TheRightStick_CanBeSwitchedOff()
        {
            yield return Start(false);
            _m.Menu._settings._open.RightStick = false;
            yield return _m.Open(R);
            Assert.IsFalse(_m.IsOpen(R));
        }

        [UnityTest]
        public IEnumerator Desktop_TheRKey_CanBeSwitchedOff()
        {
            yield return Start(true);
            _m.Menu._settings._open.RKey = false;
            yield return _m.Open(R);
            Assert.IsFalse(_m.IsOpen(R));
        }

        [UnityTest]
        public IEnumerator Vr_HoldingTheMainMenuButton_TogglesTheMenuOfItsHand()
        {
            yield return Start(false);
            _m.Input.Left.Secondary = true;
            yield return LongPress();
            _m.Input.Left.Secondary = false;
            yield return _m.Settle();
            Assert.IsTrue(_m.IsOpen(L), "the button is on the left hand");
            Assert.IsFalse(_m.IsOpen(R));
            _m.Input.Left.Secondary = true;
            yield return LongPress();
            _m.Input.Left.Secondary = false;
            yield return _m.Settle();
            Assert.IsFalse(_m.IsOpen(L), "a second long press closes it");
        }

        [UnityTest]
        public IEnumerator Vr_ATapOnTheMainMenuButton_DoesNotOpenTheMenu_AndTheSwitchTurnsHoldingOff()
        {
            yield return Start(false);
            _m.Input.Left.Secondary = true;
            yield return _m.Frames(5);
            _m.Input.Left.Secondary = false;
            yield return _m.Settle();
            Assert.IsFalse(_m.IsOpen(L), "a short press is Basis' own");
            _m.Menu._settings._open.HoldMainMenu = false;
            _m.Input.Left.Secondary = true;
            yield return LongPress();
            _m.Input.Left.Secondary = false;
            yield return _m.Settle();
            Assert.IsFalse(_m.IsOpen(L), "holding does nothing when it is off");
        }

        [UnityTest]
        public IEnumerator Desktop_HoldingTheMainMenuKey_TogglesTheRightMenu()
        {
            yield return Start(true);
            _m.Input.MainMenuKey = true;
            yield return LongPress();
            _m.Input.MainMenuKey = false;
            yield return _m.Settle();
            Assert.IsTrue(_m.IsOpen(R));
        }

        [UnityTest]
        public IEnumerator Vr_OpeningAgain_ShowsTheLastPage()
        {
            yield return Start(false);
            yield return _m.Open(R);
            yield return _m.ClickLabel("Options");
            yield return _m.Close(R);
            Assert.IsFalse(_m.IsOpen(R));
            yield return _m.Open(R);
            Assert.AreEqual("Options", _m.Title(R), Shown());
        }

        [UnityTest]
        public IEnumerator Vr_CloseButton_Closes()
        {
            yield return Start(false);
            yield return _m.Open(R);
            yield return _m.ClickLabel("Options");
            Assert.IsNotNull(_m.Find(R, MenuHarness.SlotClose), "the close button is shown" + Shown());
            yield return _m.ClickSlot(MenuHarness.SlotClose);
            Assert.IsFalse(_m.IsOpen(R), "closed by the x" + Shown());
            yield return _m.Open(R);
            Assert.AreEqual("Options", _m.Title(R), "it opens again on the same page");
        }

        [UnityTest]
        public IEnumerator Vr_Breadcrumb_GoesBackSeveralPages()
        {
            yield return Start(false);
            yield return _m.Open(R);
            yield return _m.ClickLabel("Options");
            yield return _m.ClickLabel("Appearance");
            Assert.AreEqual("Appearance", _m.Title(R), Shown());
            Assert.IsNotNull(_m.Find(R, 55), "a breadcrumb for Home" + Shown());
            Assert.IsNotNull(_m.Find(R, 56), "a breadcrumb for Options" + Shown());
            yield return _m.ClickSlot(56);
            Assert.AreEqual("Options", _m.Title(R), "the second crumb goes back to Options" + Shown());
            yield return _m.ClickLabel("Appearance");
            yield return _m.ClickSlot(55);
            Assert.AreEqual("Freehand menu", _m.Title(R), "the first crumb goes home" + Shown());
        }

        [UnityTest]
        public IEnumerator Vr_HoldAndRelease_OpensAPage()
        {
            yield return Start(false);
            _m.TurnHoldClickOn();
            yield return _m.HoldAndRelease(1);   // Options
            yield return _m.Settle();
            Assert.IsTrue(_m.IsOpen(R), "a page opener keeps the menu open");
            Assert.AreEqual("Options", _m.Title(R), Shown());
        }

        [UnityTest]
        public IEnumerator Desktop_HoldAndRelease_OpensAPage()
        {
            yield return Start(true);
            _m.TurnHoldClickOn();
            yield return _m.HoldAndRelease(1);
            yield return _m.Settle();
            Assert.AreEqual("Options", _m.Title(R), Shown());
        }

        [UnityTest]
        public IEnumerator Vr_HoldAndRelease_IsDisabled_NoRowAndReleasingDoesNothing()
        {
            yield return Start(false);
            yield return _m.Open(R);
            yield return _m.ClickLabel("Options");
            Assert.IsNull(_m.FindLabel(R, "Alyx-style weapon switch"), "the option has no row" + Shown());
            yield return _m.ClickSlot(MenuHarness.SlotBack);
            yield return _m.Close(R);
            yield return _m.HoldAndRelease(1);
            yield return _m.Settle();
            Assert.AreEqual("Freehand menu", _m.Title(R), "releasing over Options did nothing" + Shown());
        }

        // ================================================================== what the menu holds of the player while it is open

        [UnityTest]
        public IEnumerator Desktop_TheCameraIsFrozenWhileOpen()
        {
            yield return Start(true);
            Assert.IsFalse(FreehandLocks.IsLocking(FreehandPlayerLock.LookRotation));
            yield return _m.Open();
            Assert.IsTrue(FreehandLocks.IsLocking(FreehandPlayerLock.LookRotation), "look rotation locked while the menu is open");
            Assert.IsTrue(BasisHandBlocks.IsBlocked(0, BasisHandBlockKind.Raycast) && BasisHandBlocks.IsBlocked(1, BasisHandBlockKind.Raycast), "desktop: both hands' raycasts are blocked");
            yield return _m.Close();
            Assert.IsFalse(FreehandLocks.IsLocking(FreehandPlayerLock.LookRotation), "released when it closes");
            Assert.IsFalse(BasisHandBlocks.IsBlocked(1, BasisHandBlockKind.Raycast));
        }

        [UnityTest]
        public IEnumerator Vr_TheHandIsBlockedWhileItsMenuIsOpen()
        {
            yield return Start(false);
            yield return _m.Open(R);
            Assert.IsTrue(BasisHandBlocks.IsBlocked(1, BasisHandBlockKind.Raycast), "the right hand's raycast is blocked");
            Assert.IsTrue(BasisHandBlocks.IsBlocked(1, BasisHandBlockKind.Pickup), "and its pickups");
            Assert.IsFalse(BasisHandBlocks.IsBlocked(0, BasisHandBlockKind.Raycast), "not the left hand");
            Assert.IsFalse(FreehandLocks.IsLocking(FreehandPlayerLock.LookRotation), "VR: the head is never locked");
            yield return _m.Close(R);
            Assert.IsFalse(BasisHandBlocks.IsBlocked(1, BasisHandBlockKind.Raycast), "released when it closes");
        }

        [UnityTest]
        public IEnumerator Vr_AnOpenMenu_QuietsOnlyTheStickOfItsHand()
        {
            yield return Start(false);
            var move = BasisActionDriver.ActionId.SetMovementVectorFromPrimary2DAxis;
            var turn = BasisActionDriver.ActionId.RotateFromPrimary2DAxis;
            var left = BasisBoneTrackedRole.LeftHand;
            var right = BasisBoneTrackedRole.RightHand;
            var before = new List<(BasisActionDriver.ActionId, BasisBoneTrackedRole)>();
            foreach (var action in new[] { move, turn })
                foreach (var role in BasisActionDriver.GetBindings(action).ToList()) { before.Add((action, role)); BasisActionDriver.Unbind(action, role); }
            try
            {
                BasisActionDriver.Bind(move, left);
                BasisActionDriver.Bind(turn, right);
                Assert.AreEqual("", Quiet(), "nothing while no menu is open");
                yield return _m.Open(R);
                Assert.AreEqual("right", Quiet(), "the right menu: the right stick");
                Assert.IsFalse(FreehandLocks.IsLocking(FreehandPlayerLock.Movement), "no lock on the locomotion");
                yield return _m.ClickLabel("Options");
                yield return _m.ClickLabel("Allow thumbstick select");
                Assert.AreEqual("right", Quiet(), "the same with thumbstick select");
                Assert.IsFalse(FreehandLocks.IsLocking(FreehandPlayerLock.Movement), "and still no lock");
                yield return _m.Open(L);
                Assert.AreEqual("left right", Quiet(), "both menus");
                yield return _m.Close(R);
                Assert.AreEqual("left", Quiet(), "the left menu: the left stick");
                var stick = _m.Input.Hand(HVR.Freehand.Internal.FreehandControllerHand.Left);
                stick.Stick = new Vector2(0f, 1f);
                yield return _m.Close(L);
                Assert.IsFalse(_m.IsOpen(L), "closed" + Shown());
                Assert.AreEqual("left", Quiet(), "a stick still held when the menu closes stays quiet");
                stick.Stick = Vector2.zero;
                yield return _m.Frames(3);
                Assert.AreEqual("", Quiet(), "given back once at rest");
                BasisActionDriver.Unbind(move, left);
                BasisActionDriver.Bind(move, right);
                yield return _m.Open(R);
                Assert.AreEqual("right", Quiet(), "rebound: the right stick is still the one quiet");
                yield return _m.Close(R);
                yield return _m.Open(L);
                Assert.AreEqual("left", Quiet(), "and the left stick, whatever it is bound to");
            }
            finally
            {
                foreach (var action in new[] { move, turn })
                    foreach (var role in BasisActionDriver.GetBindings(action).ToList()) BasisActionDriver.Unbind(action, role);
                foreach (var (action, role) in before) BasisActionDriver.Bind(action, role);
            }
        }

        private string Quiet()
        {
            bool left = FreehandLocks.IsLocking(FreehandPlayerLock.LeftThumbstick);
            bool right = FreehandLocks.IsLocking(FreehandPlayerLock.RightThumbstick);
            return ((left ? "left " : "") + (right ? "right" : "")).Trim();
        }

        // ================================================================== options

        [UnityTest]
        public IEnumerator Vr_OptionsPage_Rows()
        {
            yield return Start(false);
            yield return _m.Open(R);
            yield return _m.ClickLabel("Options");
            string[] labels = { "Bookmarks", "Appearance", "Snap sliders", "Allow thumbstick select", "Show menu to other users", "Show other users' menus", "Menu sound", "Debug", "User-content language" };
            foreach (string l in labels) Assert.IsNotNull(_m.FindLabel(R, l), "row \"" + l + "\"" + Shown());
            Assert.IsNull(_m.FindLabel(R, "Alyx-style weapon switch"), "disabled: no row" + Shown());
            Assert.AreEqual("Editable", RowValue("Bookmarks"));
            Assert.AreEqual("OFF", RowValue("Allow thumbstick select"));
            Assert.AreEqual("Yes, except Avatar menu", RowValue("Show menu to other users"));
            Assert.AreEqual("ON", RowValue("Show other users' menus"));
            Assert.AreEqual("ON", RowValue("Menu sound"));
            Assert.IsNull(_m.FindLabel(R, "Language"), "the language is on the Debug page" + Shown());
            Assert.AreEqual("Current language, Prop default", RowValue("User-content language"));
        }

        [UnityTest]
        public IEnumerator Vr_MenuSound_TogglesAndIsSaved()
        {
            yield return Start(false);
            yield return _m.Open(R);
            yield return _m.ClickLabel("Options");
            yield return _m.ClickLabel("Menu sound");
            Assert.AreEqual("OFF", RowValue("Menu sound"));
            yield return _m.Restart();
            yield return _m.Open(R);
            if (_m.Title(R) != "Options") yield return _m.ClickLabel("Options");
            Assert.AreEqual("OFF", RowValue("Menu sound"), "loaded again after a restart");
        }

        [UnityTest]
        public IEnumerator Vr_TextSize_ScalesTheMenu()
        {
            yield return Start(false);
            yield return _m.Open(R);
            _m.AimAway(R);
            yield return _m.Settle();   // (a hovered label is drawn bigger)
            float before = _m.FindLabel(R, "Avatar").Scale;
            yield return _m.ClickLabel("Options");
            yield return _m.ClickLabel("Appearance");
            Assert.AreEqual("50%", RowValue("Text size (VR)"));
            yield return _m.ClickLabel("Text size (VR)");
            yield return _m.ClickLabel("100%");
            yield return Home();
            _m.AimAway(R);
            yield return _m.Settle();
            float after = _m.FindLabel(R, "Avatar").Scale;
            Assert.AreEqual(1.5f, after / before, 0.01f, "50% -> 100%: the menu is 1.5 times bigger (" + before + " -> " + after + ")");
        }

        [UnityTest]
        public IEnumerator Desktop_TextSizeNonVr_ScalesTheDesktopMenuOnly()
        {
            yield return Start(true);
            yield return _m.Open(R);
            float before = _m.FindLabel(R, "Avatar").Scale;
            yield return _m.ClickLabel("Options");
            yield return _m.ClickLabel("Appearance");
            Assert.AreEqual("50%", RowValue("Text size (Non-VR)"));
            yield return _m.ClickLabel("Text size (Non-VR)");
            yield return _m.ClickLabel("100%");
            yield return Home();
            _m.AimAway(R);
            yield return _m.Settle();   // (a hovered label is drawn bigger)
            float after = _m.FindLabel(R, "Avatar").Scale;
            Assert.AreEqual(1.5f, after / before, 0.01f, "the desktop menu is 1.5 times bigger (" + before + " -> " + after + ")");
            Assert.AreEqual(1, _m.Menu._settings._options.TextSize, "the VR size is not touched");
            Assert.AreEqual(3, _m.Menu._settings._options.TextSizeDesktop);
        }

        [UnityTest]
        public IEnumerator Vr_Language_ChangesTheTextsAndIsSaved()
        {
            yield return Start(false);
            yield return _m.Open(R);
            yield return _m.ClickLabel("Options");
            yield return _m.ClickLabel("Debug");
            Assert.AreEqual("English", RowValue("Language"));
            yield return _m.ClickLabel("Language");
            if (_m.FindLabel(R, "Français") == null) yield return _m.ClickLabel("»");   // (the list of the framework's languages has two pages)
            yield return _m.ClickLabel("Français");
            yield return _m.ClickSlot(55);
            Assert.IsNotNull(_m.FindLabel(R, "Favoris"), "the main menu in French" + Shown());
            yield return _m.Restart(english: false);
            yield return _m.Open(R);
            if (_m.Find(R, 55) != null) yield return _m.ClickSlot(55);
            Assert.IsNotNull(_m.FindLabel(R, "Favoris"), "still French after a restart" + Shown());
        }

        [UnityTest]
        public IEnumerator Vr_ResetToDefaults_AsksFirst()
        {
            yield return Start(false);
            yield return _m.Open(R);
            yield return _m.ClickLabel("Options");
            yield return _m.ClickLabel("Menu sound");
            Assert.AreEqual("OFF", RowValue("Menu sound"));
            yield return _m.ClickLabel("Debug");
            yield return _m.ClickLabel("Reset to defaults");
            Assert.AreEqual("Are you sure?", RowValue("Reset to defaults"), Shown());
            yield return _m.ClickLabel("Reset to defaults");
            yield return _m.ClickSlot(MenuHarness.SlotBack);
            Assert.AreEqual("ON", RowValue("Menu sound"), "reset to its default");
        }

        [UnityTest]
        public IEnumerator Vr_ShowMenuToOthers_IsAChoicePage()
        {
            yield return Start(false);
            yield return _m.Open(R);
            yield return _m.ClickLabel("Options");
            yield return _m.ClickLabel("Show menu to other users");
            Assert.IsNotNull(_m.FindLabel(R, "Yes"), Shown());
            Assert.IsNotNull(_m.FindLabel(R, "No"), Shown());
            Assert.IsTrue(_m.FindLabel(R, "Yes, except Avatar menu").Raw.Contains(""), "the current choice has the filled circle" + Shown());
            yield return _m.ClickLabel("No");
            Assert.IsTrue(_m.FindLabel(R, "No").Raw.Contains(""), "now No is chosen" + Shown());
            yield return _m.ClickSlot(MenuHarness.SlotBack);
            Assert.AreEqual("No", RowValue("Show menu to other users"));
        }

        [UnityTest]
        public IEnumerator Vr_KeepMenusCentred_IsASwitch_OnByDefault()
        {
            yield return Start(false);
            yield return _m.Open(R);
            yield return _m.ClickLabel("Options");
            yield return _m.ClickLabel("Appearance");
            Assert.AreEqual("ON", RowValue("Keep menus centred (VR)"));
            Assert.IsTrue(_m.Menu._centering.KeptCentred());
            yield return _m.ClickLabel("Keep menus centred (VR)");
            Assert.AreEqual("Appearance", _m.Title(R), "the switch opens no page" + Shown());
            Assert.AreEqual("OFF", RowValue("Keep menus centred (VR)"));
            Assert.IsFalse(_m.Menu._centering.KeptCentred());
            yield return _m.ClickLabel("Keep menus centred (VR)");
            Assert.AreEqual("ON", RowValue("Keep menus centred (VR)"));
        }

        [UnityTest]
        public IEnumerator Desktop_MenusAreKeptCentred_WithTheVrSwitchOff()
        {
            yield return Start(true);
            _m.Menu._settings._options.CenterVr = 0;
            yield return _m.Open(R);
            Assert.IsTrue(_m.Menu._centering.KeptCentred());
        }

        [UnityTest]
        public IEnumerator Vr_BackgroundOpacity_AtZeroDrawsNoBackground()
        {
            yield return Start(false);
            yield return _m.Open(R);
            yield return _m.ClickLabel("Options");
            yield return _m.ClickLabel("Appearance");
            Assert.AreEqual("50%", RowValue("Background opacity"));
            Assert.IsNotNull(GameObject.Find("MenuGlow" + R), "the faint background is drawn");
            _m.Menu._settings.OptSliderSet(FreehandSettings.OptMenuBackground, 0);
            yield return _m.Settle();
            Assert.AreEqual("0%", RowValue("Background opacity"));
            Assert.IsNull(GameObject.Find("MenuGlow" + R), "at 0% it is not drawn at all");
            _m.Menu._settings.OptSliderSet(FreehandSettings.OptMenuBackground, 40);
            yield return _m.Settle();
            var glow = GameObject.Find("MenuGlow" + R);
            Assert.IsNotNull(glow, "and it comes back");
            var block = new MaterialPropertyBlock();
            glow.GetComponent<Renderer>().GetPropertyBlock(block);
            Assert.AreEqual(0.4f, block.GetFloat("_Strength"), 0.0001f);
        }

        [UnityTest]
        public IEnumerator Vr_RootTitleAndCloseButton_CanBeHidden()
        {
            yield return Start(false);
            yield return _m.Open(R);
            yield return _m.ClickLabel("Options");
            yield return _m.ClickLabel("Appearance");
            yield return _m.ClickLabel("Show root menu title");
            Assert.AreEqual("OFF", RowValue("Show root menu title"));
            yield return _m.ClickLabel("Show close button");
            Assert.AreEqual("OFF", RowValue("Show close button"));
            Assert.IsNull(_m.Find(R, MenuHarness.SlotClose), "no x" + Shown());
            yield return _m.ClickSlot(55);
            Assert.IsNull(_m.Title(R), "the main menu has no title now" + Shown());
            CollectionAssert.AreEqual(MainItems, _m.ItemLabels(R));
        }

        [UnityTest]
        public IEnumerator Vr_AvatarAndFavourites_AreEmptyWithoutAnAvatarOrFavourites()
        {
            yield return Start(false);
            yield return _m.Open(R);
            yield return _m.ClickLabel("Avatar");
            Assert.AreEqual("Avatar", _m.Title(R), Shown());
            Assert.IsNotNull(_m.FindLabel(R, "None"), "no avatar items: None" + Shown());
            yield return _m.ClickSlot(MenuHarness.SlotBack);
            yield return _m.ClickLabel("Favourites");
            Assert.AreEqual("Favourites", _m.Title(R), Shown());
        }

        // ================================================================== bookmarks

        private MenuHarness.Shown BarItem(string plain, int h = R)
        {
            foreach (MenuHarness.Shown t in _m.ShownTexts(h)) if (t.Slot >= 19 && t.Slot <= 50 && t.Plain == plain) return t;
            return null;
        }

        [UnityTest]
        public IEnumerator Vr_Bookmark_StarAddsAPageToTheBar_AndIsSaved()
        {
            yield return Start(false);
            yield return _m.Open(R);
            yield return _m.ClickLabel("Options");
            Assert.IsNull(BarItem("Options"), "no bookmark yet" + Shown());
            yield return _m.ClickSlot(MenuHarness.SlotStar);
            Assert.IsNotNull(BarItem("Options"), "the star bookmarked Options" + Shown());
            yield return _m.ClickSlot(MenuHarness.SlotBack);
            MenuHarness.Shown bm = BarItem("Options");
            Assert.IsNotNull(bm, "the bar is on the main menu too" + Shown());
            yield return _m.ClickSlot(bm.Slot);
            Assert.AreEqual("Options", _m.Title(R), "the bookmark opens its page" + Shown());
            yield return _m.Restart();
            yield return _m.Open(R);
            Assert.IsNotNull(BarItem("Options"), "the bookmark is loaded again after a restart" + Shown());
        }

        // A player coming from a Beta build (texts saved under the "-v1" keys): the options and the ways to open the menu start from the Release defaults, the bookmarks are kept,
        // the "-v1" texts stay as they were and the "-v2" ones are written.
        [UnityTest]
        public IEnumerator Vr_BetaSettings_ResetToReleaseDefaults_BookmarksKept()
        {
            LogAssert.ignoreFailingMessages = true;
            string root = System.IO.Path.Combine(Application.temporaryCachePath, "freehand-tests", System.Guid.NewGuid().ToString("N"));
            FreehandSave.RootOverride = root;
            FreehandMenuSettings betaOptions = new FreehandMenuSettings();
            betaOptions.Sound = 0;   // (the Release default is ON)
            byte[] beta = Bytes(betaOptions.Encode(0) + "|" + FreehandMenuSettings.HexEncode(FreehandBookmarkBar.KeyOptions));
            Assert.IsTrue(FreehandSave.Save(FreehandSettingsFile.SettingsStore, FreehandSettingsFile.BetaSettingsKey, beta));
            byte[] betaOpen = Bytes("0000");   // every way to open the menu OFF
            Assert.IsTrue(FreehandSave.Save(FreehandSettingsFile.SettingsStore, "open-v1", betaOpen));
            yield return MenuHarness.Create(false, m => _m = m, root);
            yield return _m.Open(R);
            Assert.IsNotNull(BarItem("Options"), "the Beta bookmark is kept" + Shown());
            yield return _m.ClickLabel("Options");
            Assert.AreEqual("ON", RowValue("Menu sound"), "the Beta option is not used: the Release default");
            Assert.IsTrue(_m.Menu._settings._open.RightStick, "open-v1 is not read: the right thumbstick opens the menu (default)");
            Assert.IsTrue(_m.Menu._settings._open.HoldMainMenu, "open-v1 is not read: holding the main menu button opens the menu (default)");
            Assert.AreEqual(beta, FreehandSave.Load(FreehandSettingsFile.SettingsStore, FreehandSettingsFile.BetaSettingsKey), "the Beta text is left as it was");
            Assert.AreEqual(betaOpen, FreehandSave.Load(FreehandSettingsFile.SettingsStore, "open-v1"));
            Assert.IsNotNull(FreehandSave.Load(FreehandSettingsFile.SettingsStore, FreehandSettingsFile.SettingsKey), "the Release text is written");
            yield return _m.Restart();
            yield return _m.Open(R);
            Assert.IsNotNull(BarItem("Options"), "the kept bookmark is in the Release text" + Shown());
        }

        private static byte[] Bytes(string text)
        {
            byte[] data = new byte[text.Length];
            for (int i = 0; i < text.Length; i++) data[i] = (byte)text[i];
            return data;
        }

        [UnityTest]
        public IEnumerator Vr_Bookmark_StarAgainRemovesIt()
        {
            yield return Start(false);
            yield return _m.Open(R);
            yield return _m.ClickLabel("Options");
            yield return _m.ClickSlot(MenuHarness.SlotStar);
            Assert.IsNotNull(BarItem("Options"));
            yield return _m.ClickSlot(MenuHarness.SlotStar);
            Assert.IsNull(BarItem("Options"), "removed" + Shown());
        }

        [UnityTest]
        public IEnumerator Vr_Bookmarks_Hidden_HidesTheBarAndTheStar()
        {
            yield return Start(false);
            yield return _m.Open(R);
            yield return _m.ClickLabel("Options");
            yield return _m.ClickSlot(MenuHarness.SlotStar);
            yield return _m.ClickLabel("Bookmarks");
            yield return _m.ClickLabel("Hidden");
            Assert.IsNull(BarItem("Options"), "no bar" + Shown());
            Assert.IsNull(_m.Find(R, MenuHarness.SlotStar), "no star" + Shown());
        }

        // ================================================================== props

        private static Dictionary<string, string> PropTexts() => new Dictionary<string, string>
        {
            { "root", "Test menu" }, { "a", "Alpha" }, { "more", "More" }, { "b", "Beta" }, { "c", "Gamma" }, { "x", "Ex" }, { "y", "Why" }, { "z", "Zed" },
            { "left", "Left only" }, { "right", "Right only" }, { "desk", "Desktop only" }, { "v", "Volume" }, { "v2", "Volume 2" },
        };

        // Root "Test menu": Alpha (listens to everything), More > (Beta listens to Press, Gamma with a caption, unclickable, listens to Press and HoverStart).
        private BasisFreehandMenuShim StandardProp()
        {
            return StandardProp(false, default(Color));
        }

        // (hold-and-release only works on a circular layout)
        private BasisFreehandMenuShim StandardProp(FreehandLayout layout)
        {
            return StandardProp(false, default(Color), layout);
        }

        private BasisFreehandMenuShim StandardProp(Color theme)
        {
            return StandardProp(true, theme);
        }

        private BasisFreehandMenuShim StandardProp(bool hasTheme, Color theme, FreehandLayout layout = FreehandLayout.Vertical)
        {
            MenuHarness.TestRootMenu root = new MenuHarness.TestRootMenu("test-root", "root") { Layout = layout };
            root.Items.Add(MenuHarness.Listen(new FreehandItem("a"), true, true, true, true));
            FreehandMenu sub = new FreehandMenu();
            sub.Items.Add(MenuHarness.Listen(new FreehandItem("b"), true));
            sub.Items.Add(MenuHarness.Listen(new FreehandItem("c") { ValueRaw = "caption", Flags = FreehandItemFlags.ValueIsCaption | FreehandItemFlags.Unclickable }, true, false, true));
            root.Items.Add(new FreehandItem("more") { Flags = FreehandItemFlags.Submenu, Submenu = sub });
            return hasTheme ? _m.AddProp(Uuid, root, PropTexts(), theme) : _m.AddProp(Uuid, root, PropTexts());
        }

        private IEnumerator OpenProp(string title = "Test menu", int h = R)
        {
            yield return _m.ClickLabel("Props", h);
            Assert.AreEqual("Props", _m.Title(h), Shown(h));
            yield return _m.ClickLabel(title, h);
            Assert.AreEqual(title, _m.Title(h), Shown(h));
        }

        [UnityTest]
        public IEnumerator Vr_PropsItem_IsThereOnlyWithAProp()
        {
            yield return Start(false);
            yield return _m.Open(R);
            Assert.IsNull(_m.FindLabel(R, "Props"));
            BasisFreehandMenuShim shim = StandardProp();
            yield return _m.Settle();
            CollectionAssert.AreEqual(new[] { "Avatar", "Options", "Props", "Favourites" }, _m.ItemLabels(R), Shown());
            shim.Stop();   // (the shim gives its menus by itself only between AddRoot and Stop)
            yield return _m.Settle();
            CollectionAssert.AreEqual(MainItems, _m.ItemLabels(R), "gone when the prop stops, and nothing brings it back" + Shown());
            MenuHarness.TestRootMenu again = new MenuHarness.TestRootMenu("test-root", "root");
            again.Items.Add(new FreehandItem("a"));
            Assert.IsTrue(shim.AddRoot(MenuHarness.AsRoot(Uuid, again)));
            yield return _m.Settle();
            CollectionAssert.AreEqual(new[] { "Avatar", "Options", "Props", "Favourites" }, _m.ItemLabels(R), "AddRoot after Stop brings it back" + Shown());
            yield return OpenProp();
            CollectionAssert.AreEqual(new[] { "Alpha" }, _m.ItemLabels(R), "with its translations kept" + Shown());
        }

        [UnityTest]
        public IEnumerator Vr_PropMenu_ItemsAndSubmenu()
        {
            yield return Start(false);
            StandardProp();
            yield return _m.Open(R);
            yield return OpenProp();
            CollectionAssert.AreEqual(new[] { "Alpha", "More" }, _m.ItemLabels(R), Shown());
            yield return _m.ClickLabel("More");
            Assert.AreEqual("More", _m.Title(R), Shown());
            CollectionAssert.AreEqual(new[] { "Beta", "Gamma" }, _m.ItemLabels(R), Shown());
            Assert.AreEqual("caption", _m.Value(R, _m.FindLabel(R, "Gamma").Slot), "the caption under Gamma");
            yield return _m.ClickSlot(MenuHarness.SlotBack);
            Assert.AreEqual("Test menu", _m.Title(R));
        }

        [UnityTest]
        public IEnumerator Vr_PropItem_Trigger_PressAndRelease()
        {
            yield return Start(false);
            BasisFreehandMenuShim shim = StandardProp();
            yield return _m.Open(R);
            yield return OpenProp();
            MenuHarness.Events(shim);
            yield return _m.AimAtSlot(R, _m.FindLabel(R, "Alpha").Slot);
            CollectionAssert.AreEqual(new[] { "HoverStart a RightHand" }, MenuHarness.Events(shim));
            yield return _m.Click(R);
            CollectionAssert.AreEqual(new[] { "Press a RightHand", "Release a RightHand" }, MenuHarness.Events(shim));
            Assert.IsTrue(_m.IsOpen(R), "a trigger click keeps the menu open");
            _m.AimAway(R);
            yield return _m.Frames(10);
            CollectionAssert.AreEqual(new[] { "HoverEnd a RightHand" }, MenuHarness.Events(shim));
        }

        [UnityTest]
        public IEnumerator Vr_PropItem_LeftHandIsLeftHand()
        {
            yield return Start(false);
            BasisFreehandMenuShim shim = StandardProp();
            yield return _m.Open(L);
            yield return OpenProp(h: L);
            MenuHarness.Events(shim);
            yield return _m.ClickSlot(_m.FindLabel(L, "Alpha").Slot, L);
            CollectionAssert.Contains(MenuHarness.Events(shim), "Press a LeftHand");
        }

        [UnityTest]
        public IEnumerator Desktop_PropItem_IsNonHand()
        {
            yield return Start(true);
            BasisFreehandMenuShim shim = StandardProp();
            yield return _m.Open();
            yield return OpenProp();
            MenuHarness.Events(shim);
            yield return _m.ClickLabel("Alpha");
            CollectionAssert.Contains(MenuHarness.Events(shim), "Press a NonHand");
        }

        [UnityTest]
        public IEnumerator Vr_PropItem_HoldAndRelease_PressesAndCloses()
        {
            yield return Start(false);
            BasisFreehandMenuShim shim = StandardProp(FreehandLayout.Cardinal);
            yield return _m.Open(R);
            yield return OpenProp();
            int alpha = _m.FindLabel(R, "Alpha").Slot;
            yield return _m.Close(R);
            MenuHarness.Events(shim);
            _m.TurnHoldClickOn();
            yield return _m.HoldAndRelease(alpha);
            List<string> ev = MenuHarness.Events(shim);
            CollectionAssert.IsSubsetOf(new[] { "Press a RightHand", "Release a RightHand" }, ev);
            Assert.Less(ev.IndexOf("Press a RightHand"), ev.IndexOf("Release a RightHand"), "Press before Release");
            yield return _m.Settle();
            Assert.IsFalse(_m.IsOpen(R), "the menu closes after the flash" + Shown());
        }

        [UnityTest]
        public IEnumerator Vr_HoldAndRelease_DoesNothingOnALinearLayout()
        {
            yield return Start(false);
            BasisFreehandMenuShim shim = StandardProp();   // Vertical
            yield return _m.Open(R);
            yield return OpenProp();
            int alpha = _m.FindLabel(R, "Alpha").Slot;
            yield return _m.Close(R);
            MenuHarness.Events(shim);
            _m.TurnHoldClickOn();
            yield return _m.HoldAndRelease(alpha);
            CollectionAssert.DoesNotContain(MenuHarness.Events(shim), "Press a RightHand", "a column is not a circular menu");
            yield return _m.Settle();
            Assert.IsTrue(_m.IsOpen(R), "released on a linear layout, the menu stays open" + Shown());
        }

        // Cardinal: north a, east b, south x, west y. The west item has its icon on the right of its label; the others on the left, except with IconRightSide; IconLeftSide wins over the side.
        [UnityTest]
        public IEnumerator Vr_Icons_OnTheRightOfTheLabel_LeftOfBack()
        {
            yield return Start(false);
            FreehandIconRef gear = FreehandIconRef.FromName("settings");
            MenuHarness.TestRootMenu root = new MenuHarness.TestRootMenu("test-root", "root") { Layout = FreehandLayout.Cardinal };
            root.Items.Add(new FreehandItem("a") { Icon = gear, Flags = FreehandItemFlags.IconRightSide });
            root.Items.Add(new FreehandItem("b") { Icon = gear });
            root.Items.Add(new FreehandItem("x") { Icon = gear });
            root.Items.Add(new FreehandItem("y") { Icon = gear });
            BasisFreehandMenuShim shim = _m.AddProp(Uuid, root, PropTexts());
            yield return _m.Open(R);
            yield return OpenProp();
            Assert.IsTrue(IconAfter("Alpha"), "IconRightSide: on the right, even right above < Back" + Shown());
            Assert.IsFalse(IconAfter("Beta"), "east: on the left" + Shown());
            Assert.IsFalse(IconAfter("Ex"), "south, right below < Back: on the left" + Shown());
            Assert.IsTrue(IconAfter("Why"), "west: on the right" + Shown());
            shim.SetFlags("", "y", FreehandItemFlags.IconLeftSide);
            yield return _m.Settle();
            Assert.IsFalse(IconAfter("Why"), "IconLeftSide: on the left, even west" + Shown());
        }

        // Whether the icon (U+E8B8, "settings") of the item shown as plain comes after its text.
        private bool IconAfter(string plain)
        {
            MenuHarness.Shown t = _m.FindLabel(R, plain);
            Assert.IsNotNull(t, plain + " is shown" + Shown());
            int icon = t.Raw.IndexOf('\ue8b8');
            Assert.GreaterOrEqual(icon, 0, plain + " has its icon: " + t.Raw);
            return icon > t.Raw.IndexOf(plain[0]);
        }

        [UnityTest]
        public IEnumerator Vr_UnclickableItem_SendsNoPress()
        {
            yield return Start(false);
            BasisFreehandMenuShim shim = StandardProp();
            yield return _m.Open(R);
            yield return OpenProp();
            yield return _m.ClickLabel("More");
            _m.AimAway(R);   // the page is re-centred under the aim: the hover to look for is the one that starts after this
            yield return _m.Settle();
            MenuHarness.Events(shim);
            yield return _m.AimAtSlot(R, _m.FindLabel(R, "Gamma").Slot);
            yield return _m.Click(R);
            List<string> ev = MenuHarness.Events(shim);
            CollectionAssert.DoesNotContain(ev, "Press c RightHand");
            CollectionAssert.Contains(ev, "HoverStart c RightHand", "an unclickable item can still be hovered");
        }

        [UnityTest]
        public IEnumerator Vr_CloseMenuOnRelease_ClosesTheMenuWhenTheTriggerGoesUp()
        {
            yield return Start(false);
            MenuHarness.TestRootMenu root = new MenuHarness.TestRootMenu("cmor-root", "root");
            root.Items.Add(new FreehandItem("x") { Flags = FreehandItemFlags.CloseMenuOnRelease });
            root.Items.Add(new FreehandItem("y"));
            root.Items.Add(new FreehandItem("z") { Flags = FreehandItemFlags.CloseMenuOnRelease | FreehandItemFlags.Unclickable });
            BasisFreehandMenuShim shim = _m.AddProp(Uuid, root, PropTexts());
            yield return _m.Open(R);
            yield return OpenProp();

            yield return _m.AimAtSlot(R, _m.FindLabel(R, "Ex").Slot);
            _m.Input.Right.Trigger = 1f;
            yield return _m.Frames(6);
            Assert.IsTrue(_m.IsOpen(R), "the menu stays open while the trigger is held");
            _m.Input.Right.Trigger = 0f;
            yield return _m.Settle();
            Assert.IsFalse(_m.IsOpen(R), "and closes when it goes up");

            yield return _m.Open(R);
            yield return OpenProp();
            yield return _m.AimAtSlot(R, _m.FindLabel(R, "Why").Slot);
            yield return _m.Click(R);
            Assert.IsTrue(_m.IsOpen(R), "an item without the flag leaves the menu open");

            yield return _m.AimAtSlot(R, _m.FindLabel(R, "Zed").Slot);
            yield return _m.Click(R);
            Assert.IsTrue(_m.IsOpen(R), "an Unclickable item does nothing, flag or not");
        }

        [UnityTest]
        public IEnumerator Vr_HiddenItems_TakeNoPlace_OrKeepIt()
        {
            yield return Start(false);
            MenuHarness.TestRootMenu root = new MenuHarness.TestRootMenu("hid-root", "root");
            root.Items.Add(new FreehandItem("x"));
            root.Items.Add(new FreehandItem("y"));
            root.Items.Add(new FreehandItem("z"));
            BasisFreehandMenuShim shim = _m.AddProp(Uuid, root, PropTexts());
            yield return _m.Open(R);
            yield return OpenProp();
            Vector3 zAt = _m.FindLabel(R, "Zed").Position;
            shim.SetFlags("", "x", FreehandItemFlags.Hidden);
            yield return _m.Settle();
            CollectionAssert.AreEqual(new[] { "Why", "Zed" }, _m.ItemLabels(R), Shown());
            Assert.Greater(Vector3.Distance(zAt, _m.FindLabel(R, "Zed").Position), 0.005f, "Hidden: the others close up");
            shim.SetFlags("", "x", FreehandItemFlags.HiddenButTakesSpace);
            yield return _m.Settle();
            CollectionAssert.AreEqual(new[] { "Why", "Zed" }, _m.ItemLabels(R), Shown());
            Assert.Less(Vector3.Distance(zAt, _m.FindLabel(R, "Zed").Position), 0.0005f, "HiddenButTakesSpace: the others stay in place");
            shim.SetFlags("", "x", FreehandItemFlags.None);
            yield return _m.Settle();
            CollectionAssert.AreEqual(new[] { "Ex", "Why", "Zed" }, _m.ItemLabels(R), Shown());
        }

        private BasisFreehandMenuShim HandsProp()
        {
            MenuHarness.TestRootMenu root = new MenuHarness.TestRootMenu("hands-root", "root");
            root.Items.Add(new FreehandItem("left") { Flags = FreehandItemFlags.LeftHandOnly });
            root.Items.Add(new FreehandItem("right") { Flags = FreehandItemFlags.RightHandOnly });
            root.Items.Add(new FreehandItem("desk") { Flags = FreehandItemFlags.NonHandOnly });
            root.Items.Add(new FreehandItem("a"));
            return _m.AddProp(Uuid, root, PropTexts());
        }

        [UnityTest]
        public IEnumerator Vr_HandOnlyItems()
        {
            yield return Start(false);
            HandsProp();
            yield return _m.Open(R);
            yield return OpenProp();
            CollectionAssert.AreEqual(new[] { "Right only", "Alpha" }, _m.ItemLabels(R), Shown());
            yield return _m.Open(L);
            yield return OpenProp(h: L);
            CollectionAssert.AreEqual(new[] { "Left only", "Alpha" }, _m.ItemLabels(L), Shown(L));
        }

        [UnityTest]
        public IEnumerator Desktop_HandOnlyItems()
        {
            yield return Start(true);
            HandsProp();
            yield return _m.Open();
            yield return OpenProp();
            CollectionAssert.AreEqual(new[] { "Desktop only", "Alpha" }, _m.ItemLabels(R), Shown());
        }

        [UnityTest]
        public IEnumerator Vr_SetValueAndSetLabelKey_ChangeAnOpenPage()
        {
            yield return Start(false);
            MenuHarness.TestRootMenu root = new MenuHarness.TestRootMenu("set-root", "root") { Layout = FreehandLayout.Settings };
            root.Items.Add(new FreehandItem("v") { ValueRaw = "10%" });
            root.Items.Add(new FreehandItem("v2") { ValueRaw = "on" });
            BasisFreehandMenuShim shim = _m.AddProp(Uuid, root, PropTexts());
            yield return _m.Open(R);
            yield return OpenProp();
            Assert.AreEqual("10%", RowValue("Volume"));
            shim.SetValueRaw("", "v", "55%");
            yield return _m.Settle();
            Assert.AreEqual("55%", RowValue("Volume"), Shown());
            shim.SetLabelKey("", "v2", "b");
            yield return _m.Settle();
            Assert.IsNotNull(_m.FindLabel(R, "Beta"), "relabelled with the text of key b" + Shown());
            Assert.IsNull(_m.FindLabel(R, "Volume 2"));
        }

        [UnityTest]
        public IEnumerator Vr_ValueKeyAndLabelRaw_ShowTheTextOfTheKeyAndTheRawText()
        {
            yield return Start(false);
            MenuHarness.TestRootMenu root = new MenuHarness.TestRootMenu("keyed-root", "root") { Layout = FreehandLayout.Settings };
            root.Items.Add(new FreehandItem("v") { ValueKey = "a" });
            root.Items.Add(new FreehandItem("v2") { LabelRaw = "12:00:00" });
            BasisFreehandMenuShim shim = _m.AddProp(Uuid, root, PropTexts());
            yield return _m.Open(R);
            yield return OpenProp();
            Assert.AreEqual("Alpha", RowValue("Volume"), "the value is the text of its key" + Shown());
            Assert.IsNotNull(_m.FindLabel(R, "12:00:00"), "a raw label is shown as it is" + Shown());
            shim.SetValueKey("", "v", "b");
            yield return _m.Settle();
            Assert.AreEqual("Beta", RowValue("Volume"), Shown());
            shim.SetValueRaw("", "v", "55%");
            yield return _m.Settle();
            Assert.AreEqual("55%", RowValue("Volume"), Shown());
            shim.SetLabelRaw("", "v2", "12:00:01");
            yield return _m.Settle();
            Assert.IsNotNull(_m.FindLabel(R, "12:00:01"), Shown());
            Assert.IsNull(_m.FindLabel(R, "12:00:00"));
        }

        private BasisFreehandMenuShim SliderProp(List<float> values)
        {
            MenuHarness.TestRootMenu root = new MenuHarness.TestRootMenu("slider-root", "root") { Layout = FreehandLayout.Settings };
            FreehandItem item = new FreehandItem("v") { Slider = new FreehandSlider(0f, 2f, 1f) };
            item.Slider.OnValueChanged += e => values.Add(e.Value);
            root.Items.Add(item);
            return _m.AddProp(Uuid, root, PropTexts());
        }

        // Holds the trigger while aiming at the fraction f of the slider of the open page.
        private IEnumerator DragSlider(float f)
        {
            int d = _m.Menu._hands[R].Depth;
            float x = _m.Menu._nav._backX[R * FreehandNavigation.MaxDepth + d];
            float y = _m.Menu._nav._backY[R * FreehandNavigation.MaxDepth + d];
            _m.AimAt(R, _m.Menu._layout.PosAt(R, x + FreehandSliderWidget.SliderStart + FreehandSliderWidget.SliderLen * f, y));
            yield return _m.Frames(30);
            yield return _m.Click(R);
            yield return _m.Settle();
        }

        [UnityTest]
        public IEnumerator Vr_PropSlider_DragsAndTellsTheProp()
        {
            yield return Start(false);
            List<float> values = new List<float>();
            BasisFreehandMenuShim shim = SliderProp(values);
            yield return _m.Open(R);
            yield return OpenProp();
            StringAssert.StartsWith("50%", RowValue("Volume"), Shown());
            yield return _m.ClickLabel("Volume");
            Assert.AreEqual("Volume", _m.Title(R), Shown());
            Assert.IsNotNull(_m.FindLabel(R, "50%"), Shown());
            yield return DragSlider(1.05f);
            shim.PumpEvents();
            CollectionAssert.AreEqual(new[] { 2f }, values, "past the right end: the maximum, told once" + Shown());
            Assert.IsNotNull(_m.FindLabel(R, "100%"), Shown());
            shim.SetSliderValue("", "v", 0.5f);
            yield return _m.Settle();
            Assert.IsNotNull(_m.FindLabel(R, "25%"), Shown());
            shim.PumpEvents();
            Assert.AreEqual(1, values.Count, "the setter raises no event");
            shim.SetValueRaw("", "v", "0.5 m");
            yield return _m.Settle();
            Assert.IsNotNull(_m.FindLabel(R, "0.5 m"), "the prop's own value text" + Shown());
        }

        [UnityTest]
        public IEnumerator Vr_PropSlider_EventsFollowTheApplyMode()
        {
            yield return Start(false);
            List<string> log = new List<string>();
            MenuHarness.TestRootMenu root = new MenuHarness.TestRootMenu("slider-root", "root") { Layout = FreehandLayout.Settings };
            foreach (string id in new[] { "r", "w" })
            {
                FreehandItem item = new FreehandItem(id) { Slider = new FreehandSlider(0f, 2f, 1f) { ApplyMode = id == "w" ? FreehandSliderApplyMode.WhileDragging : FreehandSliderApplyMode.OnRelease } };
                item.Slider.OnDragBegan += e => log.Add("began");
                item.Slider.OnValueDragged += e => log.Add("dragged " + e.Value);
                item.Slider.OnValueChanged += e => log.Add("changed " + e.Value);
                item.Slider.OnDragEnded += e => log.Add("ended");
                root.Items.Add(item);
            }
            BasisFreehandMenuShim shim = _m.AddProp(Uuid, root, PropTexts());
            yield return _m.Open(R);
            yield return OpenProp();
            for (int i = 0; i < 2; i++)
            {
                yield return _m.ClickSlot(i);
                log.Clear();
                shim.PumpEvents();
                log.Clear();
                int d = _m.Menu._hands[R].Depth;
                float x = _m.Menu._nav._backX[R * FreehandNavigation.MaxDepth + d] + FreehandSliderWidget.SliderStart + FreehandSliderWidget.SliderLen * 1.05f;
                _m.AimAt(R, _m.Menu._layout.PosAt(R, x, _m.Menu._nav._backY[R * FreehandNavigation.MaxDepth + d]));
                yield return _m.Frames(30);
                _m.HoldTrigger(true);
                yield return _m.Frames(10);
                shim.PumpEvents();
                CollectionAssert.AreEqual(i == 0 ? new[] { "began", "dragged 2" } : new[] { "began", "dragged 2", "changed 2" }, log, "while held" + Shown());
                log.Clear();
                _m.HoldTrigger(false);
                yield return _m.Frames(3);
                shim.PumpEvents();
                CollectionAssert.AreEqual(new[] { "changed 2", "ended" }, log, "at the release" + Shown());
                yield return _m.ClickSlot(MenuHarness.SlotBack);
            }
        }

        [UnityTest]
        public IEnumerator Vr_PropSlider_BookmarkPacketAndRemoval()
        {
            yield return Start(false);
            BasisFreehandMenuShim shim = SliderProp(new List<float>());
            yield return _m.Open(R);
            yield return OpenProp();
            yield return _m.ClickLabel("Volume");
            string key = _m.Menu._bookmarkBar.PageKey(R);
            Assert.IsTrue(_m.Menu._bookmarkBar.BookmarkAvailable(key), key);
            Assert.AreEqual("Volume", _m.Menu._bookmarkBar.BookmarkName(key));
            Assert.Greater(_m.Menu._mirror.BuildMenuPacket(R, true).Length, 0);
            yield return Home();
            _m.Menu._bookmarkBar._bookmarks.Add(key);
            yield return _m.Settle();
            yield return _m.ClickLabel("Volume");   // the bookmark
            Assert.AreEqual("Volume", _m.Title(R), Shown());
            Assert.IsNotNull(_m.FindLabel(R, "50%"), Shown());
            yield return _m.ClickSlot(MenuHarness.SlotBack);
            Assert.AreEqual("Test menu", _m.Title(R), "Back goes to the menu that holds the item" + Shown());
            yield return _m.ClickLabel("Volume");
            shim.Stop();
            yield return _m.Settle();
            Assert.AreNotEqual("Volume", _m.Title(R), "the page is left when its prop goes" + Shown());
            Assert.IsFalse(_m.Menu._bookmarkBar.BookmarkAvailable(key));
        }

        [UnityTest]
        public IEnumerator Vr_TwoCopiesOfAProp_AreNumbered()
        {
            yield return Start(false);
            StandardProp();
            StandardProp();
            yield return _m.Open(R);
            yield return _m.ClickLabel("Props");
            CollectionAssert.AreEqual(new[] { "Test menu", "Test menu #2" }, _m.ItemLabels(R), Shown());
        }

        [UnityTest]
        public IEnumerator Vr_APropThatGoesAway_LeavesItsPage()
        {
            yield return Start(false);
            BasisFreehandMenuShim shim = StandardProp();
            yield return _m.Open(R);
            yield return OpenProp();
            Object.DestroyImmediate(_m.OwnerOf(shim));
            yield return _m.Frames(120);   // the menu looks about twice a second
            Assert.AreNotEqual("Test menu", _m.Title(R), "the page of a prop that is gone is left" + Shown());
            Assert.IsNull(_m.FindLabel(R, "Alpha"));
        }

        [UnityTest]
        public IEnumerator Vr_PropThemeColour_IsTheHoverColour()
        {
            yield return Start(false);
            StandardProp(new Color(0.1f, 0.8f, 0.2f));
            yield return _m.Open(R);
            yield return _m.AimAtSlot(R, 1);
            Color main = _m.FindLabel(R, "Options").Color;
            Assert.Greater(main.b, main.g, "the menu's own hover colour is bluish: " + main);
            yield return OpenProp();
            yield return _m.AimAtSlot(R, _m.FindLabel(R, "Alpha").Slot);
            Color prop = _m.FindLabel(R, "Alpha").Color;
            Assert.Greater(prop.g, prop.b, "inside the prop's menu the hover colour is the prop's green: " + prop);
            Assert.Greater(prop.g, prop.r);
        }

        [UnityTest]
        public IEnumerator Vr_LanguageOfTheProp_FollowsThePlayer()
        {
            yield return Start(false);
            BasisFreehandMenuShim shim = StandardProp();
            shim.AddLocalization("ja", new Dictionary<string, string> { { "root", "テスト" }, { "a", "アルファ" } });
            yield return _m.Open(R);
            yield return OpenProp();
            _m.Menu.Host.SetLanguageForTest("ja");
            yield return _m.FontSetLoaded(FreehandTranslations.SetJa);
            yield return _m.Settle();
            Assert.IsNotNull(_m.FindLabel(R, "アルファ"), Shown());
            Assert.IsNotNull(_m.FindLabel(R, "More"), "no Japanese text: the fallback language" + Shown());
            Assert.AreEqual(1, _m.FindLabel(R, "アルファ").Set, "Japanese text: the Japanese font set");
        }

        [UnityTest]
        public IEnumerator TheMenu_FadesInAndOut()
        {
            yield return Start(false);
            _m.HandHome(R);
            var controller = _m.Input.Hand(HVR.Freehand.Internal.FreehandControllerHand.Right);
            var seen = new System.Collections.Generic.List<float>();   // frame by frame, the opacity of the first text shown (-1: nothing shown)
            controller.StickClick = true;
            for (int i = 0; i < 16; i++)
            {
                yield return _m.Frames(1);
                var texts = _m.ShownTexts(R);
                seen.Add(texts.Count == 0 ? -1f : texts[0].Color.a);
            }
            string all = string.Join(" ", seen);
            Assert.IsTrue(seen.Exists(a => a >= 0f && a < 0.5f), "faint when it appears: " + all);
            Assert.AreEqual(1f, seen[seen.Count - 1], 0.01f, "opaque soon after: " + all);
            controller.StickClick = false;
            yield return _m.Settle();
            seen.Clear();
            controller.StickClick = true;
            for (int i = 0; i < 16; i++)
            {
                yield return _m.Frames(1);
                var texts = _m.ShownTexts(R);
                seen.Add(texts.Count == 0 ? -1f : texts[0].Color.a);
            }
            controller.StickClick = false;
            all = string.Join(" ", seen);
            Assert.IsTrue(seen.Exists(a => a > 0f && a < 0.9f), "fading when it closes: " + all);
            Assert.AreEqual(-1f, seen[seen.Count - 1], "and then gone: " + all);
        }

        // ================================================================== golden pictures

        private IEnumerator LayoutPicture(string name, FreehandLayout layout, bool lists, FreehandMenuFlags flags = FreehandMenuFlags.None, FreehandPositionHint hint = default)
        {
            yield return Start(false);
            MenuHarness.TestRootMenu root = new MenuHarness.TestRootMenu("layout-root", "root") { Layout = layout, Flags = flags, PositionHint = hint };
            FreehandItemList[] l = { FreehandItemList.Default, FreehandItemList.Down, FreehandItemList.Left, FreehandItemList.Right };
            string[] ids = { "a", "b", "c", "x", "y", "z" };
            for (int i = 0; i < ids.Length; i++)
            {
                FreehandItem it = new FreehandItem(ids[i]);
                if (lists) it.List = l[i % 4];
                if (layout == FreehandLayout.Settings && i % 2 == 0) it.ValueRaw = "value " + i;
                root.Items.Add(it);
            }
            _m.AddProp(Uuid, root, PropTexts());
            yield return _m.Open(R);
            yield return OpenProp();
            _m.AimAway(R);
            yield return _m.Settle();
            Golden.Check(name, _m.Picture());
        }

        [UnityTest] public IEnumerator Picture_Layout_Vertical() => LayoutPicture("layout-vertical", FreehandLayout.Vertical, false);
        [UnityTest] public IEnumerator Picture_Layout_Settings() => LayoutPicture("layout-settings", FreehandLayout.Settings, false);
        [UnityTest] public IEnumerator Picture_Layout_Horizontal() => LayoutPicture("layout-horizontal", FreehandLayout.Horizontal, false);
        [UnityTest] public IEnumerator Picture_Layout_Radial() => LayoutPicture("layout-radial", FreehandLayout.RadialClockwise, false);
        [UnityTest] public IEnumerator Picture_Layout_Cardinal() => LayoutPicture("layout-cardinal", FreehandLayout.Cardinal, false);
        [UnityTest] public IEnumerator Picture_Layout_RadialUpDown() => LayoutPicture("layout-radialupdown", FreehandLayout.RadialUpDown, true);
        [UnityTest] public IEnumerator Picture_Layout_CenterAndSides() => LayoutPicture("layout-centerandsides", FreehandLayout.CenterAndSides, true);
        [UnityTest] public IEnumerator Picture_Layout_VerticalUpFlip() => LayoutPicture("layout-vertical-up-flip", FreehandLayout.Vertical, false, FreehandMenuFlags.Reserved0, FreehandPositionHint.Up);

        [UnityTest]
        public IEnumerator Picture_Vr_MainMenu()
        {
            yield return Start(false);
            yield return _m.Open(R);
            Golden.Check("vr-main", _m.Picture());
        }

        [UnityTest]
        public IEnumerator Picture_Vr_LeftHandMainMenu()
        {
            yield return Start(false);
            yield return _m.Open(L);
            Golden.Check("vr-main-left", _m.Picture());
        }

        [UnityTest]
        public IEnumerator Picture_Vr_HoveredItem()
        {
            yield return Start(false);
            yield return _m.Open(R);
            yield return _m.AimAtSlot(R, 1);
            Golden.Check("vr-hover-options", _m.Picture());
        }

        [UnityTest]
        public IEnumerator Picture_Vr_Japanese()
        {
            yield return Start(false);
            _m.Menu.Host.SetLanguageForTest("ja");
            yield return _m.FontSetLoaded(FreehandTranslations.SetJa);
            yield return _m.Open(R);
            yield return _m.ClickSlot(1);   // Options
            _m.AimAway(R);
            yield return _m.Settle();
            Golden.Check("vr-options-ja", _m.Picture());
        }

        [UnityTest]
        public IEnumerator Picture_Desktop_MainMenu()
        {
            yield return Start(true);
            yield return _m.Open();
            Golden.Check("desktop-main", _m.Picture());
        }

        [UnityTest]
        public IEnumerator Picture_Desktop_Options()
        {
            yield return Start(true);
            yield return _m.Open();
            yield return _m.ClickLabel("Options");
            _m.AimAway(R);
            yield return _m.Settle();
            Golden.Check("desktop-options", _m.Picture());
        }

        private IEnumerator OptionsSubPage(string name, params string[] path)
        {
            yield return Start(false);
            yield return _m.Open(R);
            yield return _m.ClickLabel("Options");
            foreach (string p in path) yield return _m.ClickLabel(p);
            _m.AimAway(R);
            yield return _m.Settle();
            Golden.Check(name, _m.Picture());
        }

        [UnityTest] public IEnumerator Picture_Vr_Appearance() => OptionsSubPage("vr-appearance", "Appearance");
        [UnityTest] public IEnumerator Picture_Vr_ShareChoices() => OptionsSubPage("vr-share", "Show menu to other users");
        [UnityTest] public IEnumerator Picture_Vr_Debug() => OptionsSubPage("vr-debug", "Debug");
        [UnityTest] public IEnumerator Picture_Vr_Language() => OptionsSubPage("vr-language", "Debug", "Language");
        [UnityTest] public IEnumerator Picture_Vr_ContentLanguage() => OptionsSubPage("vr-content-language", "User-content language");
        [UnityTest] public IEnumerator Picture_Vr_TextColor() => OptionsSubPage("vr-textcolor", "Appearance", "Text colour");
        [UnityTest] public IEnumerator Picture_Vr_BackgroundSlider() => OptionsSubPage("vr-background-slider", "Appearance", "Text background opacity");

        [UnityTest]
        public IEnumerator Picture_Vr_BookmarksBar()
        {
            yield return Start(false);
            yield return _m.Open(R);
            yield return _m.ClickLabel("Options");
            yield return _m.ClickSlot(MenuHarness.SlotStar);
            yield return _m.ClickLabel("Appearance");
            yield return _m.ClickSlot(MenuHarness.SlotStar);
            _m.AimAway(R);
            yield return _m.Settle();
            Golden.Check("vr-bookmarks", _m.Picture());
        }

        [UnityTest]
        public IEnumerator Picture_Vr_PropFlash()
        {
            yield return Start(false);
            StandardProp(true, new Color(0.9f, 0.4f, 0.1f), FreehandLayout.Cardinal);
            yield return _m.Open(R);
            yield return OpenProp();
            int alpha = _m.FindLabel(R, "Alpha").Slot;
            yield return _m.Close(R);
            _m.TurnHoldClickOn();
            yield return _m.HoldAndRelease(alpha);   // (4 frames after the release: the middle of the 0.15 s flash)
            Assert.IsTrue(_m.IsOpen(R), "still flashing");
            Golden.Check("vr-prop-flash", _m.Picture());
        }
    }
}
