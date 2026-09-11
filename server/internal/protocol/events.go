package protocol

type WireEvent struct {
	Kind      uint8
	Tick      uint32
	Slot      uint16
	Target    uint16
	Amount    float32
	Weapon    uint8
	Zone      uint8
	ShotIndex uint32
	Ox, Oy, Oz float32
	Dx, Dy, Dz float32
}

func EncodeEvents(w *Writer, evs []WireEvent, reliable bool) {
	n := 0
	for i := range evs {
		if include(evs[i].Kind, reliable) {
			n++
		}
	}
	if n > 32 {
		n = 32
	}
	w.WriteBits(uint64(MsgGameEvents), 8)
	h := GameEvents{Count: uint8(n)}
	h.Encode(w)
	written := 0
	for i := range evs {
		if written >= n {
			break
		}
		if !include(evs[i].Kind, reliable) {
			continue
		}
		writeOne(w, evs[i])
		written++
	}
}

func include(kind uint8, reliable bool) bool {
	sig := kind == 3 || kind == 8 || kind == 4 || kind == 5 || kind == 11
	if reliable {
		return sig
	}
	return !sig
}

func writeOne(w *Writer, e WireEvent) {
	w.WriteBits(uint64(e.Kind), 8)
	w.WriteBits(uint64(e.Tick), 32)
	w.WriteBits(uint64(e.Slot), 16)
	w.WriteBits(uint64(e.Target), 16)
	w.WriteBits(uint64(e.Weapon), 8)
	w.WriteBits(uint64(e.Zone), 8)
	w.WriteBits(uint64(QuantHp(e.Amount)), HpB)
	w.WriteBits(uint64(e.ShotIndex), 16)
	w.WriteBits(uint64(QuantPosXZ(e.Ox)), PosXzB)
	w.WriteBits(uint64(QuantPosY(e.Oy)), PosYB)
	w.WriteBits(uint64(QuantPosXZ(e.Oz)), PosXzB)
	w.WriteBits(uint64(QuantVel(e.Dx)), VelB)
	w.WriteBits(uint64(QuantVel(e.Dy)), VelB)
	w.WriteBits(uint64(QuantVel(e.Dz)), VelB)
}
