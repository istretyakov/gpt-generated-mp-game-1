package sim

import (
	"os"
	"path/filepath"
	"testing"

	"mpgame/server/internal/simmath"
)

func TestVehicleGoldenTraces(t *testing.T) {
	dir := filepath.Join(repoRoot(t), "sim-spec", "vectors", "traces")
	files := []string{"veh_accel.json", "veh_turn.json", "veh_drift.json", "veh_wall.json", "veh_vs_veh.json"}
	for _, name := range files {
		t.Run(name, func(t *testing.T) {
			raw, err := os.ReadFile(filepath.Join(dir, name))
			if err != nil {
				t.Fatal(err)
			}
			js := string(raw)
			v := runVehicleTrace(js)
			ex := readF(js, "expect_x")
			ey := readF(js, "expect_y")
			ez := readF(js, "expect_z")
			evx := readF(js, "expect_vx")
			evy := readF(js, "expect_vy")
			evz := readF(js, "expect_vz")
			eyaw := readF(js, "expect_yaw")
			ehp := readF(js, "expect_hp")
			const posTol = 0.001
			const velTol = 0.001
			const angTol = 0.01 * 3.14159274 / 180
			if abs(v.Position.X-ex) > posTol || abs(v.Position.Y-ey) > posTol || abs(v.Position.Z-ez) > posTol {
				t.Fatalf("pos got=(%v,%v,%v) want=(%v,%v,%v)", v.Position.X, v.Position.Y, v.Position.Z, ex, ey, ez)
			}
			if abs(v.Velocity.X-evx) > velTol || abs(v.Velocity.Y-evy) > velTol || abs(v.Velocity.Z-evz) > velTol {
				t.Fatalf("vel got=(%v,%v,%v) want=(%v,%v,%v)", v.Velocity.X, v.Velocity.Y, v.Velocity.Z, evx, evy, evz)
			}
			yaw := simmath.YawFromQuat(v.Orientation)
			if abs(yaw-eyaw) > angTol {
				t.Fatalf("yaw got=%v want=%v", yaw, eyaw)
			}
			if abs(v.Hp-ehp) > 0.05 {
				t.Fatalf("hp got=%v want=%v", v.Hp, ehp)
			}
		})
	}
}

func TestDumpVehicleTraces(t *testing.T) {
	if os.Getenv("DUMP_GOLDEN") == "" {
		t.Skip("set DUMP_GOLDEN=1")
	}
	dir := filepath.Join(repoRoot(t), "sim-spec", "vectors", "traces")
	files := []string{"veh_accel.json", "veh_turn.json", "veh_drift.json", "veh_wall.json", "veh_vs_veh.json"}
	for _, name := range files {
		raw, err := os.ReadFile(filepath.Join(dir, name))
		if err != nil {
			t.Fatal(err)
		}
		v := runVehicleTrace(string(raw))
		yaw := simmath.YawFromQuat(v.Orientation)
		t.Logf("%s pos=(%g,%g,%g) vel=(%g,%g,%g) yaw=%g hp=%g", name, v.Position.X, v.Position.Y, v.Position.Z, v.Velocity.X, v.Velocity.Y, v.Velocity.Z, yaw, v.Hp)
	}
}

func TestEnterExitSeats(t *testing.T) {
	s := New(DefaultConfig(), FlatGround())
	y := s.VehicleRestY()
	s.SpawnVehicle(0, simmath.Vec3{X: 4, Y: y}, 0)
	s.SpawnPlayer(0, simmath.Vec3{X: 4 - 1.2, Y: 0.9, Z: 0.2}, 1)
	if !s.TryEnterVehicle(0, 0, 0) {
		t.Fatal("enter")
	}
	if s.state.Players[0].MoveState != MoveSeated {
		t.Fatal("seated")
	}
	if s.state.Vehicles[0].Seat0 != 0 {
		t.Fatal("driver seat")
	}
	if !s.TrySwitchSeat(0, 1) {
		t.Fatal("switch")
	}
	if s.state.Players[0].SeatIndex != 1 {
		t.Fatal("passenger")
	}
	if !s.TryExitVehicle(0) {
		t.Fatal("exit")
	}
	if s.state.Players[0].SeatVehicleSlot != NoSeat {
		t.Fatal("left")
	}
}

func runVehicleTrace(js string) VehicleState {
	worldName := readS(js, "world")
	var world CollisionWorld
	if worldName == "wall" {
		world = FlatGroundWithWallZ(readF(js, "wall_z"))
	} else {
		world = FlatGround()
	}
	s := New(DefaultConfig(), world)
	y := s.VehicleRestY()
	s.SpawnVehicle(0, simmath.Vec3{Y: y}, 0)
	s.SpawnPlayer(0, simmath.Vec3{X: -1.2, Y: 0.9, Z: 0.2}, 1)
	s.TryEnterVehicle(0, 0, 0)
	two := readI(js, "two_vehicles") != 0
	if two {
		s.SpawnVehicle(1, simmath.Vec3{Y: y, Z: 40}, simmath.Pi)
		s.SpawnPlayer(1, simmath.Vec3{X: 1.2, Y: 0.9, Z: 40}, 2)
		s.TryEnterVehicle(1, 1, 0)
	}
	ticks := readI(js, "ticks")
	steerAfter := readI(js, "steer_after")
	hbAfter := readI(js, "handbrake_after")
	baseX := int8(readI(js, "move_x"))
	baseY := int8(readI(js, "move_y"))
	baseBtn := uint16(readI(js, "buttons"))
	var in InputSet
	in.Count = 1
	in.Slots[0] = 0
	if two {
		in.Count = 2
		in.Slots[1] = 1
	}
	for i := 0; i < ticks; i++ {
		mx := baseX
		btn := uint16(0)
		if steerAfter == 0 || i >= steerAfter {
			mx = baseX
		} else {
			mx = 0
		}
		if hbAfter > 0 {
			if i >= hbAfter {
				btn = baseBtn
			}
		} else {
			btn = baseBtn
		}
		in.Commands[0] = InputCommand{MoveX: mx, MoveY: baseY, Buttons: btn}
		if two {
			in.Commands[1] = InputCommand{MoveY: 127}
		}
		s.Step(in)
	}
	return s.state.Vehicles[0]
}
