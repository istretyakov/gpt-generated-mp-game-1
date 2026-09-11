package sim

import "mpgame/server/internal/simmath"

func (s *Sim) stepCharacter(slot uint16, cmd InputCommand, hasInput bool) {
	p := &s.state.Players[slot]
	if !p.Occupied {
		return
	}
	if p.MoveState == MoveDead || p.Hp <= 0 {
		p.MoveState = MoveDead
		p.Velocity = simmath.Vec3{}
		return
	}
	if hasInput {
		p.Yaw = simmath.YawFromQuant(cmd.YawQ)
		p.Pitch = simmath.PitchFromQuant(cmd.PitchQ)
		if cmd.Buttons&ButtonJump != 0 {
			p.JumpBufferS = s.cfg.JumpBufferS
		}
	}
	if p.SeatVehicleSlot != NoSeat {
		p.MoveState = MoveSeated
		return
	}

	wasGrounded := p.Grounded
	wantsJump := p.JumpBufferS > 0
	if wantsJump && (p.Grounded || p.CoyoteS > 0) {
		p.Velocity.Y = s.cfg.JumpSpeedMs
		p.Grounded = false
		p.CoyoteS = 0
		p.JumpBufferS = 0
		p.TakeoffHoriz = simmath.HorizLength(p.Velocity)
	}

	p.Velocity.Y = simmath.Madd(s.cfg.GravityMs2, s.dt, p.Velocity.Y)

	stickX := float32(0)
	stickY := float32(0)
	sprint := false
	crouch := false
	if hasInput {
		stickX = float32(cmd.MoveX) * simmath.Inv127
		stickY = float32(cmd.MoveY) * simmath.Inv127
		sprint = cmd.Buttons&ButtonSprint != 0
		crouch = cmd.Buttons&ButtonCrouch != 0
	}
	magSq := stickX*stickX + stickY*stickY
	mag := simmath.Sqrt(magSq)
	if mag > 1 {
		inv := 1 / mag
		stickX = stickX * inv
		stickY = stickY * inv
		mag = 1
	}

	yaw := p.Yaw
	sn := simmath.Sin(yaw)
	cs := simmath.Cos(yaw)
	fwdX := sn
	fwdZ := cs
	rightX := cs
	rightZ := -sn
	t := fwdX * stickY
	wishX := simmath.Madd(rightX, stickX, t)
	t = fwdZ * stickY
	wishZ := simmath.Madd(rightZ, stickX, t)
	wishDir := simmath.Normalize(simmath.Vec3{X: wishX, Y: 0, Z: wishZ})

	wishSpeed := float32(0)
	gait := uint8(0)
	if mag > simmath.Epsilon {
		if crouch {
			wishSpeed = s.cfg.WalkSpeedMs * mag
			gait = 1
		} else if sprint && stickY > 0 && p.Grounded {
			wishSpeed = s.cfg.SprintSpeedMs * mag
			gait = 3
		} else if mag < s.cfg.WalkStickThreshold {
			wishSpeed = s.cfg.WalkSpeedMs * mag
			gait = 1
		} else {
			wishSpeed = s.cfg.RunSpeedMs * mag
			gait = 2
		}
	}
	p.Gait = gait

	hvel := simmath.Vec3{X: p.Velocity.X, Y: 0, Z: p.Velocity.Z}
	if p.Grounded && wishSpeed < simmath.Epsilon {
		nf := 1 - s.cfg.GroundFriction1S*s.dt
		if nf < 0 {
			nf = 0
		}
		hvel = simmath.Scale(hvel, nf)
	} else {
		accel := s.cfg.AirAccelMs2
		if p.Grounded {
			accel = s.cfg.GroundAccelMs2
		}
		wishVel := simmath.Scale(wishDir, wishSpeed)
		maxD := accel * s.dt
		hvel = simmath.MoveTowardsVec(hvel, wishVel, maxD)
	}

	if !p.Grounded {
		h := simmath.HorizLength(hvel)
		limit := p.TakeoffHoriz * (1 + s.cfg.AirSpeedGain)
		if h > limit {
			if h > simmath.Epsilon {
				sc := limit / h
				hvel = simmath.Scale(hvel, sc)
			} else {
				hvel = simmath.Vec3{}
			}
		}
	}

	p.Velocity.X = hvel.X
	p.Velocity.Z = hvel.Z

	fallVelY := p.Velocity.Y
	disp := simmath.Scale(p.Velocity, s.dt)
	s.moveAndSlide(p, disp)

	nowGrounded := s.probeGround(p, fallVelY)
	if wasGrounded && !nowGrounded && p.CoyoteS <= 0 {
		p.CoyoteS = s.cfg.CoyoteTimeS
	}
	if nowGrounded {
		p.CoyoteS = 0
	} else if p.CoyoteS > 0 {
		p.CoyoteS = p.CoyoteS - s.dt
		if p.CoyoteS < 0 {
			p.CoyoteS = 0
		}
	}
	if p.JumpBufferS > 0 {
		p.JumpBufferS = p.JumpBufferS - s.dt
		if p.JumpBufferS < 0 {
			p.JumpBufferS = 0
		}
	}

	if !wasGrounded && nowGrounded {
		impact := -fallVelY
		if impact > s.cfg.FallDamageSpeedMs {
			dmg := (impact - s.cfg.FallDamageSpeedMs) * s.cfg.FallDamagePerMs
			p.Hp = p.Hp - dmg
			s.pushEvent(EvFallDamage, slot, dmg)
			if p.Hp <= 0 {
				p.Hp = 0
				p.MoveState = MoveDead
				p.Velocity = simmath.Vec3{}
				p.Grounded = nowGrounded
				s.pushEvent(EvDied, slot, 0)
				return
			}
		}
		s.pushEvent(EvLanded, slot, impact)
	}

	p.Grounded = nowGrounded
	if nowGrounded && p.Velocity.Y < 0 {
		p.Velocity.Y = 0
	}

	if !p.Grounded {
		p.MoveState = MoveAirborne
	} else {
		hs := simmath.HorizLength(p.Velocity)
		if hs < s.cfg.IdleSpeedMs {
			p.MoveState = MoveIdle
		} else if p.Gait == 3 {
			p.MoveState = MoveSprint
		} else if p.Gait == 1 {
			p.MoveState = MoveWalk
		} else {
			p.MoveState = MoveRun
		}
	}
}

func (s *Sim) moveAndSlide(p *PlayerState, disp simmath.Vec3) {
	iters := s.cfg.CollideAndSlideIters
	if iters < 1 {
		iters = 4
	}
	radius := s.cfg.CapsuleRadiusM
	height := s.cfg.CapsuleHeightM
	for i := 0; i < iters; i++ {
		remLen := simmath.Length(disp)
		if remLen < simmath.Epsilon {
			break
		}
		if s.tryStep(p, disp, remLen) {
			break
		}
		hit := s.world.SweepCapsule(p.Position, disp, radius, height)
		if !hit.Hit {
			p.Position = simmath.Add(p.Position, disp)
			break
		}
		t := hit.T
		skinFrac := s.cfg.SkinWidthM / remLen
		moveT := t - skinFrac
		if moveT < 0 {
			moveT = 0
		}
		p.Position = simmath.Add(p.Position, simmath.Scale(disp, moveT))
		s.world.Depenetrate(&p.Position, radius, height)
		n := simmath.Normalize(simmath.Vec3{X: hit.Nx, Y: hit.Ny, Z: hit.Nz})
		remaining := simmath.Scale(disp, 1-t)
		vn := simmath.Dot(remaining, n)
		if vn < 0 {
			remaining = simmath.Sub(remaining, simmath.Scale(n, vn))
		}
		velN := simmath.Dot(p.Velocity, n)
		if velN < 0 {
			p.Velocity = simmath.Sub(p.Velocity, simmath.Scale(n, velN))
		}
		disp = remaining
	}
	s.world.Depenetrate(&p.Position, radius, height)
}

func (s *Sim) tryStep(p *PlayerState, disp simmath.Vec3, remLen float32) bool {
	if !p.Grounded {
		return false
	}
	horiz := simmath.Vec3{X: disp.X, Y: 0, Z: disp.Z}
	hlen := simmath.Length(horiz)
	if hlen < simmath.Epsilon {
		return false
	}
	wall := s.world.SweepCapsule(p.Position, horiz, s.cfg.CapsuleRadiusM, s.cfg.CapsuleHeightM)
	if !wall.Hit || wall.Ny >= s.cosMaxSlope {
		return false
	}
	if wall.T > 0.2 {
		return false
	}
	up := simmath.Vec3{Y: s.cfg.StepOffsetM}
	upHit := s.world.SweepCapsule(p.Position, up, s.cfg.CapsuleRadiusM, s.cfg.CapsuleHeightM)
	if upHit.Hit && upHit.T < 1 {
		return false
	}
	stepped := simmath.Add(p.Position, up)
	fwd := s.world.SweepCapsule(stepped, horiz, s.cfg.CapsuleRadiusM, s.cfg.CapsuleHeightM)
	ft := float32(1)
	if fwd.Hit {
		ft = fwd.T
	}
	if ft <= 0.05 {
		return false
	}
	stepped = simmath.Add(stepped, simmath.Scale(horiz, ft))
	down := simmath.Vec3{Y: -(s.cfg.StepOffsetM + s.cfg.GroundSnapM)}
	downHit := s.world.SweepCapsule(stepped, down, s.cfg.CapsuleRadiusM, s.cfg.CapsuleHeightM)
	if !downHit.Hit || downHit.Ny < s.cosMaxSlope {
		return false
	}
	skinFrac := float32(0)
	dl := simmath.Length(down)
	if dl > simmath.Epsilon {
		skinFrac = s.cfg.SkinWidthM / dl
	}
	dt := downHit.T - skinFrac
	if dt < 0 {
		dt = 0
	}
	p.Position = simmath.Add(stepped, simmath.Scale(down, dt))
	s.world.Depenetrate(&p.Position, s.cfg.CapsuleRadiusM, s.cfg.CapsuleHeightM)
	_ = remLen
	return true
}

func (s *Sim) probeGround(p *PlayerState, velY float32) bool {
	snap := s.cfg.GroundSnapM
	if velY < -s.cfg.GroundSnapMaxDownSpeedMs {
		snap = s.cfg.SkinWidthM
	}
	if velY > simmath.Epsilon && !p.Grounded {
		return false
	}
	down := simmath.Vec3{Y: -(snap + s.cfg.SkinWidthM)}
	hit := s.world.SweepCapsule(p.Position, down, s.cfg.CapsuleRadiusM, s.cfg.CapsuleHeightM)
	if !hit.Hit || hit.Ny < s.cosMaxSlope {
		return false
	}
	dl := simmath.Length(down)
	skinFrac := float32(0)
	if dl > simmath.Epsilon {
		skinFrac = s.cfg.SkinWidthM / dl
	}
	t := hit.T - skinFrac
	if t < 0 {
		t = 0
	}
	p.Position = simmath.Add(p.Position, simmath.Scale(down, t))
	s.world.Depenetrate(&p.Position, s.cfg.CapsuleRadiusM, s.cfg.CapsuleHeightM)
	return true
}
