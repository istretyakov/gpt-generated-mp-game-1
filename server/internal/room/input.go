package room

import (
	"mpgame/server/internal/protocol"
	"mpgame/server/internal/sim"
)

const (
	inputCap    = 64
	inputWindow = 30
)

type InputBuf struct {
	ticks   [inputCap]uint32
	cmds    [inputCap]sim.InputCommand
	filled  [inputCap]bool
	Last    sim.InputCommand
	HasLast bool
	Starve  int
	Late    int
	Invalid int
}

func (b *InputBuf) Push(cmd sim.InputCommand, serverTick uint32) {
	d := protocol.TickDelta(cmd.Tick, serverTick)
	if d < -inputWindow || d > inputWindow {
		b.Invalid++
		return
	}
	if protocol.TickGreater(serverTick, cmd.Tick) {
		b.Late++
		return
	}
	i := cmd.Tick % inputCap
	b.ticks[i] = cmd.Tick
	b.cmds[i] = cmd
	b.filled[i] = true
	b.Last = cmd
	b.HasLast = true
}

func (b *InputBuf) FutureDepth(serverTick uint32) int {
	n := 0
	for i := 0; i < inputCap; i++ {
		if b.filled[i] && protocol.TickGreater(b.ticks[i], serverTick) {
			n++
		}
	}
	return n
}

func (b *InputBuf) Take(tick uint32) (cmd sim.InputCommand, ok, coast bool) {
	i := tick % inputCap
	if b.filled[i] && b.ticks[i] == tick {
		cmd = b.cmds[i]
		b.filled[i] = false
		b.Starve = 0
		b.Last = cmd
		b.HasLast = true
		return cmd, true, false
	}
	b.Starve++
	if b.Starve >= 3 || !b.HasLast {
		return sim.InputCommand{}, false, true
	}
	cmd = b.Last
	cmd.Buttons = cmd.Buttons &^ protocol.OneShotButtons
	cmd.Tick = tick
	return cmd, true, false
}
