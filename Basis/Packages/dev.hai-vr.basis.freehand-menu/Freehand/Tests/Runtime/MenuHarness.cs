using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using HVR.Freehand.Internal;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;
using MenuComponent = HVR.Freehand.Internal.FreehandMenuCore;
using MenuShell = HVR.Freehand.Internal.FreehandMenu;

namespace HVR.Freehand.Tests
{
    // A menu in a controlled world, for the behaviour tests: its own save folder (so it starts from the default settings), a fixed clock (1/60 s per frame),
    // a camera, a stand-in avatar with hands and fingers, fake controllers, keyboard and mouse, and frames drawn by the test (FreehandRender.Manual).
    //
    // Everything is read from what the menu SHOWS (its text objects and renderers) and driven through the adapters (input, rig, camera), not through the
    // menu's internals, so that these tests stay valid while FreehandMenu is restructured.
    internal sealed class MenuHarness
    {
        public const int Left = 0;
        public const int Right = 1;
        public const int SlotBack = 16;
        public const int SlotStar = 18;
        public const int SlotTitle = 53;
        public const int SlotClose = 63;
        public const int RowBase = 100;   // the slot number here of row r of a long page, from the 17th row on (r >= 16): RowBase + r

        private const int Slots = 64;
        private const int Sets = 9;
        private const int TextCount = Sets * 2 * 3 * Slots;
        private static readonly Vector3 PalmOffset = new Vector3(0f, 0f, 0.048f);   // 60% of the way from the wrist to the finger roots (0.08 in front of it)

        public readonly FreehandFakeInput Input = new FreehandFakeInput();
        public MenuComponent Menu { get; private set; }
        public GameObject MenuObject { get; private set; }
        public Camera Camera { get; private set; }
        public readonly bool Desktop;
        public readonly string SaveRoot;

        private GameObject _rigObject;
        private readonly Transform[] _hands = new Transform[2];
        private readonly Vector3[] _homes = { new Vector3(-0.15f, 1.3f, 0.35f), new Vector3(0.15f, 1.3f, 0.35f) };
        private Vector2 _pointer;   // desktop: where the menu's pointer is, pixels from the centre of the screen (the menu adds the mouse movement to it)
        private RenderTexture _target;
        private float _oldCapture;

        private MenuHarness(bool desktop, string saveRoot)
        {
            Desktop = desktop;
            SaveRoot = saveRoot ?? Path.Combine(Application.temporaryCachePath, "freehand-tests", Guid.NewGuid().ToString("N"));
        }

        // ---- set up and tear down ----

        public static IEnumerator Create(bool desktop, Action<MenuHarness> done, string saveRoot = null)
        {
            while (FreehandBootstrap.Loading) { UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true; yield return null; }   // (the bootstrap's menu, loaded through Addressables, must not arrive after the test made its own)
            MenuHarness m = new MenuHarness(desktop, saveRoot);
            m._oldCapture = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            FreehandSave.RootOverride = m.SaveRoot;
            FreehandPlatform.DesktopOverride = desktop;
            FreehandControllerInput.Fake = m.Input;
            FreehandRender.Manual = true;
            FreehandTick.Manual = true;
            m.MakeCamera();
            m.MakeRig();
            foreach (MenuShell old in Object.FindObjectsByType<MenuShell>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Object.DestroyImmediate(old.transform.root.gameObject);
            yield return m.StartMenu();
            done(m);
        }

        // The menu prefab, straight from the project (the tests run in the editor; the bootstrap loads it through Addressables).
        private static GameObject LoadPrefab()
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(UnityEditor.AssetDatabase.GUIDToAssetPath(FreehandBootstrap.PrefabGuid));
#else
            return null;
#endif
        }

        private IEnumerator StartMenu(bool english = true)
        {
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;   // Basis' own errors (no scene, respawns of its player) are not ours
            if (english) global::Basis.BasisUI.BasisLocalization.LoadLanguage("en");   // (the menu follows the framework's language, which a test may have changed)
            GameObject prefab = LoadPrefab();
            Assert.IsNotNull(prefab, "the menu prefab is missing");
            MenuObject = Object.Instantiate(prefab);
            MenuObject.name = "FreehandMenu (test)";
            Menu = MenuObject.GetComponentInChildren<MenuShell>(true).Core;
            yield return Frames(45);   // Start, the first poll of the rig, the saved settings (loaded 0.5 s after the start)
            Menu._settings._open.LeftStick = true;   // (off by default: most tests are about what the left hand's menu does, not about how it opens; not saved)
            Menu._settings._open.RKey = true;        // (off by default too: the desktop tests open the menu with R; not saved)
            if (english) Menu.Host.SetLanguageForTest("en");
            yield return Frames(2);
        }

        // The menu is destroyed and made again (same save folder): what it saved is loaded again. english: the language is then set to English (as at the start of a test);
        // false keeps the saved one.
        public IEnumerator Restart(bool english = true)
        {
            Object.DestroyImmediate(MenuObject);
            yield return Frames(1);
            yield return StartMenu(english);
        }

        // The props' shims of a test: their Update runs every frame, as a prop's would.
        public readonly List<BasisFreehandMenuShim> Shims = new List<BasisFreehandMenuShim>();
        private readonly List<GameObject> _owners = new List<GameObject>();

        internal sealed class PropOwner : MonoBehaviour { }

        // A prop: its shim (owned by a new object), its English texts, and its root menu.
        public BasisFreehandMenuShim AddProp(string uuid, TestRootMenu root, Dictionary<string, string> english)
        {
            return AddProp(AsRoot(uuid, root), english);
        }

        public BasisFreehandMenuShim AddProp(string uuid, TestRootMenu root, Dictionary<string, string> english, Color theme)
        {
            return AddProp(AsRoot(uuid, root, theme), english);
        }

        private BasisFreehandMenuShim AddProp(FreehandRootMenu root, Dictionary<string, string> english)
        {
            GameObject owner = new GameObject("Freehand test prop");
            _owners.Add(owner);
            BasisFreehandMenuShim shim = new BasisFreehandMenuShim(owner.AddComponent<PropOwner>());
            if (english != null) shim.AddLocalization("en", english);
            bool ok = shim.AddRoot(root);
            Assert.IsTrue(ok, "AddRoot refused the test prop");
            Shims.Add(shim);
            return shim;
        }

        public GameObject OwnerOf(BasisFreehandMenuShim shim) => _owners[Shims.IndexOf(shim)];

        // The prop stops and is gone (as in its OnDestroy): Stop, no more Update calls, its owner destroyed.
        public void StopProp(BasisFreehandMenuShim shim)
        {
            shim.Stop();
            int i = Shims.IndexOf(shim);
            if (i < 0) return;
            Shims.RemoveAt(i);
            if (_owners[i] != null) Object.DestroyImmediate(_owners[i]);
            _owners.RemoveAt(i);
        }

        // A test menu tree that also carries the id and title key of its root.
        public class TestRootMenu : FreehandMenu
        {
            public readonly string Id;
            public readonly string LocalizationKey;
            public TestRootMenu(string id, string localizationKey = "root") { Id = id; LocalizationKey = localizationKey; }
        }

        public static FreehandRootMenu AsRoot(string uuid, TestRootMenu menu)
        {
            return new FreehandRootMenu(uuid, menu.Id, menu.LocalizationKey, menu);
        }

        public static FreehandRootMenu AsRoot(string uuid, TestRootMenu menu, Color theme)
        {
            return new FreehandRootMenu(uuid, menu.Id, menu.LocalizationKey, menu) { HasThemeColor = true, ThemeColor = theme };
        }

        private static readonly List<string> s_log = new List<string>();

        // Adds listeners to the item that write "Press a RightHand" (type, id, hand) to the log read by Events.
        public static FreehandItem Listen(FreehandItem item, bool press = false, bool release = false, bool hoverStart = false, bool hoverEnd = false)
        {
            if (press) item.OnPress += Log;
            if (release) item.OnRelease += Log;
            if (hoverStart) item.OnHoverStart += Log;
            if (hoverEnd) item.OnHoverEnd += Log;
            return item;
        }

        private static void Log(FreehandInteractionEvent e) { s_log.Add(e.EventType + " " + e.Id + " " + e.Hand); }

        // The interaction events the listeners got when the shim pumped, since the last call, as "Press a RightHand".
        public static List<string> Events(BasisFreehandMenuShim shim)
        {
            shim.PumpEvents();
            List<string> l = new List<string>(s_log);
            s_log.Clear();
            return l;
        }

        public void Dispose()
        {
            foreach (BasisFreehandMenuShim s in Shims) s.Stop();
            foreach (GameObject o in _owners) if (o != null) Object.DestroyImmediate(o);
            if (MenuObject != null) Object.DestroyImmediate(MenuObject);
            if (_rigObject != null) Object.DestroyImmediate(_rigObject);
            if (Camera != null) Object.DestroyImmediate(Camera.gameObject);
            if (_target != null) Object.DestroyImmediate(_target);
            FreehandSave.RootOverride = null;
            FreehandPlatform.DesktopOverride = null;
            FreehandControllerInput.Fake = null;
            FreehandCamera.Override = null;
            FreehandPlayers.Fake = null;
            FreehandRender.Manual = false;
            FreehandTick.Manual = false;
            FreehandLocks.ReleaseAll();
            FreehandHandBlocks.ReleaseAll();
            Time.captureDeltaTime = _oldCapture;
            try { if (Directory.Exists(SaveRoot)) Directory.Delete(SaveRoot, true); } catch (IOException) { }
            // the other tests expect the menu that FreehandBootstrap makes
            GameObject prefab = LoadPrefab();
            if (prefab != null && Object.FindFirstObjectByType<MenuShell>(FindObjectsInactive.Include) == null)
            {
                GameObject again = Object.Instantiate(prefab);
                again.name = "FreehandMenu";
                Object.DontDestroyOnLoad(again);
            }
        }

        private void MakeCamera()
        {
            GameObject go = new GameObject("Freehand test camera");
            go.transform.SetPositionAndRotation(new Vector3(0f, 1.6f, 0f), Quaternion.identity);
            Camera = go.AddComponent<Camera>();
            _target = new RenderTexture(1280, 720, 16);
            Camera.targetTexture = _target;
            Camera.fieldOfView = FreehandLayoutEngine.ReferenceFieldOfView;   // the desktop menu has its reference size here
            Camera.enabled = false;   // nothing needs to be rendered: the tests read the objects
            FreehandCamera.Override = Camera;
        }

        private void MakeRig()
        {
            _rigObject = new GameObject("Freehand test rig");
            FreehandPlayers.FakeRig rig = new FreehandPlayers.FakeRig { Animator = _rigObject.AddComponent<Animator>(), Scale = 1f };
            HumanBodyBones[][] fingers =
            {
                new[] { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftLittleProximal },
                new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightRingProximal, HumanBodyBones.RightLittleProximal },
            };
            for (int h = 0; h < 2; h++)
            {
                Transform hand = new GameObject(h == 0 ? "LeftHand" : "RightHand").transform;
                hand.SetParent(_rigObject.transform, false);
                hand.position = _homes[h];
                rig.Bones[h == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand] = hand;
                for (int f = 0; f < 4; f++)
                {
                    Transform finger = new GameObject(fingers[h][f].ToString()).transform;
                    finger.SetParent(hand, false);
                    finger.localPosition = new Vector3((f - 1.5f) * 0.02f, 0f, 0.08f);   // their mean is 0.08 in front of the wrist
                    rig.Bones[fingers[h][f]] = finger;
                }
                _hands[h] = hand;
            }
            FreehandPlayers.Fake = rig;
        }

        // ---- time ----

        // n frames: the menu ticks and reads the input (as Basis' OnUpdate would), then the frame is drawn (as Basis' camera would).
        public IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++)
            {
                UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;   // (Basis logs errors while its player falls and respawns in the empty test scene; the flag does not last)
                yield return null;
                UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
                FreehandTick.RaiseForTest();   // the menu reads the input (Basis' OnUpdate in the game)
                Input.MouseDelta = Vector2.zero;   // a movement lasts one frame
                FreehandRender.RaiseForTest();
            }
        }

        // Waits for a font set that is loaded through Addressables (Japanese, Korean, Chinese): the menu shows no text of it before it is there.
        public IEnumerator FontSetLoaded(int set)
        {
            for (int i = 0; i < 600 && Menu._view.FontSet(set) == null; i++) yield return Frames(1);
            Assert.IsNotNull(Menu._view.FontSet(set), "the font set " + set + " did not load (is it in the Addressables group \"HVR Freehand Menu Fonts\"?)");
            yield return Frames(2);
        }

        // Long enough for every animation of the menu (page transitions, hover, the bookmarks bar, centring) to finish.
        public IEnumerator Settle() => Frames(90);

        // ---- the hands (VR) and the pointer (desktop) ----

        public void HandHome(int h) => _hands[h].position = _homes[h];

        // VR: the hand is moved so that the ray from the eye through its palm goes through p. Desktop: the pointer is moved onto p.
        public void AimAt(int h, Vector3 p)
        {
            if (Desktop)
            {
                Vector3 s = Camera.WorldToScreenPoint(p);
                Vector2 want = new Vector2(s.x - Camera.pixelWidth * 0.5f, s.y - Camera.pixelHeight * 0.5f);
                Input.MouseDelta += want - _pointer;
                _pointer = want;
                return;
            }
            Vector3 eye = Camera.transform.position;
            Vector3 palm = eye + (p - eye).normalized * 0.3f;
            _hands[h].position = palm - PalmOffset;
        }

        // Aims where nothing can be hovered.
        public void AimAway(int h)
        {
            if (Desktop)
            {
                AimAt(h, Camera.transform.position + new Vector3(0.9f, -0.5f, 1f));
                return;
            }
            _hands[h].position = Camera.transform.position + new Vector3(h == 0 ? -0.3f : 0.3f, -0.6f, 0.05f) - PalmOffset;
        }

        public IEnumerator AimAtSlot(int h, int slot)
        {
            Shown t = Find(h, slot);
            Assert.IsNotNull(t, "slot " + slot + " is not shown. Shown:\n" + Describe(h));
            AimAt(h, t.Position);
            yield return Frames(30);   // the hover animation
        }

        // ---- buttons ----

        private FreehandFakeInput.Controller Controller(int h) => Input.Hand(h == 0 ? FreehandControllerHand.Left : FreehandControllerHand.Right);

        public int MenuHand => Desktop ? Right : -1;

        // Opens the menu of hand h (desktop: R) where the hand is (desktop: in front of the camera), then aims away and lets go: the menu stays open.
        public IEnumerator Open(int h = Right)
        {
            if (Desktop) h = Right;
            HandHome(h);
            yield return PressMenuButton(h, true);
            yield return Frames(4);
            AimAway(h);
            yield return Frames(4);
            yield return PressMenuButton(h, false);
            yield return Settle();
        }

        // The thumbstick click of hand h (desktop: R) down or up.
        public IEnumerator PressMenuButton(int h, bool down)
        {
            if (Desktop)
            {
                Input.RKey = down;
                if (down) _pointer = Vector2.zero;   // the menu puts its pointer back in the middle when it opens
            }
            else Controller(h).StickClick = down;
            yield return Frames(4);   // (the thumbstick click is debounced)
        }

        // Closes an open menu (the same button).
        public IEnumerator Close(int h = Right)
        {
            if (Desktop) h = Right;
            yield return PressMenuButton(h, true);
            yield return PressMenuButton(h, false);
            yield return Settle();
        }

        // The trigger (desktop: the left mouse button) pressed and let go over what is hovered.
        public void HoldTrigger(bool down, int h = Right) { Controller(h).Trigger = down ? 1f : 0f; }

        public IEnumerator Click(int h = Right)
        {
            if (Desktop) Input.MouseLeft = true; else Controller(h).Trigger = 1f;
            yield return Frames(3);
            if (Desktop) Input.MouseLeft = false; else Controller(h).Trigger = 0f;
            yield return Frames(3);
        }

        // Aims at the slot, clicks it and waits for the menu to settle.
        public IEnumerator ClickSlot(int slot, int h = Right)
        {
            if (Desktop) h = Right;
            yield return AimAtSlot(h, slot);
            yield return Click(h);
            yield return Settle();
        }

        // Aims at the shown text (of hand h) whose plain text is `label` and clicks it.
        public IEnumerator ClickLabel(string label, int h = Right)
        {
            if (Desktop) h = Right;
            Shown t = FindLabel(h, label);
            Assert.IsNotNull(t, "\"" + label + "\" is not shown. Shown:\n" + Describe(h));
            yield return ClickSlot(t.Slot, h);
        }

        // The hold-and-release option is disabled in the menu (FreehandMenuSettings.HoldClickOffered): its code is still tested by switching it on directly.
        public void TurnHoldClickOn() { Menu._settings._options.HoldClick = 1; }

        // Hold-and-release: the menu button goes down (the menu opens), the hand aims at the slot, and the button goes up.
        public IEnumerator HoldAndRelease(int slot, int h = Right)
        {
            if (Desktop) h = Right;
            HandHome(h);
            yield return PressMenuButton(h, true);
            yield return Settle();
            yield return AimAtSlot(h, slot);
            yield return PressMenuButton(h, false);
        }

        // ---- what is shown ----

        public sealed class Shown
        {
            public int Hand, Slot, Kind, Set;   // Kind: 0 centred label, 1 left-aligned value (or caption), 2 right-aligned label of a settings row
            public string Raw;
            public string Plain;
            public Vector3 Position;
            public Color Color;
            public float Scale;
            public override string ToString() => "slot " + Slot + " kind " + Kind + " set " + Set + ": " + Plain;
        }

        // The texts the menu of hand h shows, by slot.
        public List<Shown> ShownTexts(int h)
        {
            List<Shown> list = new List<Shown>();
            Transform root = Menu.menuTextRoot;
            for (int i = 0; i < TextCount && i < root.childCount; i++)
            {
                Transform c = root.GetChild(i);
                if (!c.gameObject.activeInHierarchy) continue;
                int slot = i % Slots, kind = (i / Slots) % 3, hand = (i / (Slots * 3)) % 2, set = i / (Slots * 6);
                if (hand != h) continue;
                TextMeshPro t = c.GetComponent<TextMeshPro>();
                if (t == null || string.IsNullOrEmpty(t.text)) continue;
                list.Add(new Shown { Hand = hand, Slot = slot, Kind = kind, Set = set, Raw = t.text, Plain = Plain(t.text), Position = c.position, Color = t.color, Scale = c.localScale.x });
            }
            for (int i = TextCount; i < root.childCount; i++)
            {
                // the texts the menu made for the rows the prefab has none for: "MenuTextRow" + their index in the menu of a hand's numbering
                Transform c = root.GetChild(i);
                if (!c.gameObject.activeInHierarchy || !c.name.StartsWith("MenuTextRow", StringComparison.Ordinal)) continue;
                int index = int.Parse(c.name.Substring("MenuTextRow".Length));
                int all = FreehandSlots.Slots;
                int row = index % all, kind = (index / all) % 3, hand = (index / (all * 3)) % 2, set = index / (all * 6);
                if (hand != h) continue;
                TextMeshPro t = c.GetComponent<TextMeshPro>();
                if (t == null || string.IsNullOrEmpty(t.text)) continue;
                list.Add(new Shown { Hand = hand, Slot = RowBase + row, Kind = kind, Set = set, Raw = t.text, Plain = Plain(t.text), Position = c.position, Color = t.color, Scale = c.localScale.x });
            }
            list.Sort((a, b) => a.Slot != b.Slot ? a.Slot.CompareTo(b.Slot) : a.Kind.CompareTo(b.Kind));
            return list;
        }

        public bool IsOpen(int h) => ShownTexts(h).Count > 0;

        // The label of a slot (centred or right-aligned text), null when the slot shows nothing.
        public Shown Find(int h, int slot)
        {
            foreach (Shown t in ShownTexts(h)) if (t.Slot == slot && t.Kind != 1) return t;
            foreach (Shown t in ShownTexts(h)) if (t.Slot == slot) return t;
            return null;
        }

        public string Label(int h, int slot) => Find(h, slot)?.Plain;

        // The value (or caption) of a slot, null when it has none.
        public string Value(int h, int slot)
        {
            Shown label = Find(h, slot);
            foreach (Shown t in ShownTexts(h)) if (t.Slot == slot && t.Kind == 1 && t != label) return t.Plain;
            return null;
        }

        public Shown FindLabel(int h, string plain)
        {
            foreach (Shown t in ShownTexts(h)) if (t.Plain == plain && t.Kind != 1) return t;
            foreach (Shown t in ShownTexts(h)) if (t.Plain == plain && t.Slot < SlotBack) return t;   // (an item of a side column of a "Center and sides" menu is a "choice" text)
            return null;
        }

        // The labels of the items (slots 0-15, then the rows of a long page), in slot order.
        public List<string> ItemLabels(int h)
        {
            List<string> l = new List<string>();
            int last = -1;
            foreach (Shown t in ShownTexts(h))
            {
                if ((t.Slot >= SlotBack && t.Slot < RowBase) || t.Slot == last) continue;
                Shown label = Find(h, t.Slot);
                if (label == null) continue;
                last = t.Slot;
                l.Add(label.Plain);
            }
            return l;
        }

        public string Title(int h) => Label(h, SlotTitle);

        public string Describe(int h)
        {
            StringBuilder sb = new StringBuilder();
            foreach (Shown t in ShownTexts(h)) sb.Append("  ").Append(t).Append('\n');
            return sb.Length == 0 ? "  (nothing)\n" : sb.ToString();
        }

        private static readonly Regex Tags = new Regex("<[^>]*>");

        // The text without its rich text tags and icons (Material Icons, U+E000 to U+F8FF), spaces trimmed.
        public static string Plain(string raw)
        {
            string s = Tags.Replace(raw ?? "", "");
            StringBuilder sb = new StringBuilder(s.Length);
            foreach (char c in s) if (c < '' || c > '') sb.Append(c);
            return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
        }

        // ---- the whole picture (golden files) ----

        // Every visible object of the menu (texts, rectangles, lines, dots, icons, discs): where it is (relative to the camera), its size, colour and text.
        public string Picture()
        {
            StringBuilder sb = new StringBuilder();
            Transform cam = Camera.transform;
            foreach (Renderer r in MenuObject.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                Transform t = r.transform;
                TextMeshPro tmp = r.GetComponent<TextMeshPro>();
                LineRenderer line = r as LineRenderer;
                if (tmp != null && string.IsNullOrEmpty(tmp.text)) continue;
                if (line != null && line.positionCount == 0) continue;
                sb.Append(PathOf(t)).Append(" | p ").Append(V(cam.InverseTransformPoint(t.position))).Append(" | r ").Append(V(t.rotation.eulerAngles, 1)).Append(" | s ").Append(V(t.lossyScale));
                if (tmp != null) sb.Append(" | c ").Append(C(tmp.color)).Append(" | \"").Append(tmp.text.Replace("\n", "\\n")).Append('"');
                if (line != null)
                {
                    sb.Append(" | w ").Append(F(line.widthMultiplier)).Append(" | c ").Append(C(line.startColor));
                    for (int i = 0; i < line.positionCount; i++) sb.Append(" | ").Append(V(cam.InverseTransformPoint(line.GetPosition(i))));
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }

        private string PathOf(Transform t)
        {
            string p = t.name;
            while (t.parent != null && t.parent != MenuObject.transform) { t = t.parent; p = t.name + "/" + p; }
            return p;
        }

        private static string F(float f, int digits = 4)
        {
            double r = Math.Round(f, digits);
            if (r == 0) r = 0;   // no "-0"
            return r.ToString("F" + digits, CultureInfo.InvariantCulture);
        }

        private static string V(Vector3 v, int digits = 4) => F(v.x, digits) + " " + F(v.y, digits) + " " + F(v.z, digits);
        private static string C(Color c) => F(c.r, 3) + " " + F(c.g, 3) + " " + F(c.b, 3) + " " + F(c.a, 3);
    }

    // Golden files: Freehand/Tests/Golden~/<name>.txt (Unity ignores a folder whose name ends in ~). A missing file is written (the test is then Inconclusive: check it and commit it); a different one fails and the
    // actual text is written next to it as <name>.actual.txt. FREEHAND_RECORD_GOLDEN=1 rewrites them all.
    internal static class Golden
    {
        public static string Folder
        {
            get
            {
#if UNITY_EDITOR
                UnityEditor.PackageManager.PackageInfo info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(Golden).Assembly);
                if (info != null) return Path.Combine(info.resolvedPath, "Freehand", "Tests", "Golden~");
#endif
                return Path.GetFullPath("Packages/dev.hai-vr.basis.freehand-menu/Freehand/Tests/Golden~");
            }
        }

        public static void Check(string name, string actual)
        {
            actual = actual.Replace("\r\n", "\n");
            string file = Path.Combine(Folder, name + ".txt");
            string actualFile = Path.Combine(Folder, name + ".actual.txt");
            bool record = Environment.GetEnvironmentVariable("FREEHAND_RECORD_GOLDEN") == "1";
            if (record || !File.Exists(file))
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(file, actual, new UTF8Encoding(false));
                if (File.Exists(actualFile)) File.Delete(actualFile);
                Assert.Inconclusive("golden file written: " + file);
            }
            string expected = File.ReadAllText(file, Encoding.UTF8).Replace("\r\n", "\n");
            if (expected == actual)
            {
                if (File.Exists(actualFile)) File.Delete(actualFile);
                return;
            }
            File.WriteAllText(actualFile, actual, new UTF8Encoding(false));
            string[] e = expected.Split('\n'), a = actual.Split('\n');
            StringBuilder sb = new StringBuilder("differs from the golden file " + name + ".txt (actual written to " + name + ".actual.txt):\n");
            int shown = 0;
            for (int i = 0; i < Math.Max(e.Length, a.Length) && shown < 8; i++)
            {
                string el = i < e.Length ? e[i] : "(none)", al = i < a.Length ? a[i] : "(none)";
                if (el == al) continue;
                sb.Append("line ").Append(i + 1).Append("\n  expected: ").Append(el).Append("\n  actual:   ").Append(al).Append('\n');
                shown++;
            }
            Assert.Fail(sb.ToString());
        }
    }
}
