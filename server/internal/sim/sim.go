package sim

import "mpgame/server/internal/simmath"

type NullSimulation struct {
	tick uint32
}

func NewNull() *NullSimulation {
	return &NullSimulation{}
}

func (s *NullSimulation) Tick() uint32 { return s.tick }

func (s *NullSimulation) Step(inputs InputSet) {
	_ = inputs
	s.tick++
}

func (s *NullSimulation) Save(dst *WorldState) {
	*dst = WorldState{Tick: s.tick}
}

func (s *NullSimulation) Restore(src *WorldState) {
	s.tick = src.Tick
}

func (s *NullSimulation) DrainEvents(dst *[]Event) {
	if dst == nil {
		return
	}
	*dst = (*dst)[:0]
}

type Sim struct {
	cfg         Config
	world       CollisionWorld
	dt          float32
	cosMaxSlope float32
	state       WorldState
	events      [MaxEvents]Event
	eventCount  int
	sortSlots   [MaxPlayers]uint16
	sortCmds    [MaxPlayers]InputCommand
	hasInput    [MaxPlayers]bool
	cmdBySlot   [MaxPlayers]InputCommand
	ApplySeatButtons bool
	PredictSlot      uint16
	wTravel     [4]float32
	wLoad       [4]float32
	wContact    [4]bool
	wPos        [4]simmath.Vec3
	wFwd        [4]simmath.Vec3
	wRight      [4]simmath.Vec3
	obbA        [3]simmath.Vec3
	obbB        [3]simmath.Vec3
	ApplyDamage    bool
	EventsReplayed bool
	Hitboxes       HitboxHistory
	InterpDelay    [MaxPlayers]uint8
	RttTicks       [MaxPlayers]uint16
	LagCompRejected int
}

func New(cfg Config, world CollisionWorld) *Sim {
	hz := cfg.TickHz
	if hz <= 0 {
		hz = 60
	}
	s := &Sim{
		cfg:              cfg,
		world:            world,
		dt:               1 / float32(hz),
		cosMaxSlope:      simmath.Cos(simmath.DegToRad(cfg.MaxSlopeDeg)),
		ApplySeatButtons: true,
		PredictSlot:      NoSeat,
		ApplyDamage:      true,
	}
	s.state.WorldRng = simmath.SeedPCG(0xC0FFEE, 1)
	return s
}

func (s *Sim) Tick() uint32 { return s.state.Tick }

func (s *Sim) State() WorldState { return s.state }

func (s *Sim) SpawnPlayer(slot uint16, pos simmath.Vec3, playerSeed uint32) {
	if slot >= MaxPlayers {
		return
	}
	p := &s.state.Players[slot]
	if p.Occupied {
		s.DespawnPlayer(slot)
		p = &s.state.Players[slot]
	}
	gen := p.Generation + 1
	if gen == 0 {
		gen = 1
	}
	*p = PlayerState{}
	p.Occupied = true
	p.Id = EntityId{Slot: slot, Generation: gen}
	p.Generation = gen
	p.Position = pos
	p.Hp = s.cfg.MaxHp
	p.SeatVehicleSlot = NoSeat
	p.PlayerSeed = playerSeed
	p.MoveState = MoveIdle
	p.Ammo0 = uint8(s.cfg.WpnMag[0])
	p.Ammo1 = uint8(s.cfg.WpnMag[1])
	p.Ammo2 = uint8(s.cfg.WpnMag[2])
	p.Ammo3 = uint8(s.cfg.WpnMag[3])
	s.insertActiveSlot(slot)
}

func (s *Sim) DespawnPlayer(slot uint16) {
	if slot >= MaxPlayers {
		return
	}
	p := &s.state.Players[slot]
	if !p.Occupied {
		return
	}
	gen := p.Generation
	*p = PlayerState{}
	p.Generation = gen
	s.removeActiveSlot(slot)
}

func (s *Sim) Step(inputs InputSet) {
	s.eventCount = 0
	for i := 0; i < MaxPlayers; i++ {
		s.hasInput[i] = false
	}

	n := int(inputs.Count)
	if n > MaxPlayers {
		n = MaxPlayers
	}
	if n > 0 {
		for i := 0; i < n; i++ {
			s.sortSlots[i] = inputs.Slots[i]
			s.sortCmds[i] = inputs.Commands[i]
		}
		for i := 1; i < n; i++ {
			slot := s.sortSlots[i]
			cmd := s.sortCmds[i]
			j := i - 1
			for j >= 0 && s.sortSlots[j] > slot {
				s.sortSlots[j+1] = s.sortSlots[j]
				s.sortCmds[j+1] = s.sortCmds[j]
				j--
			}
			s.sortSlots[j+1] = slot
			s.sortCmds[j+1] = cmd
		}
		for i := 0; i < n; i++ {
			slot := s.sortSlots[i]
			if slot >= MaxPlayers {
				continue
			}
			s.hasInput[slot] = true
			s.cmdBySlot[slot] = s.sortCmds[i]
		}
	}

	s.processSeatButtons()
	s.stepVehicles()

	for a := 0; a < s.state.ActivePlayerCount; a++ {
		slot := s.state.ActivePlayerSlots[a]
		var cmd InputCommand
		has := s.hasInput[slot]
		if has {
			cmd = s.cmdBySlot[slot]
		}
		s.stepCharacter(slot, cmd, has)
	}

	s.syncSeatedPlayers()
	s.stepCombat()
	s.state.Tick++
}

func (s *Sim) Save(dst *WorldState) {
	*dst = s.state
}

func (s *Sim) Restore(src *WorldState) {
	s.state = *src
}

func (s *Sim) DrainEvents(dst *[]Event) {
	if dst == nil {
		return
	}
	*dst = append((*dst)[:0], s.events[:s.eventCount]...)
	s.eventCount = 0
}

func (s *Sim) insertActiveSlot(slot uint16) {
	i := 0
	for i < s.state.ActivePlayerCount && s.state.ActivePlayerSlots[i] < slot {
		i++
	}
	if i < s.state.ActivePlayerCount && s.state.ActivePlayerSlots[i] == slot {
		return
	}
	for j := s.state.ActivePlayerCount; j > i; j-- {
		s.state.ActivePlayerSlots[j] = s.state.ActivePlayerSlots[j-1]
	}
	s.state.ActivePlayerSlots[i] = slot
	s.state.ActivePlayerCount++
}

func (s *Sim) removeActiveSlot(slot uint16) {
	i := 0
	for i < s.state.ActivePlayerCount && s.state.ActivePlayerSlots[i] != slot {
		i++
	}
	if i >= s.state.ActivePlayerCount {
		return
	}
	for j := i; j < s.state.ActivePlayerCount-1; j++ {
		s.state.ActivePlayerSlots[j] = s.state.ActivePlayerSlots[j+1]
	}
	s.state.ActivePlayerCount--
}

func (s *Sim) pushEvent(kind uint8, slot uint16, amount float32) {
	if s.eventCount >= MaxEvents {
		return
	}
	s.events[s.eventCount] = Event{
		Kind:     kind,
		Tick:     s.state.Tick,
		Slot:     slot,
		Amount:   amount,
		Replayed: s.EventsReplayed,
	}
	s.eventCount++
}
