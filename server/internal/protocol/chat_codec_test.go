package protocol

import (
	"encoding/hex"
	"encoding/json"
	"os"
	"path/filepath"
	"testing"
	"unicode/utf8"
)

func repoRoot(t *testing.T) string {
	t.Helper()
	dir, err := os.Getwd()
	if err != nil {
		t.Fatal(err)
	}
	for i := 0; i < 8; i++ {
		if _, err := os.Stat(filepath.Join(dir, "sim-spec")); err == nil {
			return dir
		}
		dir = filepath.Dir(dir)
	}
	t.Fatal("repo root")
	return ""
}

func TestChatCodecGolden(t *testing.T) {
	root := repoRoot(t)
	dir := filepath.Join(root, "sim-spec", "vectors", "proto")
	cases := []struct {
		file string
		enc  func() []byte
	}{
		{"chat_send_empty.json", func() []byte {
			return EncodeChatSend(ChatSend{Scope: 0, TargetClientId: NoneClientId, Text: ""})
		}},
		{"chat_send_max_ascii.json", func() []byte {
			b := make([]byte, 200)
			for i := range b {
				b[i] = 'a'
			}
			return EncodeChatSend(ChatSend{Scope: 0, TargetClientId: NoneClientId, Text: string(b)})
		}},
		{"chat_send_emoji.json", func() []byte {
			return EncodeChatSend(ChatSend{Scope: 0, TargetClientId: NoneClientId, Text: "😀😀"})
		}},
		{"chat_send_truncate_rune.json", func() []byte {
			// 4-byte rune; max 3 bytes must drop it entirely (CHAT-033).
			s := TruncateUTF8Bytes("😀", 3)
			if s != "" {
				t.Fatalf("truncate got %q", s)
			}
			return EncodeChatSend(ChatSend{Scope: 0, TargetClientId: NoneClientId, Text: TruncateUTF8Bytes("ab😀", 4)})
		}},
		{"chat_message.json", func() []byte {
			return EncodeChatMessage(ChatMessage{FromClientId: 1, Scope: 0, ServerTick: 42, Text: "hi"})
		}},
		{"connect_request.json", func() []byte {
			w := NewWriter(nil)
			ConnectRequest{ProtocolVersion: Version, ConfigHash: 1, MapHash: 2, ClientNonce: 9, Nickname: "test"}.Encode(w)
			return w.Bytes()
		}},
		{"connect_response_skin.json", func() []byte {
			w := NewWriter(nil)
			ConnectResponse{Challenge: 9, PasswordMac: 10, ProtocolVersion: Version, ConfigHash: 1, MapHash: 2, Nickname: "test", Skin: uint8(SkinIdKatara)}.Encode(w)
			return w.Bytes()
		}},
		{"player_appearance.json", func() []byte {
			w := NewWriter(nil)
			w.WriteBits(uint64(MsgPlayerAppearance), 8)
			PlayerAppearance{ClientId: 7, Skin: uint8(SkinIdKatara)}.Encode(w)
			return w.Bytes()
		}},
	}
	missing := false
	for _, c := range cases {
		got := hex.EncodeToString(c.enc())
		path := filepath.Join(dir, c.file)
		raw, err := os.ReadFile(path)
		if err != nil {
			t.Logf("%s hex=%s", c.file, got)
			missing = true
			continue
		}
		var rec struct {
			Hex string `json:"hex"`
		}
		if err := json.Unmarshal(raw, &rec); err != nil {
			t.Fatal(err)
		}
		if got != rec.Hex {
			t.Fatalf("%s\n got %s\nwant %s", c.file, got, rec.Hex)
		}
	}
	if missing {
		t.Fatal("golden files missing (hex logged)")
	}
}

func TestInvalidUTF8Rejected(t *testing.T) {
	w := NewWriter(nil)
	w.AlignByte()
	w.WriteBits(1, 16)
	w.WriteBits(0xFF, 8)
	if _, ok := NewReader(w.Bytes()).ReadString(200); ok {
		t.Fatal("invalid utf8 must fail")
	}
}

func TestTruncateOnRuneBoundary(t *testing.T) {
	s := TruncateUTF8Bytes("x😀y", 1)
	if s != "x" {
		t.Fatalf("%q", s)
	}
	s = TruncateUTF8Bytes("😀", 3)
	if s != "" || utf8.RuneCountInString("😀") != 1 {
		t.Fatalf("%q", s)
	}
	s = TruncateUTF8Bytes("😀", 4)
	if s != "😀" {
		t.Fatalf("%q", s)
	}
}
