using TMPro;

namespace HVR.Freehand.Internal
{
    // The fonts the Basis Framework uses for the scripts the English font cannot draw: its TMP fallback fonts (BasisTMPFontFallbacks builds them from the fonts of the operating system and adds them to
    // TMP_Settings.fallbackFontAssets, named "Basis Fallback - <script>"). The menu looks them up by name; before the framework has installed them there is none (null).
    internal static class FreehandFrameworkFonts
    {
        private const string Prefix = "Basis Fallback - ";

        // The framework's font of a font set (FreehandTranslations.SetCyrillic ... SetBengali), null for a set with its own fonts or when the framework has not made the font (yet).
        internal static TMP_FontAsset Find(int set)
        {
            string name = NameOf(set);
            if (name == null) return null;
            var list = TMP_Settings.fallbackFontAssets;
            if (list == null) return null;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].name == name) return list[i];
            }
            return null;
        }

        private static string NameOf(int set)
        {
            if (set == FreehandTranslations.SetCyrillic) return Prefix + "Cyrillic";
            if (set == FreehandTranslations.SetArabic) return Prefix + "Arabic";
            if (set == FreehandTranslations.SetDevanagari) return Prefix + "Devanagari";
            if (set == FreehandTranslations.SetBengali) return Prefix + "Bengali";
            return null;
        }
    }
}
