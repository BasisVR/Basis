// How the player opens the Freehand menu: four switches that are only in Basis' Settings (the "Freehand menu" tab, FreehandBasisSettingsTab), not in the Options of the menu itself.
// Saved apart from the options (store "freehandmenu", key "open-v2"), so the text of the options stays as it was. The text is four characters, 0 or 1, in the order of the fields.
// "-v2" since the Release (2026-12-05): the Beta's "open-v1" is not read, every player starts from the defaults below (see Data/FreehandSettingsFile.cs).
using System;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandOpenSettings
    {
        internal const string Key = "open-v2";

        internal bool LeftStick;               // Press left thumbstick to open Freehand menu (default OFF)
        internal bool RightStick = true;       // Press right thumbstick to open Freehand menu (default ON)
        internal bool HoldMainMenu = true;     // Hold main menu button down to open Freehand menu (default ON)
        internal bool RKey;                    // Press R key to open Freehand menu (default OFF)

        // Whether the thumbstick click of the hand (0 left, 1 right) may open the menu.
        internal bool StickOpens(int hand) { return hand == 0 ? LeftStick : RightStick; }

        internal string Encode()
        {
            return (LeftStick ? "1" : "0") + (RightStick ? "1" : "0") + (HoldMainMenu ? "1" : "0") + (RKey ? "1" : "0");
        }

        // Reads a text; a character that is not 0 or 1 (or is missing) leaves its switch as it is.
        internal void Decode(string text)
        {
            if (text == null) return;
            if (text.Length > 0 && (text[0] == '0' || text[0] == '1')) LeftStick = text[0] == '1';
            if (text.Length > 1 && (text[1] == '0' || text[1] == '1')) RightStick = text[1] == '1';
            if (text.Length > 2 && (text[2] == '0' || text[2] == '1')) HoldMainMenu = text[2] == '1';
            if (text.Length > 3 && (text[3] == '0' || text[3] == '1')) RKey = text[3] == '1';
        }

        internal void Load()
        {
            byte[] data = FreehandSave.Load(FreehandSettingsFile.SettingsStore, Key);
            if (data == null) return;
            char[] chars = new char[data.Length];
            for (int i = 0; i < data.Length; i++) chars[i] = (char)data[i];
            Decode(new string(chars));
        }

        internal void Save()
        {
            string text = Encode();
            byte[] data = new byte[text.Length];
            for (int i = 0; i < text.Length; i++) data[i] = (byte)text[i];
            FreehandSave.Save(FreehandSettingsFile.SettingsStore, Key, data);
        }
    }
}
