using System;
using System.IO;
using Game.Protocol;
using NUnit.Framework;

namespace Game.Protocol.Tests
{
    public sealed class ChatCodecTests
    {
        static string Root()
        {
            var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (dir != null)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "sim-spec")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
            dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "sim-spec")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("sim-spec");
        }

        static string HexOf(byte[] b)
        {
            var c = new char[b.Length * 2];
            const string hex = "0123456789abcdef";
            for (int i = 0; i < b.Length; i++)
            {
                c[i * 2] = hex[b[i] >> 4];
                c[i * 2 + 1] = hex[b[i] & 0xF];
            }
            return new string(c);
        }

        static string ReadHex(string file)
        {
            var json = File.ReadAllText(Path.Combine(Root(), "sim-spec", "vectors", "proto", file));
            var key = "\"hex\"";
            var i = json.IndexOf(key, StringComparison.Ordinal);
            i = json.IndexOf('"', i + key.Length);
            var start = i + 1;
            var end = json.IndexOf('"', start);
            return json.Substring(start, end - start);
        }

        [Test]
        public void GoldenChatSendEmpty()
        {
            Assert.AreEqual(ReadHex("chat_send_empty.json"), HexOf(ChatCodec.EncodeSend(ChatScope.All, ProtocolIds.NoneClientId, "")));
        }

        [Test]
        public void GoldenChatSendMaxAscii()
        {
            Assert.AreEqual(ReadHex("chat_send_max_ascii.json"), HexOf(ChatCodec.EncodeSend(ChatScope.All, ProtocolIds.NoneClientId, new string('a', 200))));
        }

        [Test]
        public void GoldenChatSendEmoji()
        {
            Assert.AreEqual(ReadHex("chat_send_emoji.json"), HexOf(ChatCodec.EncodeSend(ChatScope.All, ProtocolIds.NoneClientId, "😀😀")));
        }

        [Test]
        public void GoldenTruncateRune()
        {
            Assert.AreEqual("", Utf8Bytes.Truncate("😀", 3));
            Assert.AreEqual(ReadHex("chat_send_truncate_rune.json"),
                HexOf(ChatCodec.EncodeSend(ChatScope.All, ProtocolIds.NoneClientId, Utf8Bytes.Truncate("ab😀", 4))));
        }

        [Test]
        public void GoldenChatMessage()
        {
            Assert.AreEqual(ReadHex("chat_message.json"), HexOf(ChatCodec.EncodeMessage(1, ChatScope.All, 42, "hi")));
        }

        [Test]
        public void InvalidUtf8Rejected()
        {
            var w = new BitWriter(16);
            w.AlignByte();
            w.WriteBits(1, 16);
            w.WriteBits(0xFF, 8);
            var r = new BitReader(w.ToArray());
            Assert.IsFalse(r.TryReadString(200, out _));
        }

        [Test]
        public void ConnectRequestGolden()
        {
            var msg = new ConnectRequest
            {
                ProtocolVersion = 5,
                ConfigHash = 1,
                MapHash = 2,
                ClientNonce = 9,
                Nickname = "test"
            };
            var w = new BitWriter(64);
            msg.Encode(w);
            Assert.AreEqual(ReadHex("connect_request.json"), HexOf(w.ToArray()));
        }
    }
}
