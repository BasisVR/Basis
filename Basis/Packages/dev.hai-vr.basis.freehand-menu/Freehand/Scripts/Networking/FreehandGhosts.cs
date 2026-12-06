// The copies of other players' open menus ("ghosts") that this client draws: the state of each ghost and what each of its slots says, read from the packets of FreehandPacket. The Unity
// objects they are drawn with are in FreehandMenuView and the drawing is Networking/FreehandGhostView.cs. No Unity objects here: the time is given.
using UnityEngine;
using static HVR.Freehand.Internal.FreehandPacket;
using static HVR.Freehand.Internal.FreehandNetSlots;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandGhosts
    {
        internal const int Count = FreehandMenuView.Ghosts;

        internal readonly FreehandGhostState[] State = new FreehandGhostState[Count];
        // Per ghost slot (ghost * Slots + slot):
        internal readonly byte[] On = new byte[Count * Slots];
        internal readonly byte[] Flags = new byte[Count * Slots];
        internal readonly int[] Key = new int[Count * Slots];
        internal readonly int[] Lang = new int[Count * Slots];
        internal readonly float[] X = new float[Count * Slots];
        internal readonly float[] Y = new float[Count * Slots];
        internal readonly string[] Text = new string[Count * Slots];
        internal readonly string[][] Tr = new string[Count * Slots][];     // the translations of a prop's text by language, then its default (null = none): the viewer picks by their own settings
        internal readonly int[] DefLang = new int[Count * Slots];          // the language of that default text
        internal readonly int[] VKey = new int[Count * Slots];
        internal readonly int[] VLang = new int[Count * Slots];
        internal readonly string[] VText = new string[Count * Slots];
        internal readonly string[][] VTr = new string[Count * Slots][];    // the same for a prop value that is a localization key
        internal readonly int[] VDefLang = new int[Count * Slots];
        internal readonly float[] PulseT = new float[Count * Slots];       // when the sender clicked the slot with the trigger
        internal readonly float[] Anim = new float[Count * Slots];         // the hover animation (0-1), eased like the local menu
        // Per ghost:
        internal readonly float[] ChangedAt = new float[Count];            // when a packet last changed what the ghost shows (its animations run from then)
        private readonly byte[][] _applied = new byte[Count][];          // the last PacketMenu applied (one that says the same again only refreshes HeardAt)

        internal FreehandGhosts()
        {
            for (int ghost = 0; ghost < Count; ghost++) State[ghost] = new FreehandGhostState();
            for (int i = 0; i < Count * Slots; i++) PulseT[i] = -100f;
        }

        // The ghost of a player's hand (id = player id * 2 + hand), -1 when there is none.
        internal int Find(int id)
        {
            int ghost = -1;
            for (int i = 0; i < Count; i++) if (State[i].Id == id) ghost = i;
            return ghost;
        }

        // Forgets a ghost and what its slots said (the Unity objects are the menu's to hide).
        internal void Release(int ghost)
        {
            State[ghost].Id = -1;
            State[ghost].ActSeq = -1;
            State[ghost].Flash = -1;
            State[ghost].EnterT = -100f;
            State[ghost].OutT = -100f;
            State[ghost].Slider = 0;
            _applied[ghost] = null;
            for (int slot = 0; slot < Slots; slot++)
            {
                On[ghost * Slots + slot] = 0;
                Anim[ghost * Slots + slot] = 0f;
            }
        }

        // The menu another player described (an "open" PacketMenu of the player `id` = player id * 2 + hand): stores it in its ghost (a place is taken when this is a new one; nothing happens when
        // they are all taken or the packet is not valid).
        // PacketHover: only the hovered item of a menu that is already shown changed.
        internal void ApplyHover(int id, int hover, float now)
        {
            int ghost = Find(id);
            if (ghost < 0) return;
            if (State[ghost].Hover != hover) ChangedAt[ghost] = now;
            State[ghost].Hover = hover;
            State[ghost].HeardAt = now;
            byte[] applied = _applied[ghost];
            if (applied != null && applied.Length > MenuHoverAt) applied[MenuHoverAt] = (byte)(hover + 1);   // (so that the next PacketMenu saying the same is seen as the same)
        }

        // PacketCursor: where the cursor of a menu that is already shown is (size 0 = it has none).
        internal void ApplyCursor(int id, float size, Vector3 place, float now)
        {
            int ghost = Find(id);
            if (ghost < 0) return;
            FreehandGhostState state = State[ghost];
            state.CursorFrom = size > 0f && state.CursorSize > 0f ? state.CursorNow(now) : place;   // a cursor that appears is there at once
            state.CursorTo = place;
            state.CursorT = now;
            state.CursorSize = size;
        }

        internal void Apply(int id, byte[] buffer, float now)
        {
            int ghost = Find(id);
            if (buffer.Length < 2 + 12 * 4 + 8 + 12 + 2) return;
            if (ghost >= 0 && Same(_applied[ghost], buffer))
            {
                State[ghost].HeardAt = now;   // a keep-alive: nothing changed
                return;
            }
            if (ghost < 0)
            {
                for (int i = 0; i < Count; i++)
                {
                    if (State[i].Id < 0) { ghost = i; break; }
                }
                if (ghost < 0) return;   // all the places are taken
            }
            int n = 2;
            Vector3 start = GetVector(buffer, n); n += 12;
            Vector3 normal = GetVector(buffer, n); n += 12;
            Vector3 fwd = GetVector(buffer, n); n += 12;
            Vector3 up = GetVector(buffer, n); n += 12;
            float radius = GetFloat(buffer, n); n += 4;
            float k = GetFloat(buffer, n); n += 4;
            float cr = GetFloat(buffer, n); n += 4;
            float cg = GetFloat(buffer, n); n += 4;
            float cb = GetFloat(buffer, n); n += 4;
            int hover = buffer[n++] - 1;
            int count = buffer[n++];
            if (fwd.sqrMagnitude < 0.5f || up.sqrMagnitude < 0.5f || !(k > 0.001f) || !(k < 20f)) return;
            int slotBase = ghost * Slots;
            bool known = State[ghost].Id == id;
            byte oTitleOn = On[slotBase + SlotTitle];
            byte oTitleFl = Flags[slotBase + SlotTitle];
            int oTitleKey = Key[slotBase + SlotTitle];
            int oTitleLang = Lang[slotBase + SlotTitle];
            string oTitleText = Text[slotBase + SlotTitle];
            string[] oTitleTr = Tr[slotBase + SlotTitle];
            int oTitleDefLang = DefLang[slotBase + SlotTitle];
            float oTitleX = X[slotBase + SlotTitle];
            float oTitleY = Y[slotBase + SlotTitle];
            float oBackX = X[slotBase + SlotBack];
            float oBackY = Y[slotBase + SlotBack];
            for (int i = 0; i < Slots; i++) On[slotBase + i] = 0;
            bool complete = true;
            for (int c = 0; c < count; c++)
            {
                if (n + 8 > buffer.Length) { complete = false; break; }
                int slot = buffer[n++];
                int flags = buffer[n++];
                int key = buffer[n++];
                int lang = buffer[n++];
                float x = GetShort(buffer, n); n += 2;
                float y = GetShort(buffer, n); n += 2;
                if (slot >= Slots) break;
                string text = "";
                string[] tr = null;
                int defLang = 0;
                if (key == NoKey)
                {
                    n = GetString(buffer, n, out text);
                    if (n < 0) break;
                    if ((lang & NetTranslated) != 0)
                    {
                        if (!GetTranslations(buffer, ref n, text, out tr, out defLang)) break;
                    }
                }
                else if (key >= FreehandTranslations.TKeys) key = NoKey;
                lang &= ~NetTranslated;
                int vkey = NoKey;
                int vlang = 0;
                string vtext = "";
                string[] vtr = null;
                int vdefLang = 0;
                if ((flags & NetValue) != 0)
                {
                    if (n + 2 > buffer.Length) break;
                    vkey = buffer[n++];
                    vlang = buffer[n++];
                    if (vkey == NoKey)
                    {
                        n = GetString(buffer, n, out vtext);
                        if (n < 0) break;
                        if ((vlang & NetTranslated) != 0 && !GetTranslations(buffer, ref n, vtext, out vtr, out vdefLang)) break;
                    }
                    else if (vkey >= FreehandTranslations.TKeys) vkey = NoKey;
                }
                int ghostSlot = slotBase + slot;
                On[ghostSlot] = 1;
                Flags[ghostSlot] = (byte)flags;
                Key[ghostSlot] = key;
                Lang[ghostSlot] = (lang & 127) < FreehandTranslations.Langs ? lang : (lang & 128);
                X[ghostSlot] = x;
                Y[ghostSlot] = y;
                Text[ghostSlot] = text;
                Tr[ghostSlot] = tr;
                DefLang[ghostSlot] = defLang;
                VKey[ghostSlot] = vkey;
                vlang &= ~NetTranslated;
                VLang[ghostSlot] = vlang < FreehandTranslations.Langs ? vlang : 0;
                VText[ghostSlot] = vtext;
                VTr[ghostSlot] = vtr;
                VDefLang[ghostSlot] = vdefLang;
            }
            if (!known) State[ghost].CursorSize = 0f;   // (a place taken by another menu: no cursor until it says)
            State[ghost].Slider = 0;
            if (complete && n < buffer.Length && buffer[n] == 1 && n + 9 <= buffer.Length)
            {
                State[ghost].Slider = 1;
                State[ghost].SliderFraction = Mathf.Clamp01(GetFloat(buffer, n + 1));
                State[ghost].SliderX = GetShort(buffer, n + 5);
                State[ghost].SliderY = GetShort(buffer, n + 7);
            }
            if (complete)
            {
                int tn = n + (State[ghost].Slider == 1 ? 9 : 1);
                if (tn + 4 <= buffer.Length)
                {
                    int aSlot = buffer[tn] - 1;
                    int aKind = buffer[tn + 1];
                    int aSeq = buffer[tn + 2];
                    int aDep = buffer[tn + 3];
                    if (known && aDep > State[ghost].Depth && On[slotBase + SlotTitle] == 1) State[ghost].EnterT = now;   // entered a sub-menu: its title moves in from the item that opened it
                    else if (known && aDep < State[ghost].Depth && oTitleOn == 1)
                    {
                        // left one with < Back: the title it had moves back to that item (the old < Back place), on ghost slot SlotTitleOut
                        int oi = slotBase + SlotTitleOut;
                        On[oi] = 1;
                        Flags[oi] = oTitleFl;
                        Key[oi] = oTitleKey;
                        Lang[oi] = oTitleLang;
                        Text[oi] = oTitleText;
                        Tr[oi] = oTitleTr;
                        DefLang[oi] = oTitleDefLang;
                        X[oi] = oTitleX;
                        Y[oi] = oTitleY;
                        State[ghost].OutTitleX = oBackX;
                        State[ghost].OutTitleY = oBackY;
                        State[ghost].OutT = now;
                        State[ghost].EnterT = -100f;
                    }
                    State[ghost].Depth = aDep;
                    if (known && State[ghost].ActSeq >= 0 && aSeq != State[ghost].ActSeq && aSlot >= 0 && aSlot < Slots)
                    {
                        if (aKind == 1) PulseT[slotBase + aSlot] = now;
                        else if (aKind == 2)
                        {
                            State[ghost].Flash = aSlot;
                            State[ghost].FlashT = now;
                        }
                    }
                    State[ghost].ActSeq = aSeq;
                }
            }
            State[ghost].Id = id;
            State[ghost].HeardAt = now;
            ChangedAt[ghost] = now;
            byte[] copy = _applied[ghost] != null && _applied[ghost].Length == buffer.Length ? _applied[ghost] : new byte[buffer.Length];
            System.Buffer.BlockCopy(buffer, 0, copy, 0, buffer.Length);
            _applied[ghost] = copy;
            State[ghost].Start = start;
            State[ghost].Normal = normal.normalized;
            State[ghost].MenuRot = Quaternion.LookRotation(fwd, up);
            State[ghost].Radius = radius;
            State[ghost].MScale = k;
            State[ghost].Hover = hover;
            State[ghost].HoverR = cr;
            State[ghost].HoverG = cg;
            State[ghost].HoverB = cb;
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
