// The player's bookmarks: the pages they starred, in the order of the bookmarks bar, as stable keys ("options/snap-sliders", "prop|UUID|menu-id|0"...; see the Key* constants of
// Bookmarks/FreehandBookmarkBar.cs). Saved after the options in the settings text (Data/FreehandSettingsFile.cs). What the bar shows and how it is drawn is the menu's.
namespace HVR.Freehand.Internal
{
    internal sealed class FreehandBookmarks
    {
        internal const int Max = 32;                       // 4 rows of 8 places above the menu (each place is a pre-built text slot)

        internal readonly string[] Keys = new string[Max];
        internal int Count;

        internal int IndexOf(string key)
        {
            for (int i = 0; i < Count; i++) if (Keys[i] == key) return i;
            return -1;
        }

        // Adds a key at the end; false when the list is full.
        internal bool Add(string key)
        {
            if (Count >= Max) return false;
            Keys[Count++] = key;
            return true;
        }

        // The bookmark at index i leaves the list (the others close up).
        internal void RemoveAt(int i)
        {
            for (int j = i; j < Count - 1; j++) Keys[j] = Keys[j + 1];
            Count--;
        }

        internal void Swap(int a, int b)
        {
            string tmp = Keys[a];
            Keys[a] = Keys[b];
            Keys[b] = tmp;
        }

        internal void Clear()
        {
            Count = 0;
        }
    }
}
