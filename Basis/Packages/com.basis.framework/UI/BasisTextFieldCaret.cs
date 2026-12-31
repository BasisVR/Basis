using Unity.Scripting.LifecycleManagement;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.Scripts.UI
{
    [AutoStaticsCleanup]
    public static partial class BasisTextFieldCaret
    {
        private static TMP_Text overflowPatchedLabel;
        private static TextOverflowModes overflowPreviousMode;

        private static void EnsureOverflowForEditing(TMP_Text label)
        {
            if (overflowPatchedLabel == label)
            {
                return;
            }
            RestoreOverflowMode();
            if (label.overflowMode != TextOverflowModes.Overflow)
            {
                overflowPatchedLabel = label;
                overflowPreviousMode = label.overflowMode;
                label.overflowMode = TextOverflowModes.Overflow;
            }
        }

        public static void RestoreOverflowMode()
        {
            if (overflowPatchedLabel)
            {
                overflowPatchedLabel.overflowMode = overflowPreviousMode;
                RectTransform textRect = overflowPatchedLabel.rectTransform;
                Vector2 anchored = textRect.anchoredPosition;
                if (anchored.x != 0f)
                {
                    textRect.anchoredPosition = new Vector2(0f, anchored.y);
                }
            }
            overflowPatchedLabel = null;
        }

        // Caret movement is applied directly to the selection positions instead of
        // synthesising a KeyDown event for ProcessEvent: TMP_InputField and the
        // legacy InputField both ignore ProcessEvent while unfocused, and on
        // mobile/VR the field routinely loses focus to the virtual keyboard's
        // own buttons, which made the caret impossible to move there.
        public static void MoveCaret(TMP_InputField tmp, InputField legacy, int direction, bool shift, bool ctrl)
        {
            if (direction == 0)
            {
                return;
            }
            int step = direction < 0 ? -1 : 1;

            if (tmp != null)
            {
                string text = tmp.text ?? string.Empty;
                int anchor = Mathf.Clamp(tmp.selectionStringAnchorPosition, 0, text.Length);
                int focus = Mathf.Clamp(tmp.selectionStringFocusPosition, 0, text.Length);
                if (shift)
                {
                    int target = ctrl ? WordJumpTarget(text, focus, step) : focus + step;
                    tmp.selectionStringAnchorPosition = anchor;
                    tmp.selectionStringFocusPosition = Mathf.Clamp(target, 0, text.Length);
                }
                else if (anchor != focus && !ctrl)
                {
                    tmp.stringPosition = step < 0 ? Mathf.Min(anchor, focus) : Mathf.Max(anchor, focus);
                }
                else
                {
                    int target = ctrl ? WordJumpTarget(text, focus, step) : focus + step;
                    tmp.stringPosition = Mathf.Clamp(target, 0, text.Length);
                }
                tmp.ForceLabelUpdate();
                EnsureCaretVisible(tmp);
            }
            else if (legacy != null)
            {
                string text = legacy.text ?? string.Empty;
                int anchor = Mathf.Clamp(legacy.selectionAnchorPosition, 0, text.Length);
                int focus = Mathf.Clamp(legacy.selectionFocusPosition, 0, text.Length);
                if (shift)
                {
                    int target = ctrl ? WordJumpTarget(text, focus, step) : focus + step;
                    legacy.selectionAnchorPosition = anchor;
                    legacy.selectionFocusPosition = Mathf.Clamp(target, 0, text.Length);
                }
                else if (anchor != focus && !ctrl)
                {
                    legacy.caretPosition = step < 0 ? Mathf.Min(anchor, focus) : Mathf.Max(anchor, focus);
                }
                else
                {
                    int target = ctrl ? WordJumpTarget(text, focus, step) : focus + step;
                    legacy.caretPosition = Mathf.Clamp(target, 0, text.Length);
                }
                legacy.ForceLabelUpdate();
            }
        }

        private static int WordJumpTarget(string text, int position, int step)
        {
            int index = Mathf.Clamp(position, 0, text.Length);
            if (step < 0)
            {
                while (index > 0 && char.IsWhiteSpace(text[index - 1])) index--;
                while (index > 0 && !char.IsWhiteSpace(text[index - 1])) index--;
            }
            else
            {
                while (index < text.Length && !char.IsWhiteSpace(text[index])) index++;
                while (index < text.Length && char.IsWhiteSpace(text[index])) index++;
            }
            return index;
        }

        /// <summary>Current caret index (selection focus end), clamped to the text.</summary>
        public static int CaretPosition(TMP_InputField tmp, InputField legacy)
        {
            if (tmp != null)
            {
                int length = tmp.text != null ? tmp.text.Length : 0;
                return Mathf.Clamp(tmp.selectionStringFocusPosition, 0, length);
            }
            if (legacy != null)
            {
                int length = legacy.text != null ? legacy.text.Length : 0;
                return Mathf.Clamp(legacy.selectionFocusPosition, 0, length);
            }
            return 0;
        }

        public static void EnsureCaretVisible(TMP_InputField tmp)
        {
            if (tmp == null || tmp.lineType != TMP_InputField.LineType.SingleLine)
            {
                return;
            }
            TMP_Text label = tmp.textComponent;
            if (label == null)
            {
                return;
            }
            RectTransform textRect = label.rectTransform;
            RectTransform viewport = tmp.textViewport;
            if (viewport == null)
            {
                viewport = textRect.parent as RectTransform;
                if (viewport == null)
                {
                    return;
                }
            }

            EnsureOverflowForEditing(label);
            label.ForceMeshUpdate();
            TMP_TextInfo info = label.textInfo;
            int characterCount = info.characterCount;

            Rect viewportRect = viewport.rect;
            Vector2 anchored = textRect.anchoredPosition;

            if (characterCount == 0 || label.preferredWidth <= viewportRect.width)
            {
                if (anchored.x != 0f)
                {
                    textRect.anchoredPosition = new Vector2(0f, anchored.y);
                }
                return;
            }

            int caretIndex = Mathf.Clamp(tmp.caretPosition, 0, characterCount);
            float caretX = caretIndex <= 0
                ? info.characterInfo[0].origin
                : info.characterInfo[caretIndex - 1].xAdvance;

            float caretViewportX = caretX + textRect.localPosition.x;

            float rightOffset = viewportRect.xMax - (caretViewportX + label.margin.z + tmp.caretWidth);
            if (rightOffset < 0f)
            {
                textRect.anchoredPosition += new Vector2(rightOffset, 0f);
            }

            float leftOffset = (caretViewportX - label.margin.x) - viewportRect.xMin;
            if (leftOffset < 0f)
            {
                textRect.anchoredPosition += new Vector2(-leftOffset, 0f);
            }
        }

        private static int ResolveCaret(TMP_InputField tmp, int textLength)
        {
            return Mathf.Clamp(
                Mathf.Max(tmp.selectionStringAnchorPosition, tmp.selectionStringFocusPosition),
                0,
                textLength);
        }

        private static int ResolveCaret(InputField legacy, int textLength)
        {
            return Mathf.Clamp(
                Mathf.Max(legacy.selectionAnchorPosition, legacy.selectionFocusPosition),
                0,
                textLength);
        }

        public static void InsertAtCaret(TMP_InputField tmp, InputField legacy, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return;
            }

            if (tmp != null)
            {
                string text = tmp.text ?? string.Empty;
                int position = ResolveCaret(tmp, text.Length);
                tmp.text = text.Insert(position, value);
                tmp.stringPosition = Mathf.Min(position + value.Length, tmp.text.Length);
                EnsureCaretVisible(tmp);
            }
            else if (legacy != null)
            {
                string text = legacy.text ?? string.Empty;
                int position = ResolveCaret(legacy, text.Length);
                legacy.text = text.Insert(position, value);
                legacy.caretPosition = Mathf.Min(position + value.Length, legacy.text.Length);
                legacy.ForceLabelUpdate();
            }
        }

        public static void Clear(TMP_InputField tmp, InputField legacy)
        {
            if (tmp != null)
            {
                tmp.text = string.Empty;
                tmp.stringPosition = 0;
                EnsureCaretVisible(tmp);
            }
            else if (legacy != null)
            {
                legacy.text = string.Empty;
                legacy.caretPosition = 0;
                legacy.ForceLabelUpdate();
            }
        }

        public static void DeleteBeforeCaret(TMP_InputField tmp, InputField legacy)
        {
            if (tmp != null)
            {
                string text = tmp.text;
                if (string.IsNullOrEmpty(text))
                {
                    return;
                }
                int position = ResolveCaret(tmp, text.Length);
                if (position <= 0)
                {
                    return;
                }
                tmp.text = text.Remove(position - 1, 1);
                tmp.stringPosition = position - 1;
                EnsureCaretVisible(tmp);
            }
            else if (legacy != null)
            {
                string text = legacy.text;
                if (string.IsNullOrEmpty(text))
                {
                    return;
                }
                int position = ResolveCaret(legacy, text.Length);
                if (position <= 0)
                {
                    return;
                }
                legacy.text = text.Remove(position - 1, 1);
                legacy.caretPosition = position - 1;
                legacy.ForceLabelUpdate();
            }
        }
    }
}
