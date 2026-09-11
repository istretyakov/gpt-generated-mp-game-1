using Game.Net;
using NUnit.Framework;

namespace Game.Net.Tests
{
    public sealed class TransportTests
    {
        [Test]
        public void LoopbackDelivers()
        {
            LoopbackTransport.CreatePair(out var a, out var b);
            a.Send(0, new byte[] { 1, 2, 3 });
            Assert.IsTrue(b.TryReceive(out var ch, out var payload));
            Assert.AreEqual(0, ch);
            Assert.AreEqual(3, payload.Length);
            Assert.AreEqual(1, payload[0]);
        }

        [Test]
        public void SimulatedNetworkDropsAllWhenLossOne()
        {
            LoopbackTransport.CreatePair(out var a, out var b);
            var time = new ManualTimeSource();
            var sim = new SimulatedNetworkTransport(a, time, new NetworkEmulationParams { Loss = 1f });
            sim.Send(0, new byte[] { 9 });
            time.Seconds = 1;
            Assert.IsFalse(b.TryReceive(out _, out _));
        }

        [Test]
        public void ReliableDeliversOnceInOrder()
        {
            var send = new ReliableSender();
            var recv = new ReliableReceiver();
            var delivered = new System.Collections.Generic.List<byte[]>();
            for (int i = 0; i < 8; i++)
            {
                Assert.IsTrue(send.Enqueue(new byte[] { (byte)i }));
            }
            var pending = new System.Collections.Generic.List<byte[]>();
            send.CollectPending(pending);
            for (int i = 1; i < pending.Count; i += 2)
            {
                recv.Push(pending[i], delivered);
            }
            for (int i = 0; i < pending.Count; i++)
            {
                recv.Push(pending[i], delivered);
            }
            Assert.AreEqual(8, delivered.Count);
            for (int i = 0; i < 8; i++)
            {
                Assert.AreEqual((byte)i, delivered[i][0]);
            }
        }

        [Test]
        public void SimulatedNetworkDeliversAfterDelay()
        {
            LoopbackTransport.CreatePair(out var a, out var b);
            var time = new ManualTimeSource();
            var sim = new SimulatedNetworkTransport(a, time, new NetworkEmulationParams { DelayMs = 50 });
            sim.Send(0, new byte[] { 7 });
            Assert.IsFalse(b.TryReceive(out _, out _));
            time.Seconds = 0.05;
            sim.TryReceive(out _, out _);
            Assert.IsTrue(b.TryReceive(out var ch, out var p));
            Assert.AreEqual(0, ch);
            Assert.AreEqual(7, p[0]);
        }
    }
}
