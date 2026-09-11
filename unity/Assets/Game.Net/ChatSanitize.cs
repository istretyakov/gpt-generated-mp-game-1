using System.Text;

namespace Game.Net
{
    public static class ChatSanitize
    {
        public static string Sanitize(string s, int maxRunes, int maxBytes)
        {
            if (string.IsNullOrEmpty(s))
            {
                return "";
            }
            var sb = new StringBuilder(s.Length);
            bool prevSpace = false;
            for (int i = 0; i < s.Length; i++)
            {
                int len = 1;
                int cp = s[i];
                if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                {
                    cp = char.ConvertToUtf32(s, i);
                    len = 2;
                }
                if (ShouldStrip(cp))
                {
                    i += len - 1;
                    continue;
                }
                if (cp == ' ')
                {
                    if (prevSpace)
                    {
                        i += len - 1;
                        continue;
                    }
                    prevSpace = true;
                    sb.Append(' ');
                    i += len - 1;
                    continue;
                }
                prevSpace = false;
                sb.Append(s, i, len);
                i += len - 1;
            }
            var outStr = sb.ToString().Trim();
            outStr = TruncateRunes(outStr, maxRunes);
            return Game.Protocol.Utf8Bytes.Truncate(outStr, maxBytes);
        }

        public static string SanitizeNick(string s)
        {
            s = Sanitize(s, 24, 24);
            return s.Length == 0 ? "Player" : s;
        }

        static bool ShouldStrip(int r)
        {
            if (r <= 0x1F || r == 0x7F)
            {
                return true;
            }
            if (r >= 0x80 && r <= 0x9F)
            {
                return true;
            }
            if (r >= 0x200B && r <= 0x200F)
            {
                return true;
            }
            if (r >= 0x202A && r <= 0x202E)
            {
                return true;
            }
            if (r >= 0x2066 && r <= 0x2069)
            {
                return true;
            }
            return r == 0xFEFF;
        }

        static string TruncateRunes(string s, int max)
        {
            if (max <= 0 || string.IsNullOrEmpty(s))
            {
                return "";
            }
            int n = 0;
            int i = 0;
            while (i < s.Length)
            {
                int len = char.IsHighSurrogate(s[i]) && i + 1 < s.Length ? 2 : 1;
                if (n == max)
                {
                    return s.Substring(0, i);
                }
                n++;
                i += len;
            }
            return s;
        }
    }
}
