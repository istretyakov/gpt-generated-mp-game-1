package transport

import "mpgame/server/internal/protocol"

const reliableWindow = 512

// ReliableSender is a sliding-window reliable-ordered channel (NET-061).
type ReliableSender struct {
	nextSend uint16
	nextAck  uint16
	slots    [reliableWindow]relSlot
	count    int
}

type relSlot struct {
	used    bool
	seq     uint16
	payload []byte
	sends   int
}

func (s *ReliableSender) Enqueue(payload []byte) bool {
	if s.count >= reliableWindow {
		return false
	}
	idx := int(s.nextSend) % reliableWindow
	cp := make([]byte, len(payload))
	copy(cp, payload)
	s.slots[idx] = relSlot{used: true, seq: s.nextSend, payload: cp}
	s.nextSend++
	s.count++
	return true
}

func (s *ReliableSender) Pending() [][]byte {
	var out [][]byte
	seq := s.nextAck
	for i := 0; i < s.count; i++ {
		idx := int(seq) % reliableWindow
		sl := s.slots[idx]
		if !sl.used {
			break
		}
		framed := make([]byte, 2+len(sl.payload))
		framed[0] = byte(sl.seq)
		framed[1] = byte(sl.seq >> 8)
		copy(framed[2:], sl.payload)
		out = append(out, framed)
		s.slots[idx].sends++
		seq++
	}
	return out
}

func (s *ReliableSender) OnAck(ack uint16, ackBits uint32) {
	for s.count > 0 && !protocol.SeqGreater(s.nextAck, ack) && s.nextAck != ack {
		// nextAck is still behind or equal handled below
		if protocol.SeqGreater(ack, s.nextAck) || ack == s.nextAck {
			s.clear(s.nextAck)
			s.nextAck++
			continue
		}
		break
	}
	if s.count > 0 && (ack == s.nextAck || !protocol.SeqGreater(s.nextAck, ack)) {
		s.clear(ack)
		if s.nextAck == ack {
			s.nextAck++
		}
	}
	for i := 0; i < 32; i++ {
		if ackBits&(1<<uint(i)) == 0 {
			continue
		}
		seq := ack - uint16(i+1)
		s.clear(seq)
	}
}

func (s *ReliableSender) clear(seq uint16) {
	idx := int(seq) % reliableWindow
	if s.slots[idx].used && s.slots[idx].seq == seq {
		s.slots[idx] = relSlot{}
		if s.count > 0 {
			s.count--
		}
	}
}

func (s *ReliableSender) InFlight() int { return s.count }

// ReliableReceiver delivers channel-1 payloads exactly once, in order.
type ReliableReceiver struct {
	next    uint16
	hold    map[uint16][]byte
	holdMax int
}

func NewReliableReceiver() *ReliableReceiver {
	return &ReliableReceiver{hold: make(map[uint16][]byte), holdMax: 64}
}

func (r *ReliableReceiver) Push(payload []byte) [][]byte {
	if len(payload) < 2 {
		return nil
	}
	seq := uint16(payload[0]) | uint16(payload[1])<<8
	body := payload[2:]
	if !protocol.SeqGreater(seq, r.next) && seq != r.next {
		return nil
	}
	if seq != r.next {
		if len(r.hold) >= r.holdMax {
			return nil
		}
		cp := make([]byte, len(body))
		copy(cp, body)
		r.hold[seq] = cp
		return nil
	}
	var out [][]byte
	cp := make([]byte, len(body))
	copy(cp, body)
	out = append(out, cp)
	r.next++
	for {
		h, ok := r.hold[r.next]
		if !ok {
			break
		}
		delete(r.hold, r.next)
		out = append(out, h)
		r.next++
	}
	return out
}
