// Save file: loading and saving the preferences (Options), the bookmarks and the arrangement of the Avatar page, with FreehandSave (client-local files under
// persistentDataPath/HVR.Freehand). A save that fails is retried and the log says so.
//
// The settings text (store "freehandmenu", key "options-v2") is described in FreehandMenuSettings.cs, which reads and writes it.
// The arrangement of the Avatar page (edit mode: order and groups) is a second text under the key "avatar-arrange-v2", written right after each edit (see the end of this file).
//
// The keys are "-v2" since the Release (2026-12-05): many defaults changed since the Beta, whose builds wrote "-v1". A player with no "-v2" text yet starts with the defaults of the
// Release, keeping only their bookmarks (read from "options-v1") and their arrangement (copied from "avatar-arrange-v1"); the "-v1" texts are never changed or deleted, so a Beta build
// still finds its own. The ways to open the menu (FreehandOpenSettings, "open-v2") start from their defaults too.
// The menu holds it as _settingsFile.

using System;
using UnityEngine;
using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandAvatarOrganisation;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandSettingsFile
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandSettingsFile(FreehandMenuCore menu)
        {
            _menu = menu;
        }


        internal const string SettingsStore = "freehandmenu";
        internal const string SettingsKey = "options-v2";
        internal const string BetaSettingsKey = "options-v1";   // (only its bookmarks are read, once: see the top of this file)
        private byte _loadDone;
        private int _loadTries;
        private float _loadNextAt;
        private byte _savePending;
        private int _saveTries;
        private float _saveNextAt;

        // Called from Start: the first load of the options is tried after half a second.
        internal void InitSaveFile()
        {
            _loadNextAt = Time.time + 0.5f;
            _menu._settings._open.Load();
            InitArrangement();
        }

        // A load that finds nothing (or fails) is retried a few times, and a failed save is retried every few seconds.
        internal void TickSettings()
        {
            if (_loadDone == 0 && _loadNextAt > 0f && Time.time >= _loadNextAt)
            {
                _loadNextAt = -1f;
                LoadSettings();
            }
            if (_savePending == 1 && Time.time >= _saveNextAt)
            {
                _savePending = 0;
                SaveSettings();
            }
            TickArrangement();
        }

        // FreehandSave (client-local, persistent). A load that finds nothing is retried a few times, and a failed save is retried every 4 s.
        private void LoadSettings()
        {
            _loadTries++;
            byte[] data = null;
            try { data = FreehandSave.Load(SettingsStore, SettingsKey); }
            catch (Exception e) { BasisDebug.Log("[FreehandMenu] Load failed: " + e.Message, BasisDebug.LogTag.Core); }
            if (data == null || data.Length < 3)
            {
                byte[] beta = null;
                try { beta = FreehandSave.Load(SettingsStore, BetaSettingsKey); }
                catch (Exception e) { BasisDebug.Log("[FreehandMenu] Load of the Beta settings failed: " + e.Message, BasisDebug.LogTag.Core); }
                if (beta != null && beta.Length >= 3)
                {
                    KeepBetaBookmarks(TextOf(beta));
                    return;
                }
                if (_loadTries < 6) _loadNextAt = Time.time + 4f;   // refused for now, or nothing saved yet
                return;
            }
            ApplySettings(TextOf(data));
        }

        private static string TextOf(byte[] data)
        {
            char[] chars = new char[data.Length];
            for (int i = 0; i < data.Length; i++) chars[i] = (char)data[i];
            return new string(chars);
        }

        // The first start of a Release build after a Beta one: the options keep the Release defaults, the bookmarks of the Beta text are kept, and the result is saved as "options-v2".
        private void KeepBetaBookmarks(string betaText)
        {
            if (_loadDone == 1) return;   // an option changed this session wins
            _loadDone = 1;
            int bookmarkAt;
            new FreehandMenuSettings().Decode(betaText, out bookmarkAt);   // (only to find where its bookmarks start; its option values are not used)
            ApplyBookmarks(betaText, bookmarkAt);
            for (int hand = 0; hand < 2; hand++) if (_menu._hands[hand].Open == 1) _menu._layout.Layout(hand);
            BasisDebug.Log("[FreehandMenu] Release settings: the Beta options are not used; " + _menu._bookmarkBar._bookmarks.Count + " bookmark(s) kept", BasisDebug.LogTag.Core);
            SaveSettings();
        }

        // Applies a settings text (see the top of this file).
        private void ApplySettings(string text)
        {
            if (_loadDone == 1 || text == null || text.Length < 3) return;   // an option changed this session wins over a late load
            _loadDone = 1;
            int bookmarkAt;
            int lang = _menu._settings._options.Decode(text, out bookmarkAt);
            // (the language in the file is not applied: the framework's language is the language of the menu)
            _menu._settings.ApplyTextColor();
            ApplyBookmarks(text, bookmarkAt);
            _menu._settings.ApplySize();
            for (int hand = 0; hand < 2; hand++) if (_menu._hands[hand].Open == 1) _menu._layout.Layout(hand);
        }

        // The bookmarks of a settings text: "|" + the hex of each key, from bookmarkAt (-1: none).
        private void ApplyBookmarks(string text, int bookmarkAt)
        {
            if (bookmarkAt < 0) return;
            _menu._bookmarkBar._bookmarks.Clear();
            int start = bookmarkAt + 1;
            for (int i = start; i <= text.Length; i++)
            {
                if (i < text.Length && text[i] != '|') continue;
                if (i > start && _menu._bookmarkBar._bookmarks.Count < MaxBookmarks)
                {
                    string fk = MigrateKey(FreehandMenuSettings.HexDecode(text, start, i));
                    if (fk.Length > 0 && _menu._bookmarkBar.BookmarkIndex(fk) < 0) _menu._bookmarkBar._bookmarks.Add(fk);
                }
                start = i + 1;
            }
            _menu._hands[0].BookmarkMask = -1;
            _menu._hands[1].BookmarkMask = -1;
        }

        private void SaveSettings()
        {
            _loadDone = 1;   // whatever was saved, the player's choice now wins
            string text = _menu._settings._options.Encode(_menu._translations.Lang);
            for (int i = 0; i < _menu._bookmarkBar._bookmarks.Count; i++) text = text + "|" + FreehandMenuSettings.HexEncode(_menu._bookmarkBar._bookmarks.Keys[i]);
            bool ok = false;
            try
            {
                byte[] data = new byte[text.Length];
                for (int i = 0; i < text.Length; i++) data[i] = (byte)text[i];
                ok = FreehandSave.Save(SettingsStore, SettingsKey, data);
            }
            catch (Exception e) { BasisDebug.Log("[FreehandMenu] Save failed: " + e.Message, BasisDebug.LogTag.Core); }
            BasisDebug.Log("[FreehandMenu] Local save " + (ok ? "ok" : "refused") + " = " + text + " (try " + (_saveTries + 1) + ")", BasisDebug.LogTag.Core);
            if (ok) { _saveTries = 0; return; }
            if (_saveTries++ < 40) { _savePending = 1; _saveNextAt = Time.time + 4f; }
        }

        // ---- bookmarks ----

        // The bookmarks saved before the stable identifiers (one letter, or "p" + title of a prop) become the new identifiers; a prop bookmark cannot (it has no UUID): it is dropped.
        // "items" / "item|NAME" (before Items was renamed Avatar) become "avatars" / "avatar|NAME".
        private string MigrateKey(string k)
        {
            if (k == "m") return KeyMain;
            if (k == "l") return KeyProps;
            if (k == "o") return KeyOptions;
            if (k == "i" || k == "items") return KeyAvatars;
            if (k.Length > 5 && k.StartsWith("item|", System.StringComparison.Ordinal)) return "avatar|" + k.Substring(5);
            if (k == "t") return KeyTextSize;
            if (k == "s") return KeySnap;
            if (k == "g") return KeyLanguage;
            if (_menu._bookmarkBar.IsPropKey(k)) return k;
            if (k.Length > 1 && k[0] == 'p') return "";   // the old "p" + title
            return k;
        }

        // An option or a bookmark changed: lay the menus out again (the title line depends on lock / language / size and on the bookmarks) and save.
        internal int Version;   // goes up on every change of a setting (the other players' menus are drawn again)

        internal void SettingsChanged()
        {
            Version++;
            _loadDone = 1;
            _menu._hands[0].BookmarkMask = -1;
            _menu._hands[1].BookmarkMask = -1;
            SaveSettings();
        }

        // ---- the arrangement of the Avatar page (Auxiliary/FreehandAvatarOrganisation.cs) ----
        // Written after every edit (Edit mode itself is never saved) under the key "avatar-arrange-v1" of the same store; a refused save is retried every 4 s, and the load is retried like the options.
        // The text (one byte per character): "2:", the identifier the next group will get and ":", then the top-level entries joined by ";". An item is the hex of its identifier (4 digits per
        // character). A group is "G", its identifier, ".", its number, ".", 1 / 0 for open / closed (edit mode), ".", the hex of its own name (empty until groups can be renamed), then "," and
        // the hex of each member's identifier joined by ",". Version 1 (before groups had identifiers): "1:" then entries whose group is "G", its place (0-7) and 1 / 0.
        private const string ArrangeKey = "avatar-arrange-v2";
        private const string BetaArrangeKey = "avatar-arrange-v1";   // (copied once when there is no "-v2" text: see the top of this file)
        private byte _arrLoadDone;
        private int _arrLoadTries;
        private float _arrLoadNextAt;
        private byte _arrSavePending;
        private int _arrSaveTries;
        private float _arrSaveNextAt;

        private void InitArrangement()
        {
            _arrLoadNextAt = Time.time + 0.7f;
        }

        private void TickArrangement()
        {
            if (_arrLoadDone == 0 && _arrLoadNextAt > 0f && Time.time >= _arrLoadNextAt)
            {
                _arrLoadNextAt = -1f;
                LoadArrangement();
            }
            if (_arrSavePending == 1 && Time.time >= _arrSaveNextAt)
            {
                _arrSavePending = 0;
                SaveArrangement();
            }
        }

        // Version 3: "3:" next group identifier ":" the entries of the Avatar collection, "|", the entries of the Favourites collection (a hex text never holds "|"); an entry is an item or a group, ";" between entries.
        // Versions 1 and 2 (Avatar only) are still read.
        private string ArrangementText()
        {
            string text = "3:" + _menu._org._groupNextId + ":";
            for (int coll = 0; coll < Colls; coll++)
            {
                if (coll > 0) text = text + "|";
                int topBase = coll * OrgMax;
                for (int t = 0; t < _menu._org._topCount[coll]; t++)
                {
                    if (t > 0) text = text + ";";
                    int group = _menu._org._topGroup[topBase + t];
                    if (group < 0)
                    {
                        text = text + FreehandMenuSettings.HexEncode(_menu._org._topKey[topBase + t]);
                        continue;
                    }
                    text = text + "G" + _menu._org._groupId[group] + "." + _menu._org._groupNumber[group] + "." + (_menu._org._groupOpen[group] == 1 ? "1" : "0") + "." + FreehandMenuSettings.HexEncode(_menu._org._groupName[group]);
                    for (int j = 0; j < _menu._org._memberCount[group]; j++) text = text + "," + FreehandMenuSettings.HexEncode(_menu._org._memberKey[group * MaxMem + j]);
                }
            }
            return text;
        }

        internal void SaveArrangement()
        {
            _arrLoadDone = 1;   // an edit made this session wins over a late load
            string text = ArrangementText();
            bool ok = false;
            try
            {
                byte[] data = new byte[text.Length];
                for (int i = 0; i < text.Length; i++) data[i] = (byte)text[i];
                ok = FreehandSave.Save(SettingsStore, ArrangeKey, data);
            }
            catch (Exception e) { BasisDebug.Log("[FreehandMenu] Arrangement save failed: " + e.Message, BasisDebug.LogTag.Core); }
            BasisDebug.Log("[FreehandMenu] Arrangement save " + (ok ? "ok" : "refused") + " (" + text.Length + " characters, try " + (_arrSaveTries + 1) + ")", BasisDebug.LogTag.Core);
            if (ok) { _arrSaveTries = 0; return; }
            if (_arrSaveTries++ < 40) { _arrSavePending = 1; _arrSaveNextAt = Time.time + 4f; }
        }

        private void LoadArrangement()
        {
            _arrLoadTries++;
            byte[] data = null;
            try { data = FreehandSave.Load(SettingsStore, ArrangeKey); }
            catch (Exception e) { BasisDebug.Log("[FreehandMenu] Arrangement load failed: " + e.Message, BasisDebug.LogTag.Core); }
            if (data == null || data.Length < 2)
            {
                byte[] beta = null;
                try { beta = FreehandSave.Load(SettingsStore, BetaArrangeKey); }
                catch (Exception e) { BasisDebug.Log("[FreehandMenu] Load of the Beta arrangement failed: " + e.Message, BasisDebug.LogTag.Core); }
                if (beta != null && beta.Length >= 2 && _arrLoadDone == 0)
                {
                    ApplyArrangement(TextOf(beta));   // the player's own order and groups: kept as they are
                    if (_arrLoadDone == 1) SaveArrangement();   // (as "-v2")
                    return;
                }
                if (_arrLoadTries < 6) _arrLoadNextAt = Time.time + 4f;   // refused for now, or nothing saved yet
                return;
            }
            ApplyArrangement(TextOf(data));
        }

        private void ApplyArrangement(string text)
        {
            if (_arrLoadDone == 1 || text.Length < 2 || text[1] != ':' || (text[0] != '1' && text[0] != '2' && text[0] != '3')) return;
            int version = text[0] - '0';
            _arrLoadDone = 1;
            for (int c = 0; c < Colls; c++) _menu._org._topCount[c] = 0;
            for (int group = 0; group < MaxGroups; group++)
            {
                _menu._org._groupUsed[group] = 0;
                _menu._org._groupColl[group] = 0;
                _menu._org._memberCount[group] = 0;
                _menu._org._groupOpen[group] = 0;
                _menu._org._groupName[group] = "";
                _menu._org._groupId[group] = 0;
                _menu._org._groupNumber[group] = 0;
            }
            _menu._org._groupNextId = 1;
            int start = 2;
            if (version >= 2)
            {
                int colon = -1;
                for (int i = 2; i < text.Length; i++)
                {
                    if (text[i] == ':') { colon = i; break; }
                }
                if (colon < 0) return;
                _menu._org._groupNextId = ArrangementNumber(text, 2, colon);
                if (_menu._org._groupNextId < 1) _menu._org._groupNextId = 1;
                start = colon + 1;
            }
            int from = start;
            int coll = 0;
            for (int i = start; i <= text.Length; i++)
            {
                if (i < text.Length && text[i] != ';' && text[i] != '|') continue;
                if (i > from) LoadArrangementEntry(text, from, i, version, coll);
                from = i + 1;
                if (i < text.Length && text[i] == '|' && coll + 1 < Colls) coll++;
            }
            for (int group = 0; group < MaxGroups; group++)
            {
                if (_menu._org._groupUsed[group] == 1 && _menu._org._groupId[group] >= _menu._org._groupNextId) _menu._org._groupNextId = _menu._org._groupId[group] + 1;   // an identifier is never given twice
            }
            _menu._org.SyncOrg(CollAvatar);   // items the avatar has and the saved text does not go to the end, items it no longer has leave
            _menu._org.SyncOrg(CollFavourites);
            _menu._org.AvatarRowsChanged();
        }

        // The number written in text[from, to) (digits only), -1 when there is none.
        private int ArrangementNumber(string text, int from, int to)
        {
            if (to <= from) return -1;
            int n = 0;
            for (int i = from; i < to; i++)
            {
                if (text[i] < '0' || text[i] > '9') return -1;
                n = n * 10 + (text[i] - '0');
            }
            return n;
        }

        // One entry of the text, characters from to (exclusive): an item, or a group.
        private void LoadArrangementEntry(string text, int from, int to, int version, int coll)
        {
            if (text[from] != 'G')
            {
                string k = FreehandMenuSettings.HexDecode(text, from, to);
                if (k.Length > 0 && _menu._org.KeyColl(k) == coll && _menu._org.GroupOf(k) < 0 && _menu._org.TopOfItem(k) < 0) _menu._org.TopInsert(coll, _menu._org._topCount[coll], k, -1);
                return;
            }
            int headEnd = to;   // the header of a group ends at the first ","
            for (int i = from + 1; i < to; i++)
            {
                if (text[i] == ',') { headEnd = i; break; }
            }
            int group;
            if (version == 1)
            {
                // "G", its place (0-7), 1 / 0: the place is its number minus one, and its identifier is that number
                if (headEnd - from < 3) return;
                int place = text[from + 1] - '0';
                if (place < 0 || place >= MaxGroups || _menu._org._groupUsed[place] == 1) return;
                group = place;
                _menu._org._groupUsed[group] = 1;
                _menu._org._groupColl[group] = coll;
                _menu._org._memberCount[group] = 0;
                _menu._org._groupId[group] = place + 1;
                _menu._org._groupNumber[group] = place + 1;
                _menu._org._groupOpen[group] = text[from + 2] == '1' ? (byte)1 : (byte)0;
            }
            else
            {
                // "G", identifier, ".", number, ".", open, ".", name
                int d1 = -1;
                int d2 = -1;
                int d3 = -1;
                for (int i = from + 1; i < headEnd; i++)
                {
                    if (text[i] != '.') continue;
                    if (d1 < 0) d1 = i;
                    else if (d2 < 0) d2 = i;
                    else { d3 = i; break; }
                }
                if (d3 < 0) return;
                int id = ArrangementNumber(text, from + 1, d1);
                int num = ArrangementNumber(text, d1 + 1, d2);
                if (id < 1 || num < 1 || d3 - d2 != 2) return;
                for (int k2 = 0; k2 < MaxGroups; k2++)
                {
                    if (_menu._org._groupUsed[k2] == 1 && _menu._org._groupId[k2] == id) return;   // the same identifier twice
                }
                group = _menu._org.FreeGroupSlot(coll);
                if (group < 0) return;
                _menu._org._groupId[group] = id;
                _menu._org._groupNumber[group] = num;
                _menu._org._groupOpen[group] = text[d2 + 1] == '1' ? (byte)1 : (byte)0;
                _menu._org._groupName[group] = d3 + 1 < headEnd ? FreehandMenuSettings.HexDecode(text, d3 + 1, headEnd) : "";
            }
            int s = headEnd;
            for (int i = headEnd + 1; i <= to; i++)
            {
                if (i < to && text[i] != ',') continue;
                if (i > s + 1)
                {
                    string k = FreehandMenuSettings.HexDecode(text, s + 1, i);
                    if (k.Length > 0 && _menu._org.KeyColl(k) == coll && _menu._org._memberCount[group] < MaxMem && _menu._org.GroupOf(k) < 0 && _menu._org.TopOfItem(k) < 0) { _menu._org._memberKey[group * MaxMem + _menu._org._memberCount[group]] = k; _menu._org._memberCount[group]++; }
                }
                s = i;
            }
            if (_menu._org._memberCount[group] == 0)
            {
                _menu._org._groupUsed[group] = 0;
                _menu._org._groupName[group] = "";
            }
            else _menu._org.TopInsert(coll, _menu._org._topCount[coll], "", group);
        }
    }
}
