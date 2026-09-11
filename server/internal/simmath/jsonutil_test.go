package simmath

import (
	"strconv"
	"strings"
)

func readString(json, key string) string {
	needle := `"` + key + `"`
	i := strings.Index(json, needle)
	if i < 0 {
		return ""
	}
	i = strings.Index(json[i:], ":")
	if i < 0 {
		return ""
	}
	rest := json[strings.Index(json, needle)+len(needle):]
	colon := strings.Index(rest, ":")
	rest = strings.TrimSpace(rest[colon+1:])
	if strings.HasPrefix(rest, `"`) {
		rest = rest[1:]
		end := strings.Index(rest, `"`)
		if end < 0 {
			return ""
		}
		return rest[:end]
	}
	return ""
}

func readFloat(json, key string) float32 {
	s := readNumber(json, key)
	if s == "" {
		return 0
	}
	v, _ := strconv.ParseFloat(s, 32)
	return float32(v)
}

func readUint(json, key string, fallback ...uint64) uint64 {
	s := readNumber(json, key)
	if s == "" {
		if len(fallback) > 0 {
			return fallback[0]
		}
		return 0
	}
	v, _ := strconv.ParseUint(s, 10, 64)
	return v
}

func readNumber(json, key string) string {
	needle := `"` + key + `"`
	i := strings.Index(json, needle)
	if i < 0 {
		return ""
	}
	rest := json[i+len(needle):]
	colon := strings.Index(rest, ":")
	if colon < 0 {
		return ""
	}
	rest = strings.TrimSpace(rest[colon+1:])
	end := 0
	for end < len(rest) {
		c := rest[end]
		if (c >= '0' && c <= '9') || c == '-' || c == '.' || c == '+' || c == 'e' || c == 'E' {
			end++
			continue
		}
		break
	}
	return rest[:end]
}

func readU32Array(json, key string) []uint32 {
	needle := `"` + key + `"`
	i := strings.Index(json, needle)
	if i < 0 {
		return nil
	}
	rest := json[i:]
	lb := strings.Index(rest, "[")
	rb := strings.Index(rest, "]")
	if lb < 0 || rb < 0 || rb <= lb {
		return nil
	}
	inner := rest[lb+1 : rb]
	parts := strings.Split(inner, ",")
	out := make([]uint32, 0, len(parts))
	for _, p := range parts {
		p = strings.TrimSpace(p)
		if p == "" {
			continue
		}
		v, err := strconv.ParseUint(p, 10, 32)
		if err != nil {
			continue
		}
		out = append(out, uint32(v))
	}
	return out
}

func splitObjects(json string) []string {
	var out []string
	start := -1
	depth := 0
	inArr := false
	for i := 0; i < len(json); i++ {
		c := json[i]
		if c == '[' {
			inArr = true
			continue
		}
		if !inArr {
			continue
		}
		if c == '{' {
			if depth == 0 {
				start = i
			}
			depth++
		} else if c == '}' {
			depth--
			if depth == 0 && start >= 0 {
				out = append(out, json[start:i+1])
				start = -1
			}
		}
	}
	return out
}
