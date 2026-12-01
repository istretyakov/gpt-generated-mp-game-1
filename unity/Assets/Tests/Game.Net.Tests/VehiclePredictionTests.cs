using System;
using Game.Net;
using Game.Protocol;
using Game.Sim;
using Game.Sim.Data;
using NUnit.Framework;

namespace Game.Net.Tests
{
    public sealed class VehiclePredictionTests
    {
        static Simulation DriverWorld(SimConfig cfg)
        {
            var sim = new Simulation(cfg, CollisionWorld.FlatGround());
            sim.SpawnPlayer(0, new SimVec3(0, 1, 0), 1);
            sim.SpawnVehicle(0, new SimVec3(0, sim.VehicleRestY(), 0), 0);
            var world = WorldState.Create();
            sim.SaveTo(ref world);
            var p = world.Players[0];
            p.SeatVehicleSlot = 0;
            p.SeatIndex = 0;
            p.MoveState = MoveState.Seated;
            world.Players[0] = p;
            var v = world.Vehicles[0];
            v.Seat0 = 0;
            world.Vehicles[0] = v;
            sim.RestoreFrom(in world);
            return sim;
        }

        static SnapshotReceiver Snapshot(Simulation sim)
        {
            var receiver = new SnapshotReceiver();
            var p = sim.State.Players[0];
            var v = sim.State.Vehicles[0];
            receiver.Occupied[0] = true;
            receiver.Occupied[SimLimits.VehicleEntityId(0)] = true;
            receiver.Entities[0] = EntityMapper.FromPlayer(in p, true, false);
            receiver.Entities[SimLimits.VehicleEntityId(0)] = EntityMapper.FromVehicle(in v, 0, true);
            return receiver;
        }

        static InputCommand Throttle(int tick) => new InputCommand(tick, 20, 127, 0, 32767, ButtonFlags.None);

        static PredictedSimulation Advance(out Simulation authority, out SnapshotReceiver snapshot)
        {
            var cfg = SimConfigLoader.CreateDefault();
            authority = DriverWorld(cfg);
            var prediction = new PredictedSimulation(DriverWorld(cfg), 0);
            var input = SimInputSet.Create();
            for (int tick = 0; tick < 30; tick++)
            {
                input.Clear();
                input.Add(0, Throttle(tick));
                authority.Step(in input);
                prediction.Step(Throttle(tick));
            }
            snapshot = Snapshot(authority);
            for (int tick = 30; tick < 38; tick++) prediction.Step(Throttle(tick));
            return prediction;
        }

        [Test]
        public void MatchingPastSnapshotDoesNotOverwritePredictedVehicle()
        {
            var prediction = Advance(out var authority, out var snapshot);
            var before = prediction.Sim.State.Vehicles[0];
            ushort vehicleId = SimLimits.VehicleEntityId(0);
            var health = snapshot.Entities[vehicleId];
            health.VehHp = 17;
            snapshot.Entities[vehicleId] = health;
            prediction.Reconcile(snapshot.Entities[0], 29, (uint)authority.Tick, 38, snapshot);
            var after = prediction.Sim.State.Vehicles[0];
            Assert.That(after.Position.Z, Is.EqualTo(before.Position.Z).Within(0.000001));
            Assert.That(after.Position.X, Is.EqualTo(before.Position.X).Within(0.000001));
            Assert.AreEqual(0, prediction.ReplayedTicks);
            Assert.AreEqual(0, prediction.HardCorrections);
            Assert.AreEqual(17, after.Hp, "authoritative health must update even when pose matches");
        }

        [Test]
        public void LargeVehicleCorrectionResetsAccumulatedRenderError()
        {
            var prediction = Advance(out var authority, out var snapshot);
            ushort id = SimLimits.VehicleEntityId(0);
            var vehicle = snapshot.Entities[id];
            vehicle.PosX += 0.1f;
            snapshot.Entities[id] = vehicle;
            prediction.Reconcile(snapshot.Entities[0], 29, (uint)authority.Tick, 38, snapshot);
            Assert.Greater(SimMath.Length(prediction.VehicleRenderOffset), 0.02f);
            snapshot = Snapshot(prediction.Sim);
            vehicle = snapshot.Entities[id];
            vehicle.PosX += 5;
            snapshot.Entities[id] = vehicle;
            prediction.Reconcile(snapshot.Entities[0], 37, 38, 38, snapshot);
            Assert.AreEqual(0, SimMath.Length(prediction.VehicleRenderOffset));
            Assert.AreEqual(1, prediction.VehicleRotationOffset.W);
            Assert.That(prediction.Sim.State.Vehicles[0].Position.X, Is.EqualTo(vehicle.PosX).Within(0.00001));
        }

        [TestCase(60)]
        [TestCase(144)]
        public void CorrectedVehiclePreservesRenderPoseAndDecaysByElapsedTime(int fps)
        {
            var prediction = Advance(out var authority, out var snapshot);
            var before = prediction.Sim.State.Vehicles[0];
            ushort id = SimLimits.VehicleEntityId(0);
            var state = snapshot.Entities[id];
            state.PosX += 0.1f;
            SimQuat q = SimMath.QuatMul(new SimQuat(0, (float)Math.Sin(0.01), 0, (float)Math.Cos(0.01)),
                new SimQuat(state.Qx, state.Qy, state.Qz, state.Qw));
            state.Qx = q.X; state.Qy = q.Y; state.Qz = q.Z; state.Qw = q.W;
            snapshot.Entities[id] = state;
            prediction.Reconcile(snapshot.Entities[0], 29, (uint)authority.Tick, 38, snapshot);
            var after = prediction.Sim.State.Vehicles[0];
            Assert.AreEqual(8, prediction.ReplayedTicks);
            Assert.Greater(SimMath.Length(prediction.VehicleRenderOffset), 0.02f);
            var render = SimMath.Sub(after.Position, prediction.VehicleRenderOffset);
            Assert.That(SimMath.Length(SimMath.Sub(render, before.Position)), Is.LessThan(0.00001f));
            var orientation = prediction.VehicleRenderOrientation(in after);
            float dot = Math.Abs(orientation.X * before.Orientation.X + orientation.Y * before.Orientation.Y +
                orientation.Z * before.Orientation.Z + orientation.W * before.Orientation.W);
            Assert.That(dot, Is.GreaterThan(0.99999f));
            float initial = SimMath.Length(prediction.VehicleRenderOffset);
            for (int frame = 0; frame < fps; frame++) prediction.DecayOffset(1f / fps, 0.1f);
            float expected = initial * (float)Math.Exp(-1 / 0.15);
            Assert.That(SimMath.Length(prediction.VehicleRenderOffset), Is.EqualTo(expected).Within(0.000001));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NetworkDriverKeepsAdvancingAfterSnapshots(bool emulate)
        {
            var cfg = SimConfigLoader.CreateDefault();
            var time = new ManualTimeSource();
            LoopbackTransport.CreatePair(out var a, out var b);
            ITransport pipe = emulate ? new SimulatedNetworkTransport(a, time,
                new NetworkEmulationParams { DelayMs = 75, JitterMs = 30, Loss = 0.03f }, 41) : a;
            var sim = new Simulation(cfg, CollisionWorld.FlatGround());
            var host = new SimulationHost(sim, time, new DiagnosticsState(), cfg);
            var spawn = new SimVec3(-1.2f, 0.9f, 0.2f);
            host.AttachClient(b, 0, spawn, 1);
            sim.SpawnVehicle(0, new SimVec3(0, sim.VehicleRestY(), 0), 0);
            var client = new ClientSession(pipe, time, new Simulation(cfg, CollisionWorld.FlatGround()), 0,
                new DiagnosticsState(), cfg, ClientNetConfig.Multiplayer(cfg));
            client.Start(0, spawn, 1);
            bool entered = false;
            client.BuildInput = tick =>
            {
                var button = !entered ? ButtonFlags.Interact : ButtonFlags.None;
                entered = true;
                return new InputCommand((int)tick, 0, 127, 0, 32767, button);
            };
            float previous = 0;
            int backwards = 0;
            for (int frame = 0; frame < 120 * 8; frame++)
            {
                time.Seconds = (frame + 1) / 120.0;
                client.Update();
                host.Update();
                if (frame < 120 * 3) continue;
                for (int i = 0; i < client.Views.Count; i++)
                {
                    var view = client.Views.Entities[i];
                    if (!view.IsVehicle || !view.IsLocal) continue;
                    if (frame > 120 * 3 && view.Z < previous - 0.02f) backwards++;
                    previous = view.Z;
                }
            }
            Assert.AreEqual(MoveState.Seated, client.LocalPlayer.MoveState);
            Assert.Greater(previous, 5f);
            Assert.AreEqual(0, backwards, "camera target reversed after a snapshot");
        }
    }
}
