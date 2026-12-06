using System;
using Basis;
using Basis.Network.Core;
using Basis.Shims;
using HVR.Freehand;
using UnityEngine;

namespace HVR.Freehand.Example
{
    // A small example of a prop that uses the Freehand menu (see SHIM.md of the package). It is a cube that can be picked up; the menu's line is drawn towards it.
    //   bottom  a clock, updated every second       (here)
    //   right   a smiley that spawns an emoji      (FreehandExampleEmote.cs)
    //   left    send / erase a chat message         (FreehandExampleChat.cs)
    // The emoji and the messages are seen by everybody. A copy of the prop that starts late asks the other players for their message, so the message is shown to them too.
    [Cilboxable]
    public class FreehandExample : MonoBehaviour
    {
        // One JSON file per language (key -> text). English is the fallback.
        public TextAsset LocEn;
        public TextAsset LocFr;
        public TextAsset LocDe;
        public TextAsset LocJa;
        public TextAsset LocKo;
        public TextAsset LocEs;
        public TextAsset LocZhHant;
        public TextAsset LocZhHans;
        public TextAsset LocIt;
        public TextAsset LocPt;
        public TextAsset LocEsMx;
        public TextAsset LocNl;
        public TextAsset LocRu;
        public TextAsset LocAr;
        public TextAsset LocUr;
        public TextAsset LocHi;
        public TextAsset LocBn;
        public Texture2D SmileIcon;

        private const string Uuid = "5a1d3c0e-6b7f-4e29-9a54-2f8c71d0b3e6";

        private BasisFreehandMenuShim freehand;
        private BasisNetworkShim network;
        private byte _started;
        private int _lastSecond = -1;
        private Transform cube;
        private FreehandExampleChat _chat;
        private FreehandExampleEmote _emote;

        private void Start()
        {
            Transform root = transform.parent != null ? transform.parent : transform;
            cube = root.Find("Cube");
            _chat = new FreehandExampleChat();
            _chat.Init(root);
            _emote = new FreehandExampleEmote();
            _emote.Init(root);
            network = SafeUtil.MakeNetworkable(this);
            if (network != null)
            {
                _chat.network = network;
                _emote.network = network;
                network.NetworkReady += OnNetReady;
                network.NetworkMessageReceived += OnNetMessage;
            }
            _started = 1;
            StartMenu();
        }

        // ---- the menu ----

        private void StartMenu()
        {
            freehand = new BasisFreehandMenuShim(this);
            _chat.freehand = freehand;
            freehand.OnIconRequested += OnIconRequested;
            freehand.SetFallbackLanguage("en");
            freehand.AddLocalization("en", LocEn);
            freehand.AddLocalization("fr", LocFr);
            freehand.AddLocalization("de", LocDe);
            freehand.AddLocalization("ja", LocJa);
            freehand.AddLocalization("ko", LocKo);
            freehand.AddLocalization("es", LocEs);
            freehand.AddLocalization("zh-Hant", LocZhHant);
            freehand.AddLocalization("zh-Hans", LocZhHans);
            freehand.AddLocalization("it", LocIt);
            freehand.AddLocalization("pt", LocPt);
            freehand.AddLocalization("es-MX", LocEsMx);
            freehand.AddLocalization("nl", LocNl);
            freehand.AddLocalization("ru", LocRu);
            freehand.AddLocalization("ar", LocAr);
            freehand.AddLocalization("ur", LocUr);
            freehand.AddLocalization("hi", LocHi);
            freehand.AddLocalization("bn", LocBn);
            BuildMenu();
        }

        private void BuildMenu()
        {
            FreehandMenu menu = new FreehandMenu
            {
                Layout = FreehandLayout.CenterAndSides
            };

            // The time is not a translation: it is a raw label.
            FreehandItem clock = new FreehandItem("clock")
            {
                List = FreehandItemList.Down,
                Flags = FreehandItemFlags.Unclickable,
                LabelRaw = TimeText()
            };
            menu.Items.Add(clock);

            menu.Items.Add(_emote.CreateItem(e => _emote.Request()));

            menu.Items.Add(_chat.CreateSendItem(e => OpenKeyboard()));
            menu.Items.Add(_chat.CreateEraseItem(e => _chat.Erase()));

            FreehandRootMenu rootMenu = new FreehandRootMenu(Uuid, "example", "menu.title", menu)
            {
                HasThemeColor = true,
                ThemeColor = new Color(0f, 1f, 1f),
                Anchor = cube != null ? cube : transform
            };
            freehand.AddRoot(rootMenu);
        }

        private void OnEnable()
        {
            if (freehand == null && _started == 1) StartMenu();
        }

        private void OnDisable()
        {
            if (freehand != null) { freehand.Stop(); freehand = null; }
        }

        private static string Two(int value)
        {
            return value < 10 ? "0" + value : "" + value;
        }

        private string TimeText()
        {
            DateTime now = DateTime.Now;
            return Two(now.Hour) + ":" + Two(now.Minute) + ":" + Two(now.Second);
        }

        private void OnIconRequested(string name)
        {
            freehand.SendIconTexture(name, name == "smile" ? SmileIcon : null);
        }

        private void OpenKeyboard()
        {
            BasisKeyboardShim.Open(this, _chat.MineText, null, FreehandExampleChat.MaxChars, BasisKeyboardContent.Standard, OnKeyboardSubmit, null);
        }

        private void OnKeyboardSubmit(string text)
        {
            _chat.Submit(text);
        }

        // ---- network ----

        private void OnNetReady()
        {
            _chat.NetReady = 1;
            _emote.NetReady = 1;
            _chat.RequestMessages();
        }

        private void OnNetMessage(ushort playerID, byte[] b, DeliveryMethod method)
        {
            if (b == null || b.Length < 1) return;
            if (_emote.HandleNetMessage(b)) return;
            _chat.HandleNetMessage(playerID, b);
        }

        // ---- every frame ----

        private void Update()
        {
            _emote.Update();
            _chat.Update();
            int second = DateTime.Now.Second;
            if (second != _lastSecond)
            {
                _lastSecond = second;
                freehand.SetLabelRaw("", "clock", TimeText());
            }
            freehand.PumpEvents();
        }
    }
}
