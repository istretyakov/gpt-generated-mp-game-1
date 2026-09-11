package chat

import (
	"strings"
	"unicode/utf8"

	"mpgame/server/internal/protocol"
)

func Sanitize(s string, maxRunes, maxBytes int) string {
	if s == "" {
		return ""
	}
	var b strings.Builder
	b.Grow(len(s))
	prevSpace := false
	for _, r := range s {
		if shouldStrip(r) {
			continue
		}
		if r == ' ' {
			if prevSpace {
				continue
			}
			prevSpace = true
			b.WriteRune(r)
			continue
		}
		prevSpace = false
		b.WriteRune(r)
	}
	out := strings.TrimSpace(b.String())
	if maxRunes > 0 {
		out = truncateRunes(out, maxRunes)
	}
	if maxBytes > 0 {
		out = protocol.TruncateUTF8Bytes(out, maxBytes)
	}
	return out
}

func SanitizeNick(s string) string {
	s = Sanitize(s, 24, 24)
	if s == "" {
		return "Player"
	}
	return s
}

func shouldStrip(r rune) bool {
	if r <= 0x1F || r == 0x7F {
		return true
	}
	if r >= 0x80 && r <= 0x9F {
		return true
	}
	if r >= 0x200B && r <= 0x200F {
		return true
	}
	if r >= 0x202A && r <= 0x202E {
		return true
	}
	if r >= 0x2066 && r <= 0x2069 {
		return true
	}
	if r == 0xFEFF {
		return true
	}
	return false
}

func truncateRunes(s string, max int) string {
	if max <= 0 {
		return ""
	}
	n := 0
	for i := range s {
		if n == max {
			return s[:i]
		}
		n++
	}
	return s
}

func RuneCount(s string) int {
	return utf8.RuneCountInString(s)
}
