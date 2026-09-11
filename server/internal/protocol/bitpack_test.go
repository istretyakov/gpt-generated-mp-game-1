package protocol

import (
	"encoding/hex"
	"os"
	"path/filepath"
	"testing"
)

func TestRoundTripConnectRequest(t *testing.T) {
	in := ConnectRequest{
		ProtocolVersion: 1,
		ConfigHash:      0x1122334455667788,
		MapHash:         0x99aabbccddeeff00,
		ClientNonce:     0x0102030405060708,
		Nickname:        "test",
	}
	w := NewWriter(nil)
	in.Encode(w)
	raw := w.Bytes()
	out, ok := DecodeConnectRequest(NewReader(raw))
	if !ok {
		t.Fatal("decode")
	}
	if out != in {
		t.Fatalf("%+v != %+v", out, in)
	}
}

func TestSeqGreaterWrap(t *testing.T) {
	if !SeqGreater(1, 65535) {
		t.Fatal("wrap")
	}
	if SeqGreater(1, 2) {
		t.Fatal("order")
	}
}

func TestGoldenConnectRequestIfPresent(t *testing.T) {
	// Optional TEST-010 file; skip if vectors not generated yet.
	p := filepath.Join("..", "..", "..", "..", "sim-spec", "vectors", "proto", "connect_request.hex")
	b, err := os.ReadFile(p)
	if err != nil {
		t.Skip(err)
	}
	in := ConnectRequest{ProtocolVersion: 1, Nickname: "test"}
	w := NewWriter(nil)
	in.Encode(w)
	got := hex.EncodeToString(w.Bytes())
	want := string(bytesTrim(b))
	if got != want {
		t.Fatalf("golden\n got %s\nwant %s", got, want)
	}
}

func bytesTrim(b []byte) []byte {
	for len(b) > 0 && (b[len(b)-1] == '\n' || b[len(b)-1] == '\r' || b[len(b)-1] == ' ') {
		b = b[:len(b)-1]
	}
	return b
}
