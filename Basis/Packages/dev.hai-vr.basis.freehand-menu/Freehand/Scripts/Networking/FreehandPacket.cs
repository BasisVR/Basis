// The wire format of the mirroring ("Show menu to other users"): the packet kinds, the flags of a slot and the primitives that write and read them. No state; the menu fills and reads the
// packets (Networking/FreehandMirroring.cs, FreehandGhosts). Used by simple name through "using static".
using System;
using UnityEngine;

namespace HVR.Freehand.Internal
{
    internal static class FreehandPacket
    {
        // ---- Packets ----
        internal const byte PacketMenu = 0xF7;
        internal const byte PacketHover = 0xF5;             // [0xF5, hand, hover + 1]: only the hovered item of an open menu changed since the last PacketMenu (older versions ignore it)
        internal const int MenuHoverAt = 2 + 12 * 4 + 4 * 2 + 4 * 3;   // where PacketMenu has hover + 1 (after the sphere, the rotation, radius and scale, the hover colour)
        internal const byte PacketSee = 0xF6;               // [0xF6, 1 or 0, ask]: this player does (1) or does not (0) want the menu of the receiver; ask = 1: it just joined, every player answers it with its own
        internal const byte PacketCursor = 0xF4;            // [0xF4, hand, size, x, y, z]: the cursor of an open menu (older versions ignore it). size = the ring's scale over the menu's,
        internal const int CursorBytes = 9;                 //   times CursorSizeUnit, 0 = no cursor; x y z (shorts) = its place from the sphere's anchor, in the menu's frame at menu scale 1
        internal const float CursorSizeUnit = 32f;
        internal const float CursorSeconds = 0.1f;          // how often it is sent while it moves; the others glide to each new place in that time
        internal const byte SeeAsk = 1;                     //   (asked once on joining, then each player is told only when its answer changes; older versions send two bytes to all, every 5 s)
        private const int NetMaxText = 320;                // the most characters of a text in a packet (a prop's text is at most MaxPropChars, plus the markup of its icons and arrow)
        internal const int NetTranslated = 64;              // in a packet, in the language byte: the literal text is followed by its translations (PutTranslations)
        internal const byte NoKey = 255;                    // in a packet: the text is literal (no translation key)
        // In a translation's language byte: NetDefaultText = this is the prop's default text (its fallback language's, else the key), the low bits are the language it is
        // written in (its font); with NetDefaultOwn too, it is also the text of that language. (Older versions ignore both, as any language they do not know.)
        internal const int NetDefaultText = 64;
        internal const int NetDefaultOwn = 128;
        private const int NetDefaultLangMask = 63;

        // ---- Flags of a slot in the packet ----
        internal const int NetSettings = 1;                 // a settings row (label right-aligned, value left-aligned)
        internal const int NetStill = 2;                    // not clickable: does not grow when hovered
        internal const int NetBullet = 4;                   // the text starts with the checked radio icon of the current choice (sent without it)
        internal const int NetCurrent = 128;                // the bookmark of the page the sender is on: drawn as a negative image
        internal const int NetRight = 64;                   // a right-aligned text (the left column of "Center and sides"); NetChoice is the left-aligned one
        internal const int NetRadioOff = 32;                // the text starts with the unchecked radio icon of another choice (sent without it)
        internal const int NetValue = 8;                    // a value follows the label
        internal const int NetChoice = 16;                  // a value of a choice page (left-aligned)



        internal static int PutFloat(byte[] packet, int at, float v)
        {
            Buffer.BlockCopy(BitConverter.GetBytes(v), 0, packet, at, 4);
            return at + 4;
        }

        internal static int PutVector(byte[] packet, int at, Vector3 v)
        {
            Vector4 q = v;
            at = PutFloat(packet, at, q.x);
            at = PutFloat(packet, at, q.y);
            return PutFloat(packet, at, q.z);
        }

        internal static int PutShort(byte[] packet, int at, float v)
        {
            int n = Mathf.RoundToInt(Mathf.Clamp(v, -3f, 3f) * 10000f);
            packet[at] = (byte)(n & 255);
            packet[at + 1] = (byte)((n >> 8) & 255);
            return at + 2;
        }

        // A character-by-character prefix test: String.StartsWith(string) compares by culture, which ignores Private Use characters (every Material Icons glyph), so ANY label that starts with an
        // icon matched RadioOn: its icon was cut off, NetBullet was sent, and the ghost drew a radio icon in front of the icon of the (re-translated) text.
        internal static bool StartsOrdinal(string s, string p)
        {
            if (s.Length < p.Length) return false;
            for (int i = 0, iEnd = p.Length; i < iEnd; i++) if (s[i] != p[i]) return false;
            return true;
        }

        internal static int PutString(byte[] packet, int at, string t)
        {
            int n = t.Length > NetMaxText ? NetMaxText : t.Length;
            packet[at++] = (byte)(n & 255);
            packet[at++] = (byte)(n >> 8);
            for (int i = 0; i < n; i++)
            {
                int c = t[i];
                packet[at++] = (byte)(c & 255);
                packet[at++] = (byte)(c >> 8);
            }
            return at;
        }

        // How many characters a and b have in common at their start, and at their end (ordinal).
        private static int SharedStart(string a, string b)
        {
            int i = 0;
            while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
            return i;
        }

        private static int SharedEnd(string a, string b)
        {
            int i = 0;
            while (i < a.Length && i < b.Length && a[a.Length - 1 - i] == b[b.Length - 1 - i]) i++;
            return i;
        }

        internal static float GetFloat(byte[] packet, int at)
        {
            return BitConverter.ToSingle(packet, at);
        }

        internal static Vector3 GetVector(byte[] packet, int at)
        {
            return new Vector3(GetFloat(packet, at), GetFloat(packet, at + 4), GetFloat(packet, at + 8));
        }

        internal static float GetShort(byte[] packet, int at)
        {
            int n = packet[at] | (packet[at + 1] << 8);
            if (n >= 32768) n -= 65536;
            return n / 10000f;
        }

        // Reads a string (length byte, then 2 bytes per character) at `at`; returns the new position, -1 when the packet is too short.
        internal static int GetString(byte[] packet, int at, out string text)
        {
            text = "";
            if (at + 2 > packet.Length) return -1;
            int len = packet[at] | (packet[at + 1] << 8);
            at += 2;
            if (at + len * 2 > packet.Length) return -1;
            char[] chars = new char[len];
            for (int i = 0; i < len; i++)
            {
                chars[i] = (char)(packet[at] | (packet[at + 1] << 8));
                at += 2;
            }
            text = new string(chars, 0, len);
            return at;
        }


        // Reads what PutTranslations wrote after the literal text `text` at n: [count, prefix, suffix, (language, text)...]. tr[language] is the whole text in that language (null: the prop has
        // none), tr[Langs] the default text (null: not sent) and defaultLang the language that one is written in. False when the packet is bad.
        internal static bool GetTranslations(byte[] buffer, ref int n, string text, out string[] tr, out int defaultLang)
        {
            tr = null;
            defaultLang = FreehandTranslations.LangEn;
            if (n + 3 > buffer.Length) return false;
            int tc = buffer[n++];
            int pre = buffer[n++];   // the start and the end the translations share with the literal text
            int suf = buffer[n++];
            if (pre + suf > text.Length) return false;
            tr = new string[FreehandTranslations.Langs + 1];
            for (int q = 0; q < tc; q++)
            {
                if (n >= buffer.Length) return false;
                int tl = buffer[n++];
                string tt;
                n = GetString(buffer, n, out tt);
                if (n < 0) return false;
                string whole = text.Substring(0, pre) + tt + text.Substring(text.Length - suf);
                if ((tl & NetDefaultText) != 0)
                {
                    int lang = tl & NetDefaultLangMask;
                    if (lang >= FreehandTranslations.Langs) continue;
                    tr[FreehandTranslations.Langs] = whole;
                    defaultLang = lang;
                    if ((tl & NetDefaultOwn) != 0) tr[lang] = whole;
                }
                else if (tl < FreehandTranslations.Langs) tr[tl] = whole;
            }
            if (tr[FreehandTranslations.LangZhHk] == null) tr[FreehandTranslations.LangZhHk] = tr[FreehandTranslations.LangZhTw];   // (Hong Kong reads the zh-Hant text: it is not sent for it, see FreehandMirroring.PutTranslations)
            if (tr[FreehandTranslations.LangEsMx] == null) tr[FreehandTranslations.LangEsMx] = tr[FreehandTranslations.LangEs];   // (Mexican Spanish reads the Spanish text when it has none of its own)
            return true;
        }

        // A prop's text goes with its translations: its default text (tr[Langs], with defaultByte as its language byte) and the languages the prop has it in (tr[language], already without its
        // radio icon; null = none, or the default entry says it) follow `label` as [count, prefix, suffix, (language, text)...] and the language byte at langAt gets NetTranslated. The viewer then
        // picks among them by THEIR language and "User-content language" (and the font of the one picked); the literal text, what the sender reads, is only shown if none is there. What every translation shares with the literal text at its start (prefix) and its end (suffix) is not repeated: an item's icons and the arrow of a sub-menu (SubIcon,
        // 35 characters of markup) were sent once per language, which filled the packet before the title (the title of the emotes prop's menu, behind 9 such items, went without its translations
        // and the viewer read the sender's language).
        internal static int PutTranslations(byte[] packet, int pos, string label, string[] tr, int defaultByte, int langAt)
        {
            int any = 0;
            int pre = label.Length > NetMaxText ? 0 : Mathf.Min(label.Length, 255);   // (PutString cuts a literal text at NetMaxText characters: nothing of a longer one is shared; the byte holds 255)
            for (int lang = 0; lang <= FreehandTranslations.Langs; lang++)
            {
                string t = tr[lang];
                if (t == null) continue;
                any++;
                pre = Mathf.Min(pre, SharedStart(label, t));
            }
            if (any == 0) return pos;   // nothing to add: the count byte is not sent
            int suf = label.Length > NetMaxText ? 0 : Mathf.Min(255, label.Length - pre);
            for (int lang = 0; lang <= FreehandTranslations.Langs; lang++)   // (once the prefix is known, so that the two never overlap: a text equal to the literal one would otherwise leave no suffix)
            {
                string t = tr[lang];
                if (t != null) suf = Mathf.Min(suf, Mathf.Min(SharedEnd(label, t), t.Length - pre));
            }
            int countAt = pos++;
            packet[pos++] = (byte)pre;
            packet[pos++] = (byte)suf;
            int count = 0;
            for (int q = -1; q < FreehandTranslations.Langs; q++)
            {
                int lang = q < 0 ? FreehandTranslations.Langs : q;   // the default first: what is left out when the packet is full is read as it
                if (tr[lang] == null) continue;
                if (pos > 6500) break;
                packet[pos++] = (byte)(q < 0 ? defaultByte : lang);
                pos = PutString(packet, pos, tr[lang].Substring(pre, tr[lang].Length - pre - suf));
                count++;
            }
            if (count == 0) return countAt;
            packet[countAt] = (byte)count;
            packet[langAt] = (byte)(packet[langAt] | NetTranslated);
            return pos;
        }
    }
}
