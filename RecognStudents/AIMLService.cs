using AIMLbot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace AForge.WindowsForms
{
    public sealed class AIMLService
    {
        private readonly Bot _bot;
        private readonly Dictionary<long, User> _users = new Dictionary<long, User>();

        public AIMLService()
        {
            _bot = new Bot();
            _bot.loadSettings();
            _bot.isAcceptingUserInput = true;
            _bot.loadAIMLFromFiles();
        }
        private User GetOrCreateUser(long chatId, string userNameFromTelegram)
        {
            if (!_users.TryGetValue(chatId, out var user))
            {
                user = new User(chatId.ToString(), _bot);
                _users[chatId] = user;
                if (!string.IsNullOrWhiteSpace(userNameFromTelegram))
                {
                    user.Predicates.addSetting("user-name", userNameFromTelegram);
                }

            }
            else
            {
                var currentName = user.Predicates.grabSetting("user-name");
                if (string.IsNullOrWhiteSpace(currentName) && !string.IsNullOrWhiteSpace(userNameFromTelegram))
                {
                    user.Predicates.addSetting("user-name", userNameFromTelegram);
                }
            }

            return user;
        }

        public void SetPredicate(long chatId, string userNameFromTelegram, string key, string value)
        {
            var user = GetOrCreateUser(chatId, userNameFromTelegram);

            if (key == null) key = "";
            if (value == null) value = "";

            user.Predicates.addSetting(key, value);

        }

        public string Reply(long chatId, string userNameFromTelegram, string text)
        {
            var user = GetOrCreateUser(chatId, userNameFromTelegram);

            if (text == null) text = "";
            string originalText = text;
            text = NormalizeText(text);

            EnsureUserNameFromTelegram(user, userNameFromTelegram);
            var awaiting = user.Predicates.grabSetting("awaiting_name");
            if (string.Equals(awaiting, "true", StringComparison.OrdinalIgnoreCase))
            {
                if (LooksLikeSingleName(originalText))
                {
                    text = "МЕНЯ ЗОВУТ " + originalText;
                    user.Predicates.addSetting("awaiting_name", "false"); 
                }
            }
            var req = new Request(text, user, _bot);
            var res = _bot.Chat(req);

            var output = (res != null && res.Output != null) ? res.Output.Trim() : "";
            return string.IsNullOrWhiteSpace(output) ? "Я тебя услышал" : output;
        }

        public string Talk(long chatId, string userNameFromTelegram, string text)
        {
            return Reply(chatId, userNameFromTelegram, text);
        }

        private void EnsureUserNameFromTelegram(User user, string userNameFromTelegram)
        {
            if (!string.IsNullOrWhiteSpace(userNameFromTelegram))
            {
                var currentName = user.Predicates.grabSetting("user-name");
                if (string.IsNullOrWhiteSpace(currentName) ||
                    (currentName == currentName.ToUpper() && currentName.Length > 0))
                {
                    user.Predicates.addSetting("user-name", userNameFromTelegram);
                }
            }
        }

        private static string NormalizeText(string s)
        {
            if (s == null) return "";
            s = s.Trim();
            s = s.Replace('Ё', 'Е').Replace('ё', 'е');

            var sb = new StringBuilder(s.Length);
            bool prevSpace = false;
            foreach (char ch in s)
            {
                char c = ch;

                if (char.IsWhiteSpace(c))
                {
                    if (!prevSpace)
                    {
                        sb.Append(' ');
                        prevSpace = true;
                    }
                    continue;
                }

                prevSpace = false;
                sb.Append(c);
            }

            return sb.ToString();
        }

        private static bool LooksLikeSingleName(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return false;

            s = s.Trim();
            if (s.IndexOf(' ') >= 0) return false;
            if (s.Length < 2 || s.Length > 25) return false;

            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsLetter(c) || c == '-' || c == '_' || c == '\'')
                    continue;

                return false;
            }
            return true;
        }
    }
}