package sim

import "mpgame/server/internal/simmath"

var (
	unitX = simmath.Vec3{X: 1}
	unitY = simmath.Vec3{Y: 1}
	unitZ = simmath.Vec3{Z: 1}
)

func (s *Sim) VehicleRestY() float32 {
	y := -s.cfg.VehWheelAttachY
	y = y + s.cfg.VehSuspRestM
	y = y + s.cfg.VehWheelRadiusM
	return y
}

func (s *Sim) SpawnVehicle(slot uint16, pos simmath.Vec3, yaw float32) {
	if slot >= MaxVehicles {
		return
	}
	v := &s.state.Vehicles[slot]
	if v.Occupied {
		s.DespawnVehicle(slot)
		v = &s.state.Vehicles[slot]
	}
	gen := v.Generation + 1
	if gen == 0 {
		gen = 1
	}
	*v = VehicleState{}
	v.Occupied = true
	v.Generation = gen
	v.Id = EntityId{Slot: VehicleEntityId(slot), Generation: gen}
	v.Position = pos
	v.Orientation = simmath.QuatFromYaw(yaw)
	v.Hp = s.cfg.VehMaxHp
	v.Seat0, v.Seat1, v.Seat2, v.Seat3 = NoSeat, NoSeat, NoSeat, NoSeat
	s.insertActiveVehicle(slot)
}

func (s *Sim) DespawnVehicle(slot uint16) {
	if slot >= MaxVehicles {
		return
	}
	v := &s.state.Vehicles[slot]
	if !v.Occupied {
		return
	}
	s.ejectAll(slot)
	gen := v.Generation
	*v = VehicleState{}
	v.Generation = gen
	s.removeActiveVehicle(slot)
}

func (s *Sim) TryEnterVehicle(playerSlot, vehicleSlot uint16, seatHint uint8) bool {
	if playerSlot >= MaxPlayers || vehicleSlot >= MaxVehicles {
		return false
	}
	p := &s.state.Players[playerSlot]
	v := &s.state.Vehicles[vehicleSlot]
	if !p.Occupied || !v.Occupied || p.Hp <= 0 || p.MoveState == MoveDead {
		return false
	}
	if p.SeatVehicleSlot != NoSeat {
		return false
	}
	speed := simmath.Length(v.Velocity)
	if speed > s.cfg.VehEnterSpeedMs {
		return false
	}
	best := -1
	bestD := s.cfg.VehInteractRangeM
	start := 0
	if seatHint <= 3 {
		start = int(seatHint)
	}
	for k := 0; k < 4; k++ {
		i := (start + k) % 4
		if getSeat(v, i) != NoSeat {
			continue
		}
		if i == 0 && p.BlockDriverSeat {
			continue
		}
		enter := worldPoint(v, s.enterLocal(i))
		dist := simmath.Length(simmath.Sub(p.Position, enter))
		if dist <= bestD {
			bestD = dist
			best = i
		}
	}
	if best < 0 {
		return false
	}
	setSeat(v, best, playerSlot)
	p.SeatVehicleSlot = vehicleSlot
	p.SeatIndex = uint8(best)
	p.MoveState = MoveSeated
	p.Velocity = v.Velocity
	s.snapPlayerToSeat(p, v)
	v.Sleeping = false
	s.pushEvent(EvSeatChanged, playerSlot, float32(best))
	return true
}

func (s *Sim) TryExitVehicle(playerSlot uint16) bool {
	if playerSlot >= MaxPlayers {
		return false
	}
	p := &s.state.Players[playerSlot]
	if p.SeatVehicleSlot == NoSeat {
		return false
	}
	vs := p.SeatVehicleSlot
	seat := int(p.SeatIndex)
	v := &s.state.Vehicles[vs]
	speed := simmath.Length(v.Velocity)
	exit := worldPoint(v, s.exitLocal(seat))
	setSeat(v, seat, NoSeat)
	p.SeatVehicleSlot = NoSeat
	p.SeatIndex = 4
	p.Position = exit
	p.Grounded = true
	if speed > s.cfg.VehExitSpeedMs {
		p.Hp = p.Hp - s.cfg.VehExitDamage
		p.BlockDriverSeat = true
		sx := float32(-1)
		if seat == 1 || seat == 3 {
			sx = 1
		}
		side := simmath.Rotate(v.Orientation, simmath.Vec3{X: sx, Y: 0.2})
		p.Velocity = simmath.Add(v.Velocity, simmath.Scale(simmath.Normalize(side), 4))
		s.pushEvent(EvExitDamage, playerSlot, s.cfg.VehExitDamage)
		if p.Hp <= 0 {
			p.Hp = 0
			p.MoveState = MoveDead
			s.pushEvent(EvDied, playerSlot, 0)
		}
	} else {
		p.Velocity = simmath.Vec3{}
		p.MoveState = MoveIdle
	}
	s.pushEvent(EvSeatChanged, playerSlot, 4)
	return true
}

func (s *Sim) TrySwitchSeat(playerSlot uint16, target uint8) bool {
	if playerSlot >= MaxPlayers || target > 3 {
		return false
	}
	p := &s.state.Players[playerSlot]
	if p.SeatVehicleSlot == NoSeat {
		return false
	}
	v := &s.state.Vehicles[p.SeatVehicleSlot]
	if getSeat(v, int(target)) != NoSeat {
		return false
	}
	if target == 0 && p.BlockDriverSeat {
		return false
	}
	setSeat(v, int(p.SeatIndex), NoSeat)
	setSeat(v, int(target), playerSlot)
	p.SeatIndex = target
	s.snapPlayerToSeat(p, v)
	s.pushEvent(EvSeatChanged, playerSlot, float32(target))
	return true
}

func (s *Sim) processSeatButtons() {
	if !s.ApplySeatButtons {
		return
	}
	for a := 0; a < s.state.ActivePlayerCount; a++ {
		slot := s.state.ActivePlayerSlots[a]
		if !s.hasInput[slot] {
			continue
		}
		cmd := s.cmdBySlot[slot]
		if cmd.Buttons&ButtonInteract != 0 {
			p := &s.state.Players[slot]
			if p.SeatVehicleSlot != NoSeat {
				s.TryExitVehicle(slot)
			} else {
				s.tryEnterNearest(slot)
			}
		}
		if cmd.Buttons&ButtonSwitchSeat != 0 {
			p := &s.state.Players[slot]
			if p.SeatVehicleSlot != NoSeat {
				next := uint8((p.SeatIndex + 1) % 4)
				for k := 0; k < 4; k++ {
					if s.TrySwitchSeat(slot, next) {
						break
					}
					next = uint8((next + 1) % 4)
				}
			}
		}
	}
}

func (s *Sim) tryEnterNearest(playerSlot uint16) {
	p := &s.state.Players[playerSlot]
	best := s.cfg.VehInteractRangeM
	bestV := -1
	for a := 0; a < s.state.ActiveVehicleCount; a++ {
		vs := s.state.ActiveVehicleSlots[a]
		v := &s.state.Vehicles[vs]
		if !v.Occupied {
			continue
		}
		for i := 0; i < 4; i++ {
			enter := worldPoint(v, s.enterLocal(i))
			d := simmath.Length(simmath.Sub(p.Position, enter))
			if d < best {
				best = d
				bestV = int(vs)
			}
		}
	}
	if bestV >= 0 {
		s.TryEnterVehicle(playerSlot, uint16(bestV), 0)
	}
}

func (s *Sim) stepVehicles() {
	for a := 0; a < s.state.ActiveVehicleCount; a++ {
		s.state.Vehicles[s.state.ActiveVehicleSlots[a]].HardCorrection = false
	}
	n := s.state.ActiveVehicleCount
	for a := 0; a < n; a++ {
		s.stepVehicle(s.state.ActiveVehicleSlots[a])
	}
	for a := 0; a < n; a++ {
		for b := a + 1; b < n; b++ {
			s.collideVehicles(s.state.ActiveVehicleSlots[a], s.state.ActiveVehicleSlots[b])
		}
	}
}

func (s *Sim) stepVehicle(slot uint16) {
	v := &s.state.Vehicles[slot]
	if !v.Occupied || v.Hp <= 0 {
		return
	}
	driver := getSeat(v, 0)
	hasDriver := driver != NoSeat
	throttle := float32(0)
	steerIn := float32(0)
	handbrake := false
	brakePedal := false
	if hasDriver && s.hasInput[driver] {
		cmd := s.cmdBySlot[driver]
		steerIn = float32(cmd.MoveX) * simmath.Inv127
		my := float32(cmd.MoveY) * simmath.Inv127
		if my > 0 {
			throttle = my
		} else if my < 0 {
			brakePedal = true
			fwd := simmath.Dot(v.Velocity, simmath.Rotate(v.Orientation, unitZ))
			if fwd < 1 {
				throttle = my
				brakePedal = false
			}
		}
		handbrake = cmd.Buttons&ButtonHandbrake != 0
		v.Sleeping = false
	}
	if !hasDriver {
		spd := simmath.Length(v.Velocity)
		om := simmath.Length(v.AngularVelocity)
		if v.Sleeping && spd < s.cfg.VehSleepSpeedMs && om < 0.2 {
			return
		}
	}
	steps := s.cfg.VehSubsteps
	if steps < 1 {
		steps = 2
	}
	h := s.dt / float32(steps)
	for i := 0; i < steps; i++ {
		s.integrateVehicle(v, h, throttle, steerIn, brakePedal, handbrake, !hasDriver)
		s.collideVehicleWorld(v, slot)
	}
	fs := simmath.Abs(simmath.Dot(v.Velocity, simmath.Rotate(v.Orientation, unitZ)))
	rpm := float32(800)
	rpm = simmath.Madd(fs/s.cfg.VehMaxSpeedMs, 5200, rpm)
	v.EngineRpm = rpm
	if !hasDriver {
		spd := simmath.Length(v.Velocity)
		om := simmath.Length(v.AngularVelocity)
		if spd < s.cfg.VehSleepSpeedMs && om < 0.2 {
			v.Sleeping = true
			v.Velocity = simmath.Vec3{}
			v.AngularVelocity = simmath.Vec3{}
		}
	}
}

func (s *Sim) integrateVehicle(v *VehicleState, dt, throttle, steerIn float32, brakePedal, handbrake, coast bool) {
	mass := s.cfg.VehMassKg
	ixx, iyy, izz := s.bodyInertia()
	q := v.Orientation
	fwd := simmath.Rotate(q, unitZ)
	_ = fwd
	up := simmath.Rotate(q, unitY)
	comLocal := simmath.Vec3{X: s.cfg.VehComX, Y: s.cfg.VehComY, Z: s.cfg.VehComZ}
	com := simmath.Add(v.Position, simmath.Rotate(q, comLocal))
	force := simmath.Vec3{}
	torque := simmath.Vec3{}
	force.Y = simmath.Madd(mass, s.cfg.GravityMs2, force.Y)

	speed := simmath.Length(v.Velocity)
	maxSteer0 := simmath.DegToRad(s.cfg.VehSteerMax0Deg)
	maxSteer1 := simmath.DegToRad(s.cfg.VehSteerMax120Deg)
	kmh := speed * 3.6
	steerT := simmath.Clamp01(kmh / 120)
	maxSteer := simmath.Lerp(maxSteer0, maxSteer1, steerT)
	steerTarget := steerIn * maxSteer
	v.SteerAngle = simmath.MoveTowards(v.SteerAngle, steerTarget, s.cfg.VehSteerSpeed*maxSteer0*dt)

	for i := 0; i < 4; i++ {
		local := s.wheelLocal(i)
		wp := simmath.Add(v.Position, simmath.Rotate(q, local))
		s.wPos[i] = wp
		steer := float32(0)
		if i < 2 {
			steer = v.SteerAngle
		}
		lf := simmath.Vec3{X: simmath.Sin(steer), Z: simmath.Cos(steer)}
		lr := simmath.Vec3{X: simmath.Cos(steer), Z: -simmath.Sin(steer)}
		s.wFwd[i] = simmath.Rotate(q, lf)
		s.wRight[i] = simmath.Rotate(q, lr)
		rayLen := s.cfg.VehSuspRestM + s.cfg.VehWheelRadiusM + 0.05
		hit := s.world.Raycast(wp, simmath.Scale(up, -1), rayLen)
		if !hit.Hit {
			s.wTravel[i], s.wLoad[i], s.wContact[i] = 0, 0, false
			continue
		}
		dist := hit.T * rayLen
		susp := dist - s.cfg.VehWheelRadiusM
		if susp < 0 {
			susp = 0
		}
		compression := s.cfg.VehSuspRestM - susp
		if compression < 0 {
			s.wTravel[i], s.wLoad[i], s.wContact[i] = 0, 0, false
			continue
		}
		r := simmath.Sub(wp, com)
		velAt := simmath.Add(v.Velocity, simmath.Cross(v.AngularVelocity, r))
		compVel := -simmath.Dot(velAt, up)
		spring := s.cfg.VehSuspStiffness * compression
		damper := s.cfg.VehSuspDamper * compVel
		f := spring + damper
		if f < 0 {
			f = 0
		}
		s.wTravel[i] = compression
		s.wLoad[i] = f
		s.wContact[i] = true
		addForceAt(&force, &torque, com, wp, simmath.Scale(up, f))
	}
	v.WheelTravel0, v.WheelTravel1, v.WheelTravel2, v.WheelTravel3 = s.wTravel[0], s.wTravel[1], s.wTravel[2], s.wTravel[3]

	rollF := (s.wTravel[0] - s.wTravel[1]) * s.cfg.VehAntiRoll
	if s.wContact[0] && s.wContact[1] {
		addForceAt(&force, &torque, com, s.wPos[0], simmath.Scale(up, rollF))
		addForceAt(&force, &torque, com, s.wPos[1], simmath.Scale(up, -rollF))
	}
	rollR := (s.wTravel[2] - s.wTravel[3]) * s.cfg.VehAntiRoll
	if s.wContact[2] && s.wContact[3] {
		addForceAt(&force, &torque, com, s.wPos[2], simmath.Scale(up, rollR))
		addForceAt(&force, &torque, com, s.wPos[3], simmath.Scale(up, -rollR))
	}

	thrust := float32(0)
	if throttle > 0 {
		t := 1 - speed/s.cfg.VehMaxSpeedMs
		if t < 0 {
			t = 0
		}
		thrust = s.cfg.VehThrustN * throttle * t
	} else if throttle < 0 {
		t := 1 - speed/(s.cfg.VehMaxSpeedMs*0.4)
		if t < 0 {
			t = 0
		}
		thrust = s.cfg.VehThrustN * 0.4 * throttle * t
	}

	for i := 0; i < 4; i++ {
		if !s.wContact[i] || s.wLoad[i] <= simmath.Epsilon {
			continue
		}
		r := simmath.Sub(s.wPos[i], com)
		velAt := simmath.Add(v.Velocity, simmath.Cross(v.AngularVelocity, r))
		vLong := simmath.Dot(velAt, s.wFwd[i])
		vLat := simmath.Dot(velAt, s.wRight[i])
		slipLong := simmath.Abs(vLong) / simmath.Max(speed, 2)
		slipLat := simmath.Abs(vLat) / simmath.Max(speed, 2)
		shapeL := s.slipShape(slipLong)
		shapeS := s.slipShape(slipLat)
		fLatMax := s.cfg.VehMuLat * s.wLoad[i] * shapeS
		fLongMax := s.cfg.VehMuLong * s.wLoad[i] * shapeL
		fLat := -vLat * (s.wLoad[i] / simmath.Max(speed, 4)) * 4
		fLat = simmath.Clamp(fLat, -fLatMax, fLatMax)
		fLong := float32(0)
		if i >= 2 {
			fLong = fLong + thrust*0.5
		}
		brake := float32(0)
		if brakePedal {
			brake = brake + s.cfg.VehBrakeN*0.25
		}
		if handbrake && i >= 2 {
			brake = brake + s.cfg.VehHandbrakeN*0.5
		}
		if coast {
			brake = brake + s.cfg.VehBrakeN*0.02
		}
		if brake > 0 {
			fLong = fLong - simmath.Sign(vLong)*brake
		}
		fLong = simmath.Clamp(fLong, -fLongMax, fLongMax)
		nx := fLong / simmath.Max(fLongMax, simmath.Epsilon)
		ny := fLat / simmath.Max(fLatMax, simmath.Epsilon)
		mag := simmath.Sqrt(nx*nx + ny*ny)
		if mag > 1 {
			inv := 1 / mag
			fLong = fLong * inv
			fLat = fLat * inv
		}
		ft := simmath.Add(simmath.Scale(s.wFwd[i], fLong), simmath.Scale(s.wRight[i], fLat))
		addForceAt(&force, &torque, com, s.wPos[i], ft)
	}

	v2 := speed * speed
	if speed > simmath.Epsilon {
		dragDir := simmath.Scale(v.Velocity, -1/speed)
		force = simmath.Add(force, simmath.Scale(dragDir, s.cfg.VehAeroDrag*v2))
	}
	force = simmath.Add(force, simmath.Scale(up, -s.cfg.VehAeroDownforce*v2))

	if coast {
		damp := 1 - s.cfg.VehCoastDamp*dt
		if damp < 0 {
			damp = 0
		}
		v.Velocity = simmath.Scale(v.Velocity, damp)
		v.AngularVelocity = simmath.Scale(v.AngularVelocity, damp)
	}

	acc := simmath.Scale(force, 1/mass)
	tauBody := simmath.InverseRotate(q, torque)
	alphaBody := simmath.Vec3{X: tauBody.X / ixx, Y: tauBody.Y / iyy, Z: tauBody.Z / izz}
	alpha := simmath.Rotate(q, alphaBody)
	v.Velocity = simmath.Add(v.Velocity, simmath.Scale(acc, dt))
	v.AngularVelocity = simmath.Add(v.AngularVelocity, simmath.Scale(alpha, dt))
	v.Position = simmath.Add(v.Position, simmath.Scale(v.Velocity, dt))
	v.Orientation = simmath.IntegrateQuat(v.Orientation, v.AngularVelocity, dt)
}

func (s *Sim) collideVehicleWorld(v *VehicleState, slot uint16) {
	q := v.Orientation
	ax := simmath.Rotate(q, unitX)
	ay := simmath.Rotate(q, unitY)
	az := simmath.Rotate(q, unitZ)
	hx := simmath.Scale(ax, s.cfg.VehHalfX)
	hy := simmath.Scale(ay, s.cfg.VehHalfY)
	hz := simmath.Scale(az, s.cfg.VehHalfZ)
	com := simmath.Add(v.Position, simmath.Rotate(q, simmath.Vec3{X: s.cfg.VehComX, Y: s.cfg.VehComY, Z: s.cfg.VehComZ}))
	ixx, iyy, izz := s.bodyInertia()
	for i := 0; i < s.world.PlaneCount; i++ {
		p := s.world.Planes[i]
		n := simmath.Vec3{X: p.Nx, Y: p.Ny, Z: p.Nz}
		support := v.Position
		if simmath.Dot(ax, n) > 0 {
			support = simmath.Sub(support, hx)
		} else {
			support = simmath.Add(support, hx)
		}
		if simmath.Dot(ay, n) > 0 {
			support = simmath.Sub(support, hy)
		} else {
			support = simmath.Add(support, hy)
		}
		if simmath.Dot(az, n) > 0 {
			support = simmath.Sub(support, hz)
		} else {
			support = simmath.Add(support, hz)
		}
		sd := simmath.Dot(n, support) - p.D
		if sd >= 0 {
			continue
		}
		pen := -sd
		v.Position = simmath.Add(v.Position, simmath.Scale(n, pen))
		com = simmath.Add(com, simmath.Scale(n, pen))
		support = simmath.Add(support, simmath.Scale(n, pen))
		r := simmath.Sub(support, com)
		vel := simmath.Add(v.Velocity, simmath.Cross(v.AngularVelocity, r))
		vn := simmath.Dot(vel, n)
		if vn < 0 {
			s.applyImpulse(v, com, r, n, vn, ixx, iyy, izz)
			closing := -vn
			if closing > s.cfg.VehCollisionDamageSpeed {
				dmg := (closing - s.cfg.VehCollisionDamageSpeed) * s.cfg.VehCollisionDamagePerMs
				s.damageVehicle(slot, dmg)
			}
		}
	}
}

func (s *Sim) collideVehicles(a, b uint16) {
	va := &s.state.Vehicles[a]
	vb := &s.state.Vehicles[b]
	if !va.Occupied || !vb.Occupied {
		return
	}
	ok, n, pen, _ := s.obbOverlap(va, vb)
	if !ok {
		return
	}
	ax := simmath.Abs(n.X)
	ay := simmath.Abs(n.Y)
	az := simmath.Abs(n.Z)
	if az >= ax && az >= ay {
		n = simmath.Vec3{Z: simmath.Sign(n.Z)}
	} else if ax >= ay {
		n = simmath.Vec3{X: simmath.Sign(n.X)}
	} else {
		n = simmath.Vec3{Y: simmath.Sign(n.Y)}
	}
	soft := false
	if s.PredictSlot != NoSeat {
		da := getSeat(va, 0)
		db := getSeat(vb, 0)
		if (da != s.PredictSlot && da != NoSeat) || (db != s.PredictSlot && db != NoSeat) {
			soft = true
		}
	}
	if soft {
		vn := simmath.Dot(simmath.Sub(va.Velocity, vb.Velocity), n)
		if vn < 0 && getSeat(va, 0) == s.PredictSlot {
			va.Velocity = simmath.Sub(va.Velocity, simmath.Scale(n, vn*0.5))
		}
		if vn > 0 && getSeat(vb, 0) == s.PredictSlot {
			vb.Velocity = simmath.Add(vb.Velocity, simmath.Scale(n, vn*0.5))
		}
		return
	}
	half := pen * 0.5
	va.Position = simmath.Add(va.Position, simmath.Scale(n, half))
	vb.Position = simmath.Sub(vb.Position, simmath.Scale(n, half))
	rel := simmath.Sub(va.Velocity, vb.Velocity)
	vn2 := simmath.Dot(rel, n)
	if vn2 >= 0 {
		return
	}
	e := s.cfg.VehRestitution
	invM := 1 / s.cfg.VehMassKg
	k := invM
	k = k + invM
	onePe := float32(1)
	onePe = onePe + e
	j := -onePe
	j = j * vn2
	j = j / k
	imp := simmath.Scale(n, j)
	va.Velocity = simmath.Add(va.Velocity, simmath.Scale(imp, invM))
	vb.Velocity = simmath.Sub(vb.Velocity, simmath.Scale(imp, invM))
	vt := simmath.Sub(rel, simmath.Scale(n, vn2))
	vtLen := simmath.Length(vt)
	if vtLen > simmath.Epsilon {
		jtMax := s.cfg.VehFriction * simmath.Abs(j)
		jt := vtLen / k
		if jt > jtMax {
			jt = jtMax
		}
		tdir := simmath.Scale(vt, -1/vtLen)
		fimp := simmath.Scale(tdir, jt)
		va.Velocity = simmath.Add(va.Velocity, simmath.Scale(fimp, invM))
		vb.Velocity = simmath.Sub(vb.Velocity, simmath.Scale(fimp, invM))
	}
	va.HardCorrection = true
	vb.HardCorrection = true
	va.Sleeping = false
	vb.Sleeping = false
	closing := -vn2
	if closing > s.cfg.VehCollisionDamageSpeed {
		dmg := (closing - s.cfg.VehCollisionDamageSpeed) * s.cfg.VehCollisionDamagePerMs
		s.damageVehicle(a, dmg)
		s.damageVehicle(b, dmg)
	}
}

func (s *Sim) obbOverlap(a, b *VehicleState) (bool, simmath.Vec3, float32, simmath.Vec3) {
	n := simmath.Vec3{Y: 1}
	s.obbA[0] = simmath.Rotate(a.Orientation, unitX)
	s.obbA[1] = simmath.Rotate(a.Orientation, unitY)
	s.obbA[2] = simmath.Rotate(a.Orientation, unitZ)
	s.obbB[0] = simmath.Rotate(b.Orientation, unitX)
	s.obbB[1] = simmath.Rotate(b.Orientation, unitY)
	s.obbB[2] = simmath.Rotate(b.Orientation, unitZ)
	ha := simmath.Vec3{X: s.cfg.VehHalfX, Y: s.cfg.VehHalfY, Z: s.cfg.VehHalfZ}
	d := simmath.Sub(b.Position, a.Position)
	best := float32(1e9)
	bestN := n
	for i := 0; i < 3; i++ {
		ok, nb, nn := testAxis(s.obbA[i], d, s.obbA, ha, s.obbB, ha, best, bestN)
		if !ok {
			return false, n, 0, a.Position
		}
		best, bestN = nb, nn
		ok, nb, nn = testAxis(s.obbB[i], d, s.obbA, ha, s.obbB, ha, best, bestN)
		if !ok {
			return false, n, 0, a.Position
		}
		best, bestN = nb, nn
	}
	for i := 0; i < 3; i++ {
		for j := 0; j < 3; j++ {
			c := simmath.Cross(s.obbA[i], s.obbB[j])
			if simmath.LengthSq(c) < 1e-8 {
				continue
			}
			c = simmath.Normalize(c)
			ok, nb, nn := testAxis(c, d, s.obbA, ha, s.obbB, ha, best, bestN)
			if !ok {
				return false, n, 0, a.Position
			}
			best, bestN = nb, nn
		}
	}
	if simmath.Dot(bestN, d) < 0 {
		bestN = simmath.Scale(bestN, -1)
	}
	point := simmath.Add(a.Position, simmath.Scale(d, 0.5))
	return true, bestN, best, point
}

func testAxis(axis, d simmath.Vec3, axA [3]simmath.Vec3, ha simmath.Vec3, axB [3]simmath.Vec3, hb simmath.Vec3, best float32, bestN simmath.Vec3) (bool, float32, simmath.Vec3) {
	a0 := simmath.Abs(simmath.Dot(axA[0], axis))
	a0 = a0 * ha.X
	a1 := simmath.Abs(simmath.Dot(axA[1], axis))
	a1 = a1 * ha.Y
	a2 := simmath.Abs(simmath.Dot(axA[2], axis))
	a2 = a2 * ha.Z
	ra := a0
	ra = ra + a1
	ra = ra + a2
	b0 := simmath.Abs(simmath.Dot(axB[0], axis))
	b0 = b0 * hb.X
	b1 := simmath.Abs(simmath.Dot(axB[1], axis))
	b1 = b1 * hb.Y
	b2 := simmath.Abs(simmath.Dot(axB[2], axis))
	b2 = b2 * hb.Z
	rb := b0
	rb = rb + b1
	rb = rb + b2
	dist := simmath.Abs(simmath.Dot(d, axis))
	o := ra
	o = o + rb
	o = o - dist
	if o < 0 {
		return false, best, bestN
	}
	if o < best {
		return true, o, axis
	}
	return true, best, bestN
}

func (s *Sim) applyImpulse(v *VehicleState, com, r, n simmath.Vec3, vn, ixx, iyy, izz float32) {
	e := s.cfg.VehRestitution
	invM := 1 / s.cfg.VehMassKg
	rn := simmath.Cross(r, n)
	tb := simmath.InverseRotate(v.Orientation, rn)
	tb = simmath.Vec3{X: tb.X / ixx, Y: tb.Y / iyy, Z: tb.Z / izz}
	tw := simmath.Rotate(v.Orientation, tb)
	kterm := simmath.Cross(tw, r)
	k := invM + simmath.Dot(n, kterm)
	if k < simmath.Epsilon {
		return
	}
	j := -(1 + e) * vn / k
	imp := simmath.Scale(n, j)
	v.Velocity = simmath.Add(v.Velocity, simmath.Scale(imp, invM))
	tau := simmath.Cross(r, imp)
	ab := simmath.InverseRotate(v.Orientation, tau)
	ab = simmath.Vec3{X: ab.X / ixx, Y: ab.Y / iyy, Z: ab.Z / izz}
	v.AngularVelocity = simmath.Add(v.AngularVelocity, simmath.Rotate(v.Orientation, ab))
	velAt := simmath.Add(v.Velocity, simmath.Cross(v.AngularVelocity, r))
	vt := simmath.Sub(velAt, simmath.Scale(n, simmath.Dot(velAt, n)))
	vtLen := simmath.Length(vt)
	if vtLen > simmath.Epsilon {
		tdir := simmath.Scale(vt, -1/vtLen)
		jtMax := s.cfg.VehFriction * simmath.Abs(j)
		jt := vtLen / invM
		if jt > jtMax {
			jt = jtMax
		}
		fimp := simmath.Scale(tdir, jt)
		v.Velocity = simmath.Add(v.Velocity, simmath.Scale(fimp, invM))
		tauf := simmath.Cross(r, fimp)
		af := simmath.InverseRotate(v.Orientation, tauf)
		af = simmath.Vec3{X: af.X / ixx, Y: af.Y / iyy, Z: af.Z / izz}
		v.AngularVelocity = simmath.Add(v.AngularVelocity, simmath.Rotate(v.Orientation, af))
	}
	v.Sleeping = false
}

func (s *Sim) damageVehicle(slot uint16, dmg float32) {
	v := &s.state.Vehicles[slot]
	if !v.Occupied {
		return
	}
	v.Hp = v.Hp - dmg
	if v.Hp <= 0 {
		v.Hp = 0
		s.explodeVehicle(slot)
	}
}

func (s *Sim) explodeVehicle(slot uint16) {
	v := &s.state.Vehicles[slot]
	c := v.Position
	radius := s.cfg.VehExplodeRadiusM
	for a := 0; a < s.state.ActivePlayerCount; a++ {
		ps := s.state.ActivePlayerSlots[a]
		p := &s.state.Players[ps]
		if !p.Occupied || p.Hp <= 0 {
			continue
		}
		dist := simmath.Length(simmath.Sub(p.Position, c))
		if dist > radius {
			continue
		}
		t := 1 - dist/radius
		if t < 0 {
			t = 0
		}
		dmg := s.cfg.VehExplodeDamage * t
		p.Hp = p.Hp - dmg
		if p.Hp <= 0 {
			p.Hp = 0
			p.MoveState = MoveDead
			p.SeatVehicleSlot = NoSeat
			s.pushEvent(EvDied, ps, 0)
		}
	}
	s.pushEvent(EvVehicleDestroyed, slot, 0)
	s.DespawnVehicle(slot)
}

func (s *Sim) ejectAll(vehicleSlot uint16) {
	v := &s.state.Vehicles[vehicleSlot]
	for i := 0; i < 4; i++ {
		p := getSeat(v, i)
		if p == NoSeat {
			continue
		}
		s.state.Players[p].SeatVehicleSlot = NoSeat
		s.state.Players[p].SeatIndex = 4
		s.state.Players[p].Position = worldPoint(v, s.exitLocal(i))
	}
}

func (s *Sim) syncSeatedPlayers() {
	for a := 0; a < s.state.ActivePlayerCount; a++ {
		slot := s.state.ActivePlayerSlots[a]
		p := &s.state.Players[slot]
		if p.SeatVehicleSlot == NoSeat {
			continue
		}
		vs := p.SeatVehicleSlot
		if vs >= MaxVehicles || !s.state.Vehicles[vs].Occupied {
			continue
		}
		v := &s.state.Vehicles[vs]
		s.snapPlayerToSeat(p, v)
		p.MoveState = MoveSeated
		if p.Grounded && p.BlockDriverSeat {
			p.BlockDriverSeat = false
		}
	}
}

func (s *Sim) snapPlayerToSeat(p *PlayerState, v *VehicleState) {
	p.Position = worldPoint(v, s.seatLocal(int(p.SeatIndex)))
	r := simmath.Sub(p.Position, v.Position)
	p.Velocity = simmath.Add(v.Velocity, simmath.Cross(v.AngularVelocity, r))
	p.Grounded = true
}

func addForceAt(force, torque *simmath.Vec3, com, point, f simmath.Vec3) {
	*force = simmath.Add(*force, f)
	r := simmath.Sub(point, com)
	*torque = simmath.Add(*torque, simmath.Cross(r, f))
}

func (s *Sim) slipShape(slip float32) float32 {
	peak := s.cfg.VehSlipPeak
	plat := s.cfg.VehSlipPlateau
	if slip <= peak {
		return slip / simmath.Max(peak, simmath.Epsilon)
	}
	if slip <= plat {
		return 1
	}
	t := (slip - plat) / simmath.Max(plat, simmath.Epsilon)
	t = simmath.Clamp01(t)
	return 1 - 0.3*t
}

func (s *Sim) bodyInertia() (ixx, iyy, izz float32) {
	m := s.cfg.VehMassKg
	w := s.cfg.VehHalfX * 2
	h := s.cfg.VehHalfY * 2
	l := s.cfg.VehHalfZ * 2
	k := m / 12
	ixx = k * (h*h + l*l)
	iyy = k * (w*w + l*l) * s.cfg.VehYawInertiaScale
	izz = k * (w*w + h*h)
	return
}

func (s *Sim) wheelLocal(i int) simmath.Vec3 {
	x := s.cfg.VehTrackM * 0.5
	z := s.cfg.VehWheelbaseM * 0.5
	y := s.cfg.VehWheelAttachY
	switch i {
	case 0:
		return simmath.Vec3{X: -x, Y: y, Z: z}
	case 1:
		return simmath.Vec3{X: x, Y: y, Z: z}
	case 2:
		return simmath.Vec3{X: -x, Y: y, Z: -z}
	default:
		return simmath.Vec3{X: x, Y: y, Z: -z}
	}
}

func (s *Sim) seatLocal(i int) simmath.Vec3 {
	switch i {
	case 0:
		return simmath.Vec3{X: s.cfg.Seat0X, Y: s.cfg.Seat0Y, Z: s.cfg.Seat0Z}
	case 1:
		return simmath.Vec3{X: s.cfg.Seat1X, Y: s.cfg.Seat1Y, Z: s.cfg.Seat1Z}
	case 2:
		return simmath.Vec3{X: s.cfg.Seat2X, Y: s.cfg.Seat2Y, Z: s.cfg.Seat2Z}
	default:
		return simmath.Vec3{X: s.cfg.Seat3X, Y: s.cfg.Seat3Y, Z: s.cfg.Seat3Z}
	}
}

func (s *Sim) enterLocal(i int) simmath.Vec3 {
	switch i {
	case 0:
		return simmath.Vec3{X: s.cfg.Enter0X, Y: s.cfg.Enter0Y, Z: s.cfg.Enter0Z}
	case 1:
		return simmath.Vec3{X: s.cfg.Enter1X, Y: s.cfg.Enter1Y, Z: s.cfg.Enter1Z}
	case 2:
		return simmath.Vec3{X: s.cfg.Enter2X, Y: s.cfg.Enter2Y, Z: s.cfg.Enter2Z}
	default:
		return simmath.Vec3{X: s.cfg.Enter3X, Y: s.cfg.Enter3Y, Z: s.cfg.Enter3Z}
	}
}

func (s *Sim) exitLocal(i int) simmath.Vec3 {
	switch i {
	case 0:
		return simmath.Vec3{X: s.cfg.Exit0X, Y: s.cfg.Exit0Y, Z: s.cfg.Exit0Z}
	case 1:
		return simmath.Vec3{X: s.cfg.Exit1X, Y: s.cfg.Exit1Y, Z: s.cfg.Exit1Z}
	case 2:
		return simmath.Vec3{X: s.cfg.Exit2X, Y: s.cfg.Exit2Y, Z: s.cfg.Exit2Z}
	default:
		return simmath.Vec3{X: s.cfg.Exit3X, Y: s.cfg.Exit3Y, Z: s.cfg.Exit3Z}
	}
}

func worldPoint(v *VehicleState, local simmath.Vec3) simmath.Vec3 {
	return simmath.Add(v.Position, simmath.Rotate(v.Orientation, local))
}

func getSeat(v *VehicleState, i int) uint16 {
	switch i {
	case 0:
		return v.Seat0
	case 1:
		return v.Seat1
	case 2:
		return v.Seat2
	default:
		return v.Seat3
	}
}

func setSeat(v *VehicleState, i int, player uint16) {
	switch i {
	case 0:
		v.Seat0 = player
	case 1:
		v.Seat1 = player
	case 2:
		v.Seat2 = player
	default:
		v.Seat3 = player
	}
}

func (s *Sim) insertActiveVehicle(slot uint16) {
	i := 0
	for i < s.state.ActiveVehicleCount && s.state.ActiveVehicleSlots[i] < slot {
		i++
	}
	if i < s.state.ActiveVehicleCount && s.state.ActiveVehicleSlots[i] == slot {
		return
	}
	for j := s.state.ActiveVehicleCount; j > i; j-- {
		s.state.ActiveVehicleSlots[j] = s.state.ActiveVehicleSlots[j-1]
	}
	s.state.ActiveVehicleSlots[i] = slot
	s.state.ActiveVehicleCount++
}

func (s *Sim) removeActiveVehicle(slot uint16) {
	i := 0
	for i < s.state.ActiveVehicleCount && s.state.ActiveVehicleSlots[i] != slot {
		i++
	}
	if i >= s.state.ActiveVehicleCount {
		return
	}
	for j := i; j < s.state.ActiveVehicleCount-1; j++ {
		s.state.ActiveVehicleSlots[j] = s.state.ActiveVehicleSlots[j+1]
	}
	s.state.ActiveVehicleCount--
}
