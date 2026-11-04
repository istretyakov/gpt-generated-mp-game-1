using Game.Protocol;
using Game.Sim;
using Game.Sim.Data;
using NUnit.Framework;

namespace Game.Net.Tests
{
    public sealed class AppearanceTests
    {
        static ClientSession Client(ITransport transport, ManualTimeSource time, ushort slot)
        {
            var cfg = SimConfigLoader.CreateDefault();
            var client = new ClientSession(transport, time, new Simulation(cfg, CollisionWorld.FlatGround()),
                slot, new DiagnosticsState(), cfg, ClientNetConfig.Loopback(cfg));
            client.Start(0, new SimVec3(0, 0.9f, 0), 1);
            return client;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DifferentSkinsReachExistingAndLateClients(bool emulateNetwork)
        {
            var time = new ManualTimeSource();
            var cfg = SimConfigLoader.CreateDefault();
            var host = new SimulationHost(new Simulation(cfg, CollisionWorld.FlatGround()), time, new DiagnosticsState(), cfg);
            var clients = new ClientSession[3];
            var key = Envelope.SessionKey(10, 20);
            for (ushort slot = 0; slot < clients.Length; slot++)
            {
                LoopbackTransport.CreatePair(out var a, out var b);
                ITransport clientPipe = a;
                ITransport hostPipe = b;
                if (emulateNetwork)
                {
                    var profile = new NetworkEmulationParams { DelayMs = 75f, JitterMs = 30f, Loss = 0.03f };
                    clientPipe = new SimulatedNetworkTransport(a, time, profile, slot + 1);
                    hostPipe = new SimulatedNetworkTransport(b, time, profile, slot + 11);
                }
                clientPipe = new FramedTransport(clientPipe, (ulong)(slot + 1), key);
                hostPipe = new FramedTransport(hostPipe, (ulong)(slot + 1), key);
                clients[slot] = Client(clientPipe, time, slot);
                host.AttachClient(hostPipe, slot, new SimVec3(slot * 3, 0.9f, 0), 1, "player", (byte)slot);
                for (int frame = 0; frame < 600; frame++)
                {
                    time.Seconds += 1.0 / 120.0;
                    for (int i = 0; i <= slot; i++) clients[i].Update();
                    host.Update();
                }
            }
            foreach (var client in clients)
                for (int slot = 0; slot < clients.Length; slot++)
                    Assert.AreEqual((byte)slot, client.SkinForSlot(slot));
        }

        [Test]
        public void InvalidUnreliableAndLeftAppearanceCannotLeakIntoReusedSlot()
        {
            LoopbackTransport.CreatePair(out var a, out var b);
            var client = Client(a, new ManualTimeSource(), 0);
            b.Send(1, AppearanceCodec.Encode(1, (byte)SkinId.Katara));
            client.Update();
            Assert.AreEqual((byte)SkinId.Katara, client.SkinForSlot(1));
            b.Send(0, AppearanceCodec.Encode(1, (byte)SkinId.Sokka));
            b.Send(1, AppearanceCodec.Encode(1, 255));
            b.Send(1, AppearanceCodec.Encode(65535, 2));
            b.Send(1, new byte[] { MessageId.PlayerAppearance, 1 });
            client.Update();
            Assert.AreEqual((byte)SkinId.Katara, client.SkinForSlot(1));
            b.Send(1, ChatCodec.EncodePlayerLeft(1, 0));
            client.Update();
            Assert.AreEqual((byte)SkinId.Aang, client.SkinForSlot(1));
            b.Send(1, AppearanceCodec.Encode(1, (byte)SkinId.Sokka));
            client.Update();
            Assert.AreEqual((byte)SkinId.Sokka, client.SkinForSlot(1));
        }
    }
}
