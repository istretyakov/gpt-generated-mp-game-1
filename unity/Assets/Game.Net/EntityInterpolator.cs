using Game.Protocol;
using Game.Sim;

namespace Game.Net
{
    public sealed class EntityInterpolator
    {
        const int Cap = 16;
        const int MaxSlots = SimLimits.MaxEntities;

        struct Sample
        {
            public uint Tick;
            public SnapshotEntity E;
            public bool Teleport;
        }

        readonly Sample[] _buf = new Sample[MaxSlots * Cap];
        readonly int[] _count = new int[MaxSlots];
        readonly int[] _head = new int[MaxSlots];
        readonly uint[] _removeAt = new uint[MaxSlots];
        readonly bool[] _pendingRemove = new bool[MaxSlots];
        readonly bool[] _ever = new bool[MaxSlots];
        readonly float _tickSeconds;
        readonly float _maxExtrapolationSeconds;

        public EntityInterpolator() : this(ClientNetConfig.Multiplayer(null)) { }

        public EntityInterpolator(ClientNetConfig cfg)
        {
            _tickSeconds = 1f / cfg.TickHz;
            _maxExtrapolationSeconds = (float)System.Math.Min(cfg.MaxExtrapolationSeconds, 3.0 / cfg.SnapshotHz);
        }

        public void Push(uint tick, in SnapshotEntity e)
        {
            int s = e.EntityId;
            if (s >= MaxSlots)
            {
                return;
            }
            bool tp = (e.Flags & SnapshotFlags.EntTeleport) != 0;
            if (tp)
            {
                _count[s] = 0;
                _head[s] = 0;
            }
            int i = SlotIndex(s, _head[s]);
            _buf[i] = new Sample { Tick = tick, E = e, Teleport = tp };
            _head[s] = (_head[s] + 1) % Cap;
            if (_count[s] < Cap)
            {
                _count[s]++;
            }
            _ever[s] = true;
            _pendingRemove[s] = false;
        }

        public void MarkRemoved(ushort slot, uint tick)
        {
            if (slot >= MaxSlots)
            {
                return;
            }
            _pendingRemove[slot] = true;
            _removeAt[slot] = tick;
        }

        public bool TrySample(ushort slot, uint renderTick, float extraFrac, out NetViewEntity view)
        {
            view = default;
            view.Slot = slot;
            if (slot >= MaxSlots)
            {
                return false;
            }
            if (_pendingRemove[slot] && !TickMath.TickGreater(_removeAt[slot], renderTick))
            {
                _count[slot] = 0;
                _ever[slot] = false;
                _pendingRemove[slot] = false;
                return false;
            }
            if (_count[slot] < 2)
            {
                return false;
            }
            GetBounds(slot, out int oldest, out int newest);
            Sample a = _buf[SlotIndex(slot, oldest)];
            Sample b = _buf[SlotIndex(slot, newest)];
            if (a.Teleport || b.Teleport)
            {
                Fill(ref view, in b.E, slot, true);
                view.Visible = true;
                return true;
            }

            uint rt = renderTick;
            if (TickMath.TickGreater(a.Tick, rt))
            {
                Fill(ref view, in a.E, slot, false);
                view.Visible = true;
                return true;
            }

            Sample s0 = a;
            Sample s1 = b;
            bool found = false;
            for (int n = 0; n < _count[slot] - 1; n++)
            {
                int i0 = (oldest + n) % Cap;
                int i1 = (oldest + n + 1) % Cap;
                Sample x = _buf[SlotIndex(slot, i0)];
                Sample y = _buf[SlotIndex(slot, i1)];
                if (!TickMath.TickGreater(x.Tick, rt) && TickMath.TickGreater(y.Tick, rt))
                {
                    s0 = x;
                    s1 = y;
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                float ahead = TickMath.SignedDelta(rt, b.Tick) + extraFrac;
                if (ahead <= 0)
                {
                    Fill(ref view, in b.E, slot, false);
                    view.Visible = true;
                    return true;
                }
                float dt = System.Math.Min(ahead * _tickSeconds, _maxExtrapolationSeconds);
                float decay = 1f - dt / _maxExtrapolationSeconds;
                // Integral of v(t) = v0 * (1 - t / limit). Hold the endpoint after the limit.
                float distanceTime = dt * (1f - 0.5f * dt / _maxExtrapolationSeconds);
                Fill(ref view, in b.E, slot, false);
                view.X += b.E.VelX * distanceTime;
                view.Y += b.E.VelY * distanceTime;
                view.Z += b.E.VelZ * distanceTime;
                view.VelX *= decay;
                view.VelY *= decay;
                view.VelZ *= decay;
                view.Visible = true;
                return true;
            }

            int span = TickMath.SignedDelta(s1.Tick, s0.Tick);
            float u = 0f;
            if (span > 0)
            {
                u = (TickMath.SignedDelta(rt, s0.Tick) + extraFrac) / span;
            }
            if (u < 0f)
            {
                u = 0f;
            }
            if (u > 1f)
            {
                u = 1f;
            }
            view.Visible = true;
            view.IsLocal = false;
            bool veh = (s0.E.Flags & SnapshotFlags.EntVehicle) != 0 || (s1.E.Flags & SnapshotFlags.EntVehicle) != 0;
            view.IsProjectile = (s1.E.Flags & SnapshotFlags.EntProjectile) != 0;
            view.IsProp = (s1.E.Flags & SnapshotFlags.EntProp) != 0;
            if (veh)
            {
                float dtSpan = span * _tickSeconds;
                view.IsVehicle = true;
                view.X = SimMath.Hermite(s0.E.PosX, s0.E.VelX, s1.E.PosX, s1.E.VelX, u, dtSpan);
                view.Y = SimMath.Hermite(s0.E.PosY, s0.E.VelY, s1.E.PosY, s1.E.VelY, u, dtSpan);
                view.Z = SimMath.Hermite(s0.E.PosZ, s0.E.VelZ, s1.E.PosZ, s1.E.VelZ, u, dtSpan);
                SimQuat q = SimMath.SlerpQuat(
                    new SimQuat(s0.E.Qx, s0.E.Qy, s0.E.Qz, s0.E.Qw),
                    new SimQuat(s1.E.Qx, s1.E.Qy, s1.E.Qz, s1.E.Qw),
                    u);
                view.Qx = q.X;
                view.Qy = q.Y;
                view.Qz = q.Z;
                view.Qw = q.W;
                view.Yaw = SimMath.YawFromQuat(q);
                view.Steer = s0.E.Steer + (s1.E.Steer - s0.E.Steer) * u;
            }
            else
            {
                view.X = s0.E.PosX + (s1.E.PosX - s0.E.PosX) * u;
                view.Y = s0.E.PosY + (s1.E.PosY - s0.E.PosY) * u;
                view.Z = s0.E.PosZ + (s1.E.PosZ - s0.E.PosZ) * u;
                view.Yaw = LerpAngle(s0.E.Yaw, s1.E.Yaw, u);
            }
            view.VelX = s0.E.VelX + (s1.E.VelX - s0.E.VelX) * u;
            view.VelY = s0.E.VelY + (s1.E.VelY - s0.E.VelY) * u;
            view.VelZ = s0.E.VelZ + (s1.E.VelZ - s0.E.VelZ) * u;
            view.MoveState = s1.E.MoveState;
            view.SeatIndex = s1.E.SeatIndex;
            view.SeatVehicleSlot = s1.E.SeatVehicleSlot;
            return true;
        }

        public int BufferCount(ushort slot)
        {
            return slot < MaxSlots ? _count[slot] : 0;
        }

        static void Fill(ref NetViewEntity view, in SnapshotEntity e, ushort slot, bool teleport)
        {
            view.Slot = slot;
            view.Visible = true;
            view.Teleport = teleport;
            view.X = e.PosX;
            view.Y = e.PosY;
            view.Z = e.PosZ;
            view.Yaw = e.Yaw;
            view.Qx = e.Qx;
            view.Qy = e.Qy;
            view.Qz = e.Qz;
            view.Qw = e.Qw;
            view.IsVehicle = (e.Flags & SnapshotFlags.EntVehicle) != 0;
            view.IsProjectile = (e.Flags & SnapshotFlags.EntProjectile) != 0;
            view.IsProp = (e.Flags & SnapshotFlags.EntProp) != 0;
            view.Steer = e.Steer;
            view.SeatIndex = e.SeatIndex;
            view.SeatVehicleSlot = e.SeatVehicleSlot;
            view.HardCorrection = (e.Flags & SnapshotFlags.EntHardCorrection) != 0;
            view.VelX = e.VelX;
            view.VelY = e.VelY;
            view.VelZ = e.VelZ;
            view.MoveState = e.MoveState;
        }

        void GetBounds(int slot, out int oldest, out int newest)
        {
            int c = _count[slot];
            newest = (_head[slot] + Cap - 1) % Cap;
            oldest = (_head[slot] + Cap - c) % Cap;
        }

        static int SlotIndex(int slot, int i)
        {
            return slot * Cap + i;
        }

        static float LerpAngle(float a, float b, float t)
        {
            float d = b - a;
            while (d > Quantize.Pi)
            {
                d -= Quantize.Tau;
            }
            while (d < -Quantize.Pi)
            {
                d += Quantize.Tau;
            }
            return a + d * t;
        }
    }
}
