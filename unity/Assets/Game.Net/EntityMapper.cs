using Game.Protocol;
using Game.Sim;

namespace Game.Net
{
    public static class EntityMapper
    {
        public static SnapshotEntity FromPlayer(in PlayerState p, bool includeController, bool teleport)
        {
            byte seat = p.SeatVehicleSlot == SimLimits.NoSeat ? (byte)4 : p.SeatIndex;
            ushort vslot = p.SeatVehicleSlot == SimLimits.NoSeat ? (ushort)0 : p.SeatVehicleSlot;
            return new SnapshotEntity
            {
                EntityId = p.Id.Slot,
                Generation = (byte)p.Generation,
                ChangeMask = SnapshotFlags.AllGroups,
                Flags = (byte)((teleport ? SnapshotFlags.EntTeleport : 0) |
                               (includeController ? SnapshotFlags.EntController : 0)),
                PosX = p.Position.X,
                PosY = p.Position.Y,
                PosZ = p.Position.Z,
                VelX = p.Velocity.X,
                VelY = p.Velocity.Y,
                VelZ = p.Velocity.Z,
                Yaw = p.Yaw,
                Pitch = p.Pitch,
                MoveState = (byte)p.MoveState,
                Gait = p.Gait,
                Hp = p.Hp,
                Grounded = p.Grounded,
                WeaponId = p.WeaponId,
                Ammo = CombatAmmo(in p),
                Ammo1 = p.Ammo1,
                Ammo2 = p.Ammo2,
                Ammo3 = p.Ammo3,
                FireCooldown = p.FireCooldown,
                ReloadRemain = p.ReloadRemain,
                ShotIndex = p.ShotIndex,
                Bloom = p.BloomShots,
                CoyoteS = p.CoyoteS,
                JumpBufferS = p.JumpBufferS,
                TakeoffHoriz = p.TakeoffHoriz,
                PeakFallSpeed = p.PeakFallSpeed,
                SeatIndex = seat,
                SeatVehicleSlot = vslot
            };
        }

        public static SnapshotEntity FromVehicle(in VehicleState v, ushort slot, bool includeController)
        {
            byte fl = SnapshotFlags.EntVehicle;
            if (includeController)
            {
                fl |= SnapshotFlags.EntController;
            }
            if (v.HardCorrection)
            {
                fl |= SnapshotFlags.EntHardCorrection;
            }
            return new SnapshotEntity
            {
                EntityId = SimLimits.VehicleEntityId(slot),
                Generation = (byte)v.Generation,
                ChangeMask = SnapshotFlags.AllGroups,
                Flags = fl,
                PosX = v.Position.X,
                PosY = v.Position.Y,
                PosZ = v.Position.Z,
                VelX = v.Velocity.X,
                VelY = v.Velocity.Y,
                VelZ = v.Velocity.Z,
                Qx = v.Orientation.X,
                Qy = v.Orientation.Y,
                Qz = v.Orientation.Z,
                Qw = v.Orientation.W,
                Yaw = SimMath.YawFromQuat(v.Orientation),
                AngVelX = v.AngularVelocity.X,
                AngVelY = v.AngularVelocity.Y,
                AngVelZ = v.AngularVelocity.Z,
                Steer = v.SteerAngle,
                VehHp = v.Hp,
                Hp = v.Hp,
                EngineRpm = v.EngineRpm
            };
        }

        public static void ApplyToPlayer(in SnapshotEntity e, ref PlayerState p)
        {
            p.Occupied = true;
            p.Id = new EntityId(e.EntityId, e.Generation);
            p.Generation = e.Generation;
            if ((e.ChangeMask & SnapshotFlags.Transform) != 0 || e.ChangeMask == 0)
            {
                p.Position = new SimVec3(e.PosX, e.PosY, e.PosZ);
                p.Yaw = e.Yaw;
                p.Pitch = e.Pitch;
            }
            if ((e.ChangeMask & SnapshotFlags.Velocity) != 0 || e.ChangeMask == SnapshotFlags.AllGroups)
            {
                p.Velocity = new SimVec3(e.VelX, e.VelY, e.VelZ);
            }
            if ((e.ChangeMask & SnapshotFlags.Combat) != 0 || e.ChangeMask == SnapshotFlags.AllGroups)
            {
                p.MoveState = (MoveState)e.MoveState;
                p.Grounded = e.Grounded;
                p.WeaponId = e.WeaponId;
                SetCombatAmmo(ref p, e);
            }
            if ((e.ChangeMask & SnapshotFlags.Health) != 0 || e.ChangeMask == SnapshotFlags.AllGroups)
            {
                p.Hp = e.Hp;
            }
            if ((e.ChangeMask & SnapshotFlags.Seat) != 0 || e.ChangeMask == SnapshotFlags.AllGroups)
            {
                p.SeatIndex = e.SeatIndex;
                p.SeatVehicleSlot = e.SeatIndex == 4 ? SimLimits.NoSeat : e.SeatVehicleSlot;
            }
            if ((e.ChangeMask & SnapshotFlags.Cosmetic) != 0 || e.ChangeMask == SnapshotFlags.AllGroups)
            {
                p.Gait = e.Gait;
            }
            if ((e.Flags & SnapshotFlags.EntController) != 0)
            {
                p.CoyoteS = e.CoyoteS;
                p.JumpBufferS = e.JumpBufferS;
                p.TakeoffHoriz = e.TakeoffHoriz;
                p.PeakFallSpeed = e.PeakFallSpeed;
                p.Ammo1 = e.Ammo1;
                p.Ammo2 = e.Ammo2;
                p.Ammo3 = e.Ammo3;
                p.FireCooldown = e.FireCooldown;
                p.ReloadRemain = e.ReloadRemain;
                p.ShotIndex = e.ShotIndex;
                p.BloomShots = e.Bloom;
            }
        }

        static byte CombatAmmo(in PlayerState p)
        {
            if (p.WeaponId == 1) return p.Ammo1;
            if (p.WeaponId == 2) return p.Ammo2;
            if (p.WeaponId == 3) return p.Ammo3;
            return p.Ammo0;
        }

        static void SetCombatAmmo(ref PlayerState p, in SnapshotEntity e)
        {
            if (p.WeaponId == 1) p.Ammo1 = e.Ammo;
            else if (p.WeaponId == 2) p.Ammo2 = e.Ammo;
            else if (p.WeaponId == 3) p.Ammo3 = e.Ammo;
            else p.Ammo0 = e.Ammo;
        }

        public static void QuantizeInPlace(ref PlayerState p)
        {
            p.Position = new SimVec3(Quantize.SnapPosX(p.Position.X), Quantize.SnapPosY(p.Position.Y), Quantize.SnapPosZ(p.Position.Z));
            p.Velocity = new SimVec3(Quantize.SnapVel(p.Velocity.X), Quantize.SnapVel(p.Velocity.Y), Quantize.SnapVel(p.Velocity.Z));
            p.Yaw = Quantize.SnapYaw(p.Yaw);
            p.Pitch = Quantize.SnapPitch(p.Pitch);
            p.Hp = Quantize.HpFrom(Quantize.Hp(p.Hp));
        }

        public static void ApplyToVehicle(in SnapshotEntity e, ref VehicleState v)
        {
            v.Occupied = true;
            ushort slot = SimLimits.VehicleSlotFromEntity(e.EntityId);
            v.Id = new EntityId(e.EntityId, e.Generation);
            v.Generation = e.Generation;
            v.Position = new SimVec3(e.PosX, e.PosY, e.PosZ);
            v.Orientation = new SimQuat(e.Qx, e.Qy, e.Qz, e.Qw);
            v.Velocity = new SimVec3(e.VelX, e.VelY, e.VelZ);
            v.AngularVelocity = new SimVec3(e.AngVelX, e.AngVelY, e.AngVelZ);
            v.SteerAngle = e.Steer;
            v.Hp = e.VehHp > 0f ? e.VehHp : e.Hp;
            v.EngineRpm = e.EngineRpm;
            v.HardCorrection = (e.Flags & SnapshotFlags.EntHardCorrection) != 0;
            _ = slot;
        }

        public static SnapshotEntity FromProjectile(in ProjectileState p, ushort slot)
        {
            return new SnapshotEntity
            {
                EntityId = SimLimits.ProjectileEntityId(slot),
                Generation = (byte)p.Generation,
                ChangeMask = (byte)(SnapshotFlags.Transform | SnapshotFlags.Velocity | SnapshotFlags.Combat),
                Flags = SnapshotFlags.EntProjectile,
                PosX = p.Position.X,
                PosY = p.Position.Y,
                PosZ = p.Position.Z,
                VelX = p.Velocity.X,
                VelY = p.Velocity.Y,
                VelZ = p.Velocity.Z,
                WeaponId = p.WeaponId,
                ShotIndex = p.ShotIndex,
                Shooter = p.Shooter
            };
        }

        public static SnapshotEntity FromProp(in PropState r, ushort slot)
        {
            return new SnapshotEntity
            {
                EntityId = SimLimits.PropEntityId(slot),
                Generation = (byte)r.Generation,
                ChangeMask = (byte)(SnapshotFlags.Transform | SnapshotFlags.Velocity | SnapshotFlags.Health),
                Flags = SnapshotFlags.EntProp,
                PosX = r.Position.X,
                PosY = r.Position.Y,
                PosZ = r.Position.Z,
                VelX = r.Half.X,
                VelY = r.Half.Y,
                VelZ = r.Half.Z,
                Hp = r.Hp
            };
        }

        public static void QuantizeVehicle(ref VehicleState v)
        {
            v.Position = new SimVec3(Quantize.SnapPosX(v.Position.X), Quantize.SnapPosY(v.Position.Y), Quantize.SnapPosZ(v.Position.Z));
            v.Velocity = new SimVec3(Quantize.SnapVel(v.Velocity.X), Quantize.SnapVel(v.Velocity.Y), Quantize.SnapVel(v.Velocity.Z));
            v.AngularVelocity = new SimVec3(Quantize.SnapAngVel(v.AngularVelocity.X), Quantize.SnapAngVel(v.AngularVelocity.Y), Quantize.SnapAngVel(v.AngularVelocity.Z));
            v.Hp = Quantize.VehHpFrom(Quantize.VehHp(v.Hp));
        }

        public static float PosError(in PlayerState a, in SnapshotEntity b)
        {
            float dx = Quantize.SnapPosX(a.Position.X) - b.PosX;
            float dy = Quantize.SnapPosY(a.Position.Y) - b.PosY;
            float dz = Quantize.SnapPosZ(a.Position.Z) - b.PosZ;
            return (float)System.Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        public static float VelError(in PlayerState a, in SnapshotEntity b)
        {
            float dx = Quantize.SnapVel(a.Velocity.X) - b.VelX;
            float dy = Quantize.SnapVel(a.Velocity.Y) - b.VelY;
            float dz = Quantize.SnapVel(a.Velocity.Z) - b.VelZ;
            return (float)System.Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        public static float YawErrorDeg(in PlayerState a, in SnapshotEntity b)
        {
            float d = Quantize.SnapYaw(a.Yaw) - b.Yaw;
            while (d > Quantize.Pi)
            {
                d -= Quantize.Tau;
            }
            while (d < -Quantize.Pi)
            {
                d += Quantize.Tau;
            }
            return d * (180f / Quantize.Pi);
        }
    }
}
