using System;
using Game.Net;
using Game.Protocol;
using Game.Sim;
using Game.Sim.Data;
using NUnit.Framework;

namespace Game.Net.Tests
{
    public sealed class NetcodeTests
    {
        static SimConfig Cfg()
        {
            return SimConfigLoader.CreateDefault();
        }

        static void Pump(ManualTimeSource time, ClientSession client, SimulationHost server, double seconds, double frame = 1.0 / 120.0)
        {
            double end = time.Seconds + seconds;
            while (time.Seconds < end)
            {
                time.Seconds += frame;
                client.Update();
                server.Update();
            }
        }

        static InputCommand Forward(uint tick)
        {
            return new InputCommand(unchecked((int)tick), 0, 127, 0, 32767, ButtonFlags.None);
        }

        [Test]
        public void Test020_ReconcileBadProfile()
        {
            var cfg = Cfg();
            var time = new ManualTimeSource();
            LoopbackTransport.CreatePair(out var a, out var b);
            var net = new SimulatedNetworkTransport(a, time, NetworkProfiles.Bad, 7);
            var spawn = new SimVec3(0f, 0.9f, 0f);
            var server = new SimulationHost(new Simulation(cfg, CollisionWorld.FlatGround()), time, new DiagnosticsState(), cfg);
            server.AttachClient(b, 0, spawn, 1);
            var diag = new DiagnosticsState();
            var client = new ClientSession(net, time, new Simulation(cfg, CollisionWorld.FlatGround()), 0, diag, cfg, ClientNetConfig.Multiplayer(cfg));
            client.BuildInput = Forward;
            client.Start(0, spawn, 1);
            Pump(time, client, server, 1000.0 / 60.0 + 1.0);
            var cp = client.LocalPlayer.Position;
            var sp = server.Sim.State.Players[0].Position;
            float dx = cp.X - sp.X;
            float dy = cp.Y - sp.Y;
            float dz = cp.Z - sp.Z;
            float err = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
            Assert.LessOrEqual(err, 0.1f, "final pos err " + err);
            Assert.AreEqual(0, client.HardCorrections);
        }

        [Test]
        public void Test021_ZeroAllocHotPath()
        {
            var cfg = Cfg();
            var time = new ManualTimeSource();
            LoopbackTransport.CreatePair(out var a, out var b);
            var spawn = new SimVec3(0f, 0.9f, 0f);
            var server = new SimulationHost(new Simulation(cfg, CollisionWorld.FlatGround()), time, new DiagnosticsState(), cfg);
            server.AttachClient(b, 0, spawn, 1);
            var client = new ClientSession(a, time, new Simulation(cfg, CollisionWorld.FlatGround()), 0, new DiagnosticsState(), cfg, ClientNetConfig.Loopback(cfg));
            client.BuildInput = Forward;
            client.Start(0, spawn, 1);
            Pump(time, client, server, 2.0);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long before = GC.GetAllocatedBytesForCurrentThread();
            Pump(time, client, server, 10.0);
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.AreEqual(0, after - before, "allocated " + (after - before));
        }

        [Test]
        public void Test024_InputJitterSpiky()
        {
            var cfg = Cfg();
            var time = new ManualTimeSource();
            LoopbackTransport.CreatePair(out var a, out var b);
            var net = new SimulatedNetworkTransport(a, time, NetworkProfiles.Spiky, 3);
            var spawn = new SimVec3(0f, 0.9f, 0f);
            var server = new SimulationHost(new Simulation(cfg, CollisionWorld.FlatGround()), time, new DiagnosticsState(), cfg);
            server.AttachClient(b, 0, spawn, 1);
            var client = new ClientSession(net, time, new Simulation(cfg, CollisionWorld.FlatGround()), 0, new DiagnosticsState(), cfg, ClientNetConfig.Multiplayer(cfg));
            client.BuildInput = Forward;
            client.Start(0, spawn, 1);
            Pump(time, client, server, 2.0);
            int starved0 = server.StarvedTicks;
            int exec0 = server.ExecutedTicks;
            Pump(time, client, server, 12.0);
            int exec = server.ExecutedTicks - exec0;
            Assert.Greater(exec, 100);
            float starve = (server.StarvedTicks - starved0) / (float)exec;
            Assert.LessOrEqual(starve, 0.01f, "starve ratio " + starve);
        }

        [Test]
        public void Test025_InterpNoSnapOnLoss()
        {
            var cfg = Cfg();
            var time = new ManualTimeSource();
            LoopbackTransport.CreatePair(out var a0, out var b0);
            LoopbackTransport.CreatePair(out var a1, out var b1);
            var spawn0 = new SimVec3(0f, 0.9f, 0f);
            var spawn1 = new SimVec3(2f, 0.9f, 0f);
            var server = new SimulationHost(new Simulation(cfg, CollisionWorld.FlatGround()), time, new DiagnosticsState(), cfg);
            server.AttachClient(b0, 0, spawn0, 1);
            server.AttachClient(b1, 1, spawn1, 2);
            var c0 = new ClientSession(a0, time, new Simulation(cfg, CollisionWorld.FlatGround()), 0, new DiagnosticsState(), cfg, ClientNetConfig.Multiplayer(cfg));
            var c1 = new ClientSession(a1, time, new Simulation(cfg, CollisionWorld.FlatGround()), 1, new DiagnosticsState(), cfg, ClientNetConfig.Multiplayer(cfg));
            c0.BuildInput = t => new InputCommand(unchecked((int)t), 0, 0, 0, 32767, ButtonFlags.None);
            c1.BuildInput = Forward;
            c0.Start(0, spawn0, 1);
            c1.Start(0, spawn1, 2);
            PumpDual(time, c0, c1, server, 1.5);
            float prevX = RemoteX(c0, 1);
            Assert.IsTrue(prevX < 1000f);
            server.SkipSnapshots(0, 3);
            float maxJump = 0f;
            bool rollback = false;
            for (int i = 0; i < 40; i++)
            {
                time.Seconds += 1.0 / 120.0;
                c0.Update();
                c1.Update();
                server.Update();
                float x = RemoteX(c0, 1);
                float jump = Math.Abs(x - prevX);
                if (jump > maxJump)
                {
                    maxJump = jump;
                }
                if (x + 0.05f < prevX && Math.Abs(x - spawn1.X) > 0.5f)
                {
                    rollback = true;
                }
                prevX = x;
            }
            Assert.IsFalse(rollback);
            Assert.LessOrEqual(maxJump, 0.3f, "jump " + maxJump);
        }

        [Test]
        public void Test027_StaleAckSendsFullSnapshot()
        {
            var cfg = Cfg();
            var time = new ManualTimeSource();
            LoopbackTransport.CreatePair(out var a, out var b);
            var spawn = new SimVec3(0f, 0.9f, 0f);
            var server = new SimulationHost(new Simulation(cfg, CollisionWorld.FlatGround()), time, new DiagnosticsState(), cfg);
            server.AttachClient(b, 0, spawn, 1);
            var client = new ClientSession(a, time, new Simulation(cfg, CollisionWorld.FlatGround()), 0, new DiagnosticsState(), cfg, ClientNetConfig.Loopback(cfg));
            client.BuildInput = Forward;
            client.Start(0, spawn, 1);
            Pump(time, client, server, 0.4);
            client.FreezeAck = true;
            client.FrozenAckTick = 1;
            int fullBefore = server.FullSnapshots;
            Pump(time, client, server, 2.5);
            Assert.Greater(server.FullSnapshots, fullBefore);
            client.FreezeAck = false;
            Pump(time, client, server, 0.5);
            var cp = client.LocalPlayer.Position;
            var sp = server.Sim.State.Players[0].Position;
            float dx = cp.X - sp.X;
            float dz = cp.Z - sp.Z;
            Assert.Less((float)Math.Sqrt(dx * dx + dz * dz), 0.25f);
        }

        [Test]
        public void Test029_CounterWrap()
        {
            Assert.IsTrue(TickMath.SeqGreater(0, 65535));
            Assert.IsTrue(TickMath.SeqGreater(1, 65535));
            Assert.IsFalse(TickMath.SeqGreater(1, 2));
            uint t0 = uint.MaxValue - 50;
            uint t1 = 20;
            Assert.IsTrue(TickMath.TickGreater(t1, t0));
            Assert.AreEqual(71, TickMath.SignedDelta(t1, t0));

            var cfg = Cfg();
            var time = new ManualTimeSource();
            LoopbackTransport.CreatePair(out var a, out var b);
            var spawn = new SimVec3(0f, 0.9f, 0f);
            var server = new SimulationHost(new Simulation(cfg, CollisionWorld.FlatGround()), time, new DiagnosticsState(), cfg);
            server.SetTick(unchecked(uint.MaxValue - 80));
            server.AttachClient(b, 0, spawn, 1);
            var client = new ClientSession(a, time, new Simulation(cfg, CollisionWorld.FlatGround()), 0, new DiagnosticsState(), cfg, ClientNetConfig.Loopback(cfg));
            client.BuildInput = Forward;
            client.Start(unchecked(uint.MaxValue - 80), spawn, 1);
            Pump(time, client, server, 2.0);
            Assert.Greater(server.ExecutedTicks, 50);
            Assert.AreEqual(0, client.HardCorrections);
        }

        [Test]
        public void LoopbackNetConfig_ZeroInterpAndPassthrough()
        {
            var cfg = Cfg();
            var net = ClientNetConfig.Loopback(cfg);
            Assert.AreEqual(0, net.InterpolationDelayTicks);
            Assert.IsTrue(net.PredictionPassthrough);
            Assert.IsFalse(net.AdaptiveInterpolation);
            Assert.IsFalse(net.TimeDilation);

            var time = new ManualTimeSource();
            LoopbackTransport.CreatePair(out var a, out var b);
            var spawn = new SimVec3(0f, 0.9f, 0f);
            var server = new SimulationHost(new Simulation(cfg, CollisionWorld.FlatGround()), time, new DiagnosticsState(), cfg);
            server.AttachClient(b, 0, spawn, 1);
            var client = new ClientSession(a, time, new Simulation(cfg, CollisionWorld.FlatGround()), 0, new DiagnosticsState(), cfg, net);
            client.BuildInput = Forward;
            client.Start(0, spawn, 1);
            Pump(time, client, server, 1.0);
            Assert.AreEqual(0, client.Clock.InterpDelayTicks);
            Assert.AreEqual(1f, client.Clock.TickScale);
            Assert.IsTrue(client.Predicted.Passthrough);
            Assert.Greater(server.ExecutedTicks, 8);
        }

        [Test]
        public void LoopbackForwardInputMovesPlayer()
        {
            var cfg = Cfg();
            var time = new ManualTimeSource();
            LoopbackTransport.CreatePair(out var a, out var b);
            var spawn = new SimVec3(0f, 0.9f, 0f);
            var server = new SimulationHost(new Simulation(cfg, CollisionWorld.FlatGround()), time, new DiagnosticsState(), cfg);
            server.AttachClient(b, 0, spawn, 1);
            var client = new ClientSession(a, time, new Simulation(cfg, CollisionWorld.FlatGround()), 0, new DiagnosticsState(), cfg, ClientNetConfig.Loopback(cfg));
            client.BuildInput = Forward;
            client.Start(0, spawn, 1);
            double end = time.Seconds + 1.0;
            while (time.Seconds < end)
            {
                time.Seconds += 1.0 / 120.0;
                client.UpdateWithLocalAuthority(() => server.Update());
            }
            Assert.Greater(client.LocalPlayer.Position.Z, 1f);
            Assert.Greater(server.Sim.State.Players[0].Position.Z, 1f);
        }

        static void PumpDual(ManualTimeSource time, ClientSession c0, ClientSession c1, SimulationHost server, double seconds)
        {
            double end = time.Seconds + seconds;
            while (time.Seconds < end)
            {
                time.Seconds += 1.0 / 120.0;
                c0.Update();
                c1.Update();
                server.Update();
            }
        }

        static float RemoteX(ClientSession c, ushort slot)
        {
            var f = c.Views;
            for (int i = 0; i < f.Count; i++)
            {
                if (f.Entities[i].Slot == slot && f.Entities[i].Visible)
                {
                    return f.Entities[i].X;
                }
            }
            return 9999f;
        }

        [Test]
        public void MultiplayerInteractReachesAuthority()
        {
            var cfg = Cfg();
            var time = new ManualTimeSource();
            LoopbackTransport.CreatePair(out var a, out var b);
            var spawn = new SimVec3(-1.2f, 0.9f, 0.2f);
            var serverSim = new Simulation(cfg, CollisionWorld.FlatGround());
            var clientSim = new Simulation(cfg, CollisionWorld.FlatGround());
            var server = new SimulationHost(serverSim, time, new DiagnosticsState(), cfg);
            server.AttachClient(b, 0, spawn, 1);
            float y = serverSim.VehicleRestY();
            serverSim.SpawnVehicle(0, new SimVec3(0f, y, 0f), 0f);
            var client = new ClientSession(a, time, clientSim, 0, new DiagnosticsState(), cfg, ClientNetConfig.Multiplayer(cfg));
            clientSim.SpawnVehicle(0, new SimVec3(0f, y, 0f), 0f);
            bool pressed = false;
            client.BuildInput = t =>
            {
                var btn = ButtonFlags.None;
                if (!pressed)
                {
                    btn = ButtonFlags.Interact;
                    pressed = true;
                }
                return new InputCommand(unchecked((int)t), 0, 0, 0, 32767, btn);
            };
            client.Start(0, spawn, 1);
            Pump(time, client, server, 1.0);
            Assert.AreEqual(MoveState.Seated, server.Sim.State.Players[0].MoveState);
            Assert.AreEqual(0, server.Sim.State.Players[0].SeatVehicleSlot);
            Assert.AreEqual(MoveState.Seated, client.Predicted.CurrentPlayer.MoveState);
        }

        [Test]
        public void RepeatHeldStripsSwitchSeat()
        {
            var cmd = new InputCommand(3, 0, 0, 0, 0, ButtonFlags.SwitchSeat | ButtonFlags.Handbrake);
            var held = InputJitterBuffer.RepeatHeld(in cmd);
            Assert.AreEqual(ButtonFlags.Handbrake, held.Buttons);
        }

        [Test]
        public void LoopbackVehicleDrivesOnThrottle()
        {
            var cfg = Cfg();
            var time = new ManualTimeSource();
            LoopbackTransport.CreatePair(out var a, out var b);
            var spawn = new SimVec3(-1.2f, 0.9f, 0.2f);
            var serverSim = new Simulation(cfg, CollisionWorld.FlatGround());
            var clientSim = new Simulation(cfg, CollisionWorld.FlatGround());
            var server = new SimulationHost(serverSim, time, new DiagnosticsState(), cfg);
            server.AttachClient(b, 0, spawn, 1);
            float y = serverSim.VehicleRestY();
            serverSim.SpawnVehicle(0, new SimVec3(0f, y, 0f), 0f);
            var client = new ClientSession(a, time, clientSim, 0, new DiagnosticsState(), cfg, ClientNetConfig.Loopback(cfg));
            clientSim.SpawnVehicle(0, new SimVec3(0f, y, 0f), 0f);
            int n = 0;
            client.BuildInput = t =>
            {
                var btn = n == 0 ? ButtonFlags.Interact : ButtonFlags.None;
                n++;
                return new InputCommand(unchecked((int)t), 0, 127, 0, 32767, btn);
            };
            client.Start(0, spawn, 1);
            Pump(time, client, server, 2.0);
            Assert.AreEqual(MoveState.Seated, server.Sim.State.Players[0].MoveState);
            Assert.Greater(server.Sim.State.Vehicles[0].Position.Z, 2f);
        }
    }
}
