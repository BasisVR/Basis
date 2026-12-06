// Net mirroring: "Options > Show menu to other users". While a hand's menu is open this client describes it to the other players (packet 0xF7), and draws read-only copies ("ghosts") of
// THEIR open menus. The API for props (BasisFreehandMenuShim) and saving settings are NOT here.
// The menu holds it as _mirror.

using System;
using Basis.Network.Core;
using UnityEngine;
using static HVR.Freehand.Internal.FreehandAvatarOrganisation;
using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandMenuCore;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandPacket;
using static HVR.Freehand.Internal.FreehandPropHost;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandTranslations;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandMirroring
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandMirroring(FreehandMenuCore menu)
        {
            _menu = menu;
        }



        // ---- Timing ----
        internal const int Ghosts = FreehandMenuView.Ghosts;
        internal const float GhostExpire = 4f;
        private const float NetHeartbeat = 0.5f;          // how often the menu is looked at for a change nobody flagged (a slider moved by the avatar, a prop's label): sent only when it changed
        private const float NetKeepAlive = 2f;            // the whole menu is sent at least this often, even unchanged (the others drop a menu not heard of for GhostExpire)
        private const float NetMinGap = 0.06f;

        // ---- State of the mirroring: what this client sends, and the copies of the other players' menus ----
        private byte _netReady;
        private float _netFallbackAt;
        private byte[] _netBuf;
        private readonly byte[][] _netLastSent = new byte[2][];   // per hand: the last PacketMenu sent (null: the next one goes whole)
        private readonly float[] _netKeepAt = new float[2];        // per hand: when the whole menu is sent again even if unchanged
        private FreehandPeers _peers;            // who wants our menu (PacketSee)
        private byte _seeAnnounced;              // 1 once this player asked the players of this connection whether they want its menu
        private byte[] _told;                    // per player id: the answer this player last gave them (1 = send me your menu, 0 = do not), NotTold before the first
        private float _seeCheckAt;               // when the answers are checked next
        private const byte NotTold = 255;
        private const float SeeCheckSeconds = 0.25f;

        internal void InitNetwork()
        {
            _netBuf = new byte[16384];
            _peers = new FreehandPeers();
            _told = new byte[65536];
            ForgetAnswers();
            _menu._ghostView.InitGhosts();
            FreehandNetwork.Ready += OnNetReady;
            FreehandNetwork.Received += OnNetMessage;
            FreehandNetwork.PlayerLeft += OnPlayerLeft;
            FreehandNetwork.Left += OnNetLeft;
            FreehandNetwork.Start();
            _netFallbackAt = Time.time + 10f;   // if the "network ready" event never comes, try to send anyway
        }

        internal void StopNetwork()
        {
            FreehandNetwork.Ready -= OnNetReady;
            FreehandNetwork.Received -= OnNetMessage;
            FreehandNetwork.PlayerLeft -= OnPlayerLeft;
            FreehandNetwork.Left -= OnNetLeft;
            FreehandNetwork.Stop();
        }

        private void OnNetReady()
        {
            _netReady = 1;
            _seeAnnounced = 0;
        }

        // This player left the server: the answers and the other players' menus belonged to it.
        private void OnNetLeft()
        {
            _peers.Clear();
            ForgetAnswers();
            _netLastSent[0] = null;
            _netLastSent[1] = null;
            _seeAnnounced = 0;
            _menu._ghostView.FreeAllGhosts();
        }

        // Another player left: it no longer gets our menu, and its menus go at once (instead of fading out after GhostExpire). Its id may be given to a newcomer.
        private void OnPlayerLeft(ushort playerId)
        {
            _peers.Forget(playerId);
            _told[playerId] = NotTold;
            FreeGhostsOf(playerId);
        }

        private void FreeGhostsOf(int playerId)
        {
            for (int hand = 0; hand < 2; hand++)
            {
                int ghost = _menu._ghostView._ghosts.Find(playerId * 2 + hand);
                if (ghost >= 0) _menu._ghostView.FreeGhost(ghost);
            }
        }

        private void ForgetAnswers()
        {
            for (int i = 0; i < _told.Length; i++) _told[i] = NotTold;
        }

        // "Show other users' menus" changed: the answers are checked at once.
        internal void SeeChanged()
        {
            _seeCheckAt = 0f;
        }

        // Every frame: once connected, this player asks the others whether they want its menu (once), then tells each of them whether it wants THEIRS (see CheckAnswers).
        internal void TickSee()
        {
            if (!FreehandNetwork.CanSend || (_netReady == 0 && Time.time < _netFallbackAt)) return;
            if (_seeAnnounced == 0)
            {
                if (!SendSee(true)) return;
                _seeAnnounced = 1;
                _seeCheckAt = 0f;
            }
            if (Time.time < _seeCheckAt) return;
            _seeCheckAt = Time.time + SeeCheckSeconds;
            CheckAnswers();
        }

        // Each player is told, only when it changes, whether this one wants its menu: yes when "Show other users' menus" is ON and its avatar is not hidden by Basis' distance-based
        // or crowd-based reductions (FreehandRemoteAvatars). The menus of a player whose avatar is hidden that way go away at once.
        private void CheckAnswers()
        {
            int yes = 0;
            int no = 0;
            int count = FreehandRemoteAvatars.Count;
            for (int i = 0; i < count; i++)
            {
                bool hidden = FreehandRemoteAvatars.HiddenByRangeAt(i);
                ushort id = FreehandRemoteAvatars.IdAt(i);
                if (hidden) FreeGhostsOf(id);
                byte want = _menu._settings._options.SeeOthers == 1 && !hidden ? (byte)1 : (byte)0;
                if (_told[id] == want) continue;
                if (want == 1) yes++;
                else no++;
            }
            if (yes + no == 0) return;
            ushort[] toYes = yes > 0 ? new ushort[yes] : null;
            ushort[] toNo = no > 0 ? new ushort[no] : null;
            yes = 0;
            no = 0;
            for (int i = 0; i < count; i++)
            {
                ushort id = FreehandRemoteAvatars.IdAt(i);
                byte want = _menu._settings._options.SeeOthers == 1 && !FreehandRemoteAvatars.HiddenByRangeAt(i) ? (byte)1 : (byte)0;
                if (_told[id] == want) continue;
                if (want == 1 && yes < toYes.Length) toYes[yes++] = id;
                else if (want == 0 && no < toNo.Length) toNo[no++] = id;
                else continue;
                _told[id] = want;
            }
            if (toYes != null) SendSee(1, false, toYes);
            if (toNo != null) SendSee(0, false, toNo);
        }

        // ---- sending ----

        // The player clicked an item: the next packet says so, at once, and the other players animate the same click.
        internal void MirrorClick(int hand, int slot, int kind)
        {
            _menu._hands[hand].ActSlot = slot;
            _menu._hands[hand].ActKind = kind;
            _menu._hands[hand].ActSeq = (_menu._hands[hand].ActSeq + 1) & 255;
            _menu._hands[hand].NetDirty = 1;
            _menu._hands[hand].NetLast = -100f;
        }

        // True when the hand is anywhere inside the Avatar sub-menu: its page, a group of it, the page of one of its sliders or choices.
        private bool AvatarBranch(int hand)
        {
            int kind = _menu._nav.PageKind(hand);
            if (kind == KindAvatar || kind == KindSlider || kind == KindChoice) return true;
            if ((kind == KindProp || kind == KindPropSlider) && _menu._registry.IsAvatarMenu(_menu._nav.PageArg(hand))) return true;   // an avatar script's menu (opened from the Avatar page)
            return kind == KindFolder || (kind == KindGroup && _menu._org.PageColl(hand) == CollAvatar);
        }

        // A bookmark that belongs to the Avatar menu: the Avatar page, one of its items' pages, or a group of the Avatar collection. With "Yes, except Avatar menu" the others do not see it in the row of bookmarks.
        private bool BookmarkInAvatarMenu(string key)
        {
            if (key == KeyAvatars || _menu._bookmarkBar.IsAvatarKey(key)) return true;
            if (_menu._registry.IsAvatarMenu(_menu._bookmarkBar.FindPropKey(key))) return true;   // a page of an avatar script's menu
            if (FreehandBookmarkBar.IsPropSliderKey(key)) { int at = _menu._bookmarkBar.FindPropSlider(key); if (at >= 0 && _menu._registry.IsAvatarMenu(at / FreehandMenuRegistry.MaxItems)) return true; }
            if (!_menu._org.IsGroupKey(key)) return false;
            int group = _menu._org.FindGroupKey(key);
            return group >= 0 && _menu._org._groupColl[group] == CollAvatar;
        }

        // Tells the other players (or only `to`) whether this one wants their menus (`see`), so that they only send them to the players who do. `ask`: every player answers with its own.
        private bool SendSee(bool ask)
        {
            return SendSee(_menu._settings._options.SeeOthers, ask, null);
        }

        private bool SendSee(byte see, bool ask, ushort[] to)
        {
            if (!FreehandNetwork.CanSend) return false;
            if (_netReady == 0 && Time.time < _netFallbackAt) return false;
            byte[] m = new byte[3];
            m[0] = PacketSee;
            m[1] = see;
            m[2] = ask ? SeeAsk : (byte)0;
            return FreehandNetwork.Send(m, DeliveryMethod.ReliableOrdered, to);
        }

        private void OnSeeAnswer(int pid, int see, bool asked)
        {
            if (asked)
            {
                _told[pid] = NotTold;   // a player who just joined (or joined again): it gets our answer at the next check, only it
                _seeCheckAt = 0f;
            }
            if (!_peers.Heard(pid, see)) return;
            // somebody who wants our menu: it is sent again at once, whole
            for (int hand = 0; hand < 2; hand++)
            {
                _netLastSent[hand] = null;
                _cursorSent[hand] = null;
                _menu._hands[hand].NetDirty = 1;
                _menu._hands[hand].NetLast = -100f;
            }
        }

        internal void NetTick(int hand)
        {
            _menu._plates.CheckShadow();
            if (_menu._settings._options.Visible == 0 || !_peers.AnyoneListening || (_menu._settings._options.AvatarVisible == 0 && AvatarBranch(hand)))   // inside the Avatar sub-menu the others see no menu at all, unless the player allowed it
            {
                if (_menu._hands[hand].NetSent == 1)
                {
                    SendMenu(hand, false);
                    _menu._hands[hand].NetSent = 0;
                }
                return;
            }
            if (_menu._hands[hand].NetSent == 1) SendCursor(hand);
            bool changed = _menu._hands[hand].Hover != _menu._hands[hand].NetHover || _menu._hands[hand].NetDirty == 1 || _menu._hands[hand].NetSent == 0;
            float due = _menu._hands[hand].NetLast + (changed ? NetMinGap : NetHeartbeat);
            if (Time.time < due) return;
            _menu._hands[hand].NetLast = Time.time;
            _menu._hands[hand].NetHover = _menu._hands[hand].Hover;
            _menu._hands[hand].NetDirty = 0;
            if (_menu._hands[hand].NetSent == 0)
            {
                _netLastSent[hand] = null;   // the menu (re)opens: whole
                _cursorSent[hand] = null;
            }
            _menu._hands[hand].NetSent = 1;
            SendMenu(hand, true);
        }

        private readonly byte[][] _cursorSent = new byte[2][];               // per hand: the cursor packet last sent (null: none since the menu was sent whole)
        private readonly float[] _cursorAt = { -100f, -100f };               // and when
        private readonly byte[] _cursorBuf = new byte[CursorBytes];

        // Every CursorSeconds while the menu of the hand is shown to others: where its cursor is. An unchanged one is only sent again after NetKeepAlive.
        private void SendCursor(int hand)
        {
            if (!FreehandNetwork.CanSend || Time.time < _cursorAt[hand] + CursorSeconds) return;
            ushort[] listeners = _peers.Listeners();
            if (listeners.Length == 0) return;
            WriteCursorPacket(hand, _cursorBuf);
            byte[] last = _cursorSent[hand];
            if (last != null && Time.time < _cursorAt[hand] + NetKeepAlive)
            {
                int i = 0;
                while (i < CursorBytes && last[i] == _cursorBuf[i]) i++;
                if (i == CursorBytes) return;   // unchanged
            }
            _cursorAt[hand] = Time.time;
            byte[] packet = (byte[])_cursorBuf.Clone();
            _cursorSent[hand] = packet;
            FreehandNetwork.Send(packet, DeliveryMethod.ReliableOrdered, listeners);
        }

        internal void WriteCursorPacket(int hand, byte[] packet)
        {
            System.Array.Clear(packet, 0, CursorBytes);
            packet[0] = PacketCursor;
            packet[1] = (byte)(hand & 1);
            float k = _menu._hands[hand].MScale;
            if (!_menu._view.Cursor(hand, out Vector3 at, out float scale) || !(k > 0f)) return;
            if (FreehandPlatform.IsDesktop && _menu._hands[hand].AimOk == 1) at = _menu._hands[hand].AimHit;   // (the desktop pointer is drawn a little towards the eye: the others get its place on the menu)
            packet[2] = (byte)Mathf.Clamp(Mathf.RoundToInt(scale / k * CursorSizeUnit), 1, 255);
            Vector3 local = Quaternion.Inverse(_menu._hands[hand].MenuRot) * (at - _menu._hands[hand].Sph) / k;
            PutShort(packet, PutShort(packet, PutShort(packet, 3, local.x), local.y), local.z);
        }

        // The translation key of the text of a slot when it is one of the menu's own, -1 when it is literal.
        private int SlotKey(int hand, int slot)
        {
            int kind = _menu._nav.PageKind(hand);
            if (slot == SlotBack) return T_Back;
            if (_menu._bookmarkBar.IsBookmarkSlot(slot))
            {
                int bookmark = _menu._bookmarkBar.BookmarkAt(slot - SlotBookmark0);
                if (bookmark < 0) return -1;
                return _menu._bookmarkBar.KeyTextKey(_menu._bookmarkBar._bookmarks.Keys[bookmark]);
            }
            if (slot == SlotTitle) return kind == KindMain ? T_FreehandMenu : _menu._bookmarkBar.KeyTextKey(_menu._bookmarkBar.PageKey(hand));
            if (slot >= _menu._router.ItemCount(hand)) return -1;
            if (IsOwnKind(kind)) return _menu._menus.OwnItemAt(hand, slot)?.TextKeyAt(hand, slot) ?? -1;   // our own menus: each item says (Menus/FreehandOwnMenu.cs)
            if ((kind == KindAvatar || kind == KindGroup || kind == KindFolder || kind == KindFavourites) && _menu._avatarRows._avItem[hand * MaxRows + slot] == null && _menu._org._avRowKind[hand * MaxRows + slot] == RowEdit) return T_EditMode;
            if (kind == KindFavourites && _menu._avatarRows._avItem[hand * MaxRows + slot] == null && _menu._org._avRowKind[hand * MaxRows + slot] == RowEditSub) return T_EditModeSub;
            if ((kind == KindAvatar || kind == KindGroup || kind == KindFolder || kind == KindFavourites) && _menu._avatarRows._avItem[hand * MaxRows + slot] == null && _menu._org._avRowKind[hand * MaxRows + slot] == RowReset) return T_ResetValues;
            if ((kind == KindAvatar || kind == KindGroup || kind == KindFolder || kind == KindFavourites) && _menu._avatarRows._avItem[hand * MaxRows + slot] == null && _menu._org._avRowKind[hand * MaxRows + slot] == RowOther && _menu._avatarRows._avName[hand * MaxRows + slot] == _menu._translations.T(T_None)) return T_None;
            return -1;
        }

        internal int ValueKey(int hand, int slot)
        {
            if (_menu._org.OrgTopPage(hand) && slot < _menu._avatarRows._avCount[hand] && _menu._org._avRowKind[hand * MaxRows + slot] == RowReset) return _menu._settings._resetHand == hand ? T_AreYouSure : -1;
            if (_menu._org.OrgTopPage(hand)) return slot < _menu._avatarRows._avCount[hand] && _menu._org._avRowKind[hand * MaxRows + slot] == RowEdit ? (_menu._org._avEdit == 1 ? T_On : T_Off) : -1;
            if (IsOwnKind(_menu._nav.PageKind(hand))) return _menu._menus.OwnItemAt(hand, slot)?.ValueKeyAt(hand, slot) ?? -1;
            return -1;
        }

        // A prop's text goes with its translations (see FreehandPacket.PutTranslations): its default and its text in each language the prop has, without the radio icon. What THIS player reads
        // (the literal text, by their own settings) does not decide what the others read.
        internal int PutTranslations(byte[] packet, int pos, int hand, int slot, string label, int langAt)
        {
            return PutPropText(packet, pos, hand, slot, false, label, langAt);
        }

        // The same for the value of a prop's item when it is a localization key (SetValueKey). A raw value goes as it is.
        private int PutValueTranslations(byte[] packet, int pos, int hand, int slot, string value, int langAt)
        {
            return PutPropText(packet, pos, hand, slot, true, value, langAt);
        }

        private int PutPropText(byte[] packet, int pos, int hand, int slot, bool value, string literal, int langAt)
        {
            string fallback = PropSlotText(hand, slot, value, FreehandPropText.PropDefault, out int reg);
            if (string.IsNullOrEmpty(fallback)) return pos;   // not a text the prop translates
            string[] tr = new string[Langs + 1];
            string spanish = null;
            for (int lang = 0; lang < Langs; lang++)
            {
                if (lang == LangZhHk) continue;   // (no player reads Hong Kong for now: it is the Traditional Chinese of zh-Hant)
                string t = PropSlotText(hand, slot, value, lang, out _);
                if (t == null) continue;   // the prop does not have it in this language
                if (lang == LangEs) spanish = t;
                if (t.Length == 0 || (lang == LangEsMx && t == spanish)) continue;   // (Mexican Spanish with the Spanish text: the viewer reads the Spanish one, see GetTranslations)
                tr[lang] = t;
            }
            int defaultLang = _menu._propText.PropDefaultLang(reg);
            int defaultByte = NetDefaultText | defaultLang;
            if (tr[defaultLang] == fallback)
            {
                tr[defaultLang] = null;   // (sent once)
                defaultByte |= NetDefaultOwn;
            }
            tr[Langs] = fallback;
            return FreehandPacket.PutTranslations(packet, pos, literal, tr, defaultByte, langAt);
        }

        private string PropSlotText(int hand, int slot, bool value, int source, out int reg)
        {
            if (value) return _menu._propText.PropSlotValueIn(hand, slot, source, out reg);
            string t = _menu._propText.PropSlotLabelIn(hand, slot, source, out reg);
            if (t == null) return null;
            if (StartsOrdinal(t, RadioOn)) return t.Substring(RadioOn.Length);
            return StartsOrdinal(t, RadioOff) ? t.Substring(RadioOff.Length) : t;
        }

        // Sends the menu of the hand (or its closing) to the players who want it. An open menu that did not change since the last packet is not sent again (until NetKeepAlive);
        // when only its hovered item changed, a three-byte PacketHover goes instead.
        internal void SendMenu(int hand, bool open)
        {
            if (!FreehandNetwork.CanSend) return;
            if (_netReady == 0 && Time.time < _netFallbackAt) return;
            ushort[] listeners = _peers.Listeners();
            if (listeners.Length == 0) return;   // (an empty list would reach everyone)
            int length = WriteMenuPacket(hand, open);
            byte[] last = _netLastSent[hand];
            if (open && last != null && last.Length == length && Time.time < _netKeepAt[hand])
            {
                int differ = -1;
                for (int i = 0; i < length; i++)
                {
                    if (_netBuf[i] == last[i]) continue;
                    if (differ >= 0) { differ = -2; break; }
                    differ = i;
                }
                if (differ == -1) return;   // unchanged
                if (differ == MenuHoverAt)
                {
                    last[MenuHoverAt] = _netBuf[MenuHoverAt];
                    FreehandNetwork.Send(new byte[] { PacketHover, (byte)(hand & 1), _netBuf[MenuHoverAt] }, DeliveryMethod.ReliableOrdered, listeners);
                    return;
                }
            }
            byte[] packet = new byte[length];
            Buffer.BlockCopy(_netBuf, 0, packet, 0, length);
            _netLastSent[hand] = open ? packet : null;
            _netKeepAt[hand] = Time.time + NetKeepAlive;
            FreehandNetwork.Send(packet, DeliveryMethod.ReliableOrdered, listeners);
        }

        // The packet that describes the menu of the hand (or its closing) to the other players.
        internal byte[] BuildMenuPacket(int hand, bool open)
        {
            int length = WriteMenuPacket(hand, open);
            byte[] m = new byte[length];
            Buffer.BlockCopy(_netBuf, 0, m, 0, length);
            return m;
        }

        private const string MoreRows = "...";   // what the others read in the last item place of a page that has more rows than they get

        // A slot of the menu of a hand (-1 = none) as the others number it: -1 too for the rows they do not get, including the one that says MoreRows.
        private int NetSlot(int hand, int slot)
        {
            if (slot < 0) return -1;
            int net = FreehandNetSlots.Of(slot);
            return net == FreehandNetSlots.Items - 1 && slot < SlotBack && _menu._router.ItemCount(hand) > FreehandNetSlots.Items ? -1 : net;
        }

        // Writes that packet into _netBuf; returns its length.
        private int WriteMenuPacket(int hand, bool open)
        {
            byte[] packet = _netBuf;
            int pos = 0;
            packet[pos++] = PacketMenu;
            packet[pos++] = (byte)((hand & 1) | (open ? 2 : 0));
            if (open)
            {
                pos = PutVector(packet, pos, _menu._hands[hand].Sph);   // (the others lay the menu out from the sphere's anchor: the offsets below are shifted by how far Start is from it)
                pos = PutVector(packet, pos, _menu._hands[hand].Normal);
                pos = PutVector(packet, pos, _menu._hands[hand].MenuRot * Vector3.forward);
                pos = PutVector(packet, pos, _menu._hands[hand].MenuRot * Vector3.up);
                pos = PutFloat(packet, pos, _menu._hands[hand].Radius);
                pos = PutFloat(packet, pos, _menu._hands[hand].MScale);
                int tp = MainTheme;
                if (IsPropKind(_menu._nav.PageKind(hand)) && _menu._registry.HasTheme[_menu._nav.PageArg(hand)] == 1) tp = _menu._nav.PageArg(hand);
                pos = PutFloat(packet, pos, _menu._registry.ThemeR[tp]);
                pos = PutFloat(packet, pos, _menu._registry.ThemeG[tp]);
                pos = PutFloat(packet, pos, _menu._registry.ThemeB[tp]);
                packet[pos++] = (byte)(NetSlot(hand, _menu._hands[hand].Hover) + 1);
                int countAt = pos++;
                int count = 0;
                int kind = _menu._nav.PageKind(hand);
                // a page with more rows than the others get (a long Avatar page): their last item place says "..." instead of the rows from there on
                bool more = _menu._router.ItemCount(hand) > FreehandNetSlots.Items;
                for (int q = -1; q < Slots; q++)
                {
                    // the title first: the room for the translations of props' texts runs out with the last slots, and the title is the text every viewer reads
                    int slot = q < 0 ? SlotTitle : q;
                    if (q >= 0 && slot == SlotTitle) continue;
                    if (slot == SlotStar || slot == SlotLeft || slot == SlotRight || slot == SlotReserved || slot == SlotTitleOut || slot == SlotClose) continue;
                    int netSlot = FreehandNetSlots.Of(slot);
                    if (netSlot < 0) continue;
                    // (in several columns the others get the first one, under < Back as a single column is)
                    float netX = more && slot < SlotBack && _menu._layout._columns[hand] > 1 ? _menu._nav._backX[hand * MaxDepth + _menu._hands[hand].Depth] : _menu._layout._offsetX[hand * Slots + slot];
                    if (more && slot == FreehandNetSlots.Items - 1)
                    {
                        if (pos > 7000) break;
                        packet[pos++] = (byte)netSlot;
                        packet[pos++] = NetStill;
                        packet[pos++] = NoKey;
                        packet[pos++] = (byte)_menu._translations.Lang;
                        pos = PutShort(packet, pos, netX + _menu._centering.StartShiftX(hand));
                        pos = PutShort(packet, pos, _menu._layout._offsetY[hand * Slots + slot] + _menu._centering.StartShiftY(hand));
                        pos = PutString(packet, pos, MoreRows);
                        count++;
                        continue;
                    }
                    if (_menu._settings._options.AvatarVisible == 0 && _menu._bookmarkBar.IsBookmarkSlot(slot))
                    {
                        int fe = _menu._bookmarkBar.BookmarkAt(slot - SlotBookmark0);
                        if (fe >= 0 && BookmarkInAvatarMenu(_menu._bookmarkBar._bookmarks.Keys[fe])) continue;   // "Yes, except Avatar menu": its bookmarks are not shown either
                    }
                    string label = _menu._router.Label(hand, slot);   // not the per-frame copy (_label): the slider may have moved since it was made
                    if (label.Length == 0) continue;
                    if (pos > 7000) break;
                    bool isItem = slot < SlotBack;
                    int itemFlags = isItem ? _menu._router.ItemFlags(hand, slot) : 0;
                    bool settings = _menu._router.IsSettingsRow(hand, slot, itemFlags);
                    bool bullet = StartsOrdinal(label, RadioOn);
                    bool radioOff = !bullet && StartsOrdinal(label, RadioOff);
                    if (bullet) label = label.Substring(RadioOn.Length);
                    else if (radioOff) label = label.Substring(RadioOff.Length);
                    int key = SlotKey(hand, slot);
                    string value = settings ? _menu._router.ItemValue(hand, slot) : "";
                    int vkey = settings ? ValueKey(hand, slot) : -1;
                    int lang = isItem ? _menu._router.ItemLang(hand, slot) : _menu._translations.Lang;
                    if (isItem && (itemFlags & FlagDesc) != 0) lang = lang | 128;   // a description: drawn smaller by the viewer
                    if (_menu._bookmarkBar.IsBookmarkSlot(slot)) lang = _menu._bookmarkBar.BookmarkLang(_menu._bookmarkBar._bookmarks.Keys[_menu._bookmarkBar.BookmarkAt(slot - SlotBookmark0)]);
                    else if (slot == SlotTitle) lang = _menu._bookmarkBar.BookmarkLang(_menu._bookmarkBar.PageKey(hand));
                    else if (_menu._crumbs.IsCrumbSlot(slot)) lang = _menu._bookmarkBar.BookmarkLang(_menu._crumbs.CrumbKey(hand, slot - SlotCrumb0));
                    int flags = (settings ? NetSettings : 0) | ((itemFlags & FlagNoClick) != 0 || slot == SlotTitle ? NetStill : 0) | (bullet ? NetBullet : 0) | (radioOff ? NetRadioOff : 0) | (settings && value.Length > 0 ? NetValue : 0) | (isItem && (kind == KindChoice || _menu._org.AvatarLeftRow(hand, slot) || _menu._layout.SideAlign(hand, slot) == 1) ? NetChoice : 0) | (isItem && _menu._layout.SideAlign(hand, slot) == 2 ? NetRight : 0) | (_menu._plates.IsCurrentBookmarkSlot(hand, slot) ? NetCurrent : 0);
                    packet[pos++] = (byte)netSlot;
                    packet[pos++] = (byte)flags;
                    packet[pos++] = key >= 0 ? (byte)key : NoKey;
                    int langAt = pos;
                    packet[pos++] = (byte)lang;
                    pos = PutShort(packet, pos, netX + _menu._centering.StartShiftX(hand));
                    pos = PutShort(packet, pos, _menu._layout._offsetY[hand * Slots + slot] + _menu._centering.StartShiftY(hand));
                    if (key < 0) pos = PutString(packet, pos, label);
                    if (key < 0 && pos < 6000) pos = PutTranslations(packet, pos, hand, slot, label, langAt);
                    if ((flags & NetValue) != 0)
                    {
                        packet[pos++] = vkey >= 0 ? (byte)vkey : NoKey;
                        int valueLangAt = pos;
                        packet[pos++] = (byte)_menu._router.ItemValueLang(hand, slot);   // (only items have a value)
                        if (vkey < 0) pos = PutString(packet, pos, value);
                        if (vkey < 0 && pos < 6000) pos = PutValueTranslations(packet, pos, hand, slot, value, valueLangAt);   // a prop's value that is a localization key goes with its translations
                    }
                    count++;
                }
                packet[countAt] = (byte)count;
                FreehandOwnSlider ownSlider = _menu._own.SliderOf(hand);
                if ((kind == KindSlider && (_menu._avatarRows.PageItem(hand) != null || _menu._favs.FavPageIndex(hand) >= 0)) || (kind == KindPropSlider && _menu._bookmarkBar.PageSliderItem(hand) >= 0) || ownSlider != null)
                {
                    packet[pos++] = 1;   // the slider of this page: its value and where its < Back is (the line and the disc are drawn from them)
                    pos = PutFloat(packet, pos, _menu._input[hand].Drag == 1 ? _menu._input[hand].DragFrac : (ownSlider != null ? ownSlider.Get() / 100f : kind == KindPropSlider ? _menu._registry.SliderFraction(_menu._bookmarkBar.PageSliderItem(hand)) : (_menu._favs.FavPageIndex(hand) >= 0 ? _menu._favs.FavFraction(_menu._favs.FavPageIndex(hand)) : _menu._slider.SliderFraction(_menu._avatarRows.PageItem(hand)))));
                    pos = PutShort(packet, pos, _menu._nav._backX[hand * MaxDepth + _menu._hands[hand].Depth] + _menu._centering.StartShiftX(hand));
                    pos = PutShort(packet, pos, _menu._nav._backY[hand * MaxDepth + _menu._hands[hand].Depth] + _menu._centering.StartShiftY(hand));
                }
                else packet[pos++] = 0;
                packet[pos++] = (byte)(NetSlot(hand, _menu._hands[hand].ActSlot) + 1);
                packet[pos++] = (byte)_menu._hands[hand].ActKind;
                packet[pos++] = (byte)_menu._hands[hand].ActSeq;
                packet[pos++] = (byte)_menu._hands[hand].Depth;
            }
            return pos;
        }

        // ---- receiving ----

        internal void OnNetMessageTest(ushort playerID, byte[] buffer)
        {
            OnNetMessage(playerID, buffer, default(DeliveryMethod));
        }

        private void OnNetMessage(ushort playerID, byte[] buffer, DeliveryMethod method)
        {
            if (buffer == null || buffer.Length < 2) return;
            if (buffer[0] == PacketSee)
            {
                OnSeeAnswer(playerID, buffer[1], buffer.Length >= 3 && buffer[2] == SeeAsk);
                return;
            }
            if (buffer[0] == PacketHover && buffer.Length >= 3 && _menu._settings._options.SeeOthers == 1)
            {
                _menu._ghostView._ghosts.ApplyHover(playerID * 2 + (buffer[1] & 1), buffer[2] - 1, Time.time);
                return;
            }
            if (buffer[0] == PacketCursor && buffer.Length >= CursorBytes && _menu._settings._options.SeeOthers == 1)
            {
                Vector3 local = new Vector3(GetShort(buffer, 3), GetShort(buffer, 5), GetShort(buffer, 7));
                _menu._ghostView._ghosts.ApplyCursor(playerID * 2 + (buffer[1] & 1), buffer[2] / CursorSizeUnit, local, Time.time);
                return;
            }
            if (buffer[0] != PacketMenu || _menu._settings._options.SeeOthers == 0) return;   // (the menus of the others are not wanted: nothing is drawn)
            if (FreehandRemoteAvatars.HiddenByRange(playerID)) return;   // its avatar is hidden by distance or crowd: so is its menu (it was told; this is a packet on its way, or an older version)
            int hand = buffer[1] & 1;
            bool open = (buffer[1] & 2) != 0;
            int id = playerID * 2 + hand;
            if (!open)
            {
                int gg = _menu._ghostView._ghosts.Find(id);
                if (gg >= 0) _menu._ghostView.FreeGhost(gg);
                return;
            }
            _menu._ghostView._ghosts.Apply(id, buffer, Time.time);
        }
    }
}
