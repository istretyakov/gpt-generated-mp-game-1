package replication

import (
	"mpgame/server/internal/protocol"
	"mpgame/server/internal/sim"
)

const HistCap = 32

type Hist struct {
	ticks [HistCap]uint32
	ents  [HistCap][sim.MaxEntities]protocol.SnapshotEntity
	count [HistCap]int
	head  int
	n     int
}

func (h *Hist) Store(tick uint32, ents []protocol.SnapshotEntity) {
	i := h.head
	h.ticks[i] = tick
	h.count[i] = len(ents)
	for j := 0; j < len(ents); j++ {
		h.ents[i][j] = ents[j]
	}
	h.head = (h.head + 1) % HistCap
	if h.n < HistCap {
		h.n++
	}
}

func (h *Hist) Get(tick uint32) ([]protocol.SnapshotEntity, bool) {
	for i := 0; i < h.n; i++ {
		if h.ticks[i] == tick {
			n := h.count[i]
			out := make([]protocol.SnapshotEntity, n)
			copy(out, h.ents[i][:n])
			return out, true
		}
	}
	return nil, false
}

func (h *Hist) Has(tick uint32) bool {
	for i := 0; i < h.n; i++ {
		if h.ticks[i] == tick {
			return true
		}
	}
	return false
}

type Encoder struct {
	scratch  [sim.MaxEntities]protocol.SnapshotEntity
	store    [sim.MaxEntities]protocol.SnapshotEntity
	removed  [sim.MaxEntities]protocol.SnapshotRemoved
	w        *protocol.Writer
	buf      []byte
}

func NewEncoder() *Encoder {
	return &Encoder{buf: make([]byte, 0, 1200), w: protocol.NewWriter(nil)}
}

func PlayerEntity(p sim.PlayerState, local bool) protocol.SnapshotEntity {
	seat := uint8(4)
	vslot := uint16(0)
	if p.SeatVehicleSlot != sim.NoSeat {
		seat = p.SeatIndex
		vslot = p.SeatVehicleSlot
	}
	fl := uint8(0)
	if local {
		fl |= protocol.EntController
	}
	return protocol.SnapshotEntity{
		EntityId:      p.Id.Slot,
		Generation:    uint8(p.Generation),
		ChangeMask:    protocol.ChangeAll,
		Flags:         fl,
		PosX:          p.Position.X,
		PosY:          p.Position.Y,
		PosZ:          p.Position.Z,
		VelX:          p.Velocity.X,
		VelY:          p.Velocity.Y,
		VelZ:          p.Velocity.Z,
		Yaw:           p.Yaw,
		Pitch:         p.Pitch,
		MoveState:     p.MoveState,
		Gait:          p.Gait,
		Hp:            p.Hp,
		Grounded:      p.Grounded,
		CoyoteS:       p.CoyoteS,
		JumpBufferS:   p.JumpBufferS,
		TakeoffHoriz:  p.TakeoffHoriz,
		PeakFallSpeed: p.PeakFallSpeed,
		WeaponId:      p.WeaponId,
		Ammo:          combatAmmo(p),
		Ammo1:         p.Ammo1,
		Ammo2:         p.Ammo2,
		Ammo3:         p.Ammo3,
		FireCooldown:  p.FireCooldown,
		ReloadRemain:  p.ReloadRemain,
		ShotIndex:     p.ShotIndex,
		Bloom:         p.BloomShots,
		SeatIndex:       seat,
		SeatVehicleSlot: vslot,
	}
}

func VehicleEntity(v sim.VehicleState, slot uint16, localDriver bool) protocol.SnapshotEntity {
	fl := protocol.EntVehicle
	if localDriver {
		fl |= protocol.EntController
	}
	if v.HardCorrection {
		fl |= protocol.EntHardCorrection
	}
	return protocol.SnapshotEntity{
		EntityId:   sim.VehicleEntityId(slot),
		Generation: uint8(v.Generation),
		ChangeMask: protocol.ChangeAll,
		Flags:      fl,
		PosX:       v.Position.X,
		PosY:       v.Position.Y,
		PosZ:       v.Position.Z,
		VelX:       v.Velocity.X,
		VelY:       v.Velocity.Y,
		VelZ:       v.Velocity.Z,
		Qx:         v.Orientation.X,
		Qy:         v.Orientation.Y,
		Qz:         v.Orientation.Z,
		Qw:         v.Orientation.W,
		AngVelX:    v.AngularVelocity.X,
		AngVelY:    v.AngularVelocity.Y,
		AngVelZ:    v.AngularVelocity.Z,
		Steer:      v.SteerAngle,
		VehHp:      v.Hp,
		Hp:         v.Hp,
		EngineRpm:  v.EngineRpm,
	}
}

func ProjectileEntity(p sim.ProjectileState, slot uint16) protocol.SnapshotEntity {
	return protocol.SnapshotEntity{
		EntityId:   sim.ProjectileEntityId(slot),
		Generation: uint8(p.Generation),
		ChangeMask: protocol.ChangeTransform | protocol.ChangeVelocity | protocol.ChangeCombat,
		Flags:      protocol.EntProjectile,
		PosX:       p.Position.X,
		PosY:       p.Position.Y,
		PosZ:       p.Position.Z,
		VelX:       p.Velocity.X,
		VelY:       p.Velocity.Y,
		VelZ:       p.Velocity.Z,
		WeaponId:   p.WeaponId,
		ShotIndex:  p.ShotIndex,
		Shooter:    p.Shooter,
	}
}

func PropEntity(r sim.PropState, slot uint16) protocol.SnapshotEntity {
	return protocol.SnapshotEntity{
		EntityId:   sim.PropEntityId(slot),
		Generation: uint8(r.Generation),
		ChangeMask: protocol.ChangeTransform | protocol.ChangeVelocity | protocol.ChangeHealth,
		Flags:      protocol.EntProp,
		PosX:       r.Position.X,
		PosY:       r.Position.Y,
		PosZ:       r.Position.Z,
		VelX:       r.Half.X,
		VelY:       r.Half.Y,
		VelZ:       r.Half.Z,
		Hp:         r.Hp,
	}
}

func (e *Encoder) Encode(world sim.WorldState, localSlot uint16, ackedInput uint32, health int8, ackTick uint32, hist *Hist, forceFull bool) []byte {
	full := forceFull || ackTick == 0 || !hist.Has(ackTick)
	header := protocol.Snapshot{
		ServerTick:        world.Tick,
		BaselineTick:      0,
		AckedInputTick:    ackedInput,
		InputBufferHealth: health,
		Flags:             0,
	}
	if full {
		header.Flags = protocol.SnapFull
	} else {
		header.BaselineTick = ackTick
	}
	base, _ := hist.Get(ackTick)
	n := 0
	for a := 0; a < world.ActivePlayerCount; a++ {
		slot := world.ActivePlayerSlots[a]
		p := world.Players[slot]
		if !p.Occupied {
			continue
		}
		ent := PlayerEntity(p, slot == localSlot)
		if full {
			e.scratch[n] = ent
			n++
			continue
		}
		prev, ok := findEnt(base, slot)
		if !ok {
			e.scratch[n] = ent
			n++
			continue
		}
		mask := protocol.DiffMask(prev, ent)
		if slot == localSlot {
			mask = protocol.ChangeAll
			ent.Flags |= protocol.EntController
		}
		if mask != 0 {
			ent.ChangeMask = mask
			e.scratch[n] = ent
			n++
		}
	}
	for a := 0; a < world.ActiveVehicleCount; a++ {
		slot := world.ActiveVehicleSlots[a]
		v := world.Vehicles[slot]
		if !v.Occupied {
			continue
		}
		localDriver := v.Seat0 == localSlot
		ent := VehicleEntity(v, slot, localDriver)
		if full {
			e.scratch[n] = ent
			n++
			continue
		}
		prev, ok := findEnt(base, ent.EntityId)
		if !ok {
			e.scratch[n] = ent
			n++
			continue
		}
		mask := protocol.DiffMask(prev, ent)
		if localDriver {
			mask = protocol.ChangeAll
			ent.Flags |= protocol.EntController
		}
		if mask != 0 {
			ent.ChangeMask = mask
			e.scratch[n] = ent
			n++
		}
	}
	for a := 0; a < world.ActiveProjectileCount; a++ {
		slot := world.ActiveProjectileSlots[a]
		if slot >= sim.MaxNetProjectiles {
			continue
		}
		p := world.Projectiles[slot]
		if !p.Occupied {
			continue
		}
		ent := ProjectileEntity(p, slot)
		n = e.appendEnt(ent, full, base, n)
	}
	for a := 0; a < world.ActivePropCount; a++ {
		slot := world.ActivePropSlots[a]
		if slot >= sim.MaxNetProps {
			continue
		}
		r := world.Props[slot]
		if !r.Occupied {
			continue
		}
		ent := PropEntity(r, slot)
		n = e.appendEnt(ent, full, base, n)
	}
	rn := 0
	if !full {
		for i := range base {
			id := base[i].EntityId
			still := false
			if sim.IsVehicleEntity(id) {
				vs := sim.VehicleSlotFromEntity(id)
				still = vs < sim.MaxVehicles && world.Vehicles[vs].Occupied
			} else if sim.IsProjectileEntity(id) {
				ps := sim.ProjectileSlotFromEntity(id)
				still = ps < sim.MaxProjectiles && world.Projectiles[ps].Occupied
			} else if sim.IsPropEntity(id) {
				rs := sim.PropSlotFromEntity(id)
				still = rs < sim.MaxProps && world.Props[rs].Occupied
			} else {
				for a := 0; a < world.ActivePlayerCount; a++ {
					if world.ActivePlayerSlots[a] == id && world.Players[id].Occupied {
						still = true
						break
					}
				}
			}
			if !still {
				e.removed[rn] = protocol.SnapshotRemoved{EntityId: id, Generation: base[i].Generation, Reason: 0}
				rn++
			}
		}
	}
	storeN := 0
	for a := 0; a < world.ActivePlayerCount; a++ {
		slot := world.ActivePlayerSlots[a]
		e.store[storeN] = PlayerEntity(world.Players[slot], slot == localSlot)
		storeN++
	}
	for a := 0; a < world.ActiveVehicleCount; a++ {
		slot := world.ActiveVehicleSlots[a]
		e.store[storeN] = VehicleEntity(world.Vehicles[slot], slot, world.Vehicles[slot].Seat0 == localSlot)
		storeN++
	}
	for a := 0; a < world.ActiveProjectileCount; a++ {
		slot := world.ActiveProjectileSlots[a]
		if slot < sim.MaxNetProjectiles && world.Projectiles[slot].Occupied {
			e.store[storeN] = ProjectileEntity(world.Projectiles[slot], slot)
			storeN++
		}
	}
	for a := 0; a < world.ActivePropCount; a++ {
		slot := world.ActivePropSlots[a]
		if slot < sim.MaxNetProps && world.Props[slot].Occupied {
			e.store[storeN] = PropEntity(world.Props[slot], slot)
			storeN++
		}
	}
	hist.Store(world.Tick, e.store[:storeN])

	e.buf = e.buf[:0]
	e.w.Reset(e.buf)
	protocol.EncodeSnapshotBody(e.w, header, e.scratch[:n], e.removed[:rn])
	return e.w.Bytes()
}

func (e *Encoder) appendEnt(ent protocol.SnapshotEntity, full bool, base []protocol.SnapshotEntity, n int) int {
	if full {
		e.scratch[n] = ent
		return n + 1
	}
	prev, ok := findEnt(base, ent.EntityId)
	if !ok {
		e.scratch[n] = ent
		return n + 1
	}
	mask := protocol.DiffMask(prev, ent)
	if mask != 0 {
		ent.ChangeMask = mask
		e.scratch[n] = ent
		return n + 1
	}
	return n
}

func findEnt(base []protocol.SnapshotEntity, slot uint16) (protocol.SnapshotEntity, bool) {
	for i := range base {
		if base[i].EntityId == slot {
			return base[i], true
		}
	}
	return protocol.SnapshotEntity{}, false
}

func combatAmmo(p sim.PlayerState) uint8 {
	switch p.WeaponId {
	case 1:
		return p.Ammo1
	case 2:
		return p.Ammo2
	case 3:
		return p.Ammo3
	default:
		return p.Ammo0
	}
}

// EncodeEmptySnapshot kept for compatibility with M0 callers.
func EncodeEmptySnapshot(tick uint32) []byte {
	w := protocol.NewWriter(make([]byte, 0, 32))
	protocol.EncodeSnapshotBody(w, protocol.Snapshot{
		ServerTick: tick,
		Flags:      protocol.SnapFull,
	}, nil, nil)
	return w.Bytes()
}
