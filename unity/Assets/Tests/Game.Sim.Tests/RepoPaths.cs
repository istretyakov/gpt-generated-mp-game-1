using System;
using System.Globalization;
using System.IO;
using NUnit.Framework;

namespace Game.Sim.Tests
{
    internal static class RepoPaths
    {
        public static string FindRoot()
        {
            var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (dir != null)
            {
                var spec = Path.Combine(dir.FullName, "sim-spec");
                if (Directory.Exists(spec))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
            dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                var spec = Path.Combine(dir.FullName, "sim-spec");
                if (Directory.Exists(spec))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("sim-spec not found");
        }

        public static string Vectors => Path.Combine(FindRoot(), "sim-spec", "vectors");

        public static string ConfigDir => Path.Combine(FindRoot(), "sim-spec", "config");
    }

    internal static class MiniJson
    {
        public static uint ReadUInt(string json, string key, uint fallback)
        {
            var s = ReadNumberToken(json, key);
            return s != null && uint.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)
                ? v
                : fallback;
        }

        public static int ReadInt(string json, string key, int fallback)
        {
            var s = ReadNumberToken(json, key);
            return s != null && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)
                ? v
                : fallback;
        }

        public static float ReadFloat(string json, string key, float fallback)
        {
            var s = ReadNumberToken(json, key);
            return s != null && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
                ? v
                : fallback;
        }

        public static string ReadString(string json, string key, string fallback)
        {
            var needle = "\"" + key + "\"";
            var i = json.IndexOf(needle, StringComparison.Ordinal);
            if (i < 0)
            {
                return fallback;
            }
            i = json.IndexOf(':', i);
            if (i < 0)
            {
                return fallback;
            }
            i++;
            while (i < json.Length && char.IsWhiteSpace(json[i]))
            {
                i++;
            }
            if (i < json.Length && json[i] == '"')
            {
                i++;
                var start = i;
                while (i < json.Length && json[i] != '"')
                {
                    i++;
                }
                return json.Substring(start, i - start);
            }
            return fallback;
        }

        static string ReadNumberToken(string json, string key)
        {
            var needle = "\"" + key + "\"";
            var i = json.IndexOf(needle, StringComparison.Ordinal);
            if (i < 0)
            {
                return null;
            }
            i = json.IndexOf(':', i);
            if (i < 0)
            {
                return null;
            }
            i++;
            while (i < json.Length && char.IsWhiteSpace(json[i]))
            {
                i++;
            }
            var start = i;
            while (i < json.Length && (char.IsDigit(json[i]) || json[i] == '-' || json[i] == '.' || json[i] == 'e' || json[i] == 'E' || json[i] == '+'))
            {
                i++;
            }
            return json.Substring(start, i - start);
        }
    }
}
