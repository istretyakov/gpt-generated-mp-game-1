package transport

import (
	"math/rand"
	"sort"
	"time"
)

// SimParams configure the Go twin of SimulatedNetworkTransport (TEST-001).
type SimParams struct {
	Delay     time.Duration
	Jitter    time.Duration
	Loss      float64
	Duplicate float64
	Reorder   float64
	Now       func() time.Time
}

type scheduled struct {
	at   time.Time
	data []byte
	addr string
}

// Simulator delays, drops, duplicates, and reorders datagrams.
type Simulator struct {
	Params SimParams
	queue  []scheduled
	rng    *rand.Rand
}

func NewSimulator(p SimParams) *Simulator {
	if p.Now == nil {
		p.Now = time.Now
	}
	return &Simulator{Params: p, rng: rand.New(rand.NewSource(1))}
}

func (s *Simulator) Push(addr string, data []byte) {
	if s.rng.Float64() < s.Params.Loss {
		return
	}
	s.enqueue(addr, data)
	if s.rng.Float64() < s.Params.Duplicate {
		s.enqueue(addr, data)
	}
}

func (s *Simulator) enqueue(addr string, data []byte) {
	now := s.Params.Now()
	d := s.Params.Delay
	if s.Params.Jitter > 0 {
		j := time.Duration(s.rng.Int63n(int64(s.Params.Jitter*2)+1)) - s.Params.Jitter
		d += j
		if d < 0 {
			d = 0
		}
	}
	if s.rng.Float64() < s.Params.Reorder && len(s.queue) > 0 {
		d += s.Params.Delay / 2
	}
	cp := make([]byte, len(data))
	copy(cp, data)
	s.queue = append(s.queue, scheduled{at: now.Add(d), data: cp, addr: addr})
}

func (s *Simulator) PopReady() [][]byte {
	now := s.Params.Now()
	sort.SliceStable(s.queue, func(i, j int) bool { return s.queue[i].at.Before(s.queue[j].at) })
	var out [][]byte
	remain := s.queue[:0]
	for _, q := range s.queue {
		if !q.at.After(now) {
			out = append(out, q.data)
		} else {
			remain = append(remain, q)
		}
	}
	s.queue = remain
	return out
}

func (s *Simulator) Queued() int { return len(s.queue) }
