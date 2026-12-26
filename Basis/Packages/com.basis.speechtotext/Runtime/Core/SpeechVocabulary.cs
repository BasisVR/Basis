#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Basis.SpeechToText
{
    /// <summary>The multilingual speech model's tokens: the text ones by their bytes, and the ids of its control tokens.</summary>
    public sealed class SpeechVocabulary
    {
        public const int EndOfText = 50257;
        public const int StartOfTranscript = 50258;
        public const int FirstLanguage = 50259;
        public const int Translate = 50358;
        public const int Transcribe = 50359;
        public const int NoSpeech = 50362;
        public const int NoTimestamps = 50363;

        /// <summary>The spoken languages in the model's order: a language's token is <see cref="FirstLanguage"/> plus its index.</summary>
        public static readonly string[] Languages =
        {
            "en", "zh", "de", "es", "ru", "ko", "fr", "ja", "pt", "tr", "pl", "ca", "nl", "ar", "sv", "it", "id", "hi", "fi", "vi",
            "he", "uk", "el", "ms", "cs", "ro", "da", "hu", "ta", "no", "th", "ur", "hr", "bg", "lt", "la", "mi", "ml", "cy", "sk",
            "te", "fa", "lv", "bn", "sr", "az", "sl", "kn", "et", "mk", "br", "eu", "is", "hy", "ne", "mn", "bs", "kk", "sq", "sw",
            "gl", "mr", "pa", "si", "km", "sn", "yo", "so", "af", "oc", "ka", "be", "tg", "sd", "gu", "am", "yi", "lo", "uz", "fo",
            "ht", "ps", "tk", "nn", "mt", "sa", "lb", "my", "bo", "tl", "mg", "as", "tt", "haw", "ln", "ha", "ba", "jw", "su",
        };

        private readonly byte[][] _tokens;

        /// <summary>Text tokens the model must not write: brackets, music notes and other marks of sounds.</summary>
        public IReadOnlyList<int> Suppressed { get; }

        public SpeechVocabulary(string vocabularyJson, string generationJson)
        {
            _tokens = new byte[EndOfText][];
            Dictionary<char, byte> bytes = ByteCharacters();
            int at = 0;
            while (NextString(vocabularyJson, ref at, out string token))
            {
                int id = NextInteger(vocabularyJson, ref at);
                if (id < 0 || id >= _tokens.Length)
                {
                    continue;
                }
                byte[] raw = new byte[token.Length];
                for (int i = 0; i < token.Length; i++)
                {
                    if (!bytes.TryGetValue(token[i], out raw[i]))
                    {
                        throw new InvalidDataException("The speech model's vocabulary holds a character it should not.");
                    }
                }
                _tokens[id] = raw;
            }
            for (int i = 0; i < _tokens.Length; i++)
            {
                if (_tokens[i] == null)
                {
                    throw new InvalidDataException("The speech model's vocabulary is incomplete.");
                }
            }
            Suppressed = ReadSuppressed(generationJson);
        }

        public static int LanguageToken(string code)
        {
            int index = Array.IndexOf(Languages, code);
            return index < 0 ? -1 : FirstLanguage + index;
        }

        public string Decode(IReadOnlyList<int> tokens)
        {
            using MemoryStream bytes = new MemoryStream();
            for (int i = 0; i < tokens.Count; i++)
            {
                int token = tokens[i];
                if (token >= 0 && token < _tokens.Length)
                {
                    bytes.Write(_tokens[token], 0, _tokens[token].Length);
                }
            }
            // A sentence cut at the token limit can end inside a character.
            return Encoding.UTF8.GetString(bytes.GetBuffer(), 0, (int)bytes.Length).Replace("\uFFFD", string.Empty).Trim();
        }

        /// <summary>The vocabulary file writes each byte as one printable character: itself where it is printable, else 256 and up in order.</summary>
        private static Dictionary<char, byte> ByteCharacters()
        {
            Dictionary<char, byte> map = new Dictionary<char, byte>(256);
            int next = 256;
            for (int value = 0; value < 256; value++)
            {
                bool printable = (value >= '!' && value <= '~') || (value >= 0xA1 && value <= 0xAC) || value >= 0xAE;
                map[printable ? (char)value : (char)next++] = (byte)value;
            }
            return map;
        }

        private static IReadOnlyList<int> ReadSuppressed(string json)
        {
            List<int> ids = new List<int>();
            int at = json.IndexOf("\"suppress_tokens\"", StringComparison.Ordinal);
            int open = at < 0 ? -1 : json.IndexOf('[', at);
            int close = open < 0 ? -1 : json.IndexOf(']', open);
            if (close < 0)
            {
                throw new InvalidDataException("The speech model's settings have no token list.");
            }
            foreach (string part in json.Substring(open + 1, close - open - 1).Split(','))
            {
                if (int.TryParse(part.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && id >= 0)
                {
                    ids.Add(id);
                }
            }
            return ids;
        }

        private static bool NextString(string json, ref int at, out string value)
        {
            value = null;
            at = json.IndexOf('"', at);
            if (at < 0)
            {
                return false;
            }
            StringBuilder text = new StringBuilder();
            for (at++; at < json.Length && json[at] != '"'; at++)
            {
                if (json[at] != '\\')
                {
                    text.Append(json[at]);
                    continue;
                }
                at++;
                if (json[at] == 'u')
                {
                    text.Append((char)int.Parse(json.Substring(at + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    at += 4;
                }
                else
                {
                    text.Append(json[at]);
                }
            }
            at++;
            value = text.ToString();
            return true;
        }

        private static int NextInteger(string json, ref int at)
        {
            while (at < json.Length && !char.IsDigit(json[at]))
            {
                at++;
            }
            int value = 0;
            while (at < json.Length && char.IsDigit(json[at]))
            {
                value = value * 10 + (json[at++] - '0');
            }
            return value;
        }
    }
}
