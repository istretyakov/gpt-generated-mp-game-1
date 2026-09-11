package sim

import (
	"math"
	"os"
	"path/filepath"
	"runtime"
	"testing"

	"mpgame/server/internal/simmath"
)

func repoRoot(t *testing.T) string {
	t.Helper()
	_, file, _, ok := runtime.Caller(0)
	if !ok {
		t.Fatal("caller")
	}
	dir := filepath.Dir(file)
	for i := 0; i < 8; i++ {
		if _, err := os.Stat(filepath.Join(dir, "sim-spec")); err == nil {
			return dir
		}
		dir = filepath.Dir(dir)
	}
	t.Fatal("sim-spec not found")
	return ""
}

func TestCharacterGoldenTraces(t *testing.T) {
	dir := filepath.Join(repoRoot(t), "sim-spec", "vectors", "traces")
	files := []string{"run_flat_600.json", "run_slope.json", "jumps.json", "fall.json"}
	for _, name := range files {
		t.Run(name, func(t *testing.T) {
			raw, err := os.ReadFile(filepath.Join(dir, name))
			if err != nil {
				t.Fatal(err)
			}
			js := string(raw)
			p, vx, vy, vz, ms, hp := runTrace(js)
			ex := readF(js, "expect_x")
			ey := readF(js, "expect_y")
			ez := readF(js, "expect_z")
			evx := readF(js, "expect_vx")
			evy := readF(js, "expect_vy")
			evz := readF(js, "expect_vz")
			ems := uint8(readI(js, "expect_move_state"))
			ehp := readF(js, "expect_hp")
			const posTol = 0.001
			const velTol = 0.001
			if abs(p.X-ex) > posTol || abs(p.Y-ey) > posTol || abs(p.Z-ez) > posTol {
				t.Fatalf("pos got=(%v,%v,%v) want=(%v,%v,%v)", p.X, p.Y, p.Z, ex, ey, ez)
			}
			if abs(vx-evx) > velTol || abs(vy-evy) > velTol || abs(vz-evz) > velTol {
				t.Fatalf("vel got=(%v,%v,%v) want=(%v,%v,%v)", vx, vy, vz, evx, evy, evz)
			}
			if ms != ems {
				t.Fatalf("moveState got=%d want=%d", ms, ems)
			}
			if abs(hp-ehp) > 0.05 {
				t.Fatalf("hp got=%v want=%v", hp, ehp)
			}
		})
	}
}

func TestEntityGenerationIncrements(t *testing.T) {
	s := New(DefaultConfig(), FlatGround())
	s.SpawnPlayer(0, simmath.Vec3{Y: 0.9}, 1)
	g1 := s.state.Players[0].Generation
	s.DespawnPlayer(0)
	s.SpawnPlayer(0, simmath.Vec3{Y: 0.9}, 1)
	g2 := s.state.Players[0].Generation
	if g2 != g1+1 {
		t.Fatalf("gen %d -> %d", g1, g2)
	}
}

func TestSeatedSkipsLocomotion(t *testing.T) {
	s := New(DefaultConfig(), FlatGround())
	start := simmath.Vec3{X: 3, Y: 0.9, Z: 4}
	s.SpawnPlayer(0, start, 1)
	s.state.Players[0].SeatVehicleSlot = 0
	var in InputSet
	in.Count = 1
	in.Slots[0] = 0
	in.Commands[0] = InputCommand{MoveY: 127}
	for i := 0; i < 30; i++ {
		s.Step(in)
	}
	p := s.state.Players[0]
	if p.MoveState != MoveSeated {
		t.Fatalf("state %d", p.MoveState)
	}
	if p.Position != start {
		t.Fatalf("pos moved %+v", p.Position)
	}
}

func TestSaveRestore(t *testing.T) {
	s := New(DefaultConfig(), FlatGround())
	s.SpawnPlayer(0, simmath.Vec3{Y: 0.9}, 1)
	var in InputSet
	in.Count = 1
	in.Slots[0] = 0
	in.Commands[0] = InputCommand{MoveY: 127}
	s.Step(in)
	var snap WorldState
	s.Save(&snap)
	s.Step(in)
	s.Restore(&snap)
	if s.Tick() != snap.Tick {
		t.Fatal("tick")
	}
	if s.state.Players[0].Position != snap.Players[0].Position {
		t.Fatal("pos")
	}
}

func TestStepZeroAllocs(t *testing.T) {
	s := New(DefaultConfig(), FlatGround())
	s.SpawnPlayer(0, simmath.Vec3{Y: 0.9}, 1)
	var in InputSet
	in.Count = 1
	in.Slots[0] = 0
	in.Commands[0] = InputCommand{MoveY: 127}
	s.Step(in)
	allocs := testing.AllocsPerRun(200, func() {
		s.Step(in)
	})
	if allocs != 0 {
		t.Fatalf("allocs/op=%v", allocs)
	}
}

func TestDumpTraces(t *testing.T) {
	if os.Getenv("DUMP_GOLDEN") == "" {
		t.Skip("set DUMP_GOLDEN=1")
	}
	dir := filepath.Join(repoRoot(t), "sim-spec", "vectors", "traces")
	files, _ := os.ReadDir(dir)
	for _, f := range files {
		if filepath.Ext(f.Name()) != ".json" {
			continue
		}
		raw, err := os.ReadFile(filepath.Join(dir, f.Name()))
		if err != nil {
			t.Fatal(err)
		}
		p, vx, vy, vz, ms, hp := runTrace(string(raw))
		t.Logf("%s pos=(%g,%g,%g) vel=(%g,%g,%g) move=%d hp=%g", f.Name(), p.X, p.Y, p.Z, vx, vy, vz, ms, hp)
	}
}

func runTrace(js string) (pos simmath.Vec3, vx, vy, vz float32, ms uint8, hp float32) {
	worldName := readS(js, "world")
	var world CollisionWorld
	if worldName == "slope" {
		world = SlopeAlongZ(readF(js, "slope_deg"))
	} else {
		world = FlatGround()
	}
	s := New(DefaultConfig(), world)
	spawn := simmath.Vec3{X: readF(js, "spawn_x"), Y: readF(js, "spawn_y"), Z: readF(js, "spawn_z")}
	s.SpawnPlayer(0, spawn, 1)
	ticks := readI(js, "ticks")
	jumpEvery := readI(js, "jump_every")
	jumpHold := readI(js, "jump_hold")
	base := InputCommand{
		MoveX:   int8(readI(js, "move_x")),
		MoveY:   int8(readI(js, "move_y")),
		YawQ:    uint16(readI(js, "yaw_q")),
		PitchQ:  uint16(readI(js, "pitch_q")),
		Buttons: uint16(readI(js, "buttons")),
	}
	var in InputSet
	in.Count = 1
	in.Slots[0] = 0
	for i := 0; i < ticks; i++ {
		cmd := base
		if jumpEvery > 0 {
			mod := i % jumpEvery
			if mod < jumpHold {
				cmd.Buttons |= ButtonJump
			}
		}
		in.Commands[0] = cmd
		s.Step(in)
	}
	p := s.state.Players[0]
	return p.Position, p.Velocity.X, p.Velocity.Y, p.Velocity.Z, p.MoveState, p.Hp
}

func abs(x float32) float32 {
	return float32(math.Abs(float64(x)))
}
