using System;
using System.Security.Cryptography;

namespace Game.Protocol
{
    public static class Envelope
    {
        public const byte HandshakeMagic0 = (byte)'G';
        public const byte HandshakeMagic1 = (byte)'M';
        public const int ChannelUnreliable = 0;
        public const int ChannelReliable = 1;
        public const int MacSize = 8;
        public const int HeaderSize = 8 + 2 + 2 + 4 + 1;

        public static byte[] EncodeHandshake(byte msgId, ReadOnlySpan<byte> payload)
        {
            var dst = new byte[3 + payload.Length];
            dst[0] = HandshakeMagic0;
            dst[1] = HandshakeMagic1;
            dst[2] = msgId;
            payload.CopyTo(dst.AsSpan(3));
            return dst;
        }

        public static bool IsHandshake(ReadOnlySpan<byte> p)
        {
            return p.Length >= 3 && p[0] == HandshakeMagic0 && p[1] == HandshakeMagic1;
        }

        public static bool TryDecodeHandshake(ReadOnlySpan<byte> p, out byte msgId, out byte[] payload)
        {
            msgId = 0;
            payload = null;
            if (!IsHandshake(p))
            {
                return false;
            }
            msgId = p[2];
            payload = p.Slice(3).ToArray();
            return true;
        }

        public static byte[] EncodePacket(ulong sessionId, ushort sequence, ushort ack, uint ackBits,
            int channel, ReadOnlySpan<byte> payload, byte[] key)
        {
            int need = HeaderSize + 1 + 2 + payload.Length + MacSize;
            var dst = new byte[need];
            int off = 0;
            WriteU64(dst, ref off, sessionId);
            WriteU16(dst, ref off, sequence);
            WriteU16(dst, ref off, ack);
            WriteU32(dst, ref off, ackBits);
            dst[off++] = 1;
            dst[off++] = (byte)channel;
            WriteU16(dst, ref off, (ushort)payload.Length);
            payload.CopyTo(dst.AsSpan(off));
            off += payload.Length;
            var mac = TruncatedMac(key, dst.AsSpan(0, off));
            mac.CopyTo(dst.AsSpan(off));
            return dst;
        }

        public static bool TryDecodePacket(ReadOnlySpan<byte> src, byte[] key, out ulong sessionId,
            out ushort sequence, out ushort ack, out uint ackBits, out int channel, out byte[] payload)
        {
            sessionId = 0;
            sequence = 0;
            ack = 0;
            ackBits = 0;
            channel = 0;
            payload = null;
            if (src.Length < HeaderSize + MacSize)
            {
                return false;
            }
            var body = src.Slice(0, src.Length - MacSize);
            var mac = src.Slice(src.Length - MacSize);
            if (key != null && !MacEquals(mac, TruncatedMac(key, body)))
            {
                return false;
            }
            int off = 0;
            sessionId = ReadU64(body, ref off);
            sequence = ReadU16(body, ref off);
            ack = ReadU16(body, ref off);
            ackBits = ReadU32(body, ref off);
            int count = body[off++];
            if (count < 1 || off + 3 > body.Length)
            {
                return false;
            }
            channel = body[off++];
            int len = ReadU16(body, ref off);
            if (off + len > body.Length)
            {
                return false;
            }
            payload = body.Slice(off, len).ToArray();
            return true;
        }

        public static ulong PasswordMac(string password, ulong challenge)
        {
            if (string.IsNullOrEmpty(password))
            {
                return 0;
            }
            var buf = new byte[8];
            int o = 0;
            WriteU64(buf, ref o, challenge);
            using var h = new HMACSHA256(System.Text.Encoding.UTF8.GetBytes(password));
            var sum = h.ComputeHash(buf);
            int r = 0;
            return ReadU64(sum, ref r);
        }

        public static byte[] SessionKey(ulong k0, ulong k1)
        {
            var key = new byte[16];
            int o = 0;
            WriteU64(key, ref o, k0);
            WriteU64(key, ref o, k1);
            return key;
        }

        public static byte[] TruncatedMac(byte[] key, ReadOnlySpan<byte> data)
        {
            using var h = new HMACSHA256(key ?? Array.Empty<byte>());
            var sum = h.ComputeHash(data.ToArray());
            var mac = new byte[MacSize];
            Buffer.BlockCopy(sum, 0, mac, 0, MacSize);
            return mac;
        }

        public static bool SeqGreater(ushort a, ushort b)
        {
            return (short)(a - b) > 0;
        }

        static bool MacEquals(ReadOnlySpan<byte> a, byte[] b)
        {
            if (a.Length != b.Length)
            {
                return false;
            }
            int d = 0;
            for (int i = 0; i < a.Length; i++)
            {
                d |= a[i] ^ b[i];
            }
            return d == 0;
        }

        static void WriteU16(byte[] d, ref int o, ushort v)
        {
            d[o++] = (byte)v;
            d[o++] = (byte)(v >> 8);
        }

        static void WriteU32(byte[] d, ref int o, uint v)
        {
            d[o++] = (byte)v;
            d[o++] = (byte)(v >> 8);
            d[o++] = (byte)(v >> 16);
            d[o++] = (byte)(v >> 24);
        }

        static void WriteU64(byte[] d, ref int o, ulong v)
        {
            WriteU32(d, ref o, (uint)v);
            WriteU32(d, ref o, (uint)(v >> 32));
        }

        static ushort ReadU16(ReadOnlySpan<byte> d, ref int o)
        {
            ushort v = (ushort)(d[o] | (d[o + 1] << 8));
            o += 2;
            return v;
        }

        static uint ReadU32(ReadOnlySpan<byte> d, ref int o)
        {
            uint v = (uint)(d[o] | (d[o + 1] << 8) | (d[o + 2] << 16) | (d[o + 3] << 24));
            o += 4;
            return v;
        }

        static ulong ReadU64(ReadOnlySpan<byte> d, ref int o)
        {
            ulong lo = ReadU32(d, ref o);
            ulong hi = ReadU32(d, ref o);
            return lo | (hi << 32);
        }
    }
}
