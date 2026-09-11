package sim

import (
	"strconv"
	"strings"
)

func hasKey(json, key string) bool {
	return strings.Contains(json, `"`+key+`"`)
}

func readS(json, key string) string {
	needle := `"` + key + `"`
	i := strings.Index(json, needle)
	if i < 0 {
		return ""
	}
	rest := strings.TrimSpace(json[i+len(needle):])
	if !strings.HasPrefix(rest, ":") {
		return ""
	}
	rest = strings.TrimSpace(rest[1:])
	if strings.HasPrefix(rest, `"`) {
		rest = rest[1:]
		end := strings.IndexByte(rest, '"')
		if end < 0 {
			return ""
		}
		return rest[:end]
	}
	return ""
}

func readF(json, key string) float32 {
	s := readNum(json, key)
	if s == "" {
		return 0
	}
	v, _ := strconv.ParseFloat(s, 32)
	return float32(v)
}

func readI(json, key string) int {
	s := readNum(json, key)
	if s == "" {
		return 0
	}
	v, _ := strconv.Atoi(s)
	return v
}

func readNum(json, key string) string {
	needle := `"` + key + `"`
	i := strings.Index(json, needle)
	if i < 0 {
		return ""
	}
	rest := strings.TrimSpace(json[i+len(needle):])
	if !strings.HasPrefix(rest, ":") {
		return ""
	}
	rest = strings.TrimSpace(rest[1:])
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
