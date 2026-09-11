using Game.Net;
using Game.Protocol;
using NUnit.Framework;

namespace Game.Net.Tests
{
    public sealed class ChatTests
    {
        [Test]
        public void SanitizeStripsBidiAndControls()
        {
            var s = ChatSanitize.Sanitize("hello\n" + (char)0x202E + "world\u200B", 120, 200);
            Assert.AreEqual("helloworld", s);
            Assert.AreEqual("<color=red>x</color>", ChatSanitize.Sanitize("<color=red>x</color>", 120, 200));
        }

        [Test]
        public void RateLimitBurst()
        {
            var h = new ChatHost(new ChatHostConfig());
            h.Join(0, "a");
            h.SetReady(0, true);
            h.Join(1, "b");
            h.SetReady(1, true);
            int accepted = 0;
            for (int i = 0; i < 20; i++)
            {
                ulong before = h.Stats.MessagesAll;
                var msg = new ChatSend
                {
                    Scope = (byte)ChatScope.All,
                    TargetClientId = ProtocolIds.NoneClientId,
                    Text = "m" + (char)('a' + i % 26) + (i / 10)
                };
                h.HandleSend(0, msg, 10);
                if (h.Stats.MessagesAll > before)
                {
                    accepted++;
                }
            }
            Assert.AreEqual(3, accepted);
            Assert.Greater(h.Stats.RejectedRate, 0UL);
        }

        [Test]
        public void CommandsStayLocal()
        {
            LoopbackTransport.CreatePair(out var a, out var b);
            var time = new ManualTimeSource();
            var chat = new ChatClient(a, time);
            chat.RegisterSelf(0, "me");
            Assert.IsTrue(chat.TrySubmit("/help", out _));
            Assert.IsFalse(b.TryReceive(out _, out _));
            Assert.IsTrue(chat.TrySubmit("/nope", out _));
            Assert.IsFalse(b.TryReceive(out _, out _));
        }

        [Test]
        public void HistoryIsRingBuffer()
        {
            var chat = new ChatClient(null, new ManualTimeSource(), 8);
            chat.RegisterSelf(0, "me");
            for (int i = 0; i < 20; i++)
            {
                chat.HandlePayload(ChatCodec.EncodeMessage(1, ChatScope.All, (uint)i, "n" + i));
            }
            Assert.AreEqual(8, chat.Count);
        }

        [Test]
        public void UnknownNickFallback()
        {
            var chat = new ChatClient(null, new ManualTimeSource());
            chat.HandlePayload(ChatCodec.EncodeMessage(7, ChatScope.All, 1, "hi"));
            Assert.AreEqual("[ALL] Player #7: hi", chat.LineAt(0).Display);
        }

        [Test]
        public void ReliableChatOrderWithLoss()
        {
            var send = new ReliableSender();
            var recv = new ReliableReceiver();
            var delivered = new System.Collections.Generic.List<byte[]>();
            for (int i = 0; i < 100; i++)
            {
                Assert.IsTrue(send.Enqueue(ChatCodec.EncodeMessage(0, ChatScope.All, (uint)i, "x" + i)));
            }
            var pending = new System.Collections.Generic.List<byte[]>();
            send.CollectPending(pending);
            for (int i = 0; i < pending.Count; i++)
            {
                if (i % 3 == 0)
                {
                    continue;
                }
                recv.Push(pending[i], delivered);
            }
            send.CollectPending(pending);
            for (int i = 0; i < pending.Count; i++)
            {
                recv.Push(pending[i], delivered);
            }
            Assert.AreEqual(100, delivered.Count);
            var chat = new ChatClient(null, new ManualTimeSource(), 128);
            for (int i = 0; i < delivered.Count; i++)
            {
                chat.HandlePayload(delivered[i]);
            }
            Assert.AreEqual(100, chat.Count);
            Assert.AreEqual("x0", chat.LineAt(0).Text);
            Assert.AreEqual("x99", chat.LineAt(99).Text);
        }

        [Test]
        public void HostAndClientLoopbackChat()
        {
            LoopbackTransport.CreatePair(out var a, out var b);
            var time = new ManualTimeSource();
            var hostChat = new ChatHost(new ChatHostConfig());
            hostChat.Join(0, "me");
            hostChat.BroadcastPlayerList(0);
            var client = new ChatClient(a, time);
            client.RegisterSelf(0, "me");
            foreach (var m in hostChat.Flush(0, 512))
            {
                client.HandlePayload(m);
            }
            Assert.IsTrue(client.TrySubmit("hello", out _));
            Assert.IsTrue(b.TryReceive(out var ch, out var send));
            Assert.AreEqual(1, ch);
            var r = new BitReader(send.ToArray());
            r.TryReadBits(8, out var mid);
            Assert.AreEqual(MessageId.ChatSend, (byte)mid);
            ChatSend.TryDecode(ref r, out var msg);
            hostChat.HandleSend(0, msg, 1);
            var outMsgs = hostChat.Flush(0, 512);
            Assert.AreEqual(1, outMsgs.Count);
            client.HandlePayload(outMsgs[0]);
            Assert.IsTrue(client.LineAt(client.Count - 1).Display.Contains("hello"));
        }
    }
}
