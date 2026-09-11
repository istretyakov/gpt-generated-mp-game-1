package chat

import (
	"log/slog"

	"mpgame/server/internal/protocol"
)

const MaxClients = 64

type Config struct {
	Enabled            bool
	MaxBytes           int
	MaxRunes           int
	Burst              float64
	RefillPerS         float64
	MinIntervalMs      int
	LocalRadiusM       float32
	QueuePerClient     int
	BytesPerTick       int
	TickHz             int
	DuplicateWindowS   int
	RateLimitedNotifyS int
	LogText            bool
}

func DefaultConfig() Config {
	return Config{
		Enabled:            true,
		MaxBytes:           200,
		MaxRunes:           120,
		Burst:              3,
		RefillPerS:         0.5,
		MinIntervalMs:      500,
		LocalRadiusM:       40,
		QueuePerClient:     32,
		BytesPerTick:       512,
		TickHz:             60,
		DuplicateWindowS:   5,
		RateLimitedNotifyS: 3,
	}
}

type Stats struct {
	MessagesAll       uint64
	MessagesLocal     uint64
	MessagesWhisper   uint64
	RejectedRate      uint64
	RejectedMalformed uint64
	RejectedDisabled  uint64
	RejectedEmpty     uint64
	RejectedTarget    uint64
	BytesOut          uint64
	QueueDropped      uint64
}

type Pos struct {
	X, Y, Z float32
	Ok      bool
}

type player struct {
	used             bool
	ready            bool
	nick             string
	tokens           float64
	hasRefill        bool
	lastRefillTick   uint32
	lastAcceptTick   uint32
	lastDupTick      uint32
	lastDupText      string
	lastRateNoteTick uint32
	acceptedBurst    int
	q                [][]byte
	pos              Pos
}

type Service struct {
	cfg   Config
	log   *slog.Logger
	p     [MaxClients]player
	Stats Stats
}

func New(cfg Config, log *slog.Logger) *Service {
	if cfg.TickHz <= 0 {
		cfg.TickHz = 60
	}
	if cfg.Burst <= 0 {
		cfg.Burst = 3
	}
	if cfg.QueuePerClient <= 0 {
		cfg.QueuePerClient = 32
	}
	s := &Service{cfg: cfg, log: log}
	return s
}

func (s *Service) Config() Config { return s.cfg }

func (s *Service) Join(id uint16, nick string) {
	if int(id) >= MaxClients {
		return
	}
	s.p[id] = player{
		used:      true,
		ready:     false,
		nick:      SanitizeNick(nick),
		tokens:    s.cfg.Burst,
		hasRefill: true,
	}
}

func (s *Service) Leave(id uint16) {
	if int(id) >= MaxClients {
		return
	}
	s.p[id] = player{}
}

func (s *Service) SetReady(id uint16, ready bool) {
	if int(id) >= MaxClients || !s.p[id].used {
		return
	}
	s.p[id].ready = ready
}

func (s *Service) SetPos(id uint16, x, y, z float32, ok bool) {
	if int(id) >= MaxClients || !s.p[id].used {
		return
	}
	if ok {
		s.p[id].pos = Pos{X: x, Y: y, Z: z, Ok: true}
	}
}

func (s *Service) Nick(id uint16) string {
	if int(id) >= MaxClients || !s.p[id].used {
		return ""
	}
	return s.p[id].nick
}

func (s *Service) SnapshotPlayers() (ids []uint16, nicks []string) {
	for i := uint16(0); i < MaxClients; i++ {
		if !s.p[i].used {
			continue
		}
		ids = append(ids, i)
		nicks = append(nicks, s.p[i].nick)
	}
	return ids, nicks
}

func (s *Service) BroadcastPlayerList(to uint16) {
	ids, nicks := s.SnapshotPlayers()
	s.push(to, protocol.EncodePlayerList(ids, nicks))
	s.SetReady(to, true)
}

func (s *Service) AnnounceJoin(id uint16) {
	nick := s.Nick(id)
	msg := protocol.EncodePlayerJoined(protocol.PlayerJoined{ClientId: id, Nickname: nick})
	sys := protocol.EncodeChatSystem(protocol.ChatSystem{
		Code: uint8(protocol.ChatSystemCodePlayerJoined), ActorClientId: id, Arg: 0,
	})
	for i := uint16(0); i < MaxClients; i++ {
		if !s.p[i].used || !s.p[i].ready {
			continue
		}
		if i != id {
			s.push(i, msg)
		}
		s.push(i, sys)
	}
}

func (s *Service) AnnounceLeave(id uint16, reason uint8) {
	msg := protocol.EncodePlayerLeft(protocol.PlayerLeft{ClientId: id, Reason: reason})
	sys := protocol.EncodeChatSystem(protocol.ChatSystem{
		Code: uint8(protocol.ChatSystemCodePlayerLeft), ActorClientId: id, Arg: uint16(reason),
	})
	for i := uint16(0); i < MaxClients; i++ {
		if !s.p[i].used || !s.p[i].ready || i == id {
			continue
		}
		s.push(i, msg)
		s.push(i, sys)
	}
}

func (s *Service) HandleSend(from uint16, msg protocol.ChatSend, tick uint32) {
	if int(from) >= MaxClients || !s.p[from].used {
		return
	}
	if !s.cfg.Enabled {
		s.Stats.RejectedDisabled++
		s.push(from, protocol.EncodeChatSystem(protocol.ChatSystem{
			Code: uint8(protocol.ChatSystemCodeChatDisabled), ActorClientId: protocol.NoneClientId,
		}))
		return
	}
	if msg.Scope == uint8(protocol.ChatScopeSystem) {
		s.Stats.RejectedMalformed++
		return
	}
	if msg.Scope > uint8(protocol.ChatScopeWhisper) {
		s.Stats.RejectedMalformed++
		return
	}
	s.refill(from, tick)
	p := &s.p[from]
	if !s.allowRate(from, tick, msg.Text) {
		s.Stats.RejectedRate++
		s.noteRateLimited(from, tick)
		return
	}
	text := Sanitize(msg.Text, s.cfg.MaxRunes, s.cfg.MaxBytes)
	if text == "" {
		s.Stats.RejectedEmpty++
		return
	}
	p.lastAcceptTick = tick
	p.lastDupTick = tick
	p.lastDupText = msg.Text
	p.acceptedBurst++
	p.tokens--
	if p.tokens < 0 {
		p.tokens = 0
	}

	recipients := s.recipients(from, protocol.ChatScope(msg.Scope), msg.TargetClientId)
	if protocol.ChatScope(msg.Scope) == protocol.ChatScopeWhisper && len(recipients) == 0 {
		s.Stats.RejectedTarget++
		s.push(from, protocol.EncodeChatSystem(protocol.ChatSystem{
			Code: uint8(protocol.ChatSystemCodeTargetNotFound), ActorClientId: msg.TargetClientId,
		}))
		return
	}
	out := protocol.EncodeChatMessage(protocol.ChatMessage{
		FromClientId: from,
		Scope:        msg.Scope,
		ServerTick:   tick,
		Text:         text,
	})
	for _, to := range recipients {
		s.push(to, out)
	}
	switch protocol.ChatScope(msg.Scope) {
	case protocol.ChatScopeAll:
		s.Stats.MessagesAll++
	case protocol.ChatScopeLocal:
		s.Stats.MessagesLocal++
	case protocol.ChatScopeWhisper:
		s.Stats.MessagesWhisper++
	}
	if s.log != nil {
		attrs := []any{"client_id", from, "nick", p.nick, "scope", msg.Scope, "len", len(text), "recipients", len(recipients)}
		if s.cfg.LogText {
			attrs = append(attrs, "text", text)
		}
		s.log.Info("chat", attrs...)
	}
}

func (s *Service) Flush(id uint16, budget int) [][]byte {
	if int(id) >= MaxClients || !s.p[id].used || !s.p[id].ready {
		return nil
	}
	if budget <= 0 {
		return nil
	}
	p := &s.p[id]
	var out [][]byte
	sent := 0
	for len(p.q) > 0 {
		msg := p.q[0]
		if sent+len(msg) > budget {
			break
		}
		p.q = p.q[1:]
		out = append(out, msg)
		sent += len(msg)
		s.Stats.BytesOut += uint64(len(msg))
	}
	return out
}

func (s *Service) refill(id uint16, tick uint32) {
	p := &s.p[id]
	if !p.hasRefill {
		p.tokens = s.cfg.Burst
		p.lastRefillTick = tick
		p.hasRefill = true
		return
	}
	if tick <= p.lastRefillTick {
		return
	}
	dt := float64(tick-p.lastRefillTick) / float64(s.cfg.TickHz)
	p.tokens += dt * s.cfg.RefillPerS
	if p.tokens > s.cfg.Burst {
		p.tokens = s.cfg.Burst
	}
	p.lastRefillTick = tick
}

func (s *Service) allowRate(id uint16, tick uint32, text string) bool {
	p := &s.p[id]
	if p.lastDupText != "" && text == p.lastDupText && s.cfg.DuplicateWindowS > 0 {
		win := uint32(s.cfg.DuplicateWindowS * s.cfg.TickHz)
		if tick-p.lastDupTick <= win {
			return false
		}
	}
	if p.tokens < 1 {
		return false
	}
	if p.lastAcceptTick != 0 && s.cfg.MinIntervalMs > 0 {
		elapsedMs := float64(tick-p.lastAcceptTick) * 1000.0 / float64(s.cfg.TickHz)
		if elapsedMs > 0 && elapsedMs < float64(s.cfg.MinIntervalMs) && p.acceptedBurst >= int(s.cfg.Burst) {
			return false
		}
		if elapsedMs >= float64(s.cfg.MinIntervalMs) {
			p.acceptedBurst = 0
		}
	}
	return true
}

func (s *Service) noteRateLimited(id uint16, tick uint32) {
	p := &s.p[id]
	win := uint32(s.cfg.RateLimitedNotifyS * s.cfg.TickHz)
	if p.lastRateNoteTick != 0 && tick-p.lastRateNoteTick < win {
		return
	}
	p.lastRateNoteTick = tick
	s.push(id, protocol.EncodeChatSystem(protocol.ChatSystem{
		Code: uint8(protocol.ChatSystemCodeRateLimited), ActorClientId: protocol.NoneClientId,
	}))
}

func (s *Service) recipients(from uint16, scope protocol.ChatScope, target uint16) []uint16 {
	switch scope {
	case protocol.ChatScopeAll:
		var out []uint16
		for i := uint16(0); i < MaxClients; i++ {
			if s.p[i].used && s.p[i].ready {
				out = append(out, i)
			}
		}
		return out
	case protocol.ChatScopeLocal:
		sp := s.p[from].pos
		r := s.cfg.LocalRadiusM
		r2 := r * r
		var out []uint16
		for i := uint16(0); i < MaxClients; i++ {
			if !s.p[i].used || !s.p[i].ready {
				continue
			}
			if i == from {
				out = append(out, i)
				continue
			}
			if !sp.Ok || !s.p[i].pos.Ok {
				continue
			}
			dx := s.p[i].pos.X - sp.X
			dy := s.p[i].pos.Y - sp.Y
			dz := s.p[i].pos.Z - sp.Z
			if dx*dx+dy*dy+dz*dz <= r2 {
				out = append(out, i)
			}
		}
		return out
	case protocol.ChatScopeWhisper:
		if int(target) >= MaxClients || !s.p[target].used || !s.p[target].ready || target == protocol.NoneClientId {
			return nil
		}
		if target == from {
			return []uint16{from}
		}
		return []uint16{from, target}
	default:
		return nil
	}
}

func (s *Service) push(id uint16, payload []byte) {
	if int(id) >= MaxClients || !s.p[id].used {
		return
	}
	p := &s.p[id]
	dropped := 0
	for len(p.q) >= s.cfg.QueuePerClient {
		p.q = p.q[1:]
		dropped++
	}
	p.q = append(p.q, payload)
	if dropped > 0 {
		s.Stats.QueueDropped += uint64(dropped)
		note := protocol.EncodeChatSystem(protocol.ChatSystem{
			Code: uint8(protocol.ChatSystemCodeMessagesDropped), ActorClientId: protocol.NoneClientId, Arg: uint16(dropped),
		})
		for len(p.q) >= s.cfg.QueuePerClient {
			p.q = p.q[1:]
			dropped++
			s.Stats.QueueDropped++
		}
		p.q = append(p.q, note)
	}
}
