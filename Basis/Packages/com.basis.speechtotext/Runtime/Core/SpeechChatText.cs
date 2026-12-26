#nullable disable
using System.Collections.Generic;
using System.Text;

namespace Basis.SpeechToText
{
    /// <summary>Fits recognized speech into chat messages: whole sentences where they fit, else whole words.</summary>
    public static class SpeechChatText
    {
        public static List<string> Split(string text, int maxCharacters, int maxBytes)
        {
            List<string> messages = new List<string>();
            string rest = (text ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Trim();
            while (rest.Length > 0)
            {
                int fits = Fitting(rest, maxCharacters, maxBytes);
                if (fits == 0)
                {
                    break;
                }
                int cut = fits < rest.Length ? BreakBefore(rest, fits) : fits;
                string message = rest.Substring(0, cut).Trim();
                if (message.Length > 0)
                {
                    messages.Add(message);
                }
                rest = rest.Substring(cut).TrimStart();
            }
            return messages;
        }

        private static int Fitting(string text, int maxCharacters, int maxBytes)
        {
            int bytes = 0;
            int at = 0;
            while (at < text.Length)
            {
                int size = char.IsHighSurrogate(text[at]) && at + 1 < text.Length ? 2 : 1;
                bytes += Encoding.UTF8.GetByteCount(text.Substring(at, size));
                if (at + size > maxCharacters || bytes > maxBytes)
                {
                    break;
                }
                at += size;
            }
            return at;
        }

        private static int BreakBefore(string text, int limit)
        {
            for (int i = limit; i > limit / 2; i--)
            {
                char last = text[i - 1];
                bool wide = last == '\u3002' || last == '\uFF01' || last == '\uFF1F';
                if (wide || ((last == '.' || last == '!' || last == '?') && char.IsWhiteSpace(text[i])))
                {
                    return i;
                }
            }
            for (int i = limit; i > limit / 2; i--)
            {
                if (char.IsWhiteSpace(text[i]))
                {
                    return i;
                }
            }
            return limit;
        }
    }
}
