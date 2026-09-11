namespace Game.Protocol
{
    public static class SnapshotFlags
    {
        public const byte Full = 1;
        public const byte Overloaded = 2;

        public const byte Transform = 1;
        public const byte Velocity = 2;
        public const byte Combat = 4;
        public const byte Health = 8;
        public const byte Seat = 16;
        public const byte Cosmetic = 32;
        public const byte AllGroups = Transform | Velocity | Combat | Health | Seat | Cosmetic;

        public const byte EntTeleport = 1;
        public const byte EntCoarse = 2;
        public const byte EntController = 4;
        public const byte EntVehicle = 8;
        public const byte EntHardCorrection = 16;
        public const byte EntProjectile = 32;
        public const byte EntProp = 64;

        public const byte RemovedDestroyed = 0;
        public const byte RemovedLeftRelevancy = 1;
    }

    public struct SnapshotEntity
    {
        public ushort EntityId;
        public byte Generation;
        public byte ChangeMask;
        public byte Flags;
        public float PosX, PosY, PosZ;
        public float VelX, VelY, VelZ;
        public float Yaw, Pitch;
        public byte MoveState;
        public byte Gait;
        public float Hp;
        public bool Grounded;
        public float CoyoteS;
        public float JumpBufferS;
        public float TakeoffHoriz;
        public float PeakFallSpeed;
        public byte SeatIndex;
        public ushort SeatVehicleSlot;
        public float Qx, Qy, Qz, Qw;
        public float AngVelX, AngVelY, AngVelZ;
        public float Steer;
        public float VehHp;
        public float EngineRpm;
        public byte WeaponId;
        public byte Ammo;
        public byte Ammo1, Ammo2, Ammo3;
        public ushort FireCooldown;
        public ushort ReloadRemain;
        public uint ShotIndex;
        public byte Bloom;
        public ushort Shooter;
    }

    public struct SnapshotRemoved
    {
        public ushort EntityId;
        public byte Generation;
        public byte Reason;
    }

    public sealed class SnapshotMessage
    {
        public uint ServerTick;
        public uint BaselineTick;
        public uint AckedInputTick;
        public sbyte InputBufferHealth;
        public byte Flags;
        public int EntityCount;
        public readonly SnapshotEntity[] Entities = new SnapshotEntity[192];
        public int RemovedCount;
        public readonly SnapshotRemoved[] Removed = new SnapshotRemoved[128];

        public void Clear()
        {
            EntityCount = 0;
            RemovedCount = 0;
        }
    }

    public static class SnapshotPayload
    {
        public static void WriteMessage(BitWriter w, SnapshotMessage msg)
        {
            w.WriteBits(MessageId.Snapshot, 8);
            var header = new Snapshot
            {
                ServerTick = msg.ServerTick,
                BaselineTick = msg.BaselineTick,
                AckedInputTick = msg.AckedInputTick,
                InputBufferHealth = msg.InputBufferHealth,
                Flags = msg.Flags,
                EntityCount = (ushort)msg.EntityCount
            };
            header.Encode(w);
            for (int i = 0; i < msg.EntityCount; i++)
            {
                WriteEntity(w, in msg.Entities[i]);
            }
            w.WriteBits((ushort)msg.RemovedCount, 16);
            for (int i = 0; i < msg.RemovedCount; i++)
            {
                w.WriteBits(msg.Removed[i].EntityId, 16);
                w.WriteBits(msg.Removed[i].Generation, 8);
                w.WriteBits(msg.Removed[i].Reason, 8);
            }
        }

        public static bool TryReadMessage(ref BitReader r, SnapshotMessage msg)
        {
            msg.Clear();
            if (!r.TryReadBits(8, out var id) || id != MessageId.Snapshot)
            {
                return false;
            }
            if (!Snapshot.TryDecode(ref r, out var header))
            {
                return false;
            }
            msg.ServerTick = header.ServerTick;
            msg.BaselineTick = header.BaselineTick;
            msg.AckedInputTick = header.AckedInputTick;
            msg.InputBufferHealth = header.InputBufferHealth;
            msg.Flags = header.Flags;
            int n = header.EntityCount;
            if (n > msg.Entities.Length)
            {
                return false;
            }
            msg.EntityCount = n;
            for (int i = 0; i < n; i++)
            {
                if (!TryReadEntity(ref r, out msg.Entities[i]))
                {
                    return false;
                }
            }
            if (!r.TryReadBits(16, out var rc))
            {
                return false;
            }
            int rn = (int)rc;
            if (rn > msg.Removed.Length)
            {
                return false;
            }
            msg.RemovedCount = rn;
            for (int i = 0; i < rn; i++)
            {
                if (!r.TryReadBits(16, out var eid) || !r.TryReadBits(8, out var gen) || !r.TryReadBits(8, out var reason))
                {
                    return false;
                }
                msg.Removed[i] = new SnapshotRemoved
                {
                    EntityId = (ushort)eid,
                    Generation = (byte)gen,
                    Reason = (byte)reason
                };
            }
            return true;
        }

        public static void WriteEntity(BitWriter w, in SnapshotEntity e)
        {
            w.WriteBits(e.EntityId, 16);
            w.WriteBits(e.Generation, 8);
            w.WriteBits(e.ChangeMask, 8);
            w.WriteBits(e.Flags, 8);
            bool coarse = (e.Flags & SnapshotFlags.EntCoarse) != 0;
            bool veh = (e.Flags & SnapshotFlags.EntVehicle) != 0;
            bool proj = (e.Flags & SnapshotFlags.EntProjectile) != 0;
            bool prop = (e.Flags & SnapshotFlags.EntProp) != 0;
            if ((e.ChangeMask & SnapshotFlags.Transform) != 0)
            {
                if (coarse)
                {
                    w.WriteBits(Quantize.PosXZCoarse(e.PosX), Quantize.PosXzCoarseBits);
                    w.WriteBits(Quantize.PosY(e.PosY), Quantize.PosYBits);
                    w.WriteBits(Quantize.PosXZCoarse(e.PosZ), Quantize.PosXzCoarseBits);
                }
                else
                {
                    w.WriteBits(Quantize.PosXZ(e.PosX), Quantize.PosXzBits);
                    w.WriteBits(Quantize.PosY(e.PosY), Quantize.PosYBits);
                    w.WriteBits(Quantize.PosXZ(e.PosZ), Quantize.PosXzBits);
                }
                if (veh)
                {
                    Quantize.QuatSmallestThree(e.Qx, e.Qy, e.Qz, e.Qw, out var qi, out var qa, out var qb, out var qc);
                    w.WriteBits(qi, 2);
                    w.WriteBits(qa, Quantize.QuatCompBits);
                    w.WriteBits(qb, Quantize.QuatCompBits);
                    w.WriteBits(qc, Quantize.QuatCompBits);
                }
                else if (!proj && !prop)
                {
                    w.WriteBits(Quantize.Yaw12(e.Yaw), Quantize.YawBits);
                    w.WriteBits(Quantize.Pitch10(e.Pitch), Quantize.PitchBits);
                }
            }
            if ((e.ChangeMask & SnapshotFlags.Velocity) != 0)
            {
                w.WriteBits(Quantize.Vel(e.VelX), Quantize.VelBits);
                w.WriteBits(Quantize.Vel(e.VelY), Quantize.VelBits);
                w.WriteBits(Quantize.Vel(e.VelZ), Quantize.VelBits);
            }
            if ((e.ChangeMask & SnapshotFlags.Combat) != 0)
            {
                if (proj)
                {
                    w.WriteBits(e.WeaponId, 2);
                    w.WriteBits(e.ShotIndex, 16);
                    w.WriteBits(e.Shooter, 6);
                }
                else
                {
                    w.WriteBits(e.MoveState, Quantize.MoveBits);
                    w.WriteBits(e.Grounded ? 1UL : 0UL, 1);
                    if (!veh && !prop)
                    {
                        w.WriteBits(e.WeaponId, 2);
                        w.WriteBits(e.Ammo, 6);
                    }
                }
            }
            if ((e.ChangeMask & SnapshotFlags.Health) != 0)
            {
                if (veh)
                {
                    w.WriteBits(Quantize.VehHp(e.VehHp), Quantize.VehHpBits);
                }
                else if (!proj)
                {
                    w.WriteBits(Quantize.Hp(e.Hp), Quantize.HpBits);
                }
            }
            if ((e.ChangeMask & SnapshotFlags.Seat) != 0 && !proj && !prop)
            {
                w.WriteBits(e.SeatIndex, Quantize.SeatBits);
                w.WriteBits(e.SeatVehicleSlot, Quantize.VehicleSlotBits);
            }
            if ((e.ChangeMask & SnapshotFlags.Cosmetic) != 0 && !proj && !prop)
            {
                if (veh)
                {
                    w.WriteBits(Quantize.Steer8(e.Steer), Quantize.SteerBits);
                }
                else
                {
                    w.WriteBits(e.Gait, Quantize.MoveBits);
                }
            }
            if ((e.Flags & SnapshotFlags.EntController) != 0 && !proj && !prop)
            {
                if (veh)
                {
                    w.WriteBits(Quantize.AngVel(e.AngVelX), Quantize.AngVelBits);
                    w.WriteBits(Quantize.AngVel(e.AngVelY), Quantize.AngVelBits);
                    w.WriteBits(Quantize.AngVel(e.AngVelZ), Quantize.AngVelBits);
                    w.WriteBits(Quantize.Speed14(e.EngineRpm), Quantize.VelBits);
                }
                else
                {
                    w.WriteBits(Quantize.Time8(e.CoyoteS), 8);
                    w.WriteBits(Quantize.Time8(e.JumpBufferS), 8);
                    w.WriteBits(Quantize.Speed14(e.TakeoffHoriz), Quantize.VelBits);
                    w.WriteBits(Quantize.Vel(e.PeakFallSpeed), Quantize.VelBits);
                    w.WriteBits(e.Ammo1, 6);
                    w.WriteBits(e.Ammo2, 6);
                    w.WriteBits(e.Ammo3, 6);
                    w.WriteBits(e.FireCooldown, 8);
                    w.WriteBits(e.ReloadRemain, 8);
                    w.WriteBits(e.ShotIndex, 16);
                    w.WriteBits(e.Bloom, 8);
                }
            }
        }

        public static bool TryReadEntity(ref BitReader r, out SnapshotEntity e)
        {
            e = default;
            if (!r.TryReadBits(16, out var id) || !r.TryReadBits(8, out var gen) ||
                !r.TryReadBits(8, out var mask) || !r.TryReadBits(8, out var flags))
            {
                return false;
            }
            e.EntityId = (ushort)id;
            e.Generation = (byte)gen;
            e.ChangeMask = (byte)mask;
            e.Flags = (byte)flags;
            bool coarse = (e.Flags & SnapshotFlags.EntCoarse) != 0;
            bool veh = (e.Flags & SnapshotFlags.EntVehicle) != 0;
            bool proj = (e.Flags & SnapshotFlags.EntProjectile) != 0;
            bool prop = (e.Flags & SnapshotFlags.EntProp) != 0;
            if ((e.ChangeMask & SnapshotFlags.Transform) != 0)
            {
                if (coarse)
                {
                    if (!r.TryReadBits(Quantize.PosXzCoarseBits, out var x) ||
                        !r.TryReadBits(Quantize.PosYBits, out var y) ||
                        !r.TryReadBits(Quantize.PosXzCoarseBits, out var z))
                    {
                        return false;
                    }
                    e.PosX = Quantize.PosXZCoarseFrom(x);
                    e.PosY = Quantize.PosYFrom(y);
                    e.PosZ = Quantize.PosXZCoarseFrom(z);
                }
                else
                {
                    if (!r.TryReadBits(Quantize.PosXzBits, out var x) ||
                        !r.TryReadBits(Quantize.PosYBits, out var y) ||
                        !r.TryReadBits(Quantize.PosXzBits, out var z))
                    {
                        return false;
                    }
                    e.PosX = Quantize.PosXZFrom(x);
                    e.PosY = Quantize.PosYFrom(y);
                    e.PosZ = Quantize.PosXZFrom(z);
                }
                if (veh)
                {
                    if (!r.TryReadBits(2, out var qi) ||
                        !r.TryReadBits(Quantize.QuatCompBits, out var qa) ||
                        !r.TryReadBits(Quantize.QuatCompBits, out var qb) ||
                        !r.TryReadBits(Quantize.QuatCompBits, out var qc))
                    {
                        return false;
                    }
                    Quantize.QuatFromSmallestThree(qi, qa, qb, qc, out e.Qx, out e.Qy, out e.Qz, out e.Qw);
                    e.Yaw = 0f;
                }
                else if (!proj && !prop)
                {
                    if (!r.TryReadBits(Quantize.YawBits, out var yaw) || !r.TryReadBits(Quantize.PitchBits, out var pitch))
                    {
                        return false;
                    }
                    e.Yaw = Quantize.Yaw12From(yaw);
                    e.Pitch = Quantize.Pitch10From(pitch);
                }
            }
            if ((e.ChangeMask & SnapshotFlags.Velocity) != 0)
            {
                if (!r.TryReadBits(Quantize.VelBits, out var vx) ||
                    !r.TryReadBits(Quantize.VelBits, out var vy) ||
                    !r.TryReadBits(Quantize.VelBits, out var vz))
                {
                    return false;
                }
                e.VelX = Quantize.VelFrom(vx);
                e.VelY = Quantize.VelFrom(vy);
                e.VelZ = Quantize.VelFrom(vz);
            }
            if ((e.ChangeMask & SnapshotFlags.Combat) != 0)
            {
                if (proj)
                {
                    if (!r.TryReadBits(2, out var wpn) || !r.TryReadBits(16, out var si) || !r.TryReadBits(6, out var sh))
                    {
                        return false;
                    }
                    e.WeaponId = (byte)wpn;
                    e.ShotIndex = (uint)si;
                    e.Shooter = (ushort)sh;
                }
                else
                {
                    if (!r.TryReadBits(Quantize.MoveBits, out var ms) || !r.TryReadBits(1, out var g))
                    {
                        return false;
                    }
                    e.MoveState = (byte)ms;
                    e.Grounded = g != 0;
                    if (!veh && !prop)
                    {
                        if (!r.TryReadBits(2, out var wpn) || !r.TryReadBits(6, out var ammo))
                        {
                            return false;
                        }
                        e.WeaponId = (byte)wpn;
                        e.Ammo = (byte)ammo;
                    }
                }
            }
            if ((e.ChangeMask & SnapshotFlags.Health) != 0)
            {
                if (veh)
                {
                    if (!r.TryReadBits(Quantize.VehHpBits, out var hp))
                    {
                        return false;
                    }
                    e.VehHp = Quantize.VehHpFrom(hp);
                    e.Hp = e.VehHp;
                }
                else if (!proj)
                {
                    if (!r.TryReadBits(Quantize.HpBits, out var hp))
                    {
                        return false;
                    }
                    e.Hp = Quantize.HpFrom(hp);
                }
            }
            if ((e.ChangeMask & SnapshotFlags.Seat) != 0 && !proj && !prop)
            {
                if (!r.TryReadBits(Quantize.SeatBits, out var seat) || !r.TryReadBits(Quantize.VehicleSlotBits, out var vs))
                {
                    return false;
                }
                e.SeatIndex = (byte)seat;
                e.SeatVehicleSlot = (ushort)vs;
            }
            if ((e.ChangeMask & SnapshotFlags.Cosmetic) != 0 && !proj && !prop)
            {
                if (veh)
                {
                    if (!r.TryReadBits(Quantize.SteerBits, out var st))
                    {
                        return false;
                    }
                    e.Steer = Quantize.Steer8From(st);
                }
                else
                {
                    if (!r.TryReadBits(Quantize.MoveBits, out var gait))
                    {
                        return false;
                    }
                    e.Gait = (byte)gait;
                }
            }
            if ((e.Flags & SnapshotFlags.EntController) != 0 && !proj && !prop)
            {
                if (veh)
                {
                    if (!r.TryReadBits(Quantize.AngVelBits, out var ax) ||
                        !r.TryReadBits(Quantize.AngVelBits, out var ay) ||
                        !r.TryReadBits(Quantize.AngVelBits, out var az) ||
                        !r.TryReadBits(Quantize.VelBits, out var rpm))
                    {
                        return false;
                    }
                    e.AngVelX = Quantize.AngVelFrom(ax);
                    e.AngVelY = Quantize.AngVelFrom(ay);
                    e.AngVelZ = Quantize.AngVelFrom(az);
                    e.EngineRpm = Quantize.Speed14From(rpm);
                }
                else
                {
                    if (!r.TryReadBits(8, out var coy) || !r.TryReadBits(8, out var jb) ||
                        !r.TryReadBits(Quantize.VelBits, out var th) || !r.TryReadBits(Quantize.VelBits, out var pf) ||
                        !r.TryReadBits(6, out var a1) || !r.TryReadBits(6, out var a2) || !r.TryReadBits(6, out var a3) ||
                        !r.TryReadBits(8, out var cd) || !r.TryReadBits(8, out var rr) ||
                        !r.TryReadBits(16, out var si) || !r.TryReadBits(8, out var bl))
                    {
                        return false;
                    }
                    e.CoyoteS = Quantize.Time8From(coy);
                    e.JumpBufferS = Quantize.Time8From(jb);
                    e.TakeoffHoriz = Quantize.Speed14From(th);
                    e.PeakFallSpeed = Quantize.VelFrom(pf);
                    e.Ammo1 = (byte)a1;
                    e.Ammo2 = (byte)a2;
                    e.Ammo3 = (byte)a3;
                    e.FireCooldown = (ushort)cd;
                    e.ReloadRemain = (ushort)rr;
                    e.ShotIndex = (uint)si;
                    e.Bloom = (byte)bl;
                }
            }
            return true;
        }

        public static byte DiffMask(in SnapshotEntity a, in SnapshotEntity b)
        {
            byte m = 0;
            if (Quantize.PosXZ(a.PosX) != Quantize.PosXZ(b.PosX) ||
                Quantize.PosY(a.PosY) != Quantize.PosY(b.PosY) ||
                Quantize.PosXZ(a.PosZ) != Quantize.PosXZ(b.PosZ) ||
                Quantize.Yaw12(a.Yaw) != Quantize.Yaw12(b.Yaw) ||
                Quantize.Pitch10(a.Pitch) != Quantize.Pitch10(b.Pitch))
            {
                m |= SnapshotFlags.Transform;
            }
            if (Quantize.Vel(a.VelX) != Quantize.Vel(b.VelX) ||
                Quantize.Vel(a.VelY) != Quantize.Vel(b.VelY) ||
                Quantize.Vel(a.VelZ) != Quantize.Vel(b.VelZ))
            {
                m |= SnapshotFlags.Velocity;
            }
            if (a.MoveState != b.MoveState || a.Grounded != b.Grounded || a.WeaponId != b.WeaponId || a.Ammo != b.Ammo ||
                a.ShotIndex != b.ShotIndex || a.Shooter != b.Shooter)
            {
                m |= SnapshotFlags.Combat;
            }
            if (Quantize.Hp(a.Hp) != Quantize.Hp(b.Hp))
            {
                m |= SnapshotFlags.Health;
            }
            if (a.SeatIndex != b.SeatIndex || a.SeatVehicleSlot != b.SeatVehicleSlot)
            {
                m |= SnapshotFlags.Seat;
            }
            if (a.Gait != b.Gait || Quantize.Steer8(a.Steer) != Quantize.Steer8(b.Steer))
            {
                m |= SnapshotFlags.Cosmetic;
            }
            if ((a.Flags & SnapshotFlags.EntVehicle) != 0)
            {
                if (Quantize.VehHp(a.VehHp) != Quantize.VehHp(b.VehHp))
                {
                    m |= SnapshotFlags.Health;
                }
            }
            return m;
        }

        public static void ApplyDelta(ref SnapshotEntity dst, in SnapshotEntity delta)
        {
            dst.EntityId = delta.EntityId;
            dst.Generation = delta.Generation;
            dst.Flags = delta.Flags;
            if ((delta.ChangeMask & SnapshotFlags.Transform) != 0)
            {
                dst.PosX = delta.PosX;
                dst.PosY = delta.PosY;
                dst.PosZ = delta.PosZ;
                dst.Yaw = delta.Yaw;
                dst.Pitch = delta.Pitch;
                dst.Qx = delta.Qx;
                dst.Qy = delta.Qy;
                dst.Qz = delta.Qz;
                dst.Qw = delta.Qw;
            }
            if ((delta.ChangeMask & SnapshotFlags.Velocity) != 0)
            {
                dst.VelX = delta.VelX;
                dst.VelY = delta.VelY;
                dst.VelZ = delta.VelZ;
            }
            if ((delta.ChangeMask & SnapshotFlags.Combat) != 0)
            {
                dst.MoveState = delta.MoveState;
                dst.Grounded = delta.Grounded;
                dst.WeaponId = delta.WeaponId;
                dst.Ammo = delta.Ammo;
                dst.ShotIndex = delta.ShotIndex;
                dst.Shooter = delta.Shooter;
            }
            if ((delta.ChangeMask & SnapshotFlags.Health) != 0)
            {
                dst.Hp = delta.Hp;
            }
            if ((delta.ChangeMask & SnapshotFlags.Seat) != 0)
            {
                dst.SeatIndex = delta.SeatIndex;
                dst.SeatVehicleSlot = delta.SeatVehicleSlot;
            }
            if ((delta.ChangeMask & SnapshotFlags.Cosmetic) != 0)
            {
                dst.Gait = delta.Gait;
                dst.Steer = delta.Steer;
            }
            if ((delta.Flags & SnapshotFlags.EntController) != 0)
            {
                dst.CoyoteS = delta.CoyoteS;
                dst.JumpBufferS = delta.JumpBufferS;
                dst.TakeoffHoriz = delta.TakeoffHoriz;
                dst.PeakFallSpeed = delta.PeakFallSpeed;
                dst.Ammo1 = delta.Ammo1;
                dst.Ammo2 = delta.Ammo2;
                dst.Ammo3 = delta.Ammo3;
                dst.FireCooldown = delta.FireCooldown;
                dst.ReloadRemain = delta.ReloadRemain;
                dst.ShotIndex = delta.ShotIndex;
                dst.Bloom = delta.Bloom;
                dst.AngVelX = delta.AngVelX;
                dst.AngVelY = delta.AngVelY;
                dst.AngVelZ = delta.AngVelZ;
                dst.EngineRpm = delta.EngineRpm;
            }
            if ((delta.Flags & SnapshotFlags.EntVehicle) != 0)
            {
                dst.Qx = delta.Qx;
                dst.Qy = delta.Qy;
                dst.Qz = delta.Qz;
                dst.Qw = delta.Qw;
                dst.VehHp = delta.VehHp;
            }
            dst.ChangeMask = SnapshotFlags.AllGroups;
        }
    }
}
