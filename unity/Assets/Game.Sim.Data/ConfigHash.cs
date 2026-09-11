using System;
using System.Collections.Generic;
using System.Text;

namespace Game.Sim.Data
{
    public static class ConfigHash
    {
        public const ulong FnvOffset = 14695981039346656037UL;
        public const ulong FnvPrime = 1099511628211UL;

        public static ulong Fnv1A64(ReadOnlySpan<byte> data)
        {
            ulong h = FnvOffset;
            for (int i = 0; i < data.Length; i++)
            {
                h ^= data[i];
                h *= FnvPrime;
            }
            return h;
        }

        public static ulong HashNamedBlobs(IReadOnlyList<(string name, byte[] normalizedJson)> files)
        {
            ulong h = FnvOffset;
            for (int i = 0; i < files.Count; i++)
            {
                var nameBytes = Encoding.UTF8.GetBytes(files[i].name);
                h = Mix(h, nameBytes);
                h = Mix(h, files[i].normalizedJson);
            }
            return h;
        }

        public static ulong MapHash(string mapName)
        {
            var bytes = Encoding.UTF8.GetBytes("map:" + mapName);
            return Fnv1A64(bytes);
        }

        static ulong Mix(ulong h, ReadOnlySpan<byte> data)
        {
            for (int i = 0; i < data.Length; i++)
            {
                h ^= data[i];
                h *= FnvPrime;
            }
            return h;
        }
    }
}
