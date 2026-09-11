using System;
using System.Text;

namespace Game.Protocol
{
    public sealed class BitWriter
    {
        byte[] _buf;
        int _bit;

        public BitWriter(int capacity)
        {
            _buf = new byte[capacity];
            _bit = 0;
        }

        public BitWriter(byte[] buffer)
        {
            _buf = buffer ?? Array.Empty<byte>();
            _bit = 0;
        }

        public int BitPosition => _bit;
        public int ByteCount => (_bit + 7) / 8;

        public ReadOnlySpan<byte> WrittenSpan()
        {
            int n = ByteCount;
            if (_buf == null || n <= 0)
            {
                return ReadOnlySpan<byte>.Empty;
            }
            return _buf.AsSpan(0, n);
        }

        public void Reset()
        {
            if (_buf != null)
            {
                Array.Clear(_buf, 0, _buf.Length);
            }
            _bit = 0;
        }

        public void Reset(byte[] buffer)
        {
            _buf = buffer ?? Array.Empty<byte>();
            Array.Clear(_buf, 0, _buf.Length);
            _bit = 0;
        }

        public void WriteBits(ulong v, int bits)
        {
            Ensure((_bit + bits + 7) / 8);
            for (int i = 0; i < bits; i++)
            {
                int byteIndex = _bit / 8;
                if (((v >> i) & 1UL) != 0)
                {
                    _buf[byteIndex] |= (byte)(1 << (_bit % 8));
                }
                _bit++;
            }
        }

        public void AlignByte()
        {
            int rem = _bit % 8;
            if (rem != 0)
            {
                WriteBits(0, 8 - rem);
            }
        }

        public void WriteString(string s, int max)
        {
            byte[] bytes = Utf8Bytes.Encode(s, max);
            AlignByte();
            WriteBits((ulong)bytes.Length, 16);
            for (int i = 0; i < bytes.Length; i++)
            {
                WriteBits(bytes[i], 8);
            }
        }

        public byte[] ToArray()
        {
            int n = (_bit + 7) / 8;
            var dst = new byte[n];
            if (_buf != null && n > 0)
            {
                Buffer.BlockCopy(_buf, 0, dst, 0, n);
            }
            return dst;
        }

        void Ensure(int bytes)
        {
            if (_buf == null)
            {
                _buf = new byte[Math.Max(16, bytes)];
                return;
            }
            if (bytes <= _buf.Length)
            {
                return;
            }
            Array.Resize(ref _buf, Math.Max(_buf.Length * 2, bytes));
        }
    }

    public struct BitReader
    {
        readonly byte[] _buf;
        readonly int _len;
        int _bit;

        public BitReader(byte[] buf)
        {
            _buf = buf ?? Array.Empty<byte>();
            _len = _buf.Length;
            _bit = 0;
        }

        public BitReader(byte[] buf, int length)
        {
            _buf = buf ?? Array.Empty<byte>();
            _len = length < 0 ? 0 : Math.Min(length, _buf.Length);
            _bit = 0;
        }

        public bool TryReadBits(int bits, out ulong v)
        {
            v = 0;
            for (int i = 0; i < bits; i++)
            {
                int byteIndex = _bit / 8;
                if (byteIndex >= _len)
                {
                    return false;
                }
                if (((_buf[byteIndex] >> (_bit % 8)) & 1) != 0)
                {
                    v |= 1UL << i;
                }
                _bit++;
            }
            return true;
        }

        public void AlignByte()
        {
            int rem = _bit % 8;
            if (rem != 0)
            {
                _bit += 8 - rem;
            }
        }

        public bool TryReadString(int max, out string s)
        {
            s = null;
            AlignByte();
            if (!TryReadBits(16, out var n) || (int)n > max)
            {
                return false;
            }
            var tmp = new byte[(int)n];
            for (int i = 0; i < (int)n; i++)
            {
                if (!TryReadBits(8, out var ch))
                {
                    return false;
                }
                tmp[i] = (byte)ch;
            }
            return Utf8Bytes.TryDecode(tmp, out s);
        }
    }

    public static class Utf8Bytes
    {
        static readonly UTF8Encoding Strict = new UTF8Encoding(false, true);
        static readonly UTF8Encoding Relaxed = new UTF8Encoding(false, false);

        public static byte[] Encode(string s, int maxBytes)
        {
            if (s == null)
            {
                s = string.Empty;
            }
            s = Truncate(s, maxBytes);
            return Relaxed.GetBytes(s);
        }

        public static string Truncate(string s, int maxBytes)
        {
            if (s == null || maxBytes <= 0)
            {
                return string.Empty;
            }
            if (Relaxed.GetByteCount(s) <= maxBytes)
            {
                return s;
            }
            int chars = s.Length;
            while (chars > 0)
            {
                if (chars < s.Length && char.IsHighSurrogate(s[chars - 1]))
                {
                    chars--;
                }
                if (Relaxed.GetByteCount(s.Substring(0, chars)) <= maxBytes)
                {
                    return s.Substring(0, chars);
                }
                chars--;
            }
            return string.Empty;
        }

        public static bool TryDecode(byte[] bytes, out string s)
        {
            s = null;
            if (bytes == null)
            {
                return false;
            }
            try
            {
                s = Strict.GetString(bytes);
                return true;
            }
            catch (DecoderFallbackException)
            {
                return false;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }
    }
}
