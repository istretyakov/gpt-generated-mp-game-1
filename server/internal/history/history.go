package history

import "mpgame/server/internal/protocol"

const Cap = 64

type Sample struct {
	Tick uint32
	X, Y, Z [64]float32
	Occ     [64]bool
}

type Buffer struct {
	slots [Cap]Sample
	head  int
	n     int
}

func (b *Buffer) Store(tick uint32, x, y, z []float32, occ []bool) {
	s := &b.slots[b.head]
	s.Tick = tick
	for i := 0; i < 64 && i < len(x); i++ {
		s.X[i] = protocol.SnapPosX(x[i])
		s.Y[i] = protocol.SnapPosY(y[i])
		s.Z[i] = protocol.SnapPosZ(z[i])
		s.Occ[i] = i < len(occ) && occ[i]
	}
	b.head = (b.head + 1) % Cap
	if b.n < Cap {
		b.n++
	}
}
