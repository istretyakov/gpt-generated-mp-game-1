using System;
using Game.Net;
using Game.Protocol;
using Game.Sim;
using Game.Sim.Data;
using NUnit.Framework;

namespace Game.Net.Tests
{
    public sealed class RemoteMotionTests
    {
        [TestCase(60)]
        [TestCase(120)]
        [TestCase(144)]
        [TestCase(240)]
        public void RenderClockAdvancesBetweenPacketsWithoutArrivalJumps(int fps)
        {
            var clock = new NetworkClock(new ClientNetConfig(60, 8, 6, false, false, false));
            clock.Init(100, 0);
            clock.OnSnapshot(100, 2, 0, false);
            clock.AdvanceRender(0);
            double previous = clock.RenderTick + clock.RenderFraction;
            double nextArrival = 1.0 / 30;
            uint tick = 100;
            for (int frame = 1; frame <= fps * 3; frame++)
            {
                double now = frame / (double)fps;
                if (now >= nextArrival)
                {
                    tick += 2;
                    clock.OnSnapshot(tick, 2, now, false);
                    double unchanged = clock.RenderTick + clock.RenderFraction;
                    Assert.AreEqual(previous, unchanged, "packet arrival must not move presentation");
                    nextArrival += 1.0 / 30;
                }
                clock.AdvanceRender(now);
                double current = clock.RenderTick + clock.RenderFraction;
                Assert.That(current - previous, Is.InRange(0.94 * 60 / fps, 1.06 * 60 / fps));
                previous = current;
            }
        }

        [Test]
        public void ClockWrapAndLongOutageKeepFractionAndFreezeAtExtrapolationLimit()
        {
            var clock = new NetworkClock(new ClientNetConfig(60, 8, 4, false, false, false));
            uint start = uint.MaxValue - 2;
            clock.Init(start, 0);
            clock.OnSnapshot(start, 2, 0, false);
            clock.AdvanceRender(0);
            for (int i = 1; i <= 12; i++) clock.AdvanceRender(i / 120.0);
            Assert.AreEqual(uint.MaxValue, clock.RenderTick);
            Assert.That(clock.RenderFraction, Is.EqualTo(0).Within(0.0001));
            clock.OnSnapshot(3, 2, 0.1, false);
            clock.AdvanceRender(0.1);
            for (int i = 13; i <= 260; i++) clock.AdvanceRender(i / 120.0);
            Assert.AreEqual(9u, clock.RenderTick);
            uint frozen = clock.RenderTick;
            clock.AdvanceRender(3);
            Assert.AreEqual(frozen, clock.RenderTick);
        }

        [Test]
        public void FractionAtSnapshotBoundaryUsesFollowingSegment()
        {
            var interp = new EntityInterpolator();
            interp.Push(10, new SnapshotEntity { EntityId = 1, PosX = 0, VelX = 60 });
            interp.Push(12, new SnapshotEntity { EntityId = 1, PosX = 2, VelX = 60 });
            interp.Push(14, new SnapshotEntity { EntityId = 1, PosX = 4, VelX = 60 });
            Assert.IsTrue(interp.TrySample(1, 12, 0.5f, out var view));
            Assert.That(view.X, Is.EqualTo(2.5f).Within(0.0001));
        }

        [TestCase(60, 30)]
        [TestCase(120, 60)]
        [TestCase(60, 60)]
        public void ExtrapolationSlowsWithoutReversingAndHoldsEndpoint(int tickHz, int snapshotHz)
        {
            var cfg = new ClientNetConfig(tickHz, 8, 4, false, false, false, snapshotHz);
            var interp = new EntityInterpolator(cfg);
            interp.Push(98, new SnapshotEntity { EntityId = 1, PosX = 9, VelX = 10 });
            interp.Push(100, new SnapshotEntity { EntityId = 1, PosX = 10, VelX = 10 });
            float previous = 10;
            for (int i = 0; i <= tickHz; i++)
            {
                Assert.IsTrue(interp.TrySample(1, (uint)(100 + i / 4), i % 4 / 4f, out var view));
                Assert.GreaterOrEqual(view.X, previous);
                Assert.That(view.VelX, Is.InRange(0f, 10f));
                previous = view.X;
            }
            float expected = 10 + 10 * (float)Math.Min(0.1, 3.0 / snapshotHz) / 2;
            Assert.That(previous, Is.EqualTo(expected).Within(0.0001));
            interp.TrySample(1, 300, 0, out var frozen);
            Assert.That(frozen.X, Is.EqualTo(expected).Within(0.0001));
            Assert.AreEqual(0, frozen.VelX);
        }

        [TestCase(60, false)]
        [TestCase(120, false)]
        [TestCase(144, false)]
        [TestCase(240, false)]
        [TestCase(120, true)]
        public void TwoClientsRenderRemoteMovementEveryFrame(int fps, bool emulate)
        {
            var cfg = SimConfigLoader.CreateDefault();
            var time = new ManualTimeSource();
            var host = new SimulationHost(new Simulation(cfg, CollisionWorld.FlatGround()), time, new DiagnosticsState(), cfg);
            var clients = new ClientSession[2];
            for (ushort slot = 0; slot < 2; slot++)
            {
                LoopbackTransport.CreatePair(out var a, out var b);
                ITransport pipe = emulate
                    ? new SimulatedNetworkTransport(a, time, new NetworkEmulationParams { DelayMs = 75, JitterMs = 30, Loss = 0.03f }, slot + 10)
                    : a;
                var spawn = new SimVec3(slot * 3, 0.9f, 0);
                host.AttachClient(b, slot, spawn, 1);
                clients[slot] = new ClientSession(pipe, time, new Simulation(cfg, CollisionWorld.FlatGround()), slot,
                    new DiagnosticsState(), cfg, ClientNetConfig.Multiplayer(cfg));
                clients[slot].Start(0, spawn, 1);
            }
            clients[1].BuildInput = t => new InputCommand(unchecked((int)t), 0, 127, 0, 32767, ButtonFlags.None);
            float previous = 0;
            int movingFrames = 0;
            for (int frame = 0; frame < fps * 6; frame++)
            {
                time.Seconds = (frame + 1.0) / fps;
                clients[0].Update();
                clients[1].Update();
                host.Update();
                if (frame < fps * 3) continue;
                var view = Remote(clients[0], 1);
                if (frame > fps * 3)
                {
                    float distance = view.Z - previous;
                    Assert.GreaterOrEqual(distance, -0.02f, "remote movement reversed");
                    Assert.Less(distance, 0.3f, "remote movement jumped");
                    if (distance > 0.0001f) movingFrames++;
                }
                previous = view.Z;
            }
            Assert.Greater(movingFrames, fps * 3 * (emulate ? 0.85 : 0.98), "repeated frames indicate packet-driven rendering");
        }

        static NetViewEntity Remote(ClientSession client, ushort slot)
        {
            for (int i = 0; i < client.Views.Count; i++)
                if (client.Views.Entities[i].Slot == slot) return client.Views.Entities[i];
            Assert.Fail("Remote entity is missing");
            return default;
        }
    }
}
