package config

import (
	"os"
	"path/filepath"
	"testing"
)

func TestLoadDirStable(t *testing.T) {
	dir := t.TempDir()
	_ = os.WriteFile(filepath.Join(dir, "a.json"), []byte("{\n  \"x\": 1\n}"), 0o644)
	_, h1, err := LoadDir(dir)
	if err != nil {
		t.Fatal(err)
	}
	_, h2, err := LoadDir(dir)
	if err != nil {
		t.Fatal(err)
	}
	if h1 == 0 || h1 != h2 {
		t.Fatalf("%x %x", h1, h2)
	}
}
