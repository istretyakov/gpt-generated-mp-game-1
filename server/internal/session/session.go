package session

import (
	"crypto/rand"
	"encoding/binary"
	"log/slog"
	"net"
	"time"

	"mpgame/server/internal/chat"
	"mpgame/server/internal/protocol"
	"mpgame/server/internal/transport"
)

type State int

const (
	StateChallenged State = iota
	StateConnected
)

type Peer struct {
	Addr        *net.UDPAddr
	State       State
	Challenge   uint64
	SessionID   uint64
	SessionKey  []byte
	ClientID    uint16
	Nickname    string
	Skin        uint8
	LastRecv    time.Time
	LastSeq     uint16
	HasSeq      bool
	RemoteAck   uint16
	AckBits     uint32
	OutSeq      uint16
	Reliable    transport.ReliableSender
	RelRecv     *transport.ReliableReceiver
	LeaveReason uint8
}

type Settings struct {
	ProtocolVersion uint16
	ConfigHash      uint64
	MapHash         uint64
	Password        string
	MaxPlayers      int
	Timeout         time.Duration
}

type Hub struct {
	Log        *slog.Logger
	Settings   Settings
	UDP        *transport.UDP
	OnAccept   func(p *Peer)
	OnLeave    func(p *Peer)
	OnInput    func(p *Peer, payload []byte)
	OnReliable func(p *Peer, payload []byte)
	OnPacket   func(p *Peer)
	ServerTick func() uint32

	peers     map[string]*Peer
	bySession map[uint64]*Peer
	attempts  map[string][]time.Time
	slots     []bool
}

func NewHub(log *slog.Logger, settings Settings, udp *transport.UDP) *Hub {
	return &Hub{
		Log:       log,
		Settings:  settings,
		UDP:       udp,
		peers:     make(map[string]*Peer),
		bySession: make(map[uint64]*Peer),
		attempts:  make(map[string][]time.Time),
		slots:     make([]bool, settings.MaxPlayers),
	}
}

func (h *Hub) Handle(now time.Time, in transport.Incoming) {
	key := in.Addr.String()
	if protocol.IsHandshake(in.Data) {
		h.handleHandshake(now, key, in)
		return
	}
	p := h.lookup(in.Data, key)
	if p == nil {
		return
	}
	pkt, ok := protocol.DecodePacket(in.Data, p.SessionKey)
	if !ok || pkt.SessionID != p.SessionID {
		return
	}
	p.LastRecv = now
	p.RemoteAck = pkt.Ack
	p.AckBits = pkt.AckBits
	p.Reliable.OnAck(pkt.Ack, pkt.AckBits)
	if p.HasSeq && !protocol.SeqGreater(pkt.Sequence, p.LastSeq) && pkt.Sequence != p.LastSeq {
		// old packet; still process reliable acks
	} else {
		p.LastSeq = pkt.Sequence
		p.HasSeq = true
	}
	if h.OnPacket != nil {
		h.OnPacket(p)
	}
	for _, ch := range pkt.Channels {
		switch ch.Channel {
		case protocol.ChannelUnreliable:
			if h.OnInput != nil {
				h.OnInput(p, ch.Payload)
			}
		case protocol.ChannelReliable:
			for _, msg := range p.RelRecv.Push(ch.Payload) {
				h.handleReliable(p, msg)
			}
		}
	}
}

func (h *Hub) lookup(data []byte, addrKey string) *Peer {
	if len(data) < 8 {
		return nil
	}
	sid := uint64(data[0]) | uint64(data[1])<<8 | uint64(data[2])<<16 | uint64(data[3])<<24 |
		uint64(data[4])<<32 | uint64(data[5])<<40 | uint64(data[6])<<48 | uint64(data[7])<<56
	if p := h.bySession[sid]; p != nil {
		return p
	}
	return h.peers[addrKey]
}

func (h *Hub) handleHandshake(now time.Time, key string, in transport.Incoming) {
	msgID, payload, ok := protocol.DecodeHandshake(in.Data)
	if !ok {
		return
	}
	switch msgID {
	case protocol.MsgConnectRequest:
		h.onRequest(now, key, in.Addr, payload)
	case protocol.MsgConnectResponse:
		h.onResponse(now, key, in.Addr, payload)
	}
}

func (h *Hub) onRequest(now time.Time, key string, addr *net.UDPAddr, payload []byte) {
	if !h.allowAttempt(now, key) {
		h.sendReject(addr, protocol.RejectReasonRateLimited, "rate limited", len(payload)+3)
		return
	}
	r := protocol.NewReader(payload)
	req, ok := protocol.DecodeConnectRequest(r)
	if !ok {
		h.sendReject(addr, protocol.RejectReasonMalformed, "bad request", len(payload)+3)
		return
	}
	if req.ProtocolVersion != h.Settings.ProtocolVersion {
		h.sendReject(addr, protocol.RejectReasonProtocolMismatch, "version mismatch", len(payload)+3)
		return
	}
	if req.ConfigHash != h.Settings.ConfigHash {
		h.sendReject(addr, protocol.RejectReasonConfigHashMismatch, "config hash", len(payload)+3)
		return
	}
	if req.MapHash != h.Settings.MapHash {
		h.sendReject(addr, protocol.RejectReasonMapHashMismatch, "map hash", len(payload)+3)
		return
	}
	ch, err := randU64()
	if err != nil {
		return
	}
	h.peers[key] = &Peer{
		Addr:      addr,
		State:     StateChallenged,
		Challenge: ch,
		LastRecv:  now,
		RelRecv:   transport.NewReliableReceiver(),
		Nickname:  chat.SanitizeNick(req.Nickname),
	}
	msg := protocol.ConnectChallenge{Challenge: ch}
	w := protocol.NewWriter(make([]byte, 0, 16))
	msg.Encode(w)
	out := protocol.EncodeHandshake(nil, protocol.MsgConnectChallenge, w.Bytes())
	_ = h.UDP.Send(addr, out)
}

func (h *Hub) onResponse(now time.Time, key string, addr *net.UDPAddr, payload []byte) {
	p := h.peers[key]
	if p == nil || p.State != StateChallenged {
		return
	}
	r := protocol.NewReader(payload)
	resp, ok := protocol.DecodeConnectResponse(r)
	if !ok || resp.Challenge != p.Challenge {
		h.sendReject(addr, protocol.RejectReasonMalformed, "bad response", len(payload)+3)
		return
	}
	if resp.Skin > uint8(protocol.SkinIdKatara) {
		h.sendReject(addr, protocol.RejectReasonMalformed, "unknown skin", len(payload)+3)
		h.drop(p)
		return
	}
	want := protocol.PasswordMAC(h.Settings.Password, p.Challenge)
	if resp.PasswordMac != want {
		h.sendReject(addr, protocol.RejectReasonBadPassword, "bad password", len(payload)+3)
		h.drop(p)
		return
	}
	if resp.ProtocolVersion != h.Settings.ProtocolVersion || resp.ConfigHash != h.Settings.ConfigHash || resp.MapHash != h.Settings.MapHash {
		h.sendReject(addr, protocol.RejectReasonProtocolMismatch, "hash", len(payload)+3)
		h.drop(p)
		return
	}
	slot := h.allocSlot()
	if slot < 0 {
		h.sendReject(addr, protocol.RejectReasonServerFull, "server full", len(payload)+3)
		h.drop(p)
		return
	}
	sid, err := randU64()
	if err != nil {
		h.freeSlot(slot)
		return
	}
	k0, _ := randU64()
	k1, _ := randU64()
	seed, _ := randU64()
	p.State = StateConnected
	p.SessionID = sid
	p.SessionKey = protocol.SessionKeyBytes(k0, k1)
	p.ClientID = uint16(slot)
	p.LastRecv = now
	p.Nickname = chat.SanitizeNick(resp.Nickname)
	p.Skin = resp.Skin
	h.bySession[sid] = p
	acc := protocol.ConnectAccept{
		ClientId:      p.ClientID,
		PlayerSeed:    seed,
		ServerTick:    h.currentTick(),
		SimConfigHash: h.Settings.ConfigHash,
		SessionId:     sid,
		SessionKey0:   k0,
		SessionKey1:   k1,
	}
	w := protocol.NewWriter(make([]byte, 0, 64))
	acc.Encode(w)
	out := protocol.EncodeHandshake(nil, protocol.MsgConnectAccept, w.Bytes())
	_ = h.UDP.Send(addr, out)
	if h.OnAccept != nil {
		h.OnAccept(p)
	}
	h.Log.Info("client accepted", "addr", addr.String(), "client_id", p.ClientID, "nick", p.Nickname)
}

func (h *Hub) handleReliable(p *Peer, payload []byte) {
	if len(payload) == 0 {
		return
	}
	if payload[0] == protocol.MsgDisconnect {
		h.Log.Info("client disconnect", "client_id", p.ClientID)
		p.LeaveReason = uint8(protocol.KickReasonNone)
		h.Leave(p)
		return
	}
	if h.OnReliable != nil {
		h.OnReliable(p, payload)
	}
}

func (h *Hub) SendUnreliable(p *Peer, payload []byte) int {
	if p == nil {
		return 0
	}
	pkt := protocol.Packet{
		SessionID: p.SessionID,
		Sequence:  p.OutSeq,
		Ack:       p.LastSeq,
		AckBits:   0,
		Channels:  []protocol.ChannelBlob{{Channel: protocol.ChannelUnreliable, Payload: payload}},
	}
	p.OutSeq++
	raw := protocol.EncodePacket(nil, pkt, p.SessionKey)
	_ = h.UDP.Send(p.Addr, raw)
	return len(raw)
}

func (h *Hub) SendReliable(p *Peer, payload []byte) int {
	if p == nil {
		return 0
	}
	p.Reliable.Enqueue(payload)
	return h.FlushReliable(p)
}

func (h *Hub) FlushReliable(p *Peer) int {
	if p == nil {
		return 0
	}
	n := 0
	for _, rel := range p.Reliable.Pending() {
		pkt := protocol.Packet{
			SessionID: p.SessionID,
			Sequence:  p.OutSeq,
			Ack:       p.LastSeq,
			Channels:  []protocol.ChannelBlob{{Channel: protocol.ChannelReliable, Payload: rel}},
		}
		p.OutSeq++
		raw := protocol.EncodePacket(nil, pkt, p.SessionKey)
		_ = h.UDP.Send(p.Addr, raw)
		n += len(raw)
	}
	return n
}

func (h *Hub) BroadcastKick(reason protocol.KickReason) {
	for _, p := range h.peers {
		if p.State != StateConnected {
			continue
		}
		msg := protocol.Kick{Reason: uint8(reason)}
		w := protocol.NewWriter(make([]byte, 0, 8))
		msg.Encode(w)
		body := append([]byte{protocol.MsgKick}, w.Bytes()...)
		p.Reliable.Enqueue(body)
		for _, rel := range p.Reliable.Pending() {
			pkt := protocol.Packet{
				SessionID: p.SessionID,
				Sequence:  p.OutSeq,
				Ack:       p.LastSeq,
				Channels:  []protocol.ChannelBlob{{Channel: protocol.ChannelReliable, Payload: rel}},
			}
			p.OutSeq++
			_ = h.UDP.Send(p.Addr, protocol.EncodePacket(nil, pkt, p.SessionKey))
		}
	}
}

func (h *Hub) Sweep(now time.Time) {
	timeout := h.Settings.Timeout
	if timeout <= 0 {
		timeout = 10 * time.Second
	}
	for _, p := range h.peers {
		if now.Sub(p.LastRecv) > timeout {
			h.Log.Info("client timeout", "client_id", p.ClientID, "addr", p.Addr.String())
			p.LeaveReason = uint8(protocol.KickReasonTimeout)
			h.Leave(p)
		}
	}
}

func (h *Hub) Leave(p *Peer) {
	if p == nil {
		return
	}
	key := p.Addr.String()
	if p.State == StateConnected && h.OnLeave != nil {
		h.OnLeave(p)
	}
	h.freeSlot(int(p.ClientID))
	delete(h.bySession, p.SessionID)
	delete(h.peers, key)
}

func (h *Hub) drop(p *Peer) {
	if p == nil || p.Addr == nil {
		return
	}
	delete(h.peers, p.Addr.String())
}

func (h *Hub) currentTick() uint32 {
	if h.ServerTick != nil {
		return h.ServerTick()
	}
	return 0
}

func (h *Hub) sendReject(addr *net.UDPAddr, reason protocol.RejectReason, detail string, requestBytes int) {
	msg := protocol.ConnectReject{
		Reason:         uint8(reason),
		ServerProtocol: h.Settings.ProtocolVersion,
		Detail:         detail,
	}
	for {
		w := protocol.NewWriter(make([]byte, 0, 64))
		msg.Encode(w)
		out := protocol.EncodeHandshake(nil, protocol.MsgConnectReject, w.Bytes())
		if requestBytes <= 0 || len(out) <= requestBytes {
			_ = h.UDP.Send(addr, out)
			return
		}
		if msg.Detail == "" {
			return
		}
		msg.Detail = msg.Detail[:len(msg.Detail)-1]
	}
}

func (h *Hub) allowAttempt(now time.Time, key string) bool {
	window := now.Add(-10 * time.Second)
	list := h.attempts[key]
	kept := list[:0]
	for _, t := range list {
		if t.After(window) {
			kept = append(kept, t)
		}
	}
	if len(kept) >= 5 {
		h.attempts[key] = kept
		return false
	}
	h.attempts[key] = append(kept, now)
	return true
}

func (h *Hub) allocSlot() int {
	for i := range h.slots {
		if !h.slots[i] {
			h.slots[i] = true
			return i
		}
	}
	return -1
}

func (h *Hub) freeSlot(i int) {
	if i >= 0 && i < len(h.slots) {
		h.slots[i] = false
	}
}

func (h *Hub) ConnectedCount() int {
	n := 0
	for _, p := range h.peers {
		if p.State == StateConnected {
			n++
		}
	}
	return n
}

func (h *Hub) Connected() []*Peer {
	out := make([]*Peer, 0, len(h.peers))
	for _, p := range h.peers {
		if p.State == StateConnected {
			out = append(out, p)
		}
	}
	return out
}

func randU64() (uint64, error) {
	var b [8]byte
	if _, err := rand.Read(b[:]); err != nil {
		return 0, err
	}
	return binary.LittleEndian.Uint64(b[:]), nil
}
