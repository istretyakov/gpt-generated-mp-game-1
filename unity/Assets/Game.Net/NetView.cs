using Game.Sim;

namespace Game.Net
{
    public struct NetViewEntity
    {
        public ushort Slot;
        public bool Visible;
        public bool IsLocal;
        public bool Teleport;
        public float X, Y, Z;
        public float Yaw;
        public float VelX, VelY, VelZ;
        public byte MoveState;
        public bool IsVehicle;
        public bool IsProjectile;
        public bool IsProp;
        public float Qx, Qy, Qz, Qw;
        public float Steer;
        public byte SeatIndex;
        public ushort SeatVehicleSlot;
        public bool HardCorrection;
    }

    public sealed class NetViewFrame
    {
        public uint RenderTick;
        public float Alpha;
        public int Count;
        public readonly NetViewEntity[] Entities = new NetViewEntity[SimLimits.MaxEntities];

        public void Clear()
        {
            Count = 0;
        }

        public void Add(in NetViewEntity e)
        {
            if (Count >= Entities.Length)
            {
                return;
            }
            Entities[Count++] = e;
        }
    }
}
