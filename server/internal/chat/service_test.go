package chat

import (
	"testing"
	"unicode/utf8"

	"mpgame/server/internal/protocol"
)

func TestSanitizeStripsControlsAndBidi(t *testing.T) {
	in := "hello\n\t\x00" + string(rune(0x202E)) + "world\u200B"
	out := Sanitize(in, 120, 200)
	if out != "helloworld" {
		t.Fatalf("got %q", out)
	}
	if Sanitize("  a   b  ", 120, 200) != "a b" {
		t.Fatal("collapse")
	}
	if Sanitize("   ", 120, 200) != "" {
		t.Fatal("blank")
	}
	if Sanitize("<color=red>x</color>", 120, 200) != "<color=red>x</color>" {
		t.Fatal("tags kept")
	}
}

func TestRateLimitBurst(t *testing.T) {
	s := New(DefaultConfig(), nil)
	s.Join(0, "a")
	s.SetReady(0, true)
	s.Join(1, "b")
	s.SetReady(1, true)
	var accepted int
	for i := 0; i < 20; i++ {
		before := s.Stats.MessagesAll
		s.HandleSend(0, protocol.ChatSend{Scope: uint8(protocol.ChatScopeAll), TargetClientId: protocol.NoneClientId, Text: "m" + string(rune('a'+i%26)) + string(rune('0'+i/10))}, 10)
		if s.Stats.MessagesAll > before {
			accepted++
		}
	}
	if accepted != 3 {
		t.Fatalf("accepted=%d want 3", accepted)
	}
	if s.Stats.RejectedRate == 0 {
		t.Fatal("expected rejects")
	}
}

func TestWhisperMissingTarget(t *testing.T) {
	s := New(DefaultConfig(), nil)
	s.Join(0, "a")
	s.SetReady(0, true)
	s.HandleSend(0, protocol.ChatSend{Scope: uint8(protocol.ChatScopeWhisper), TargetClientId: 9, Text: "hi"}, 1)
	if s.Stats.RejectedTarget != 1 {
		t.Fatalf("target %d", s.Stats.RejectedTarget)
	}
	out := s.Flush(0, 512)
	if len(out) != 1 {
		t.Fatalf("len %d", len(out))
	}
}

func TestLocalRadius(t *testing.T) {
	s := New(DefaultConfig(), nil)
	s.Join(0, "a")
	s.Join(1, "b")
	s.Join(2, "c")
	s.SetReady(0, true)
	s.SetReady(1, true)
	s.SetReady(2, true)
	s.SetPos(0, 0, 0, 0, true)
	s.SetPos(1, 5, 0, 0, true)
	s.SetPos(2, 100, 0, 0, true)
	s.HandleSend(0, protocol.ChatSend{Scope: uint8(protocol.ChatScopeLocal), TargetClientId: protocol.NoneClientId, Text: "near"}, 1)
	if s.Stats.MessagesLocal != 1 {
		t.Fatal("local")
	}
	if n := len(s.Flush(1, 512)); n != 1 {
		t.Fatalf("p1 %d", n)
	}
	if n := len(s.Flush(2, 512)); n != 0 {
		t.Fatalf("p2 %d", n)
	}
}

func TestTruncateRunes(t *testing.T) {
	s := ""
	for i := 0; i < 200; i++ {
		s += "😀"
	}
	out := Sanitize(s, 3, 200)
	if utf8.RuneCountInString(out) != 3 {
		t.Fatalf("runes %d", utf8.RuneCountInString(out))
	}
}
