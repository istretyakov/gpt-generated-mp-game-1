package sim

import (
	"mpgame/server/internal/simmath"
)

type traceHit struct {
	hit  bool
	t    float32
	zone uint8
	kind uint8
	slot uint16
	pos  simmath.Vec3
	n    simmath.Vec3
}

func (s *Sim) SpawnProp(slot uint16, pos, half simmath.Vec3, hp float32) {
	if slot >= MaxProps {
		return
	}
	r := &s.state.Props[slot]
	if r.Occupied {
		s.DespawnProp(slot)
		r = &s.state.Props[slot]
	}
	gen := r.Generation + 1
	if gen == 0 {
		gen = 1
	}
	*r = PropState{}
	r.Occupied = true
	r.Generation = gen
	r.Id = EntityId{Slot: PropEntityId(slot), Generation: gen}
	r.Position = pos
	r.Half = half
	r.Hp = hp
	if r.Hp <= 0 {
		r.Hp = s.cfg.PropMaxHp
	}
	s.insertActive(&s.state.ActivePropCount, s.state.ActivePropSlots[:], slot)
}

func (s *Sim) DespawnProp(slot uint16) {
	if slot >= MaxProps {
		return
	}
	r := &s.state.Props[slot]
	if !r.Occupied {
		return
	}
	gen := r.Generation
	*r = PropState{}
	r.Generation = gen
	s.removeActive(&s.state.ActivePropCount, s.state.ActivePropSlots[:], slot)
}

func (s *Sim) stepCombat() {
	for a := 0; a < s.state.ActivePlayerCount; a++ {
		slot := s.state.ActivePlayerSlots[a]
		var cmd InputCommand
		has := s.hasInput[slot]
		if has {
			cmd = s.cmdBySlot[slot]
		}
		s.stepWeapon(slot, cmd, has)
	}
	s.stepProjectiles()
}

func (s *Sim) stepWeapon(slot uint16, cmd InputCommand, has bool) {
	p := &s.state.Players[slot]
	if !p.Occupied || p.MoveState == MoveDead || p.Hp <= 0 {
		return
	}
	if p.FireCooldown > 0 {
		p.FireCooldown--
	}
	if p.ReloadRemain > 0 {
		p.ReloadRemain--
		if p.ReloadRemain == 0 {
			setAmmo(p, p.WeaponId, uint8(s.cfg.WpnMag[p.WeaponId]))
		}
	}
	if p.BloomShots > 0 && (!has || cmd.Buttons&ButtonFire == 0) {
		p.BloomShots--
	}
	if has {
		w := cmd.WeaponSlot
		if w > 3 {
			w = 3
		}
		if w != p.WeaponId {
			p.WeaponId = w
			p.ReloadRemain = 0
			p.BloomShots = 0
		}
	}
	if !has {
		return
	}
	if cmd.Buttons&ButtonReload != 0 && p.ReloadRemain == 0 {
		if int(getAmmo(p, p.WeaponId)) < s.cfg.WpnMag[p.WeaponId] {
			s.startReload(p)
		}
	}
	if cmd.Buttons&ButtonFire == 0 {
		return
	}
	if !s.canFireFromSeat(p) {
		return
	}
	if p.ReloadRemain > 0 || p.FireCooldown > 0 {
		return
	}
	if getAmmo(p, p.WeaponId) == 0 {
		s.startReload(p)
		return
	}
	s.fireWeapon(slot, p, cmd)
}

func (s *Sim) canFireFromSeat(p *PlayerState) bool {
	if p.SeatVehicleSlot == NoSeat {
		return true
	}
	if p.SeatIndex == 0 {
		return false
	}
	vs := p.SeatVehicleSlot
	if vs >= MaxVehicles || !s.state.Vehicles[vs].Occupied {
		return true
	}
	aim := simmath.AimDir(p.Yaw, p.Pitch)
	aim = simmath.Vec3{X: aim.X, Z: aim.Z}
	aim = simmath.Normalize(aim)
	vright := simmath.Rotate(s.state.Vehicles[vs].Orientation, unitX)
	vright = simmath.Vec3{X: vright.X, Z: vright.Z}
	vright = simmath.Normalize(vright)
	side := simmath.Abs(simmath.Dot(aim, vright))
	lim := simmath.Cos(simmath.DegToRad(s.cfg.PassengerFireDeg))
	return side >= lim
}

func (s *Sim) startReload(p *PlayerState) {
	sec := s.cfg.WpnReloadS[p.WeaponId]
	ticks := int(sec/s.dt + 0.999)
	if ticks < 1 {
		ticks = 1
	}
	p.ReloadRemain = uint16(ticks)
}

func (s *Sim) fireWeapon(slot uint16, p *PlayerState, cmd InputCommand) {
	w := int(p.WeaponId)
	ammo := getAmmo(p, p.WeaponId)
	ammo--
	setAmmo(p, p.WeaponId, ammo)
	rpm := int(s.cfg.WpnRpm[w])
	if rpm < 1 {
		rpm = 1
	}
	hz := s.cfg.TickHz
	if hz < 1 {
		hz = 60
	}
	cd := (hz*60 + rpm - 1) / rpm
	p.FireCooldown = uint16(cd)
	p.ShotIndex++
	if p.BloomShots < 255 {
		p.BloomShots++
	}
	origin := s.muzzle(p)
	aim := simmath.AimDir(p.Yaw, p.Pitch)
	s.pushCombat(EvShot, slot, 0, 0, uint8(w), 0, p.ShotIndex, origin, aim)
	if s.cfg.WpnProjectile[w] != 0 {
		if s.ApplyDamage {
			s.spawnProjectile(slot, p.ShotIndex, uint8(w), origin, simmath.Scale(aim, s.cfg.WpnProjSpeed[w]))
		}
		return
	}
	pellets := s.cfg.WpnPellets[w]
	if pellets < 1 {
		pellets = 1
	}
	rewind := s.resolveRewind(slot, cmd.Tick)
	for i := 0; i < pellets; i++ {
		dir := s.spreadDir(aim, slot, p.ShotIndex, uint32(i), w, p.BloomShots)
		hit := s.traceShot(origin, dir, s.cfg.WpnRangeM[w], slot, rewind)
		if !hit.hit {
			continue
		}
		if !s.ApplyDamage {
			continue
		}
		s.pushCombat(EvImpact, slot, hit.slot, 0, uint8(w), hit.zone, p.ShotIndex, hit.pos, hit.n)
		dmg := s.hitscanDamage(w, hit.t*s.cfg.WpnRangeM[w], hit.zone)
		s.applyTraceDamage(slot, hit, dmg, uint8(w), p.ShotIndex)
	}
}

func (s *Sim) resolveRewind(shooter uint16, shotTick uint32) uint32 {
	cur := s.state.Tick
	maxR := uint32(s.cfg.MaxRewindTicks)
	if maxR < 1 {
		maxR = 15
	}
	interp := uint32(s.InterpDelay[shooter])
	if interp > 20 {
		interp = 20
	}
	rttHalf := uint32((s.RttTicks[shooter] + 1) / 2)
	lag := interp + rttHalf
	est := cur
	if cur > lag {
		est = cur - lag
	} else {
		est = 0
	}
	claimed := shotTick
	if shotTick > lag {
		claimed = shotTick - lag
	} else {
		claimed = 0
	}
	use := claimed
	d := int32(claimed) - int32(est)
	if d < 0 {
		d = -d
	}
	if d > 5 {
		use = est
		s.LagCompRejected++
	}
	if cur > maxR && use < cur-maxR {
		use = cur - maxR
	}
	if use > cur {
		use = cur
	}
	return use
}

func (s *Sim) spreadDir(aim simmath.Vec3, slot uint16, shotIndex, pellet uint32, weapon int, bloom uint8) simmath.Vec3 {
	smin := simmath.DegToRad(s.cfg.WpnSpreadMinDeg[weapon])
	smax := simmath.DegToRad(s.cfg.WpnSpreadMaxDeg[weapon])
	t := float32(0)
	bs := s.cfg.BloomShots
	if bs < 1 {
		bs = 1
	}
	if bloom > 1 {
		t = float32(bloom-1) / float32(bs)
		if t > 1 {
			t = 1
		}
	}
	spread := simmath.Lerp(smin, smax, t)
	seed := uint64(s.state.Players[slot].PlayerSeed) * 0x9E3779B97F4A7C15
	seed = seed + uint64(shotIndex)
	rng := simmath.SeedPCG(seed, uint64(pellet)+1)
	u := rng.NextFloat01()
	v := rng.NextFloat01()
	az := v * simmath.Tau
	r := simmath.Tan(spread) * simmath.Sqrt(u)
	up := unitY
	if simmath.Abs(aim.Y) > 0.9 {
		up = unitX
	}
	right := simmath.Normalize(simmath.Cross(up, aim))
	up = simmath.Cross(aim, right)
	off := simmath.Add(simmath.Scale(right, simmath.Cos(az)*r), simmath.Scale(up, simmath.Sin(az)*r))
	return simmath.Normalize(simmath.Add(aim, off))
}

func (s *Sim) muzzle(p *PlayerState) simmath.Vec3 {
	fwd := simmath.AimDir(p.Yaw, p.Pitch)
	o := p.Position
	o.Y = o.Y + s.cfg.MuzzleY
	return simmath.Add(o, simmath.Scale(fwd, s.cfg.MuzzleFwd))
}

func (s *Sim) traceShot(origin, dir simmath.Vec3, rng float32, shooter uint16, rewind uint32) traceHit {
	best := traceHit{t: 2}
	nd := simmath.Normalize(dir)
	world := s.world.Raycast(origin, nd, rng)
	if world.Hit && world.T < best.t {
		best.hit = true
		best.t = world.T
		best.kind = 0
		best.zone = ZoneWorld
		best.n = simmath.Vec3{X: world.Nx, Y: world.Ny, Z: world.Nz}
		best.pos = simmath.Add(origin, simmath.Scale(nd, world.T*rng))
	}
	var frame HitboxFrame
	useHist := rewind < s.state.Tick
	if useHist {
		var ok bool
		frame, ok = s.Hitboxes.TryGet(rewind)
		useHist = ok
	}
	s.tracePlayers(origin, nd, rng, shooter, useHist, frame, &best)
	s.traceVehicles(origin, nd, rng, useHist, frame, &best)
	s.traceProps(origin, nd, rng, useHist, frame, &best)
	return best
}

func (s *Sim) tracePlayers(origin, nd simmath.Vec3, rng float32, shooter uint16, useHist bool, frame HitboxFrame, best *traceHit) {
	for i := uint16(0); i < MaxPlayers; i++ {
		if i == shooter {
			continue
		}
		var pos simmath.Vec3
		var yaw float32
		occ := false
		dead := true
		if useHist {
			occ = frame.POcc[i]
			dead = frame.PDead[i]
			pos = frame.PPos[i]
			yaw = frame.PYaw[i]
		} else {
			p := &s.state.Players[i]
			occ = p.Occupied
			dead = p.MoveState == MoveDead || p.Hp <= 0
			pos = p.Position
			yaw = p.Yaw
		}
		if !occ || dead {
			continue
		}
		s.tryPlayerHitboxes(origin, nd, rng, pos, yaw, i, best)
	}
}

func (s *Sim) tryPlayerHitboxes(origin, nd simmath.Vec3, rng float32, pos simmath.Vec3, yaw float32, slot uint16, best *traceHit) {
	s.considerCap(origin, nd, rng, pos, yaw, simmath.Vec3{Y: s.cfg.HbHeadY}, s.cfg.HbHeadH, s.cfg.HbHeadR, ZoneHead, slot, best)
	s.considerCap(origin, nd, rng, pos, yaw, simmath.Vec3{Y: s.cfg.HbTorsoY}, s.cfg.HbTorsoH, s.cfg.HbTorsoR, ZoneTorso, slot, best)
	s.considerCap(origin, nd, rng, pos, yaw, simmath.Vec3{X: -s.cfg.HbArmX, Y: s.cfg.HbArmY}, s.cfg.HbArmH, s.cfg.HbArmR, ZoneLimb, slot, best)
	s.considerCap(origin, nd, rng, pos, yaw, simmath.Vec3{X: s.cfg.HbArmX, Y: s.cfg.HbArmY}, s.cfg.HbArmH, s.cfg.HbArmR, ZoneLimb, slot, best)
	s.considerCap(origin, nd, rng, pos, yaw, simmath.Vec3{X: -s.cfg.HbLegX, Y: s.cfg.HbLegY}, s.cfg.HbLegH, s.cfg.HbLegR, ZoneLimb, slot, best)
	s.considerCap(origin, nd, rng, pos, yaw, simmath.Vec3{X: s.cfg.HbLegX, Y: s.cfg.HbLegY}, s.cfg.HbLegH, s.cfg.HbLegR, ZoneLimb, slot, best)
}

func (s *Sim) considerCap(origin, nd simmath.Vec3, rng float32, pos simmath.Vec3, yaw float32, local simmath.Vec3, height, rad float32, zone uint8, slot uint16, best *traceHit) {
	c := simmath.Add(pos, simmath.YawRotate(local, yaw))
	hh := height * 0.5
	a := simmath.Vec3{X: c.X, Y: c.Y - hh, Z: c.Z}
	b := simmath.Vec3{X: c.X, Y: c.Y + hh, Z: c.Z}
	t, ok := rayCapsule(origin, nd, rng, a, b, rad)
	if !ok || t >= best.t {
		return
	}
	best.hit = true
	best.t = t
	best.kind = 1
	best.slot = slot
	best.zone = zone
	best.pos = simmath.Add(origin, simmath.Scale(nd, t*rng))
	best.n = simmath.Normalize(simmath.Sub(best.pos, c))
}

func (s *Sim) traceVehicles(origin, nd simmath.Vec3, rng float32, useHist bool, frame HitboxFrame, best *traceHit) {
	half := simmath.Vec3{X: s.cfg.VehHalfX, Y: s.cfg.VehHalfY, Z: s.cfg.VehHalfZ}
	for i := uint16(0); i < MaxVehicles; i++ {
		var pos simmath.Vec3
		var ori simmath.Quat
		occ := false
		if useHist {
			occ = frame.VOcc[i]
			pos = frame.VPos[i]
			ori = frame.VOri[i]
		} else {
			v := &s.state.Vehicles[i]
			occ = v.Occupied
			pos = v.Position
			ori = v.Orientation
		}
		if !occ {
			continue
		}
		if t, ok := rayObb(origin, nd, rng, pos, ori, half); ok && t < best.t {
			best.hit = true
			best.t = t
			best.kind = 2
			best.slot = i
			best.zone = ZoneVehicleBody
			best.pos = simmath.Add(origin, simmath.Scale(nd, t*rng))
			best.n = simmath.Rotate(ori, unitY)
		}
		for w := 0; w < 4; w++ {
			wp := simmath.Add(pos, simmath.Rotate(ori, s.wheelLocal(w)))
			if tw, ok := raySphere(origin, nd, rng, wp, s.cfg.VehWheelRadiusM); ok && tw < best.t {
				best.hit = true
				best.t = tw
				best.kind = 2
				best.slot = i
				best.zone = ZoneVehicleWheel
				best.pos = simmath.Add(origin, simmath.Scale(nd, tw*rng))
				best.n = simmath.Normalize(simmath.Sub(best.pos, wp))
			}
		}
	}
}

func (s *Sim) traceProps(origin, nd simmath.Vec3, rng float32, useHist bool, frame HitboxFrame, best *traceHit) {
	for i := uint16(0); i < MaxProps; i++ {
		var pos, half simmath.Vec3
		occ := false
		if useHist {
			occ = frame.ROcc[i]
			pos = frame.RPos[i]
			half = frame.RHalf[i]
		} else {
			r := &s.state.Props[i]
			occ = r.Occupied
			pos = r.Position
			half = r.Half
		}
		if !occ {
			continue
		}
		t, ok := rayAabb(origin, nd, rng, pos, half)
		if !ok || t >= best.t {
			continue
		}
		best.hit = true
		best.t = t
		best.kind = 3
		best.slot = i
		best.zone = ZoneProp
		best.pos = simmath.Add(origin, simmath.Scale(nd, t*rng))
		best.n = unitY
	}
}

func (s *Sim) hitscanDamage(weapon int, dist float32, zone uint8) float32 {
	rng := s.cfg.WpnRangeM[weapon]
	dmg := s.cfg.WpnDamage[weapon]
	start := s.cfg.FalloffStart * rng
	if dist > start && rng > simmath.Epsilon {
		u := (dist - start) / (rng - start)
		if u > 1 {
			u = 1
		}
		sc := 1 - u
		sc = sc + u*s.cfg.FalloffMin
		dmg = dmg * sc
	}
	switch zone {
	case ZoneHead:
		dmg = dmg * s.cfg.MulHead
	case ZoneLimb:
		dmg = dmg * s.cfg.MulLimb
	case ZoneVehicleWheel:
		dmg = dmg * s.cfg.MulWheel
	}
	return dmg
}

func (s *Sim) applyTraceDamage(shooter uint16, hit traceHit, dmg float32, weapon uint8, shotIndex uint32) {
	switch hit.kind {
	case 1:
		s.hurtPlayer(hit.slot, dmg, shooter, weapon, hit.zone, shotIndex)
	case 2:
		s.damageVehicle(hit.slot, dmg)
		s.pushCombat(EvHitConfirm, shooter, VehicleEntityId(hit.slot), dmg, weapon, hit.zone, shotIndex, hit.pos, hit.n)
	case 3:
		s.hurtProp(hit.slot, dmg)
		s.pushCombat(EvHitConfirm, shooter, PropEntityId(hit.slot), dmg, weapon, ZoneProp, shotIndex, hit.pos, hit.n)
	}
}

func (s *Sim) hurtPlayer(slot uint16, dmg float32, shooter uint16, weapon, zone uint8, shotIndex uint32) {
	p := &s.state.Players[slot]
	if !p.Occupied || p.Hp <= 0 {
		return
	}
	p.Hp = p.Hp - dmg
	s.pushCombat(EvHitConfirm, shooter, slot, dmg, weapon, zone, shotIndex, p.Position, unitY)
	if p.Hp <= 0 {
		p.Hp = 0
		p.MoveState = MoveDead
		p.Velocity = simmath.Vec3{}
		if p.SeatVehicleSlot != NoSeat {
			s.TryExitVehicle(slot)
		}
		s.pushCombat(EvDied, slot, shooter, 0, weapon, zone, shotIndex, p.Position, simmath.Vec3{})
	}
}

func (s *Sim) hurtProp(slot uint16, dmg float32) {
	if slot >= MaxProps {
		return
	}
	r := &s.state.Props[slot]
	if !r.Occupied {
		return
	}
	r.Hp = r.Hp - dmg
	if r.Hp <= 0 {
		r.Hp = 0
		s.pushCombat(EvPropDestroyed, slot, 0, 0, 0, ZoneProp, 0, r.Position, simmath.Vec3{})
		s.DespawnProp(slot)
	}
}

func (s *Sim) spawnProjectile(shooter uint16, shotIndex uint32, weapon uint8, pos, vel simmath.Vec3) {
	slot := uint16(0xFFFF)
	for i := uint16(0); i < MaxProjectiles; i++ {
		if !s.state.Projectiles[i].Occupied {
			slot = i
			break
		}
	}
	if slot == 0xFFFF {
		return
	}
	pr := &s.state.Projectiles[slot]
	gen := pr.Generation + 1
	if gen == 0 {
		gen = 1
	}
	*pr = ProjectileState{}
	pr.Occupied = true
	pr.Generation = gen
	pr.Id = EntityId{Slot: ProjectileEntityId(slot), Generation: gen}
	pr.Shooter = shooter
	pr.ShotIndex = shotIndex
	pr.WeaponId = weapon
	pr.Position = pos
	pr.Velocity = vel
	pr.LifeTicks = 300
	s.insertActive(&s.state.ActiveProjectileCount, s.state.ActiveProjectileSlots[:], slot)
}

func (s *Sim) despawnProjectile(slot uint16) {
	pr := &s.state.Projectiles[slot]
	if !pr.Occupied {
		return
	}
	gen := pr.Generation
	*pr = ProjectileState{}
	pr.Generation = gen
	s.removeActive(&s.state.ActiveProjectileCount, s.state.ActiveProjectileSlots[:], slot)
}

func (s *Sim) stepProjectiles() {
	for a := s.state.ActiveProjectileCount - 1; a >= 0; a-- {
		slot := s.state.ActiveProjectileSlots[a]
		pr := &s.state.Projectiles[slot]
		if !pr.Occupied {
			continue
		}
		if pr.LifeTicks == 0 {
			s.despawnProjectile(slot)
			continue
		}
		pr.LifeTicks--
		disp := simmath.Scale(pr.Velocity, s.dt)
		dist := simmath.Length(disp)
		nd := unitZ
		if dist > simmath.Epsilon {
			nd = simmath.Scale(disp, 1/dist)
		}
		md := dist
		if md < simmath.Epsilon {
			md = simmath.Epsilon
		}
		hit := s.traceShot(pr.Position, nd, md, pr.Shooter, s.state.Tick)
		if hit.hit {
			s.explodeAt(hit.pos, s.cfg.WpnExplodeRadiusM[pr.WeaponId], s.cfg.WpnExplodeDamage[pr.WeaponId], pr.Shooter, pr.WeaponId, pr.ShotIndex)
			s.despawnProjectile(slot)
			continue
		}
		pr.Position = simmath.Add(pr.Position, disp)
	}
}

func (s *Sim) explodeAt(c simmath.Vec3, radius, dmg0 float32, shooter uint16, weapon uint8, shotIndex uint32) {
	s.pushCombat(EvExplosion, shooter, 0, radius, weapon, 0, shotIndex, c, simmath.Vec3{})
	if !s.ApplyDamage || radius < simmath.Epsilon {
		return
	}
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
		s.hurtPlayer(ps, dmg0*t, shooter, weapon, ZoneTorso, shotIndex)
	}
	for a := 0; a < s.state.ActiveVehicleCount; a++ {
		vs := s.state.ActiveVehicleSlots[a]
		v := &s.state.Vehicles[vs]
		dist := simmath.Length(simmath.Sub(v.Position, c))
		if dist > radius {
			continue
		}
		t := 1 - dist/radius
		s.damageVehicle(vs, dmg0*t)
	}
	for a := s.state.ActivePropCount - 1; a >= 0; a-- {
		rs := s.state.ActivePropSlots[a]
		r := &s.state.Props[rs]
		dist := simmath.Length(simmath.Sub(r.Position, c))
		if dist > radius {
			continue
		}
		t := 1 - dist/radius
		s.hurtProp(rs, dmg0*t)
	}
}

func getAmmo(p *PlayerState, w uint8) uint8 {
	switch w {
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

func setAmmo(p *PlayerState, w, n uint8) {
	switch w {
	case 1:
		p.Ammo1 = n
	case 2:
		p.Ammo2 = n
	case 3:
		p.Ammo3 = n
	default:
		p.Ammo0 = n
	}
}

func (s *Sim) pushCombat(kind uint8, slot, target uint16, amount float32, weapon, zone uint8, shotIndex uint32, o, d simmath.Vec3) {
	if s.eventCount >= MaxEvents {
		return
	}
	s.events[s.eventCount] = Event{
		Kind: kind, Tick: s.state.Tick, Slot: slot, Target: target, Amount: amount,
		Weapon: weapon, Zone: zone, ShotIndex: shotIndex,
		Ox: o.X, Oy: o.Y, Oz: o.Z, Dx: d.X, Dy: d.Y, Dz: d.Z,
		Replayed: s.EventsReplayed,
	}
	s.eventCount++
}

func (s *Sim) insertActive(count *int, slots []uint16, slot uint16) {
	i := 0
	for i < *count && slots[i] < slot {
		i++
	}
	if i < *count && slots[i] == slot {
		return
	}
	if *count >= len(slots) {
		return
	}
	for j := *count; j > i; j-- {
		slots[j] = slots[j-1]
	}
	slots[i] = slot
	*count++
}

func (s *Sim) removeActive(count *int, slots []uint16, slot uint16) {
	i := 0
	for i < *count && slots[i] != slot {
		i++
	}
	if i >= *count {
		return
	}
	for j := i; j < *count-1; j++ {
		slots[j] = slots[j+1]
	}
	*count--
}
