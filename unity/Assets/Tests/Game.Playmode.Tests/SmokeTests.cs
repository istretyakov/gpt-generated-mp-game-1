using Game.Net;
using Game.Sim;
using Game.Sim.Data;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Game.Playmode.Tests
{
    public sealed class SmokeTests
    {
        [Test]
        public void HostAdvancesTicks()
        {
            var diag = new DiagnosticsState();
            var time = new ManualTimeSource();
            var host = new SimulationHost(new NullSimulation(), time, diag, 60);
            host.StepForDuration(1.0);
            Assert.GreaterOrEqual(diag.ServerTick, 8u);
        }

        [Test]
        public void Mcp041_SinglePlayerLoopbackFiveSimSeconds()
        {
            LogAssert.NoUnexpectedReceived();
            var cfg = SimConfigLoader.CreateDefault();
            var diag = new DiagnosticsState();
            var time = new ManualTimeSource();
            LoopbackTransport.CreatePair(out var a, out var b);
            var spawn = new SimVec3(0f, 0.9f, 0f);
            var host = new SimulationHost(new Simulation(cfg, CollisionWorld.FlatGround()), time, diag, cfg);
            host.AttachClient(b, 0, spawn, 1);
            var client = new ClientSession(a, time, new Simulation(cfg, CollisionWorld.FlatGround()), 0, diag, cfg, ClientNetConfig.Loopback(cfg));
            client.Start(0, spawn, 1);
            double end = time.Seconds + 5.0;
            while (time.Seconds < end)
            {
                time.Seconds += 1.0 / 120.0;
                client.Update();
                host.Update();
            }
            Assert.Greater(diag.ServerTick, 0u);
            Assert.Greater(client.Clock.LocalTick, 0u);
            Assert.AreEqual(0, client.Clock.InterpDelayTicks);
            Assert.IsTrue(client.Predicted.Passthrough);
        }
    }
}
