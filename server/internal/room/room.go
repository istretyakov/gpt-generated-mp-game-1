package room

import (
	"log/slog"
	"time"

	"mpgame/server/internal/chat"
	"mpgame/server/internal/history"
	"mpgame/server/internal/metrics"
	"mpgame/server/internal/protocol"
	"mpgame/server/internal/replication"
	"mpgame/server/internal/session"
	"mpgame/server/internal/sim"
	"mpgame/server/internal/simmath"
	"mpgame/server/internal/transport"
)

type playerNet struct {
	peer        *session.Peer
	buf         InputBuf
	hist        replication.Hist
	ack         uint32
	lastApplied uint32
	skipSnaps   int
	interpDelay uint8
	bytesTick   int
}

type pendingChat struct {
	from uint16
	msg  protocol.ChatSend
}

type Room struct {
	Log        *slog.Logger
	Sim        sim.Simulation
	Hub        *session.Hub
	Metrics    *metrics.Registry
	TickHz     int
	SnapshotHz int
	Chat       *chat.Service
	Inbox      <-chan transport.Incoming
	History    *history.Buffer
	Spawn      simmath.Vec3

	players [sim.MaxPlayers]*playerNet
	pending []pendingChat
	enc     *replication.Encoder
	inputs  sim.InputSet
	world   sim.WorldState
	pace    int

	stop chan struct{}
	done chan struct{}
}

func New(log *slog.Logger, s sim.Simulation, hub *session.Hub, met *metrics.Registry, tickHz, snapshotHz int, inbox <-chan transport.Incoming, chatCfg chat.Config) *Room {
	if tickHz <= 0 {
		tickHz = 60
	}
	chatCfg.TickHz = tickHz
	if snapshotHz <= 0 {
		snapshotHz = 30
	}
	r := &Room{
		Log:        log,
		Sim:        s,
		Hub:        hub,
		Metrics:    met,
		TickHz:     tickHz,
		SnapshotHz: snapshotHz,
		Inbox:      inbox,
		History:    &history.Buffer{},
		Spawn:      simmath.Vec3{X: 0, Y: 0.9, Z: 0},
		enc:        replication.NewEncoder(),
		Chat:       chat.New(chatCfg, log),
		stop:       make(chan struct{}),
		done:       make(chan struct{}),
	}
	if sp, ok := s.(*sim.Sim); ok {
		y := sp.VehicleRestY()
		sp.SpawnVehicle(0, simmath.Vec3{X: 6, Y: y, Z: 4}, 0)
	}
	hub.OnAccept = r.onAccept
	hub.OnLeave = r.onLeave
	hub.OnInput = r.onInput
	hub.OnReliable = r.onReliable
	return r
}

func (r *Room) onAccept(p *session.Peer) {
	if sp, ok := r.Sim.(*sim.Sim); ok {
		sp.SpawnPlayer(p.ClientID, r.Spawn, uint32(p.ClientID)+1)
	}
	r.players[p.ClientID] = &playerNet{peer: p}
	// SKIN-002: initialize late joiners and publish only server-validated appearance.
	for _, pn := range r.players {
		if pn == nil || pn.peer == nil {
			continue
		}
		r.Hub.SendReliable(p, appearancePayload(pn.peer))
		if pn.peer != p {
			r.Hub.SendReliable(pn.peer, appearancePayload(p))
		}
	}
	if r.Chat != nil {
		r.Chat.Join(p.ClientID, p.Nickname)
		r.Chat.BroadcastPlayerList(p.ClientID)
		r.Chat.AnnounceJoin(p.ClientID)
	}
	if r.Metrics != nil {
		r.Metrics.Players.Add(1)
	}
}

func appearancePayload(p *session.Peer) []byte {
	w := protocol.NewWriter(make([]byte, 0, 4))
	w.WriteBits(uint64(protocol.MsgPlayerAppearance), 8)
	protocol.PlayerAppearance{ClientId: p.ClientID, Skin: p.Skin}.Encode(w)
	return w.Bytes()
}

func (r *Room) onLeave(p *session.Peer) {
	if p == nil {
		return
	}
	if sp, ok := r.Sim.(*sim.Sim); ok {
		sp.DespawnPlayer(p.ClientID)
	}
	if r.Chat != nil {
		r.Chat.AnnounceLeave(p.ClientID, p.LeaveReason)
		r.Chat.Leave(p.ClientID)
	}
	r.players[p.ClientID] = nil
	if r.Metrics != nil {
		r.Metrics.Players.Add(-1)
	}
}

func (r *Room) onInput(p *session.Peer, payload []byte) {
	pn := r.players[p.ClientID]
	if pn == nil {
		return
	}
	h, cmds, ok := protocol.DecodeClientInputMsg(payload)
	if !ok {
		pn.buf.Invalid++
		return
	}
	pn.ack = h.AckSnapshotTick
	if h.InterpDelayTicks > 20 {
		pn.interpDelay = 20
	} else {
		pn.interpDelay = h.InterpDelayTicks
	}
	st := r.Sim.Tick()
	for i := 0; i < len(cmds); i++ {
		c := cmds[i]
		cmd := sim.InputCommand{
			Tick:       h.FirstTick + uint32(i),
			MoveX:      c.MoveX,
			MoveY:      c.MoveY,
			YawQ:       c.YawQ,
			PitchQ:     c.PitchQ,
			Buttons:    c.Buttons,
			WeaponSlot: c.WeaponSlot,
		}
		pn.buf.Push(cmd, st)
	}
}

func (r *Room) onReliable(p *session.Peer, payload []byte) {
	if p == nil || len(payload) == 0 || payload[0] != protocol.MsgChatSend {
		return
	}
	msg, ok := protocol.DecodeChatSend(protocol.NewReader(payload[1:]))
	if !ok {
		if r.Chat != nil {
			r.Chat.Stats.RejectedMalformed++
		}
		return
	}
	r.pending = append(r.pending, pendingChat{from: p.ClientID, msg: msg})
}

func (r *Room) Run() {
	defer close(r.done)
	defer func() {
		if rec := recover(); rec != nil {
			r.Log.Error("room panic", "err", rec, "tick", r.Sim.Tick())
		}
	}()
	dt := time.Second / time.Duration(r.TickHz)
	ticker := time.NewTicker(dt)
	defer ticker.Stop()
	snapEvery := r.TickHz / r.SnapshotHz
	if snapEvery < 1 {
		snapEvery = 1
	}
	var acc time.Duration
	last := time.Now()
	for {
		select {
		case <-r.stop:
			return
		case in := <-r.Inbox:
			r.Hub.Handle(time.Now(), in)
		case now := <-ticker.C:
			elapsed := now.Sub(last)
			last = now
			acc += elapsed
			steps := 0
			for acc >= dt && steps < 4 {
				r.tickOnce(snapEvery)
				acc -= dt
				steps++
			}
			if acc >= dt {
				skipped := int(acc / dt)
				acc = acc % dt
				if r.Metrics != nil {
					r.Metrics.TicksSkipped.Add(uint64(skipped))
					r.Metrics.TickOverruns.Add(1)
				}
			}
		}
	}
}

func (r *Room) tickOnce(snapEvery int) {
	start := time.Now()
	r.drainInbox()
	tick := r.Sim.Tick()
	r.inputs.Count = 0
	if sp, ok := r.Sim.(*sim.Sim); ok {
		for s := uint16(0); s < sim.MaxPlayers; s++ {
			if r.players[s] != nil {
				sp.InterpDelay[s] = r.players[s].interpDelay
			}
		}
	}
	for s := uint16(0); s < sim.MaxPlayers; s++ {
		pn := r.players[s]
		if pn == nil {
			continue
		}
		cmd, ok, coast := pn.buf.Take(tick)
		if coast {
			if r.Metrics != nil {
				r.Metrics.InputStarved.Add(1)
			}
			continue
		}
		if !ok {
			continue
		}
		i := r.inputs.Count
		r.inputs.Slots[i] = s
		r.inputs.Commands[i] = cmd
		r.inputs.Count++
		pn.lastApplied = tick
		if pn.buf.Late > 0 && r.Metrics != nil {
			r.Metrics.InputLate.Store(uint64(pn.buf.Late))
		}
	}
	r.Sim.Step(r.inputs)
	r.Sim.Save(&r.world)
	r.storeHistory()
	r.processChat()
	r.sendEvents()
	if int(r.Sim.Tick())%snapEvery == 0 {
		r.sendSnapshots()
	}
	r.flushChat()
	if r.Metrics != nil {
		r.Metrics.ServerTick.Store(r.Sim.Tick())
		if sp, ok := r.Sim.(*sim.Sim); ok {
			r.Metrics.LagCompRejected.Store(uint64(sp.LagCompRejected))
		}
		if time.Since(start) > time.Second/time.Duration(r.TickHz) {
			r.Metrics.TickOverruns.Add(1)
		}
	}
	r.Hub.Sweep(start)
}

func (r *Room) storeHistory() {
	for a := 0; a < r.world.ActivePlayerCount; a++ {
		s := r.world.ActivePlayerSlots[a]
		p := r.world.Players[s]
		p.Position.X = protocol.SnapPosX(p.Position.X)
		p.Position.Y = protocol.SnapPosY(p.Position.Y)
		p.Position.Z = protocol.SnapPosZ(p.Position.Z)
		r.world.Players[s] = p
	}
	if sp, ok := r.Sim.(*sim.Sim); ok {
		sp.Hitboxes.Store(r.world)
	}
	var x, y, z [sim.MaxPlayers]float32
	var occ [sim.MaxPlayers]bool
	for a := 0; a < r.world.ActivePlayerCount; a++ {
		s := r.world.ActivePlayerSlots[a]
		p := r.world.Players[s]
		x[s], y[s], z[s] = p.Position.X, p.Position.Y, p.Position.Z
		occ[s] = p.Occupied
	}
	r.History.Store(r.world.Tick, x[:], y[:], z[:], occ[:])
}

func (r *Room) sendEvents() {
	var evs []sim.Event
	r.Sim.DrainEvents(&evs)
	if len(evs) == 0 {
		return
	}
	wire := make([]protocol.WireEvent, len(evs))
	for i := range evs {
		e := evs[i]
		wire[i] = protocol.WireEvent{
			Kind: e.Kind, Tick: e.Tick, Slot: e.Slot, Target: e.Target, Amount: e.Amount,
			Weapon: e.Weapon, Zone: e.Zone, ShotIndex: e.ShotIndex,
			Ox: e.Ox, Oy: e.Oy, Oz: e.Oz, Dx: e.Dx, Dy: e.Dy, Dz: e.Dz,
		}
	}
	wRel := protocol.NewWriter(make([]byte, 0, 256))
	protocol.EncodeEvents(wRel, wire, true)
	wUn := protocol.NewWriter(make([]byte, 0, 256))
	protocol.EncodeEvents(wUn, wire, false)
	rel := wRel.Bytes()
	un := wUn.Bytes()
	for s := uint16(0); s < sim.MaxPlayers; s++ {
		pn := r.players[s]
		if pn == nil || pn.peer == nil {
			continue
		}
		if len(un) > 2 {
			pn.bytesTick += r.Hub.SendUnreliable(pn.peer, un)
		}
		if len(rel) > 2 {
			pn.bytesTick += r.Hub.SendReliable(pn.peer, rel)
		}
	}
}

func (r *Room) sendSnapshots() {
	started := r.pace
	r.pace++
	for k := 0; k < sim.MaxPlayers; k++ {
		s := uint16((started + k) % sim.MaxPlayers)
		pn := r.players[s]
		if pn == nil || pn.peer == nil {
			continue
		}
		health := int8(pn.buf.FutureDepth(r.Sim.Tick()))
		force := pn.ack == 0 || !pn.hist.Has(pn.ack)
		payload := r.enc.Encode(r.world, s, pn.lastApplied, health, pn.ack, &pn.hist, force)
		pn.bytesTick += r.Hub.SendUnreliable(pn.peer, payload)
	}
}

func (r *Room) processChat() {
	if r.Chat == nil {
		r.pending = r.pending[:0]
		return
	}
	tick := r.Sim.Tick()
	for s := uint16(0); s < sim.MaxPlayers; s++ {
		if r.players[s] == nil {
			continue
		}
		r.players[s].bytesTick = 0
		if s < uint16(len(r.world.Players)) {
			p := r.world.Players[s]
			r.Chat.SetPos(s, p.Position.X, p.Position.Y, p.Position.Z, p.Occupied)
		}
	}
	for i := range r.pending {
		r.Chat.HandleSend(r.pending[i].from, r.pending[i].msg, tick)
	}
	r.pending = r.pending[:0]
}

func (r *Room) flushChat() {
	if r.Chat == nil {
		return
	}
	cfg := r.Chat.Config()
	for s := uint16(0); s < sim.MaxPlayers; s++ {
		pn := r.players[s]
		if pn == nil || pn.peer == nil {
			continue
		}
		remain := protocol.MaxPacketBytes - pn.bytesTick
		if remain < 0 {
			remain = 0
		}
		budget := cfg.BytesPerTick
		if remain < budget {
			budget = remain
		}
		msgs := r.Chat.Flush(s, budget)
		for _, m := range msgs {
			pn.bytesTick += r.Hub.SendReliable(pn.peer, m)
		}
		r.Hub.FlushReliable(pn.peer)
	}
	if r.Metrics != nil {
		st := r.Chat.Stats
		r.Metrics.ChatMessagesAll.Store(st.MessagesAll)
		r.Metrics.ChatMessagesLocal.Store(st.MessagesLocal)
		r.Metrics.ChatMessagesWhisper.Store(st.MessagesWhisper)
		r.Metrics.ChatRejectedRate.Store(st.RejectedRate)
		r.Metrics.ChatRejectedMalformed.Store(st.RejectedMalformed)
		r.Metrics.ChatBytesOut.Store(st.BytesOut)
		r.Metrics.ChatQueueDropped.Store(st.QueueDropped)
	}
}

func (r *Room) drainInbox() {
	for {
		select {
		case in := <-r.Inbox:
			r.Hub.Handle(time.Now(), in)
		default:
			return
		}
	}
}

func (r *Room) Stop() {
	close(r.stop)
	<-r.done
}
