using System;
using System.IO;
using Game.Sim;
using Game.Sim.Data;
using NUnit.Framework;

namespace Game.Sim.Tests
{
    public sealed class CharacterTraceTests
    {
        const float PosTol = 0.001f;
        const float VelTol = 0.001f;

        [TestCase("run_flat_600.json")]
        [TestCase("run_slope.json")]
        [TestCase("jumps.json")]
        [TestCase("fall.json")]
        public void Test013_GoldenTrace(string name)
        {
            var json = File.ReadAllText(Path.Combine(RepoPaths.Vectors, "traces", name));
            RunTrace(json, out var p, out var vx, out var vy, out var vz, out var ms, out var hp);
            float ex = MiniJson.ReadFloat(json, "expect_x", 0f);
            float ey = MiniJson.ReadFloat(json, "expect_y", 0f);
            float ez = MiniJson.ReadFloat(json, "expect_z", 0f);
            float evx = MiniJson.ReadFloat(json, "expect_vx", 0f);
            float evy = MiniJson.ReadFloat(json, "expect_vy", 0f);
            float evz = MiniJson.ReadFloat(json, "expect_vz", 0f);
            int ems = MiniJson.ReadInt(json, "expect_move_state", 0);
            float ehp = MiniJson.ReadFloat(json, "expect_hp", 0f);
            Assert.That(Math.Abs(p.X - ex), Is.LessThanOrEqualTo(PosTol), "x");
            Assert.That(Math.Abs(p.Y - ey), Is.LessThanOrEqualTo(PosTol), "y");
            Assert.That(Math.Abs(p.Z - ez), Is.LessThanOrEqualTo(PosTol), "z");
            Assert.That(Math.Abs(vx - evx), Is.LessThanOrEqualTo(VelTol), "vx");
            Assert.That(Math.Abs(vy - evy), Is.LessThanOrEqualTo(VelTol), "vy");
            Assert.That(Math.Abs(vz - evz), Is.LessThanOrEqualTo(VelTol), "vz");
            Assert.AreEqual(ems, (int)ms);
            Assert.That(Math.Abs(hp - ehp), Is.LessThanOrEqualTo(0.05f), "hp");
        }

        [Test]
        public void EntityGenerationIncrements()
        {
            var sim = NewSim(CollisionWorld.FlatGround());
            sim.SpawnPlayer(0, new SimVec3(0f, 0.9f, 0f), 1);
            ushort g1 = sim.State.Players[0].Generation;
            sim.DespawnPlayer(0);
            sim.SpawnPlayer(0, new SimVec3(0f, 0.9f, 0f), 1);
            ushort g2 = sim.State.Players[0].Generation;
            Assert.AreEqual(g1 + 1, g2);
        }

        [Test]
        public void SeatedSkipsLocomotion()
        {
            var sim = NewSim(CollisionWorld.FlatGround());
            var start = new SimVec3(3f, 0.9f, 4f);
            sim.SpawnPlayer(0, start, 1);
            var players = sim.State.Players;
            var seated = players[0];
            seated.SeatVehicleSlot = 0;
            players[0] = seated;
            var inputs = SimInputSet.Create();
            inputs.Add(0, new InputCommand(0, 0, 127, 0, 32768, ButtonFlags.None));
            for (int i = 0; i < 30; i++)
            {
                sim.Step(in inputs);
            }
            var p = sim.State.Players[0];
            Assert.AreEqual(MoveState.Seated, p.MoveState);
            Assert.AreEqual(start.X, p.Position.X);
            Assert.AreEqual(start.Y, p.Position.Y);
            Assert.AreEqual(start.Z, p.Position.Z);
        }

        [Test]
        public void SaveRestoreRoundtrip()
        {
            var sim = NewSim(CollisionWorld.FlatGround());
            sim.SpawnPlayer(0, new SimVec3(0f, 0.9f, 0f), 1);
            var inputs = SimInputSet.Create();
            inputs.Add(0, new InputCommand(0, 0, 127, 0, 32768, ButtonFlags.None));
            sim.Step(in inputs);
            var snap = WorldState.Create();
            sim.SaveTo(ref snap);
            sim.Step(in inputs);
            sim.RestoreFrom(in snap);
            Assert.AreEqual(snap.Tick, sim.Tick);
            Assert.AreEqual(snap.Players[0].Position.Z, sim.State.Players[0].Position.Z);
        }

        static Simulation NewSim(CollisionWorld world)
        {
            var cfgJson = File.ReadAllText(Path.Combine(RepoPaths.ConfigDir, "sim.json"));
            var cfg = SimConfigLoader.FromSimJson(cfgJson, 0);
            return new Simulation(cfg, world);
        }

        static void RunTrace(string json, out SimVec3 p, out float vx, out float vy, out float vz, out MoveState ms, out float hp)
        {
            var worldName = MiniJson.ReadString(json, "world", "flat");
            CollisionWorld world;
            if (worldName == "slope")
            {
                world = CollisionWorld.SlopeAlongZ(MiniJson.ReadFloat(json, "slope_deg", 30f));
            }
            else
            {
                world = CollisionWorld.FlatGround();
            }
            var sim = NewSim(world);
            var spawn = new SimVec3(
                MiniJson.ReadFloat(json, "spawn_x", 0f),
                MiniJson.ReadFloat(json, "spawn_y", 0.9f),
                MiniJson.ReadFloat(json, "spawn_z", 0f));
            sim.SpawnPlayer(0, spawn, 1);
            int ticks = MiniJson.ReadInt(json, "ticks", 0);
            int jumpEvery = MiniJson.ReadInt(json, "jump_every", 0);
            int jumpHold = MiniJson.ReadInt(json, "jump_hold", 0);
            var inputs = SimInputSet.Create();
            for (int i = 0; i < ticks; i++)
            {
                var buttons = (ButtonFlags)MiniJson.ReadInt(json, "buttons", 0);
                if (jumpEvery > 0 && (i % jumpEvery) < jumpHold)
                {
                    buttons |= ButtonFlags.Jump;
                }
                var cmd = new InputCommand(
                    i,
                    (sbyte)MiniJson.ReadInt(json, "move_x", 0),
                    (sbyte)MiniJson.ReadInt(json, "move_y", 0),
                    (ushort)MiniJson.ReadInt(json, "yaw_q", 0),
                    (ushort)MiniJson.ReadInt(json, "pitch_q", 0),
                    buttons);
                inputs.Clear();
                inputs.Add(0, cmd);
                sim.Step(in inputs);
            }
            var pl = sim.State.Players[0];
            p = pl.Position;
            vx = pl.Velocity.X;
            vy = pl.Velocity.Y;
            vz = pl.Velocity.Z;
            ms = pl.MoveState;
            hp = pl.Hp;
        }
    }
}
