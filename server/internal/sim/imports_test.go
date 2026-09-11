package sim

import (
	"bufio"
	"os"
	"path/filepath"
	"strings"
	"testing"
)

// TestImportsForbidden is TEST-012 / SRV-001.
func TestImportsForbidden(t *testing.T) {
	forbidden := []string{
		`"time"`,
		`"net"`,
		`"math/rand"`,
		`"log"`,
		`"mpgame/server/internal/transport"`,
		`"mpgame/server/internal/protocol"`,
		`"mpgame/server/internal/session"`,
		`"mpgame/server/internal/chat"`,
	}
	root := "."
	err := filepath.Walk(root, func(path string, info os.FileInfo, err error) error {
		if err != nil {
			return err
		}
		if info.IsDir() || !strings.HasSuffix(path, ".go") {
			return nil
		}
		if strings.HasSuffix(path, "_test.go") {
			return nil
		}
		f, err := os.Open(path)
		if err != nil {
			return err
		}
		defer f.Close()
		sc := bufio.NewScanner(f)
		inImport := false
		for sc.Scan() {
			line := strings.TrimSpace(sc.Text())
			if strings.HasPrefix(line, "import (") {
				inImport = true
				continue
			}
			if inImport && line == ")" {
				inImport = false
				continue
			}
			check := line
			if strings.HasPrefix(line, "import ") {
				check = strings.TrimPrefix(line, "import ")
			} else if !inImport {
				continue
			}
			for _, bad := range forbidden {
				if strings.Contains(check, bad) {
					t.Errorf("%s imports forbidden package %s", path, bad)
				}
			}
		}
		return sc.Err()
	})
	if err != nil {
		t.Fatal(err)
	}
}

func TestNullSimulationTicks(t *testing.T) {
	s := NewNull()
	if s.Tick() != 0 {
		t.Fatalf("tick=%d", s.Tick())
	}
	s.Step(InputSet{})
	if s.Tick() != 1 {
		t.Fatalf("tick=%d", s.Tick())
	}
	var st WorldState
	s.Save(&st)
	s.Step(InputSet{})
	s.Restore(&st)
	if s.Tick() != 1 {
		t.Fatalf("restore tick=%d", s.Tick())
	}
}
