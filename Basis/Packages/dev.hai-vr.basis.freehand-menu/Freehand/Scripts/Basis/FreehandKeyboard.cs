using System;
using Basis.BasisUI;
using TMPro;

namespace HVR.Freehand.Internal
{
    internal enum FreehandKeyboardContent { Standard = 0, Integer = 1, Decimal = 2, Alphanumeric = 3 }

    // Direct use of the Basis text request (replaces BasisKeyboardShim). The asker shown to the player is "Freehand menu".
    internal static class FreehandKeyboard
    {
        private static string Asker => FreehandTranslations.Text("freehand.menu_title");

        internal static bool Open(object owner, string text, string prompt, int characterLimit, FreehandKeyboardContent content, Action<string> onSubmit, Action onCancel)
        {
            return BasisMenuVirtualKeyboardPanel.OpenTextRequest(owner, Asker, prompt, text, characterLimit, ContentType(content), onSubmit, onCancel);
        }

        internal static bool IsOpen(object owner) => BasisMenuVirtualKeyboardPanel.IsTextRequestOpen(owner);

        internal static void Close(object owner) => BasisMenuVirtualKeyboardPanel.CloseTextRequest(owner);

        private static TMP_InputField.ContentType ContentType(FreehandKeyboardContent content)
        {
            switch (content)
            {
                case FreehandKeyboardContent.Integer: return TMP_InputField.ContentType.IntegerNumber;
                case FreehandKeyboardContent.Decimal: return TMP_InputField.ContentType.DecimalNumber;
                case FreehandKeyboardContent.Alphanumeric: return TMP_InputField.ContentType.Alphanumeric;
                default: return TMP_InputField.ContentType.Standard;
            }
        }
    }
}
