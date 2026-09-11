package room

import (
	"testing"

	"mpgame/server/internal/sim"
)

func TestInputBufferStarvesThenCoasts(t *testing.T) {
	var b InputBuf
	b.Push(sim.InputCommand{Tick: 10, MoveY: 10}, 10)
	_, ok, coast := b.Take(10)
	if !ok || coast {
		t.Fatal("have input")
	}
	_, ok, coast = b.Take(11)
	if !ok || coast {
		t.Fatal("repeat 1")
	}
	_, ok, coast = b.Take(12)
	if !ok || coast {
		t.Fatal("repeat 2")
	}
	_, ok, coast = b.Take(13)
	if ok || !coast {
		t.Fatal("expected coast")
	}
}

func TestLateInputDropped(t *testing.T) {
	var b InputBuf
	b.Push(sim.InputCommand{Tick: 5}, 10)
	if b.Late == 0 {
		t.Fatal("late")
	}
}
