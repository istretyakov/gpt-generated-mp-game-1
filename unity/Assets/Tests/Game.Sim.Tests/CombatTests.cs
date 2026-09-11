using System.Collections.Generic;
using System.IO;
using Game.Sim;
using Game.Sim.Data;
using NUnit.Framework;

namespace Game.Sim.Tests
{
    public sealed class CombatTests
    {
        [Test]
        public void PistolHitsStandingTargetAndDamages()
        {
            var sim = NewSim();
            sim.SpawnPlayer(0, new SimVec3(0f, 0.9f, 0f), 1);
            sim.SpawnPlayer(1, new SimVec3(0f, 0.9f, 12f), 2);
            var inputs = SimInputSet.Create();
            float yaw = SimMath.Atan2(0f, 12f);
            var cmd = new InputCommand(0, 0, 0, SimMath.YawToQuant(yaw), SimMath.PitchToQuant(0f), ButtonFlags.Fire);
            inputs.Add(0, cmd);
            sim.Step(in inputs);
            var ev = new List<SimEvent>();
            sim.DrainEvents(ev);
            bool hit = false;
            for (int i = 0; i < ev.Count; i++)
            {
                if (ev[i].Kind == SimEventKind.HitConfirm)
                {
                    hit = true;
                }
            }
            Assert.IsTrue(hit, "expected hit confirm");
            Assert.Less(sim.State.Players[1].Hp, sim.Config.MaxHp);
            Assert.AreEqual(11, sim.State.Players[0].Ammo0);
        }

        [Test]
        public void PredictedSimDoesNotApplyDamage()
        {
            var sim = NewSim();
            sim.ApplyDamage = false;
            sim.SpawnPlayer(0, new SimVec3(0f, 0.9f, 0f), 1);
            sim.SpawnPlayer(1, new SimVec3(0f, 0.9f, 12f), 2);
            float hp = sim.State.Players[1].Hp;
            var inputs = SimInputSet.Create();
            inputs.Add(0, new InputCommand(0, 0, 0, SimMath.YawToQuant(0f), SimMath.PitchToQuant(0f), ButtonFlags.Fire));
            sim.Step(in inputs);
            Assert.AreEqual(hp, sim.State.Players[1].Hp);
            Assert.AreEqual(11, sim.State.Players[0].Ammo0);
            var ev = new List<SimEvent>();
            sim.DrainEvents(ev);
            for (int i = 0; i < ev.Count; i++)
            {
                Assert.AreNotEqual(SimEventKind.HitConfirm, ev[i].Kind);
                Assert.AreNotEqual(SimEventKind.Impact, ev[i].Kind);
            }
        }

        [Test]
        public void PropTakesDamage()
        {
            var sim = NewSim();
            sim.SpawnPlayer(0, new SimVec3(0f, 0.9f, 0f), 1);
            sim.SpawnProp(0, new SimVec3(0f, 1.5f, 8f), new SimVec3(0.5f, 0.8f, 0.5f), 40f);
            var inputs = SimInputSet.Create();
            inputs.Add(0, new InputCommand(0, 0, 0, SimMath.YawToQuant(0f), SimMath.PitchToQuant(0f), ButtonFlags.Fire));
            sim.Step(in inputs);
            Assert.Less(sim.State.Props[0].Hp, 40f);
        }

        [Test]
        public void DriverCannotFire()
        {
            var sim = NewSim();
            float y = sim.VehicleRestY();
            sim.SpawnVehicle(0, new SimVec3(0f, y, 0f), 0f);
            sim.SpawnPlayer(0, new SimVec3(-1.2f, 0.9f, 0.2f), 1);
            Assert.IsTrue(sim.TryEnterVehicle(0, 0, 0));
            float ammo = sim.State.Players[0].Ammo0;
            var inputs = SimInputSet.Create();
            inputs.Add(0, new InputCommand(0, 0, 0, 0, 32767, ButtonFlags.Fire));
            sim.Step(in inputs);
            Assert.AreEqual(ammo, sim.State.Players[0].Ammo0);
        }

        [Test]
        public void LagCompensationHitsStrafingTarget()
        {
            int[] rtts = { 40, 90, 180, 300 };
            for (int r = 0; r < rtts.Length; r++)
            {
                LagCompRun(rtts[r], 6, out int hits, out int shots);
                Assert.Greater(shots, 0, "rtt " + rtts[r]);
                Assert.GreaterOrEqual((float)hits / shots, 0.97f, "TEST-026 rtt=" + rtts[r] + " hits=" + hits + "/" + shots);
            }
        }

        static void LagCompRun(int rttMs, int interp, out int hits, out int shots)
        {
            hits = 0;
            shots = 0;
            var sim = NewSim();
            sim.SpawnPlayer(0, new SimVec3(0f, 0.9f, 0f), 1);
            sim.SpawnPlayer(1, new SimVec3(0f, 0.9f, 12f), 2);
            sim.InterpDelay[0] = (byte)interp;
            sim.RttTicks[0] = (ushort)(rttMs * sim.Config.TickHz / 1000);
            var inputs = SimInputSet.Create();
            var ev = new List<SimEvent>(16);
            for (int i = 0; i < 360; i++)
            {
                inputs.Clear();
                uint lag = sim.InterpDelay[0] + (uint)((sim.RttTicks[0] + 1) / 2);
                uint rewind = unchecked((uint)sim.Tick);
                if (rewind > lag)
                {
                    rewind -= lag;
                }
                else
                {
                    rewind = 0;
                }
                float tx = sim.State.Players[1].Position.X;
                float ty = sim.State.Players[1].Position.Y + sim.Config.HbTorsoY;
                float tz = sim.State.Players[1].Position.Z;
                if (sim.HitboxHist.TryGet(rewind, out var frame))
                {
                    tx = frame.PPos[1].X;
                    ty = frame.PPos[1].Y + sim.Config.HbTorsoY;
                    tz = frame.PPos[1].Z;
                }
                var shooter = sim.State.Players[0];
                var fwd = SimMath.AimDir(shooter.Yaw, shooter.Pitch);
                var muzzle = new SimVec3(shooter.Position.X, shooter.Position.Y + sim.Config.MuzzleY, shooter.Position.Z);
                muzzle = SimMath.Add(muzzle, SimMath.Scale(fwd, sim.Config.MuzzleFwd));
                float dx = tx - muzzle.X;
                float dy = ty - muzzle.Y;
                float dz = tz - muzzle.Z;
                float yaw = SimMath.Atan2(dx, dz);
                float horiz = SimMath.Sqrt(dx * dx + dz * dz);
                float pitch = SimMath.Atan2(dy, horiz);
                ButtonFlags fire = i > 40 ? ButtonFlags.Fire : ButtonFlags.None;
                inputs.Add(0, new InputCommand(sim.Tick, 0, 0, SimMath.YawToQuant(yaw), SimMath.PitchToQuant(pitch), fire));
                inputs.Add(1, new InputCommand(sim.Tick, 127, 0, SimMath.YawToQuant(0f), SimMath.PitchToQuant(0f), ButtonFlags.None));
                sim.Step(in inputs);
                var p1 = sim.State.Players[1];
                p1.Hp = sim.Config.MaxHp;
                if (p1.MoveState == MoveState.Dead)
                {
                    p1.MoveState = MoveState.Run;
                }
                sim.State.Players[1] = p1;
                sim.DrainEvents(ev);
                for (int e = 0; e < ev.Count; e++)
                {
                    if (ev[e].Kind == SimEventKind.Shot && ev[e].Slot == 0)
                    {
                        shots++;
                    }
                    if (ev[e].Kind == SimEventKind.HitConfirm && ev[e].Slot == 0)
                    {
                        hits++;
                    }
                }
                var world = sim.State;
                sim.HitboxHist.Store(in world);
            }
        }

        static Simulation NewSim()
        {
            var cfgJson = File.ReadAllText(Path.Combine(RepoPaths.ConfigDir, "sim.json"));
            var cfg = SimConfigLoader.FromSimJson(cfgJson, 0);
            var veh = File.ReadAllText(Path.Combine(RepoPaths.ConfigDir, "vehicles.json"));
            SimConfigLoader.ApplyVehiclesJson(cfg, veh);
            var wpn = File.ReadAllText(Path.Combine(RepoPaths.ConfigDir, "weapons.json"));
            SimConfigLoader.ApplyWeaponsJson(cfg, wpn);
            return new Simulation(cfg, CollisionWorld.FlatGround());
        }
    }
}
