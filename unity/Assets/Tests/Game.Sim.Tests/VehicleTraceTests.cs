using System;
using System.IO;
using Game.Sim;
using Game.Sim.Data;
using NUnit.Framework;

namespace Game.Sim.Tests
{
    public sealed class VehicleTraceTests
    {
        const float PosTol = 0.001f;
        const float VelTol = 0.001f;
        const float AngTol = 0.01f * 3.14159274f / 180f;

        [TestCase("veh_accel.json")]
        [TestCase("veh_turn.json")]
        [TestCase("veh_drift.json")]
        [TestCase("veh_wall.json")]
        [TestCase("veh_vs_veh.json")]
        public void VehicleGoldenTrace(string name)
        {
            var json = File.ReadAllText(Path.Combine(RepoPaths.Vectors, "traces", name));
            var v = RunVehicleTrace(json);
            float ex = MiniJson.ReadFloat(json, "expect_x", 0f);
            float ey = MiniJson.ReadFloat(json, "expect_y", 0f);
            float ez = MiniJson.ReadFloat(json, "expect_z", 0f);
            float evx = MiniJson.ReadFloat(json, "expect_vx", 0f);
            float evy = MiniJson.ReadFloat(json, "expect_vy", 0f);
            float evz = MiniJson.ReadFloat(json, "expect_vz", 0f);
            float eyaw = MiniJson.ReadFloat(json, "expect_yaw", 0f);
            float ehp = MiniJson.ReadFloat(json, "expect_hp", 0f);
            Assert.That(Math.Abs(v.Position.X - ex), Is.LessThanOrEqualTo(PosTol), "x");
            Assert.That(Math.Abs(v.Position.Y - ey), Is.LessThanOrEqualTo(PosTol), "y");
            Assert.That(Math.Abs(v.Position.Z - ez), Is.LessThanOrEqualTo(PosTol), "z");
            Assert.That(Math.Abs(v.Velocity.X - evx), Is.LessThanOrEqualTo(VelTol), "vx");
            Assert.That(Math.Abs(v.Velocity.Y - evy), Is.LessThanOrEqualTo(VelTol), "vy");
            Assert.That(Math.Abs(v.Velocity.Z - evz), Is.LessThanOrEqualTo(VelTol), "vz");
            float yaw = SimMath.YawFromQuat(v.Orientation);
            Assert.That(Math.Abs(yaw - eyaw), Is.LessThanOrEqualTo(AngTol), "yaw");
            Assert.That(Math.Abs(v.Hp - ehp), Is.LessThanOrEqualTo(0.05f), "hp");
        }

        [Test]
        public void EnterSwitchExitSeats()
        {
            var sim = NewSim(CollisionWorld.FlatGround());
            float y = sim.VehicleRestY();
            sim.SpawnVehicle(0, new SimVec3(4f, y, 0f), 0f);
            sim.SpawnPlayer(0, new SimVec3(4f - 1.2f, 0.9f, 0.2f), 1);
            Assert.IsTrue(sim.TryEnterVehicle(0, 0, 0));
            Assert.AreEqual(MoveState.Seated, sim.State.Players[0].MoveState);
            Assert.AreEqual(0, sim.State.Vehicles[0].Seat0);
            Assert.IsTrue(sim.TrySwitchSeat(0, 1));
            Assert.AreEqual(1, sim.State.Players[0].SeatIndex);
            Assert.IsTrue(sim.TryExitVehicle(0));
            Assert.AreEqual(SimLimits.NoSeat, sim.State.Players[0].SeatVehicleSlot);
        }

        static Simulation NewSim(CollisionWorld world)
        {
            var cfgJson = File.ReadAllText(Path.Combine(RepoPaths.ConfigDir, "sim.json"));
            var cfg = SimConfigLoader.FromSimJson(cfgJson, 0);
            var veh = File.ReadAllText(Path.Combine(RepoPaths.ConfigDir, "vehicles.json"));
            SimConfigLoader.ApplyVehiclesJson(cfg, veh);
            return new Simulation(cfg, world);
        }

        static VehicleState RunVehicleTrace(string json)
        {
            var worldName = MiniJson.ReadString(json, "world", "flat");
            CollisionWorld world;
            if (worldName == "wall")
            {
                world = CollisionWorld.FlatGroundWithWallZ(MiniJson.ReadFloat(json, "wall_z", 25f));
            }
            else
            {
                world = CollisionWorld.FlatGround();
            }
            var sim = NewSim(world);
            float y = sim.VehicleRestY();
            sim.SpawnVehicle(0, new SimVec3(0f, y, 0f), 0f);
            sim.SpawnPlayer(0, new SimVec3(-1.2f, 0.9f, 0.2f), 1);
            sim.TryEnterVehicle(0, 0, 0);
            bool two = MiniJson.ReadInt(json, "two_vehicles", 0) != 0;
            if (two)
            {
                sim.SpawnVehicle(1, new SimVec3(0f, y, 40f), SimMath.Pi);
                sim.SpawnPlayer(1, new SimVec3(1.2f, 0.9f, 40f), 2);
                sim.TryEnterVehicle(1, 1, 0);
            }
            int ticks = MiniJson.ReadInt(json, "ticks", 0);
            int steerAfter = MiniJson.ReadInt(json, "steer_after", 0);
            int hbAfter = MiniJson.ReadInt(json, "handbrake_after", 0);
            sbyte baseX = (sbyte)MiniJson.ReadInt(json, "move_x", 0);
            sbyte baseY = (sbyte)MiniJson.ReadInt(json, "move_y", 0);
            var baseBtn = (ButtonFlags)MiniJson.ReadInt(json, "buttons", 0);
            var inputs = SimInputSet.Create();
            for (int i = 0; i < ticks; i++)
            {
                sbyte mx = steerAfter == 0 || i >= steerAfter ? baseX : (sbyte)0;
                var btn = ButtonFlags.None;
                if (hbAfter > 0)
                {
                    if (i >= hbAfter)
                    {
                        btn = baseBtn;
                    }
                }
                else
                {
                    btn = baseBtn;
                }
                inputs.Clear();
                inputs.Add(0, new InputCommand(i, mx, baseY, 0, 32768, btn));
                if (two)
                {
                    inputs.Add(1, new InputCommand(i, 0, 127, 0, 32768, ButtonFlags.None));
                }
                sim.Step(in inputs);
            }
            return sim.State.Vehicles[0];
        }
    }
}
