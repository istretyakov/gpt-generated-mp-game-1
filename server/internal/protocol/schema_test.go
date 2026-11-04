package protocol

import (
	"hash/fnv"
	"os"
	"path/filepath"
	"testing"
)

// PinnedSchemaHash is TEST-011 / PROTO-050. Update together with protocol_version.
const PinnedProtocolVersion uint16 = 6
const PinnedSchemaHash uint64 = 0x1e11d78641c063eb

func TestSchemaVersionPinned(t *testing.T) {
	if Version != PinnedProtocolVersion {
		t.Fatalf("generated Version=%d pinned=%d", Version, PinnedProtocolVersion)
	}
	root := repoRoot(t)
	raw, err := os.ReadFile(filepath.Join(root, "proto", "schema", "protocol.yaml"))
	if err != nil {
		t.Fatal(err)
	}
	h := fnv.New64a()
	_, _ = h.Write(raw)
	sum := h.Sum64()
	if sum != PinnedSchemaHash {
		t.Fatalf("TEST-011 schema hash changed: got %016x want %016x (increment protocol_version and pin)", sum, PinnedSchemaHash)
	}
}
