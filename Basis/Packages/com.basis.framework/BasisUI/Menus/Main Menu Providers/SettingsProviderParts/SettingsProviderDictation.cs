namespace Basis.BasisUI
{
    public partial class SettingsProvider
    {
        private static string _dictatedChat = string.Empty;

        /// <summary>
        /// Adds dictated text after what the chat message field holds, or keeps it until the field is built.
        /// Nothing is sent.
        /// </summary>
        public static void AppendDictatedChat(string text)
        {
            _dictatedChat = JoinDictatedChat(_dictatedChat, text);
            ApplyDictatedChat();
        }

        private static void ApplyDictatedChat()
        {
            if (_dictatedChat.Length == 0 || _chatTextField == null || _chatTextField._inputField == null || !_chatTextField._inputField.interactable)
            {
                return;
            }

            _chatTextField.SetValueWithoutNotify(JoinDictatedChat(_chatTextField._inputField.text, _dictatedChat));
            _dictatedChat = string.Empty;
            BasisNetworkHandleChatTyping.SendTypingState(true);
        }

        private static string JoinDictatedChat(string held, string more)
        {
            string text = string.IsNullOrEmpty(held) ? more : held.TrimEnd() + " " + more;
            int longest = BasisNetworkHandleChat.MaxMessageLength;
            if (text.Length <= longest)
            {
                return text;
            }
            return text.Substring(0, char.IsHighSurrogate(text[longest - 1]) ? longest - 1 : longest);
        }
    }
}
