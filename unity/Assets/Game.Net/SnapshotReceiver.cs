using Game.Protocol;
using Game.Sim;

namespace Game.Net
{
    public sealed class SnapshotReceiver
    {
        public readonly SnapshotEntity[] Entities = new SnapshotEntity[SimLimits.MaxEntities];
        public readonly bool[] Occupied = new bool[SimLimits.MaxEntities];
        public uint LastTick;
        public uint LastAckedInput;
        public sbyte BufferHealth;
        public bool LastWasFull;
        public bool HasAny;

        public bool Apply(SnapshotMessage msg)
        {
            if (HasAny && !TickMath.TickGreater(msg.ServerTick, LastTick) && msg.ServerTick != LastTick)
            {
                return false;
            }
            bool full = (msg.Flags & SnapshotFlags.Full) != 0 || msg.BaselineTick == 0;
            LastWasFull = full;
            if (full)
            {
                for (int i = 0; i < Occupied.Length; i++)
                {
                    Occupied[i] = false;
                }
            }
            else if (HasAny && msg.BaselineTick != LastTick && msg.BaselineTick != 0)
            {
                // Cannot apply delta against unknown baseline.
                return false;
            }
            for (int i = 0; i < msg.EntityCount; i++)
            {
                var e = msg.Entities[i];
                int slot = e.EntityId;
                if (slot >= Entities.Length)
                {
                    continue;
                }
                if (full || !Occupied[slot])
                {
                    e.ChangeMask = SnapshotFlags.AllGroups;
                    Entities[slot] = e;
                    Occupied[slot] = true;
                }
                else
                {
                    SnapshotPayload.ApplyDelta(ref Entities[slot], in e);
                    Occupied[slot] = true;
                }
            }
            for (int i = 0; i < msg.RemovedCount; i++)
            {
                int slot = msg.Removed[i].EntityId;
                if (slot < Occupied.Length)
                {
                    Occupied[slot] = false;
                }
            }
            LastTick = msg.ServerTick;
            LastAckedInput = msg.AckedInputTick;
            BufferHealth = msg.InputBufferHealth;
            HasAny = true;
            return true;
        }
    }
}
