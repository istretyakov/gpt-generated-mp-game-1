using Game.Protocol;
using NUnit.Framework;

namespace Game.Protocol.Tests
{
    public sealed class SnapshotCodecTests
    {
        [Test]
        public void SnapshotEntityRoundTrip()
        {
            var msg = new SnapshotMessage
            {
                ServerTick = 42,
                AckedInputTick = 40,
                InputBufferHealth = 2,
                Flags = SnapshotFlags.Full,
                EntityCount = 1
            };
            msg.Entities[0] = new SnapshotEntity
            {
                EntityId = 3,
                Generation = 1,
                ChangeMask = SnapshotFlags.AllGroups,
                Flags = SnapshotFlags.EntController,
                PosX = 4.5f,
                PosY = 0.9f,
                PosZ = -1.25f,
                VelX = 2f,
                Hp = 90,
                Grounded = true,
                MoveState = 2
            };
            var w = new BitWriter(256);
            SnapshotPayload.WriteMessage(w, msg);
            var r = new BitReader(w.ToArray());
            var outMsg = new SnapshotMessage();
            Assert.IsTrue(SnapshotPayload.TryReadMessage(ref r, outMsg));
            Assert.AreEqual(42u, outMsg.ServerTick);
            Assert.AreEqual(1, outMsg.EntityCount);
            Assert.AreEqual(3, outMsg.Entities[0].EntityId);
            Assert.AreEqual(Quantize.SnapPosX(4.5f), outMsg.Entities[0].PosX, 0.01f);
        }

        [Test]
        public void VehicleSnapshotRoundTrip()
        {
            var msg = new SnapshotMessage
            {
                ServerTick = 7,
                Flags = SnapshotFlags.Full,
                EntityCount = 1
            };
            msg.Entities[0] = new SnapshotEntity
            {
                EntityId = 64,
                Generation = 1,
                ChangeMask = SnapshotFlags.AllGroups,
                Flags = (byte)(SnapshotFlags.EntVehicle | SnapshotFlags.EntController | SnapshotFlags.EntHardCorrection),
                PosX = 6f,
                PosY = 0.8f,
                PosZ = 4f,
                VelX = 1f,
                VelZ = 12f,
                Qx = 0f,
                Qy = 0.1f,
                Qz = 0f,
                Qw = 0.995f,
                Steer = 0.4f,
                VehHp = 800f,
                EngineRpm = 3500f,
                SeatIndex = 0,
                SeatVehicleSlot = 0
            };
            var w = new BitWriter(256);
            SnapshotPayload.WriteMessage(w, msg);
            var r = new BitReader(w.ToArray());
            var outMsg = new SnapshotMessage();
            Assert.IsTrue(SnapshotPayload.TryReadMessage(ref r, outMsg));
            Assert.AreEqual(64, outMsg.Entities[0].EntityId);
            Assert.AreEqual(SnapshotFlags.EntVehicle, outMsg.Entities[0].Flags & SnapshotFlags.EntVehicle);
            Assert.AreEqual(SnapshotFlags.EntHardCorrection, outMsg.Entities[0].Flags & SnapshotFlags.EntHardCorrection);
            Assert.AreEqual(Quantize.SnapPosX(6f), outMsg.Entities[0].PosX, 0.02f);
            Assert.AreEqual(0, outMsg.Entities[0].SeatVehicleSlot);
        }

        [Test]
        public void TickWrapHelpers()
        {
            Assert.IsTrue(TickMath.SeqGreater(0, 65535));
            Assert.IsTrue(TickMath.TickGreater(10, uint.MaxValue - 10));
        }
    }
}
