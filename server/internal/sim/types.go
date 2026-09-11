package sim

import "mpgame/server/internal/simmath"

const (
	MaxPlayers     = 64
	MaxVehicles    = 64
	MaxProjectiles = 256
	MaxProps       = 1024
	MaxEvents      = 64
	MaxPlanes      = 16
	MaxNetProjectiles = 32
	MaxNetProps       = 32
	HitboxHistoryCap  = 64
	VehicleEntityBase    uint16 = 64
	ProjectileEntityBase uint16 = 128
	PropEntityBase       uint16 = 160
	MaxEntities          = 192

	ButtonJump       uint16 = 1
	ButtonSprint     uint16 = 2
	ButtonFire       uint16 = 4
	ButtonAltFire    uint16 = 8
	ButtonReload     uint16 = 16
	ButtonInteract   uint16 = 32
	ButtonHandbrake  uint16 = 64
	ButtonHorn       uint16 = 128
	ButtonSwitchSeat uint16 = 256
	ButtonCrouch     uint16 = 512

	MoveIdle     uint8 = 0
	MoveWalk     uint8 = 1
	MoveRun      uint8 = 2
	MoveSprint   uint8 = 3
	MoveAirborne uint8 = 4
	MoveSeated   uint8 = 5
	MoveDead     uint8 = 6

	EvNone              uint8 = 0
	EvFallDamage        uint8 = 1
	EvLanded            uint8 = 2
	EvDied              uint8 = 3
	EvSeatChanged       uint8 = 4
	EvVehicleDestroyed  uint8 = 5
	EvExitDamage        uint8 = 6
	EvShot              uint8 = 7
	EvHitConfirm        uint8 = 8
	EvImpact            uint8 = 9
	EvExplosion         uint8 = 10
	EvPropDestroyed     uint8 = 11

	ZoneNone         uint8 = 0
	ZoneHead         uint8 = 1
	ZoneTorso        uint8 = 2
	ZoneLimb         uint8 = 3
	ZoneVehicleBody  uint8 = 4
	ZoneVehicleWheel uint8 = 5
	ZoneProp         uint8 = 6
	ZoneWorld        uint8 = 7

	NoSeat uint16 = 0xFFFF
)

func VehicleEntityId(slot uint16) uint16 {
	return VehicleEntityBase + slot
}

func VehicleSlotFromEntity(id uint16) uint16 {
	return id - VehicleEntityBase
}

func IsVehicleEntity(id uint16) bool {
	return id >= VehicleEntityBase && id < VehicleEntityBase+MaxVehicles
}

func ProjectileEntityId(slot uint16) uint16 {
	return ProjectileEntityBase + slot
}

func ProjectileSlotFromEntity(id uint16) uint16 {
	return id - ProjectileEntityBase
}

func IsProjectileEntity(id uint16) bool {
	return id >= ProjectileEntityBase && id < ProjectileEntityBase+MaxNetProjectiles
}

func PropEntityId(slot uint16) uint16 {
	return PropEntityBase + slot
}

func PropSlotFromEntity(id uint16) uint16 {
	return id - PropEntityBase
}

func IsPropEntity(id uint16) bool {
	return id >= PropEntityBase && id < PropEntityBase+MaxNetProps
}

type EntityId struct {
	Slot       uint16
	Generation uint16
}

type InputCommand struct {
	Tick       uint32
	MoveX      int8
	MoveY      int8
	YawQ       uint16
	PitchQ     uint16
	Buttons    uint16
	WeaponSlot uint8
}

type InputSet struct {
	Count    uint8
	Slots    [MaxPlayers]uint16
	Commands [MaxPlayers]InputCommand
}

type Event struct {
	Kind      uint8
	Tick      uint32
	Slot      uint16
	Target    uint16
	Amount    float32
	Weapon    uint8
	Zone      uint8
	ShotIndex uint32
	Ox, Oy, Oz float32
	Dx, Dy, Dz float32
	Replayed  bool
}

type PlayerState struct {
	Id               EntityId
	Occupied         bool
	Position         simmath.Vec3
	Velocity         simmath.Vec3
	Yaw              float32
	Pitch            float32
	MoveState        uint8
	Hp               float32
	Grounded         bool
	CoyoteS          float32
	JumpBufferS      float32
	TakeoffHoriz     float32
	SeatVehicleSlot  uint16
	SeatIndex        uint8
	PlayerSeed       uint32
	PeakFallSpeed    float32
	Gait             uint8
	Generation       uint16
	BlockDriverSeat  bool
	WeaponId         uint8
	Ammo0, Ammo1, Ammo2, Ammo3 uint8
	FireCooldown     uint16
	ReloadRemain     uint16
	ShotIndex        uint32
	BloomShots       uint8
}

type VehicleState struct {
	Occupied         bool
	Id               EntityId
	Generation       uint16
	Position         simmath.Vec3
	Orientation      simmath.Quat
	Velocity         simmath.Vec3
	AngularVelocity  simmath.Vec3
	SteerAngle       float32
	Hp               float32
	EngineRpm        float32
	WheelTravel0     float32
	WheelTravel1     float32
	WheelTravel2     float32
	WheelTravel3     float32
	Seat0            uint16
	Seat1            uint16
	Seat2            uint16
	Seat3            uint16
	Sleeping         bool
	HardCorrection   bool
	DeniedDriverMask uint64
}

type ProjectileState struct {
	Occupied   bool
	Id         EntityId
	Generation uint16
	Shooter    uint16
	ShotIndex  uint32
	WeaponId   uint8
	Position   simmath.Vec3
	Velocity   simmath.Vec3
	LifeTicks  uint16
}

type PropState struct {
	Occupied   bool
	Id         EntityId
	Generation uint16
	Position   simmath.Vec3
	Half       simmath.Vec3
	Hp         float32
}

type WorldState struct {
	Tick               uint32
	ActivePlayerCount  int
	ActivePlayerSlots  [MaxPlayers]uint16
	ActiveVehicleCount int
	ActiveVehicleSlots [MaxVehicles]uint16
	ActiveProjectileCount int
	ActiveProjectileSlots [MaxProjectiles]uint16
	ActivePropCount    int
	ActivePropSlots    [MaxProps]uint16
	Players            [MaxPlayers]PlayerState
	Vehicles           [MaxVehicles]VehicleState
	Projectiles        [MaxProjectiles]ProjectileState
	Props              [MaxProps]PropState
	WorldRng           simmath.PCG32
}

type Simulation interface {
	Tick() uint32
	Step(inputs InputSet)
	Save(dst *WorldState)
	Restore(src *WorldState)
	DrainEvents(dst *[]Event)
}
