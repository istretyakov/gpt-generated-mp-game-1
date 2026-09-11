package protocol

import "testing"

func TestTickWrap(t *testing.T) {
	if !TickGreater(20, ^uint32(0)-50) {
		t.Fatal("tick wrap")
	}
	if TickAbsDelta(20, ^uint32(0)-50) != 71 {
		t.Fatalf("delta %d", TickAbsDelta(20, ^uint32(0)-50))
	}
	if !SeqGreater(0, 65535) {
		t.Fatal("seq wrap")
	}
}

func TestSnapshotRoundTrip(t *testing.T) {
	ents := []SnapshotEntity{{
		EntityId: 1, Generation: 2, ChangeMask: ChangeAll, Flags: EntController,
		PosX: 1.5, PosY: 0.9, PosZ: -2, VelX: 3, Yaw: 0.4, Hp: 80, Grounded: true,
	}}
	w := NewWriter(nil)
	EncodeSnapshotBody(w, Snapshot{ServerTick: 10, Flags: SnapFull, AckedInputTick: 8, InputBufferHealth: 2}, ents, nil)
	body, ok := DecodeSnapshotBody(w.Bytes())
	if !ok {
		t.Fatal("decode")
	}
	if body.Header.ServerTick != 10 || len(body.Ents) != 1 {
		t.Fatalf("%+v", body)
	}
	if body.Ents[0].EntityId != 1 {
		t.Fatal("id")
	}
}

func TestInputRoundTrip(t *testing.T) {
	w := NewWriter(nil)
	w.WriteBits(uint64(MsgClientInput), 8)
	ClientInput{FirstTick: 9, Count: 1, AckSnapshotTick: 4, InterpDelayTicks: 5, ClientTimeMs: 100}.Encode(w)
	WriteWireInput(w, WireInput{MoveX: 10, MoveY: -20, YawQ: 100, PitchQ: 200, Buttons: 1})
	h, cmds, ok := DecodeClientInputMsg(w.Bytes())
	if !ok || h.FirstTick != 9 || len(cmds) != 1 || cmds[0].MoveY != -20 {
		t.Fatalf("%v %v %v", ok, h, cmds)
	}
}
