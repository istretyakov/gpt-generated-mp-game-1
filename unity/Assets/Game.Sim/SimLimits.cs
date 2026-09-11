namespace Game.Sim
{
    public static class SimLimits
    {
        public const int MaxPlayers = 64;
        public const int MaxVehicles = 64;
        public const int MaxProjectiles = 256;
        public const int MaxProps = 1024;
        public const int MaxNetProjectiles = 32;
        public const int MaxNetProps = 32;
        public const int MaxEventsPerTick = 64;
        public const int MaxCollisionPlanes = 16;
        public const int HitboxHistoryCap = 64;
        public const int WeaponCount = 4;
        public const ushort VehicleEntityBase = 64;
        public const ushort ProjectileEntityBase = 128;
        public const ushort PropEntityBase = 160;
        public const int MaxEntities = 192;
        public const ushort NoSeat = 0xFFFF;

        public static bool IsVehicleEntity(ushort id)
        {
            return id >= VehicleEntityBase && id < VehicleEntityBase + MaxVehicles;
        }

        public static ushort VehicleEntityId(ushort slot)
        {
            return (ushort)(VehicleEntityBase + slot);
        }

        public static ushort VehicleSlotFromEntity(ushort id)
        {
            return (ushort)(id - VehicleEntityBase);
        }

        public static bool IsProjectileEntity(ushort id)
        {
            return id >= ProjectileEntityBase && id < ProjectileEntityBase + MaxNetProjectiles;
        }

        public static ushort ProjectileEntityId(ushort slot)
        {
            return (ushort)(ProjectileEntityBase + slot);
        }

        public static ushort ProjectileSlotFromEntity(ushort id)
        {
            return (ushort)(id - ProjectileEntityBase);
        }

        public static bool IsPropEntity(ushort id)
        {
            return id >= PropEntityBase && id < PropEntityBase + MaxNetProps;
        }

        public static ushort PropEntityId(ushort slot)
        {
            return (ushort)(PropEntityBase + slot);
        }

        public static ushort PropSlotFromEntity(ushort id)
        {
            return (ushort)(id - PropEntityBase);
        }
    }

    public enum WeaponId : byte
    {
        Pistol = 0,
        Rifle = 1,
        Shotgun = 2,
        Launcher = 3
    }

    public enum HitZone : byte
    {
        None = 0,
        Head = 1,
        Torso = 2,
        Limb = 3,
        VehicleBody = 4,
        VehicleWheel = 5,
        Prop = 6,
        World = 7
    }
}
