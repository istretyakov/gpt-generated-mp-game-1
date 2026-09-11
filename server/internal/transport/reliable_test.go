package transport

import (
	"testing"
	"time"
)

func TestReliableOnceInOrder(t *testing.T) {
	var s ReliableSender
	recv := NewReliableReceiver()
	for i := 0; i < 8; i++ {
		if !s.Enqueue([]byte{byte(i)}) {
			t.Fatal("enqueue")
		}
	}
	pending := s.Pending()
	var delivered []byte
	// Simulate 30% loss + reorder by skipping even first pass, then sending all.
	for i := 1; i < len(pending); i += 2 {
		for _, msg := range recv.Push(pending[i]) {
			delivered = append(delivered, msg[0])
		}
	}
	for i := 0; i < len(pending); i++ {
		for _, msg := range recv.Push(pending[i]) {
			delivered = append(delivered, msg[0])
		}
	}
	if len(delivered) != 8 {
		t.Fatalf("got %v", delivered)
	}
	for i := 0; i < 8; i++ {
		if delivered[i] != byte(i) {
			t.Fatalf("order %v", delivered)
		}
	}
}

func TestSimulatorLossCapsQueue(t *testing.T) {
	now := time.Unix(0, 0)
	sim := NewSimulator(SimParams{
		Delay: 10 * time.Millisecond,
		Loss:  1,
		Now:   func() time.Time { return now },
	})
	for i := 0; i < 100; i++ {
		sim.Push("a", []byte{1})
	}
	if sim.Queued() != 0 {
		t.Fatalf("queue=%d", sim.Queued())
	}
}

func TestSimulatorDelay(t *testing.T) {
	now := time.Unix(0, 0)
	sim := NewSimulator(SimParams{
		Delay: 50 * time.Millisecond,
		Now:   func() time.Time { return now },
	})
	sim.Push("a", []byte{9})
	if len(sim.PopReady()) != 0 {
		t.Fatal("too early")
	}
	now = now.Add(50 * time.Millisecond)
	got := sim.PopReady()
	if len(got) != 1 || got[0][0] != 9 {
		t.Fatalf("%v", got)
	}
}
