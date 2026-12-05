using System;
using Basis;
using Basis.Network.Core;
using Basis.Scripts.BasisSdk.Players;
using Basis.Shims;
using HVR.Freehand;
using TMPro;
using UnityEngine;

namespace HVR.Freehand.Example
{
    // The chat of prop-freehand-example. A plain class owned by FreehandExample (which creates it, forwards the menu listeners and the network messages to it).
    //
    // "Send message" opens the Basis keyboard; the text becomes the item's caption and floats above your head, upright (it only turns about the world's Y axis to face whoever looks at it), until it is erased.
    // It is drawn with the same fonts as the Freehand menu; which font set is used depends on the language of the player who wrote it, so that CJK text uses the right glyph variants.
    // "Erase" is hidden (but keeps its place) until a message exists.
    [Cilboxable]
    public class FreehandExampleChat
    {
        public const int MaxChars = 120;

        private const int ChatSlots = 8;        // messages shown at the same time (the local player's and the others')
        private const int FontSets = 6;         // 0 Latin, 1 Japanese, 2 Korean, 3 Traditional Chinese (TW), 4 Simplified Chinese, 5 Hong Kong
        private const float ChatHeight = 0.5f;      // metres above the head bone (times the avatar scale)
        private const byte MsgChat = 2;
        private const byte MsgClear = 3;
        private const byte MsgRequest = 4;   // "who has a message?": sent by a copy of the prop that just started, answered by the players who have one
        private const int LocalKey = -1;

        // given by FreehandExample
        public BasisFreehandMenuShim freehand;
        public BasisNetworkShim network;
        public byte NetReady;

        // the local player's message (what the menu shows)
        public byte HaveMine;
        public string MineText = "";
        private int _mineSet;

        // one object per slot with one TextMeshPro per font set (made in the prefab; only the text and the active state change here)
        private Transform _chatsRoot;
        private Transform[] _chatTransforms;
        private int[] _chatKeys;        // -2 = free, LocalKey = the local player, otherwise a player id

        // root is the prop's root, "Chats" is a child of it
        public void Init(Transform root)
        {
            _chatTransforms = new Transform[ChatSlots];
            _chatKeys = new int[ChatSlots];
            _chatsRoot = root.Find("Chats");
            for (int i = 0; i < ChatSlots; i++)
            {
                _chatKeys[i] = -2;
                if (_chatsRoot == null) continue;
                _chatTransforms[i] = _chatsRoot.GetChild(i);
                _chatTransforms[i].gameObject.SetActive(false);
            }
        }

        // ---- the menu items (FreehandExample gives the OnPress listeners: they must be methods of the MonoBehaviour) ----

        // The Send item opens the keyboard: the menu closes when the trigger is released, so that the keyboard has the view to itself.
        private const FreehandItemFlags SendFlags = FreehandItemFlags.CloseMenuOnRelease;

        // Once a message exists, the item shows it as a caption (ValueIsCaption + Value).
        public FreehandItem CreateSendItem(Action<FreehandInteractionEvent> onPress)
        {
            return new FreehandItem("send", "item.send", onPress)
            {
                List = FreehandItemList.Left,
                Flags = HaveMine == 1 ? SendFlags | FreehandItemFlags.ValueIsCaption : SendFlags,
                ValueRaw = HaveMine == 1 ? MineText : ""   // what the player typed is not a translation: a raw value
            };
        }

        // HiddenButTakesSpace: not drawn and not clickable, but it keeps its place so that the menu does not jump when it appears.
        public FreehandItem CreateEraseItem(Action<FreehandInteractionEvent> onPress)
        {
            return new FreehandItem("erase", "item.erase", onPress)
            {
                List = FreehandItemList.Left,
                Flags = HaveMine == 1 ? FreehandItemFlags.None : FreehandItemFlags.HiddenButTakesSpace
            };
        }

        // ---- the local player ----

        // The keyboard was submitted.
        public void Submit(string text)
        {
            if (text == null) return;
            if (text.Length > MaxChars) text = text.Substring(0, MaxChars);
            if (text.Length == 0) { Erase(); return; }
            HaveMine = 1;
            MineText = text;
            // The menu item changes in place: it keeps its id, only its Value and flags change.
            if (freehand != null)
            {
                freehand.SetValueRaw("", "send", text);
                freehand.SetFlags("", "send", SendFlags | FreehandItemFlags.ValueIsCaption, FreehandItemList.Left);
                freehand.SetFlags("", "erase", FreehandItemFlags.None, FreehandItemList.Left);
            }
            _mineSet = FontSetOf(SafeUtil.GetCurrentLanguage());
            ShowChat(LocalKey, _mineSet, text);
            SendChat(_mineSet, text, null);
        }

        // "Erase" was pressed.
        public void Erase()
        {
            HaveMine = 0;
            MineText = "";
            if (freehand != null)
            {
                freehand.SetValueRaw("", "send", "");
                freehand.SetFlags("", "send", SendFlags, FreehandItemList.Left);
                freehand.SetFlags("", "erase", FreehandItemFlags.HiddenButTakesSpace, FreehandItemList.Left);
            }
            HideChat(LocalKey);
            if (network != null && NetReady == 1)
            {
                byte[] packet = new byte[1];
                packet[0] = MsgClear;
                network.SendCustomNetworkEvent(packet, DeliveryMethod.ReliableOrdered);
            }
        }

        // The font set for a language tag; the same mapping as the Freehand menu.
        private int FontSetOf(string lang)
        {
            if (lang == null) return 0;
            if (lang == "ja" || lang == "ja-JP" || lang == "jp") return 1;
            if (lang == "ko" || lang == "ko-KR") return 2;
            if (lang == "zh-TW" || lang == "zh-Hant") return 3;
            if (lang == "zh-HK" || lang == "zh-Hant-HK" || lang == "zh-MO") return 5;
            if (lang == "zh" || lang == "zh-CN" || lang == "zh-Hans" || lang == "zh-SG") return 4;
            return 0;
        }

        // ---- network ----

        // recipients null = everybody
        private void SendChat(int set, string text, ushort[] recipients)
        {
            if (network == null || NetReady != 1) return;
            byte[] packet = new byte[2 + text.Length * 2];
            packet[0] = MsgChat;
            packet[1] = (byte)set;
            for (int i = 0; i < text.Length; i++)
            {
                int character = text[i];
                packet[2 + i * 2] = (byte)(character & 255);
                packet[3 + i * 2] = (byte)(character >> 8);
            }
            network.SendCustomNetworkEvent(packet, DeliveryMethod.ReliableOrdered, recipients);
        }

        // This copy of the prop just started: ask the players who already have a message to send it again, to us only.
        public void RequestMessages()
        {
            if (network == null || NetReady != 1) return;
            byte[] packet = new byte[1];
            packet[0] = MsgRequest;
            network.SendCustomNetworkEvent(packet, DeliveryMethod.ReliableOrdered);
        }

        // A network message arrived; true when it was a chat message.
        public bool HandleNetMessage(ushort playerID, byte[] packet)
        {
            if (packet[0] == MsgChat && packet.Length >= 2)
            {
                int set = packet[1];
                if (set >= FontSets) set = 0;
                int length = (packet.Length - 2) / 2;
                if (length > MaxChars) length = MaxChars;
                char[] chars = new char[length];
                for (int i = 0; i < length; i++) chars[i] = (char)(packet[2 + i * 2] | (packet[3 + i * 2] << 8));
                ShowChat((int)playerID, set, new string(chars));
                return true;
            }
            if (packet[0] == MsgClear)
            {
                HideChat((int)playerID);
                return true;
            }
            if (packet[0] == MsgRequest)
            {
                if (HaveMine == 1) SendChat(_mineSet, MineText, new ushort[] { playerID });
                return true;
            }
            return false;
        }

        // ---- above the heads ----

        private void ShowChat(int key, int set, string text)
        {
            if (_chatsRoot == null) return;
            int slot = -1;
            for (int i = 0; i < ChatSlots; i++)
            {
                if (_chatKeys[i] == key) { slot = i; break; }
            }
            if (slot < 0)
            {
                for (int i = 0; i < ChatSlots; i++)
                {
                    if (_chatKeys[i] == -2) { slot = i; break; }
                }
            }
            if (slot < 0) return;   // all slots are used by other players' messages
            Transform chat = _chatTransforms[slot];
            for (int fontSetIndex = 0; fontSetIndex < FontSets; fontSetIndex++)
            {
                Transform fontSet = chat.GetChild(fontSetIndex);
                if (fontSetIndex == set)
                {
                    fontSet.GetComponent<TextMeshPro>().text = text;
                    fontSet.gameObject.SetActive(true);
                }
                else fontSet.gameObject.SetActive(false);
            }
            _chatKeys[slot] = key;
            chat.gameObject.SetActive(true);
            PlaceChat(slot);
        }

        private void HideChat(int key)
        {
            for (int i = 0; i < ChatSlots; i++)
            {
                if (_chatKeys[i] != key) continue;
                _chatKeys[i] = -2;
                if (_chatTransforms[i] != null) _chatTransforms[i].gameObject.SetActive(false);
            }
        }

        private IBasisPlayer PlayerOf(int key)
        {
            if (key == LocalKey) return BasisPlayersShim.Local;
            return BasisPlayersShim.GetById((ushort)key);
        }

        // Above the head, upright, turned about world Y towards the camera.
        private void PlaceChat(int slot)
        {
            IBasisPlayer p = PlayerOf(_chatKeys[slot]);
            if (p == null) { _chatKeys[slot] = -2; _chatTransforms[slot].gameObject.SetActive(false); return; }
            float scale = 1f;
            float sc = BasisPlayersShim.GetAvatarScale(p);
            if (sc > 0.05f && sc < 10f) scale = sc;
            Vector3 head = p.GetBonePosition(HumanBodyBones.Head);
            if (head.sqrMagnitude < 0.0001f) return;
            Vector3 pos = head + Vector3.up * (ChatHeight * scale);
            Quaternion rot = Quaternion.identity;
            Camera cam = Camera.main;
            if (cam != null)
            {
                Vector3 d = pos - cam.transform.position;
                d.y = 0f;
                if (d.sqrMagnitude > 0.0001f) rot = Quaternion.LookRotation(d.normalized, Vector3.up);
            }
            _chatTransforms[slot].SetPositionAndRotation(pos, rot);
            _chatTransforms[slot].localScale = Vector3.one * scale;
        }

        // every frame: the messages follow their players
        public void Update()
        {
            for (int i = 0; i < ChatSlots; i++)
            {
                if (_chatKeys[i] != -2) PlaceChat(i);
            }
        }
    }
}
