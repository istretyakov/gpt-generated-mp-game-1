namespace Game.Sim
{
    public enum MoveState : byte
    {
        Idle = 0,
        Walk = 1,
        Run = 2,
        Sprint = 3,
        Airborne = 4,
        Seated = 5,
        Dead = 6
    }

    public enum SimEventKind : byte
    {
        None = 0,
        FallDamage = 1,
        Landed = 2,
        Died = 3,
        SeatChanged = 4,
        VehicleDestroyed = 5,
        ExitDamage = 6,
        Shot = 7,
        HitConfirm = 8,
        Impact = 9,
        Explosion = 10,
        PropDestroyed = 11
    }

    public struct PlayerState
    {
        public EntityId Id;
        public bool Occupied;
        public SimVec3 Position;
        public SimVec3 Velocity;
        public float Yaw;
        public float Pitch;
        public MoveState MoveState;
        public float Hp;
        public bool Grounded;
        public float CoyoteS;
        public float JumpBufferS;
        public float TakeoffHoriz;
        public ushort SeatVehicleSlot;
        public byte SeatIndex;
        public uint PlayerSeed;
        public float PeakFallSpeed;
        public byte Gait;
        public ushort Generation;
        public bool BlockDriverSeat;
        public byte WeaponId;
        public byte Ammo0;
        public byte Ammo1;
        public byte Ammo2;
        public byte Ammo3;
        public ushort FireCooldown;
        public ushort ReloadRemain;
        public uint ShotIndex;
        public byte BloomShots;
    }

    public struct VehicleState
    {
        public bool Occupied;
        public EntityId Id;
        public ushort Generation;
        public SimVec3 Position;
        public SimQuat Orientation;
        public SimVec3 Velocity;
        public SimVec3 AngularVelocity;
        public float SteerAngle;
        public float Hp;
        public float EngineRpm;
        public float WheelTravel0;
        public float WheelTravel1;
        public float WheelTravel2;
        public float WheelTravel3;
        public ushort Seat0;
        public ushort Seat1;
        public ushort Seat2;
        public ushort Seat3;
        public bool Sleeping;
        public bool HardCorrection;
    }

    public struct ProjectileState
    {
        public bool Occupied;
        public EntityId Id;
        public ushort Generation;
        public ushort Shooter;
        public uint ShotIndex;
        public byte WeaponId;
        public SimVec3 Position;
        public SimVec3 Velocity;
        public ushort LifeTicks;
    }

    public struct PropState
    {
        public bool Occupied;
        public EntityId Id;
        public ushort Generation;
        public SimVec3 Position;
        public SimVec3 Half;
        public float Hp;
    }

    public struct WorldState
    {
        public int Tick;
        public int ActivePlayerCount;
        public ushort[] ActivePlayerSlots;
        public int ActiveVehicleCount;
        public ushort[] ActiveVehicleSlots;
        public int ActiveProjectileCount;
        public ushort[] ActiveProjectileSlots;
        public int ActivePropCount;
        public ushort[] ActivePropSlots;
        public PlayerState[] Players;
        public VehicleState[] Vehicles;
        public ProjectileState[] Projectiles;
        public PropState[] Props;
        public Pcg32 WorldRng;

        public static WorldState Create()
        {
            return new WorldState
            {
                ActivePlayerSlots = new ushort[SimLimits.MaxPlayers],
                ActiveVehicleSlots = new ushort[SimLimits.MaxVehicles],
                ActiveProjectileSlots = new ushort[SimLimits.MaxProjectiles],
                ActivePropSlots = new ushort[SimLimits.MaxProps],
                Players = new PlayerState[SimLimits.MaxPlayers],
                Vehicles = new VehicleState[SimLimits.MaxVehicles],
                Projectiles = new ProjectileState[SimLimits.MaxProjectiles],
                Props = new PropState[SimLimits.MaxProps]
            };
        }

        public void CopyFrom(in WorldState src)
        {
            Tick = src.Tick;
            ActivePlayerCount = src.ActivePlayerCount;
            ActiveVehicleCount = src.ActiveVehicleCount;
            ActiveProjectileCount = src.ActiveProjectileCount;
            ActivePropCount = src.ActivePropCount;
            WorldRng = src.WorldRng;
            EnsureBuffers();
            if (src.Players == null)
            {
                return;
            }
            for (int i = 0; i < SimLimits.MaxPlayers; i++)
            {
                Players[i] = src.Players[i];
                ActivePlayerSlots[i] = src.ActivePlayerSlots[i];
            }
            if (src.Vehicles != null)
            {
                for (int i = 0; i < SimLimits.MaxVehicles; i++)
                {
                    Vehicles[i] = src.Vehicles[i];
                    if (src.ActiveVehicleSlots != null)
                    {
                        ActiveVehicleSlots[i] = src.ActiveVehicleSlots[i];
                    }
                }
            }
            if (src.Projectiles != null)
            {
                for (int i = 0; i < SimLimits.MaxProjectiles; i++)
                {
                    Projectiles[i] = src.Projectiles[i];
                    if (src.ActiveProjectileSlots != null)
                    {
                        ActiveProjectileSlots[i] = src.ActiveProjectileSlots[i];
                    }
                }
            }
            if (src.Props != null)
            {
                for (int i = 0; i < SimLimits.MaxProps; i++)
                {
                    Props[i] = src.Props[i];
                    if (src.ActivePropSlots != null)
                    {
                        ActivePropSlots[i] = src.ActivePropSlots[i];
                    }
                }
            }
        }

        public void EnsureBuffers()
        {
            if (ActivePlayerSlots == null)
            {
                ActivePlayerSlots = new ushort[SimLimits.MaxPlayers];
            }
            if (ActiveVehicleSlots == null)
            {
                ActiveVehicleSlots = new ushort[SimLimits.MaxVehicles];
            }
            if (ActiveProjectileSlots == null)
            {
                ActiveProjectileSlots = new ushort[SimLimits.MaxProjectiles];
            }
            if (ActivePropSlots == null)
            {
                ActivePropSlots = new ushort[SimLimits.MaxProps];
            }
            if (Players == null)
            {
                Players = new PlayerState[SimLimits.MaxPlayers];
            }
            if (Vehicles == null)
            {
                Vehicles = new VehicleState[SimLimits.MaxVehicles];
            }
            if (Projectiles == null)
            {
                Projectiles = new ProjectileState[SimLimits.MaxProjectiles];
            }
            if (Props == null)
            {
                Props = new PropState[SimLimits.MaxProps];
            }
        }
    }

    public struct SimEvent
    {
        public SimEventKind Kind;
        public int Tick;
        public ushort Slot;
        public ushort Target;
        public float Amount;
        public byte Weapon;
        public byte Zone;
        public uint ShotIndex;
        public float Ox, Oy, Oz;
        public float Dx, Dy, Dz;
        public bool Replayed;
    }
}
