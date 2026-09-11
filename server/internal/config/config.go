package config

import (
	"hash/fnv"
	"os"
	"path/filepath"
	"sort"
)

// LoadDir reads every *.json in dir and returns FNV-1a 64 of name+whitespace-stripped bytes (PROTO-004).
func LoadDir(dir string) (normalized []byte, hash uint64, err error) {
	entries, err := os.ReadDir(dir)
	if err != nil {
		return nil, 0, err
	}
	var names []string
	for _, e := range entries {
		if !e.IsDir() && filepath.Ext(e.Name()) == ".json" {
			names = append(names, e.Name())
		}
	}
	sort.Strings(names)
	h := fnv.New64a()
	var all []byte
	for _, name := range names {
		raw, err := os.ReadFile(filepath.Join(dir, name))
		if err != nil {
			return nil, 0, err
		}
		norm := stripJSONSpace(raw)
		_, _ = h.Write([]byte(name))
		_, _ = h.Write(norm)
		all = append(all, norm...)
	}
	return all, h.Sum64(), nil
}

func MapHash(mapName string) uint64 {
	h := fnv.New64a()
	_, _ = h.Write([]byte("map:"))
	_, _ = h.Write([]byte(mapName))
	return h.Sum64()
}

func stripJSONSpace(raw []byte) []byte {
	out := make([]byte, 0, len(raw))
	inStr := false
	for i := 0; i < len(raw); i++ {
		c := raw[i]
		if c == '"' && (i == 0 || raw[i-1] != '\\') {
			inStr = !inStr
		}
		if !inStr && (c == ' ' || c == '\n' || c == '\r' || c == '\t') {
			continue
		}
		out = append(out, c)
	}
	return out
}
