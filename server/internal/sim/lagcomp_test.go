package sim

import (
	"testing"

	"mpgame/server/internal/simmath"
)

func TestPistolHitStanding(t *testing.T) {
	s := New(DefaultConfig(), FlatGround())
	s.SpawnPlayer(0, simmath.Vec3{Y: 0.9}, 1)
	s.SpawnPlayer(1, simmath.Vec3{Y: 0.9, Z: 12}, 2)
	var in InputSet
	in.Count = 1
	in.Slots[0] = 0
	in.Commands[0] = InputCommand{
		YawQ:    simmath.YawToQuant(0),
		PitchQ:  simmath.PitchToQuant(0),
		Buttons: ButtonFire,
	}
	s.Step(in)
	var ev []Event
	s.DrainEvents(&ev)
	hit := false
	for _, e := range ev {
		if e.Kind == EvHitConfirm {
			hit = true
		}
	}
	if !hit {
		t.Fatal("expected hit confirm")
	}
	if s.State().Players[1].Hp >= s.cfg.MaxHp {
		t.Fatalf("hp %v", s.State().Players[1].Hp)
	}
}

func TestApplyDamageOff(t *testing.T) {
	s := New(DefaultConfig(), FlatGround())
	s.ApplyDamage = false
	s.SpawnPlayer(0, simmath.Vec3{Y: 0.9}, 1)
	s.SpawnPlayer(1, simmath.Vec3{Y: 0.9, Z: 12}, 2)
	hp := s.State().Players[1].Hp
	var in InputSet
	in.Count = 1
	in.Slots[0] = 0
	in.Commands[0] = InputCommand{YawQ: simmath.YawToQuant(0), PitchQ: simmath.PitchToQuant(0), Buttons: ButtonFire}
	s.Step(in)
	if s.State().Players[1].Hp != hp {
		t.Fatal("predicted sim must not apply damage")
	}
	var ev []Event
	s.DrainEvents(&ev)
	for _, e := range ev {
		if e.Kind == EvHitConfirm || e.Kind == EvImpact || e.Kind == EvDied {
			t.Fatal("predicted sim must not emit hit/damage events")
		}
	}
}

func TestLagCompensationHits(t *testing.T) {
	// TEST-026: aim at visible (rewound) center, ≥97% confirms up to 300 ms (Bad).
	rtts := []int{40, 90, 180, 300}
	for _, rttMs := range rtts {
		hits, shots := lagcompRun(rttMs, 6)
		if shots == 0 {
			t.Fatalf("rtt %d: no shots", rttMs)
		}
		ratio := float64(hits) / float64(shots)
		if ratio < 0.97 {
			t.Fatalf("TEST-026 rtt=%dms hits=%d/%d ratio=%.3f", rttMs, hits, shots, ratio)
		}
	}
}

func lagcompRun(rttMs, interp int) (hits, shots int) {
	cfg := DefaultConfig()
	s := New(cfg, FlatGround())
	s.SpawnPlayer(0, simmath.Vec3{X: 0, Y: 0.9, Z: 0}, 1)
	s.SpawnPlayer(1, simmath.Vec3{X: 0, Y: 0.9, Z: 12}, 2)
	s.InterpDelay[0] = uint8(interp)
	s.RttTicks[0] = uint16(rttMs * cfg.TickHz / 1000)
	var in InputSet
	for i := 0; i < 360; i++ {
		in.Count = 2
		in.Slots[0] = 0
		in.Slots[1] = 1
		in.Commands[1] = InputCommand{MoveX: 127, YawQ: simmath.YawToQuant(0), PitchQ: simmath.PitchToQuant(0)}
		lag := uint32(s.InterpDelay[0]) + uint32((s.RttTicks[0]+1)/2)
		rewind := s.Tick()
		if rewind > lag {
			rewind = rewind - lag
		} else {
			rewind = 0
		}
		frame, ok := s.Hitboxes.TryGet(rewind)
		tx := s.state.Players[1].Position.X
		ty := s.state.Players[1].Position.Y + s.cfg.HbTorsoY
		tz := s.state.Players[1].Position.Z
		if ok {
			tx = frame.PPos[1].X
			ty = frame.PPos[1].Y + s.cfg.HbTorsoY
			tz = frame.PPos[1].Z
		}
		muzzle := s.muzzle(&s.state.Players[0])
		dx := tx - muzzle.X
		dy := ty - muzzle.Y
		dz := tz - muzzle.Z
		yaw := simmath.Atan2(dx, dz)
		horiz := simmath.Sqrt(dx*dx + dz*dz)
		pitch := simmath.Atan2(dy, horiz)
		fire := uint16(0)
		if i > 40 {
			fire = ButtonFire
		}
		in.Commands[0] = InputCommand{
			Tick:       s.Tick(),
			YawQ:       simmath.YawToQuant(yaw),
			PitchQ:     simmath.PitchToQuant(pitch),
			Buttons:    fire,
			WeaponSlot: 0,
		}
		s.Step(in)
		// Keep the target alive so the sample is hit-rate, not time-to-kill.
		if s.state.Players[1].Occupied {
			s.state.Players[1].Hp = s.cfg.MaxHp
			s.state.Players[1].MoveState = MoveRun
		}
		var ev []Event
		s.DrainEvents(&ev)
		for _, e := range ev {
			if e.Kind == EvShot && e.Slot == 0 {
				shots++
			}
			if e.Kind == EvHitConfirm && e.Slot == 0 {
				hits++
			}
		}
		s.Hitboxes.Store(s.state)
	}
	return hits, shots
}

func TestPassengerFiresSideways(t *testing.T) {
	s := New(DefaultConfig(), FlatGround())
	y := s.VehicleRestY()
	s.SpawnVehicle(0, simmath.Vec3{Y: y}, 0)
	s.SpawnPlayer(0, simmath.Vec3{X: 0.4, Y: 0.9, Z: 0.2}, 1)
	if !s.TryEnterVehicle(0, 0, 1) {
		t.Fatal("enter passenger")
	}
	if s.State().Players[0].SeatIndex == 0 {
		if !s.TrySwitchSeat(0, 1) {
			t.Fatal("switch to passenger")
		}
	}
	ammo := s.State().Players[0].Ammo0
	var in InputSet
	in.Count = 1
	in.Slots[0] = 0
	in.Commands[0] = InputCommand{YawQ: simmath.YawToQuant(simmath.Pi * 0.5), PitchQ: simmath.PitchToQuant(0), Buttons: ButtonFire}
	s.Step(in)
	if s.State().Players[0].Ammo0 == ammo {
		t.Fatal("passenger should fire when aiming sideways")
	}
}

func TestLauncherExplodes(t *testing.T) {
	s := New(DefaultConfig(), FlatGround())
	s.SpawnPlayer(0, simmath.Vec3{Y: 0.9}, 1)
	s.SpawnPlayer(1, simmath.Vec3{Y: 0.9, Z: 8}, 2)
	var in InputSet
	in.Count = 1
	in.Slots[0] = 0
	in.Commands[0] = InputCommand{YawQ: simmath.YawToQuant(0), PitchQ: simmath.PitchToQuant(0), Buttons: ButtonFire, WeaponSlot: 3}
	s.Step(in)
	exploded := false
	for i := 0; i < 40; i++ {
		in.Commands[0].Buttons = 0
		s.Step(in)
		var ev []Event
		s.DrainEvents(&ev)
		for _, e := range ev {
			if e.Kind == EvExplosion {
				exploded = true
			}
		}
	}
	if !exploded {
		t.Fatal("expected explosion")
	}
	if s.State().Players[1].Hp >= s.cfg.MaxHp {
		t.Fatal("explosion should damage nearby player")
	}
}
