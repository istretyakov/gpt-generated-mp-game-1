package simmath

import (
	"fmt"
	"math"
	"os"
	"path/filepath"
	"runtime"
	"testing"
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

func TestPCG32Sequence(t *testing.T) {
	path := filepath.Join(repoRoot(t), "sim-spec", "vectors", "simmath", "pcg32.json")
	raw, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	js := string(raw)
	seed := uint64(readUint(js, "seed", 42))
	stream := uint64(readUint(js, "stream", 54))
	rng := SeedPCG(seed, stream)
	got := make([]uint32, 32)
	for i := 0; i < 32; i++ {
		got[i] = rng.NextU32()
	}
	expect := readU32Array(js, "values")
	if len(expect) != 32 {
		t.Fatalf("values len %d", len(expect))
	}
	for i := 0; i < 32; i++ {
		if got[i] != expect[i] {
			t.Fatalf("i=%d got=%d want=%d", i, got[i], expect[i])
		}
	}
}

func TestSimMathGoldenBits(t *testing.T) {
	path := filepath.Join(repoRoot(t), "sim-spec", "vectors", "simmath", "simmath.json")
	raw, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	cases := splitObjects(string(raw))
	if len(cases) < 20 {
		t.Fatalf("too few cases %d", len(cases))
	}
	for _, c := range cases {
		fn := readString(c, "fn")
		x := readFloat(c, "x")
		y := readFloat(c, "y")
		t0 := readFloat(c, "t")
		want := uint32(readUint(c, "bits"))
		got := evalFn(fn, x, y, t0)
		if got != want {
			t.Errorf("%s x=%v y=%v t=%v got=%08x want=%08x", fn, x, y, t0, got, want)
		}
	}
}

func evalFn(fn string, x, y, t float32) uint32 {
	var v float32
	switch fn {
	case "sin":
		v = Sin(x)
	case "cos":
		v = Cos(x)
	case "tan":
		v = Tan(x)
	case "atan":
		v = Atan(x)
	case "atan2":
		v = Atan2(y, x)
	case "asin":
		v = Asin(x)
	case "acos":
		v = Acos(x)
	case "sqrt":
		v = Sqrt(x)
	case "exp":
		v = Exp(x)
	case "log":
		v = Log(x)
	case "pow":
		v = Pow(x, y)
	case "lerp":
		v = Lerp(x, y, t)
	case "clamp":
		v = Clamp(x, y, t)
	case "movetowards":
		v = MoveTowards(x, y, t)
	case "floor":
		v = Floor(x)
	case "length":
		v = Length(Vec3{X: x, Y: y, Z: t})
	case "normalize_x":
		v = Normalize(Vec3{X: x, Y: y, Z: t}).X
	case "slerp_x":
		v = Slerp(Vec3{X: 1, Y: 0, Z: 0}, Vec3{X: 0, Y: 1, Z: 0}, x).X
	default:
		return 0
	}
	return math.Float32bits(v)
}

func TestDumpPCGAndMath(t *testing.T) {
	if os.Getenv("DUMP_GOLDEN") == "" {
		t.Skip("set DUMP_GOLDEN=1")
	}
	rng := SeedPCG(42, 54)
	fmt.Print("pcg:")
	for i := 0; i < 32; i++ {
		fmt.Printf(" %d", rng.NextU32())
	}
	fmt.Println()
	type rec struct{ fn string; x, y, t float32 }
	recs := []rec{
		{"sin", 0, 0, 0}, {"sin", 0.5, 0, 0}, {"sin", 1, 0, 0}, {"sin", Pi / 2, 0, 0},
		{"sin", Pi, 0, 0}, {"sin", 3, 0, 0}, {"sin", -1, 0, 0}, {"sin", 6.5, 0, 0},
		{"cos", 0, 0, 0}, {"cos", 0.5, 0, 0}, {"cos", 1, 0, 0}, {"cos", Pi, 0, 0},
		{"tan", 0.3, 0, 0}, {"tan", 0.7, 0, 0},
		{"atan", 0.5, 0, 0}, {"atan", 2, 0, 0}, {"atan", -0.75, 0, 0},
		{"atan2", 1, 1, 0}, {"atan2", 0, 1, 0}, {"atan2", 1, 0, 0}, {"atan2", -1, -1, 0},
		{"asin", 0, 0, 0}, {"asin", 0.5, 0, 0}, {"asin", 1, 0, 0}, {"asin", -1, 0, 0},
		{"acos", 0, 0, 0}, {"acos", 0.5, 0, 0}, {"acos", 1, 0, 0},
		{"sqrt", 0, 0, 0}, {"sqrt", 1, 0, 0}, {"sqrt", 2, 0, 0}, {"sqrt", 4, 0, 0}, {"sqrt", 0.25, 0, 0},
		{"exp", 0, 0, 0}, {"exp", 1, 0, 0}, {"exp", -1, 0, 0}, {"exp", 2, 0, 0},
		{"log", 1, 0, 0}, {"log", 2, 0, 0},
		{"pow", 2, 3, 0}, {"pow", 4, 0.5, 0},
		{"lerp", 0, 10, 0.25}, {"clamp", 5, 0, 1}, {"movetowards", 0, 10, 3},
		{"floor", 3.7, 0, 0}, {"floor", -1.2, 0, 0},
		{"length", 3, 4, 0}, {"normalize_x", 0, 0, 0}, {"normalize_x", 3, 4, 0},
		{"slerp_x", 0.5, 0, 0},
	}
	fmt.Println("[")
	for i, r := range recs {
		bits := evalFn(r.fn, r.x, r.y, r.t)
		comma := ","
		if i == len(recs)-1 {
			comma = ""
		}
		fmt.Printf("  {\"fn\":\"%s\",\"x\":%g,\"y\":%g,\"t\":%g,\"bits\":%d}%s\n", r.fn, r.x, r.y, r.t, bits, comma)
	}
	fmt.Println("]")
}
