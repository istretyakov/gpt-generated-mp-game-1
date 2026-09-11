package protocol

const (
	SnapFull       uint8 = 1
	SnapOverloaded uint8 = 2

	ChangeTransform uint8 = 1
	ChangeVelocity  uint8 = 2
	ChangeCombat    uint8 = 4
	ChangeHealth    uint8 = 8
	ChangeSeat      uint8 = 16
	ChangeCosmetic  uint8 = 32
	ChangeAll       uint8 = ChangeTransform | ChangeVelocity | ChangeCombat | ChangeHealth | ChangeSeat | ChangeCosmetic

	EntTeleport        uint8 = 1
	EntCoarse          uint8 = 2
	EntController      uint8 = 4
	EntVehicle         uint8 = 8
	EntHardCorrection  uint8 = 16
	EntProjectile      uint8 = 32
	EntProp            uint8 = 64

	MaxInputRedundancy = 4
	OneShotButtons     = 1 | 4 | 16 | 32 | 256 // Jump, Fire, Reload, Interact, SwitchSeat
)

type WireInput struct {
	MoveX      int8
	MoveY      int8
	YawQ       uint16
	PitchQ     uint16
	Buttons    uint16
	WeaponSlot uint8
}

func WriteWireInput(w *Writer, c WireInput) {
	w.WriteBits(uint64(uint8(c.MoveX)), 8)
	w.WriteBits(uint64(uint8(c.MoveY)), 8)
	w.WriteBits(uint64(c.YawQ), 16)
	w.WriteBits(uint64(c.PitchQ), 16)
	w.WriteBits(uint64(c.Buttons), 16)
	w.WriteBits(uint64(c.WeaponSlot), 8)
}

func ReadWireInput(r *Reader) (WireInput, bool) {
	var c WireInput
	v, ok := r.ReadBits(8)
	if !ok {
		return c, false
	}
	c.MoveX = int8(uint8(v))
	v, ok = r.ReadBits(8)
	if !ok {
		return c, false
	}
	c.MoveY = int8(uint8(v))
	v, ok = r.ReadBits(16)
	if !ok {
		return c, false
	}
	c.YawQ = uint16(v)
	v, ok = r.ReadBits(16)
	if !ok {
		return c, false
	}
	c.PitchQ = uint16(v)
	v, ok = r.ReadBits(16)
	if !ok {
		return c, false
	}
	c.Buttons = uint16(v)
	v, ok = r.ReadBits(8)
	if !ok {
		return c, false
	}
	c.WeaponSlot = uint8(v)
	return c, true
}

func RepeatHeld(last WireInput) WireInput {
	last.Buttons = last.Buttons &^ OneShotButtons
	return last
}

func DecodeClientInputMsg(payload []byte) (ClientInput, []WireInput, bool) {
	r := NewReader(payload)
	id, ok := r.ReadBits(8)
	if !ok || uint8(id) != MsgClientInput {
		return ClientInput{}, nil, false
	}
	h, ok := DecodeClientInput(r)
	if !ok || h.Count < 1 || h.Count > MaxInputRedundancy {
		return ClientInput{}, nil, false
	}
	cmds := make([]WireInput, h.Count)
	for i := 0; i < int(h.Count); i++ {
		c, ok := ReadWireInput(r)
		if !ok {
			return ClientInput{}, nil, false
		}
		cmds[i] = c
	}
	return h, cmds, true
}

type SnapshotEntity struct {
	EntityId       uint16
	Generation     uint8
	ChangeMask     uint8
	Flags          uint8
	PosX, PosY, PosZ float32
	VelX, VelY, VelZ float32
	Yaw, Pitch     float32
	MoveState      uint8
	Gait           uint8
	Hp             float32
	Grounded       bool
	CoyoteS        float32
	JumpBufferS    float32
	TakeoffHoriz   float32
	PeakFallSpeed  float32
	SeatIndex      uint8
	SeatVehicleSlot uint16
	Qx, Qy, Qz, Qw float32
	AngVelX, AngVelY, AngVelZ float32
	Steer          float32
	VehHp          float32
	EngineRpm      float32
	WeaponId       uint8
	Ammo           uint8
	Ammo1, Ammo2, Ammo3 uint8
	FireCooldown   uint16
	ReloadRemain   uint16
	ShotIndex      uint32
	Bloom          uint8
	Shooter        uint16
}

type SnapshotRemoved struct {
	EntityId   uint16
	Generation uint8
	Reason     uint8
}

type SnapshotBody struct {
	Header  Snapshot
	Ents    []SnapshotEntity
	Removed []SnapshotRemoved
}

func WriteSnapshotEntity(w *Writer, e SnapshotEntity) {
	w.WriteBits(uint64(e.EntityId), 16)
	w.WriteBits(uint64(e.Generation), 8)
	w.WriteBits(uint64(e.ChangeMask), 8)
	w.WriteBits(uint64(e.Flags), 8)
	coarse := e.Flags&EntCoarse != 0
	veh := e.Flags&EntVehicle != 0
	proj := e.Flags&EntProjectile != 0
	prop := e.Flags&EntProp != 0
	if e.ChangeMask&ChangeTransform != 0 {
		if coarse {
			w.WriteBits(uint64(QuantPosXZCoarse(e.PosX)), PosXzCB)
			w.WriteBits(uint64(QuantPosY(e.PosY)), PosYB)
			w.WriteBits(uint64(QuantPosXZCoarse(e.PosZ)), PosXzCB)
		} else {
			w.WriteBits(uint64(QuantPosXZ(e.PosX)), PosXzB)
			w.WriteBits(uint64(QuantPosY(e.PosY)), PosYB)
			w.WriteBits(uint64(QuantPosXZ(e.PosZ)), PosXzB)
		}
		if veh {
			qi, qa, qb, qc := QuantQuatST(e.Qx, e.Qy, e.Qz, e.Qw)
			w.WriteBits(uint64(qi), 2)
			w.WriteBits(uint64(qa), QuatCompB)
			w.WriteBits(uint64(qb), QuatCompB)
			w.WriteBits(uint64(qc), QuatCompB)
		} else if !proj && !prop {
			w.WriteBits(uint64(QuantYaw12(e.Yaw)), YawB)
			w.WriteBits(uint64(QuantPitch10(e.Pitch)), PitchB)
		}
	}
	if e.ChangeMask&ChangeVelocity != 0 {
		w.WriteBits(uint64(QuantVel(e.VelX)), VelB)
		w.WriteBits(uint64(QuantVel(e.VelY)), VelB)
		w.WriteBits(uint64(QuantVel(e.VelZ)), VelB)
	}
	if e.ChangeMask&ChangeCombat != 0 {
		if proj {
			w.WriteBits(uint64(e.WeaponId), 2)
			w.WriteBits(uint64(e.ShotIndex), 16)
			w.WriteBits(uint64(e.Shooter), 6)
		} else {
			w.WriteBits(uint64(e.MoveState), MoveB)
			if e.Grounded {
				w.WriteBits(1, 1)
			} else {
				w.WriteBits(0, 1)
			}
			if !veh && !prop {
				w.WriteBits(uint64(e.WeaponId), 2)
				w.WriteBits(uint64(e.Ammo), 6)
			}
		}
	}
	if e.ChangeMask&ChangeHealth != 0 {
		if veh {
			w.WriteBits(uint64(QuantVehHp(e.VehHp)), VehHpB)
		} else if !proj {
			w.WriteBits(uint64(QuantHp(e.Hp)), HpB)
		}
	}
	if e.ChangeMask&ChangeSeat != 0 && !proj && !prop {
		w.WriteBits(uint64(e.SeatIndex), SeatB)
		w.WriteBits(uint64(e.SeatVehicleSlot), VehSlotB)
	}
	if e.ChangeMask&ChangeCosmetic != 0 && !proj && !prop {
		if veh {
			w.WriteBits(uint64(QuantSteer8(e.Steer)), SteerB)
		} else {
			w.WriteBits(uint64(e.Gait), MoveB)
		}
	}
	if e.Flags&EntController != 0 && !proj && !prop {
		if veh {
			w.WriteBits(uint64(QuantAngVel(e.AngVelX)), AngVelB)
			w.WriteBits(uint64(QuantAngVel(e.AngVelY)), AngVelB)
			w.WriteBits(uint64(QuantAngVel(e.AngVelZ)), AngVelB)
			w.WriteBits(uint64(QuantSpeed14(e.EngineRpm)), VelB)
		} else {
			w.WriteBits(uint64(QuantTime8(e.CoyoteS)), 8)
			w.WriteBits(uint64(QuantTime8(e.JumpBufferS)), 8)
			w.WriteBits(uint64(QuantSpeed14(e.TakeoffHoriz)), VelB)
			w.WriteBits(uint64(QuantVel(e.PeakFallSpeed)), VelB)
			w.WriteBits(uint64(e.Ammo1), 6)
			w.WriteBits(uint64(e.Ammo2), 6)
			w.WriteBits(uint64(e.Ammo3), 6)
			w.WriteBits(uint64(e.FireCooldown), 8)
			w.WriteBits(uint64(e.ReloadRemain), 8)
			w.WriteBits(uint64(e.ShotIndex), 16)
			w.WriteBits(uint64(e.Bloom), 8)
		}
	}
}

func ReadSnapshotEntity(r *Reader) (SnapshotEntity, bool) {
	var e SnapshotEntity
	v, ok := r.ReadBits(16)
	if !ok {
		return e, false
	}
	e.EntityId = uint16(v)
	v, ok = r.ReadBits(8)
	if !ok {
		return e, false
	}
	e.Generation = uint8(v)
	v, ok = r.ReadBits(8)
	if !ok {
		return e, false
	}
	e.ChangeMask = uint8(v)
	v, ok = r.ReadBits(8)
	if !ok {
		return e, false
	}
	e.Flags = uint8(v)
	coarse := e.Flags&EntCoarse != 0
	veh := e.Flags&EntVehicle != 0
	proj := e.Flags&EntProjectile != 0
	prop := e.Flags&EntProp != 0
	if e.ChangeMask&ChangeTransform != 0 {
		if coarse {
			x, ok1 := r.ReadBits(PosXzCB)
			y, ok2 := r.ReadBits(PosYB)
			z, ok3 := r.ReadBits(PosXzCB)
			if !ok1 || !ok2 || !ok3 {
				return e, false
			}
			e.PosX = DequantPosXZCoarse(uint32(x))
			e.PosY = DequantPosY(uint32(y))
			e.PosZ = DequantPosXZCoarse(uint32(z))
		} else {
			x, ok1 := r.ReadBits(PosXzB)
			y, ok2 := r.ReadBits(PosYB)
			z, ok3 := r.ReadBits(PosXzB)
			if !ok1 || !ok2 || !ok3 {
				return e, false
			}
			e.PosX = DequantPosXZ(uint32(x))
			e.PosY = DequantPosY(uint32(y))
			e.PosZ = DequantPosXZ(uint32(z))
		}
		if veh {
			qi, ok1 := r.ReadBits(2)
			qa, ok2 := r.ReadBits(QuatCompB)
			qb, ok3 := r.ReadBits(QuatCompB)
			qc, ok4 := r.ReadBits(QuatCompB)
			if !ok1 || !ok2 || !ok3 || !ok4 {
				return e, false
			}
			e.Qx, e.Qy, e.Qz, e.Qw = DequantQuatST(uint32(qi), uint32(qa), uint32(qb), uint32(qc))
		} else if !proj && !prop {
			yaw, ok4 := r.ReadBits(YawB)
			pitch, ok5 := r.ReadBits(PitchB)
			if !ok4 || !ok5 {
				return e, false
			}
			e.Yaw = DequantYaw12(uint32(yaw))
			e.Pitch = DequantPitch10(uint32(pitch))
		}
	}
	if e.ChangeMask&ChangeVelocity != 0 {
		vx, ok1 := r.ReadBits(VelB)
		vy, ok2 := r.ReadBits(VelB)
		vz, ok3 := r.ReadBits(VelB)
		if !ok1 || !ok2 || !ok3 {
			return e, false
		}
		e.VelX = DequantVel(uint32(vx))
		e.VelY = DequantVel(uint32(vy))
		e.VelZ = DequantVel(uint32(vz))
	}
	if e.ChangeMask&ChangeCombat != 0 {
		if proj {
			wpn, ok1 := r.ReadBits(2)
			si, ok2 := r.ReadBits(16)
			sh, ok3 := r.ReadBits(6)
			if !ok1 || !ok2 || !ok3 {
				return e, false
			}
			e.WeaponId = uint8(wpn)
			e.ShotIndex = uint32(si)
			e.Shooter = uint16(sh)
		} else {
			ms, ok1 := r.ReadBits(MoveB)
			g, ok2 := r.ReadBits(1)
			if !ok1 || !ok2 {
				return e, false
			}
			e.MoveState = uint8(ms)
			e.Grounded = g != 0
			if !veh && !prop {
				wpn, ok3 := r.ReadBits(2)
				ammo, ok4 := r.ReadBits(6)
				if !ok3 || !ok4 {
					return e, false
				}
				e.WeaponId = uint8(wpn)
				e.Ammo = uint8(ammo)
			}
		}
	}
	if e.ChangeMask&ChangeHealth != 0 {
		if veh {
			hp, ok := r.ReadBits(VehHpB)
			if !ok {
				return e, false
			}
			e.VehHp = DequantVehHp(uint32(hp))
			e.Hp = e.VehHp
		} else if !proj {
			hp, ok := r.ReadBits(HpB)
			if !ok {
				return e, false
			}
			e.Hp = float32(hp)
		}
	}
	if e.ChangeMask&ChangeSeat != 0 && !proj && !prop {
		s, ok1 := r.ReadBits(SeatB)
		vs, ok2 := r.ReadBits(VehSlotB)
		if !ok1 || !ok2 {
			return e, false
		}
		e.SeatIndex = uint8(s)
		e.SeatVehicleSlot = uint16(vs)
	}
	if e.ChangeMask&ChangeCosmetic != 0 && !proj && !prop {
		if veh {
			st, ok := r.ReadBits(SteerB)
			if !ok {
				return e, false
			}
			e.Steer = DequantSteer8(uint32(st))
		} else {
			g, ok := r.ReadBits(MoveB)
			if !ok {
				return e, false
			}
			e.Gait = uint8(g)
		}
	}
	if e.Flags&EntController != 0 && !proj && !prop {
		if veh {
			ax, ok1 := r.ReadBits(AngVelB)
			ay, ok2 := r.ReadBits(AngVelB)
			az, ok3 := r.ReadBits(AngVelB)
			rpm, ok4 := r.ReadBits(VelB)
			if !ok1 || !ok2 || !ok3 || !ok4 {
				return e, false
			}
			e.AngVelX = DequantAngVel(uint32(ax))
			e.AngVelY = DequantAngVel(uint32(ay))
			e.AngVelZ = DequantAngVel(uint32(az))
			e.EngineRpm = DequantSpeed14(uint32(rpm))
		} else {
			c, ok1 := r.ReadBits(8)
			j, ok2 := r.ReadBits(8)
			th, ok3 := r.ReadBits(VelB)
			pf, ok4 := r.ReadBits(VelB)
			a1, ok5 := r.ReadBits(6)
			a2, ok6 := r.ReadBits(6)
			a3, ok7 := r.ReadBits(6)
			cd, ok8 := r.ReadBits(8)
			rr, ok9 := r.ReadBits(8)
			si, ok10 := r.ReadBits(16)
			bl, ok11 := r.ReadBits(8)
			if !ok1 || !ok2 || !ok3 || !ok4 || !ok5 || !ok6 || !ok7 || !ok8 || !ok9 || !ok10 || !ok11 {
				return e, false
			}
			e.CoyoteS = DequantTime8(uint32(c))
			e.JumpBufferS = DequantTime8(uint32(j))
			e.TakeoffHoriz = DequantSpeed14(uint32(th))
			e.PeakFallSpeed = DequantVel(uint32(pf))
			e.Ammo1 = uint8(a1)
			e.Ammo2 = uint8(a2)
			e.Ammo3 = uint8(a3)
			e.FireCooldown = uint16(cd)
			e.ReloadRemain = uint16(rr)
			e.ShotIndex = uint32(si)
			e.Bloom = uint8(bl)
		}
	}
	return e, true
}

func EncodeSnapshotBody(w *Writer, h Snapshot, ents []SnapshotEntity, removed []SnapshotRemoved) {
	w.WriteBits(uint64(MsgSnapshot), 8)
	h.EntityCount = uint16(len(ents))
	h.Encode(w)
	for i := range ents {
		WriteSnapshotEntity(w, ents[i])
	}
	w.WriteBits(uint64(len(removed)), 16)
	for i := range removed {
		w.WriteBits(uint64(removed[i].EntityId), 16)
		w.WriteBits(uint64(removed[i].Generation), 8)
		w.WriteBits(uint64(removed[i].Reason), 8)
	}
}

func DecodeSnapshotBody(payload []byte) (SnapshotBody, bool) {
	r := NewReader(payload)
	id, ok := r.ReadBits(8)
	if !ok || uint8(id) != MsgSnapshot {
		return SnapshotBody{}, false
	}
	h, ok := DecodeSnapshot(r)
	if !ok {
		return SnapshotBody{}, false
	}
	body := SnapshotBody{Header: h, Ents: make([]SnapshotEntity, h.EntityCount)}
	for i := 0; i < int(h.EntityCount); i++ {
		e, ok := ReadSnapshotEntity(r)
		if !ok {
			return SnapshotBody{}, false
		}
		body.Ents[i] = e
	}
	rc, ok := r.ReadBits(16)
	if !ok {
		return SnapshotBody{}, false
	}
	body.Removed = make([]SnapshotRemoved, rc)
	for i := 0; i < int(rc); i++ {
		id, ok1 := r.ReadBits(16)
		g, ok2 := r.ReadBits(8)
		rs, ok3 := r.ReadBits(8)
		if !ok1 || !ok2 || !ok3 {
			return SnapshotBody{}, false
		}
		body.Removed[i] = SnapshotRemoved{EntityId: uint16(id), Generation: uint8(g), Reason: uint8(rs)}
	}
	return body, true
}

func DiffMask(a, b SnapshotEntity) uint8 {
	var m uint8
	if QuantPosXZ(a.PosX) != QuantPosXZ(b.PosX) || QuantPosY(a.PosY) != QuantPosY(b.PosY) || QuantPosXZ(a.PosZ) != QuantPosXZ(b.PosZ) ||
		QuantYaw12(a.Yaw) != QuantYaw12(b.Yaw) || QuantPitch10(a.Pitch) != QuantPitch10(b.Pitch) {
		m |= ChangeTransform
	}
	if QuantVel(a.VelX) != QuantVel(b.VelX) || QuantVel(a.VelY) != QuantVel(b.VelY) || QuantVel(a.VelZ) != QuantVel(b.VelZ) {
		m |= ChangeVelocity
	}
	if a.MoveState != b.MoveState || a.Grounded != b.Grounded || a.WeaponId != b.WeaponId || a.Ammo != b.Ammo ||
		a.ShotIndex != b.ShotIndex || a.Shooter != b.Shooter {
		m |= ChangeCombat
	}
	if QuantHp(a.Hp) != QuantHp(b.Hp) {
		m |= ChangeHealth
	}
	if a.SeatIndex != b.SeatIndex || a.SeatVehicleSlot != b.SeatVehicleSlot {
		m |= ChangeSeat
	}
	if a.Gait != b.Gait || QuantSteer8(a.Steer) != QuantSteer8(b.Steer) {
		m |= ChangeCosmetic
	}
	return m
}
