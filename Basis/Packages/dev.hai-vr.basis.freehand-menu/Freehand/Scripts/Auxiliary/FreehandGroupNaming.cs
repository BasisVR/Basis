// Group names: in edit mode a group header has a pen icon (left of its folder icon, after the drag handle); pressing it renames that group with Basis' on-screen keyboard
// (FreehandKeyboard). When the group still has its default name ("Group N") the keyboard starts empty, so a whole new name can be typed at once; otherwise it starts with the current name.
// A cancelled keyboard, or an empty / blank name, changes nothing: the group keeps its previous name (the custom one, or else the default "Group N" in the language of the menu).
// The name is saved with the arrangement (Data/FreehandSettingsFile.cs) and shown on the group's row, its page title and its bookmark.
// The menu holds it as _naming.

using System;
using static HVR.Freehand.Internal.FreehandAvatarOrganisation;
using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandGroupNaming
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandGroupNaming(FreehandMenuCore menu)
        {
            _menu = menu;
        }


        private int _renameGroup = -1;             // the group whose name is being asked for, -1 = none

        // The pen of the group was pressed on the hand.
        internal void BeginRename(int group)
        {
            if (group < 0 || group >= MaxGroups || _menu._org._groupUsed[group] == 0) return;
            _renameGroup = group;
            OpenNameKeyboard(_menu._org._groupName[group]);   // "" while the group has its default name
        }

        // Shows Basis' on-screen keyboard with `current` as its starting text. Basis may refuse (Open returns false): the rename is then dropped.
        private void OpenNameKeyboard(string current)
        {
            bool opened = false;
            try
            {
                opened = FreehandKeyboard.Open(this, current, _menu._translations.Label(T_RenamePrompt), MaxChars, FreehandKeyboardContent.Standard, OnNameSubmitted, OnNameCancelled);
            }
            catch (Exception e)
            {
                BasisDebug.LogWarning("[FreehandMenu] The keyboard could not be opened: " + e.Message, BasisDebug.LogTag.Input);
            }
            if (!opened) _renameGroup = -1;
        }

        private void OnNameSubmitted(string text)
        {
            EndRename(text, true);
        }

        private void OnNameCancelled()
        {
            EndRename("", false);
        }

        // The keyboard is done: `accepted` is false when it was cancelled. Names are cleaned (no rich text tags, no line breaks, at most MaxChars characters); an empty or blank text changes nothing (the group keeps its previous name).
        private void EndRename(string text, bool accepted)
        {
            int group = _renameGroup;
            _renameGroup = -1;
            if (!accepted || group < 0 || group >= MaxGroups || _menu._org._groupUsed[group] == 0) return;
            SetGroupName(group, text);
        }

        private void SetGroupName(int group, string text)
        {
            string name = Clean(text, MaxChars);
            bool blank = true;
            for (int i = 0; i < name.Length; i++)
            {
                if (name[i] != ' ') { blank = false; break; }
            }
            if (blank) return;   // the previous name stays: the custom one, or else the default "Group N"
            _menu._org._groupName[group] = name;
            _menu._org.AvatarRowsChanged();
            _menu._settingsFile.SaveArrangement();
        }
    }
}
