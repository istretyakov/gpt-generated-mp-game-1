// Protocol code generator (PROTO-001, PROTO-002).
// Reads /proto/schema/*.yaml and writes Go + C# serializers.
package main

import (
	"flag"
	"fmt"
	"go/format"
	"os"
	"path/filepath"
	"sort"
	"strconv"
	"strings"
)

func main() {
	schemaDir := flag.String("schema", "proto/schema", "schema directory")
	goOut := flag.String("go", "server/internal/protocol", "Go output directory")
	csOut := flag.String("cs", "unity/Assets/Game.Protocol/Generated", "C# output directory")
	flag.Parse()

	schema, err := loadSchemas(*schemaDir)
	if err != nil {
		fmt.Fprintf(os.Stderr, "load schema: %v\n", err)
		os.Exit(1)
	}
	if err := os.MkdirAll(*goOut, 0o755); err != nil {
		fmt.Fprintf(os.Stderr, "%v\n", err)
		os.Exit(1)
	}
	if err := os.MkdirAll(*csOut, 0o755); err != nil {
		fmt.Fprintf(os.Stderr, "%v\n", err)
		os.Exit(1)
	}
	if err := writeGo(*goOut, schema); err != nil {
		fmt.Fprintf(os.Stderr, "write go: %v\n", err)
		os.Exit(1)
	}
	if err := writeCS(*csOut, schema); err != nil {
		fmt.Fprintf(os.Stderr, "write cs: %v\n", err)
		os.Exit(1)
	}
	fmt.Printf("generated protocol v%d (%d messages)\n", schema.Version, len(schema.Messages))
}

type Schema struct {
	Version        int
	MaxPacketBytes int
	Enums          []Enum
	Messages       []Message
}

type Enum struct {
	Name   string
	Values []string
}

type Message struct {
	Name   string
	ID     int
	Fields []Field
}

type Field struct {
	Name string
	Type string
	Max  int
}

func loadSchemas(dir string) (Schema, error) {
	entries, err := os.ReadDir(dir)
	if err != nil {
		return Schema{}, err
	}
	var names []string
	for _, e := range entries {
		if !e.IsDir() && (strings.HasSuffix(e.Name(), ".yaml") || strings.HasSuffix(e.Name(), ".yml")) {
			names = append(names, filepath.Join(dir, e.Name()))
		}
	}
	sort.Strings(names)
	var merged Schema
	merged.MaxPacketBytes = 1200
	for _, name := range names {
		data, err := os.ReadFile(name)
		if err != nil {
			return Schema{}, err
		}
		part, err := parseYAML(string(data))
		if err != nil {
			return Schema{}, fmt.Errorf("%s: %w", name, err)
		}
		if part.Version != 0 {
			merged.Version = part.Version
		}
		if part.MaxPacketBytes != 0 {
			merged.MaxPacketBytes = part.MaxPacketBytes
		}
		merged.Enums = append(merged.Enums, part.Enums...)
		merged.Messages = append(merged.Messages, part.Messages...)
	}
	if merged.Version == 0 {
		return Schema{}, fmt.Errorf("protocol_version missing")
	}
	return merged, nil
}

// parseYAML understands the restricted schema dialect used in proto/schema.
func parseYAML(src string) (Schema, error) {
	var s Schema
	lines := strings.Split(src, "\n")
	mode := ""
	var curEnum *Enum
	var curMsg *Message
	var curField *Field
	flushField := func() {
		if curField != nil && curMsg != nil && curField.Name != "" {
			curMsg.Fields = append(curMsg.Fields, *curField)
		}
		curField = nil
	}
	flushMsg := func() {
		flushField()
		if curMsg != nil && curMsg.Name != "" {
			s.Messages = append(s.Messages, *curMsg)
		}
		curMsg = nil
	}
	flushEnum := func() {
		if curEnum != nil && curEnum.Name != "" {
			s.Enums = append(s.Enums, *curEnum)
		}
		curEnum = nil
	}
	for _, raw := range lines {
		line := strings.TrimRight(raw, " \t\r")
		trim := strings.TrimSpace(line)
		if trim == "" || strings.HasPrefix(trim, "#") {
			continue
		}
		indent := len(line) - len(strings.TrimLeft(line, " "))
		if indent == 0 && strings.Contains(trim, ":") && !strings.HasPrefix(trim, "-") {
			flushMsg()
			flushEnum()
			key, val := splitKV(trim)
			switch key {
			case "protocol_version":
				s.Version, _ = strconv.Atoi(val)
			case "max_packet_bytes":
				s.MaxPacketBytes, _ = strconv.Atoi(val)
			case "enums":
				mode = "enums"
			case "messages":
				mode = "messages"
			}
			continue
		}
		if mode == "enums" {
			if strings.HasPrefix(trim, "- name:") {
				flushEnum()
				curEnum = &Enum{Name: valueAfter(trim, "- name:")}
				continue
			}
			if curEnum != nil && strings.HasPrefix(trim, "- ") && indent >= 4 && !strings.HasPrefix(trim, "- name:") && !strings.HasPrefix(trim, "- values:") {
				curEnum.Values = append(curEnum.Values, strings.TrimPrefix(trim, "- "))
			}
			if curEnum != nil && strings.HasPrefix(trim, "values:") {
				continue
			}
			continue
		}
		if mode == "messages" {
			if strings.HasPrefix(trim, "- name:") && indent <= 2 {
				flushMsg()
				curMsg = &Message{Name: valueAfter(trim, "- name:")}
				continue
			}
			if curMsg != nil && indent == 4 && strings.HasPrefix(trim, "id:") {
				curMsg.ID, _ = strconv.Atoi(valueAfter(trim, "id:"))
				continue
			}
			if strings.HasPrefix(trim, "fields:") {
				continue
			}
			if strings.HasPrefix(trim, "- name:") && indent >= 6 {
				flushField()
				curField = &Field{Name: valueAfter(trim, "- name:")}
				continue
			}
			if curField != nil && strings.HasPrefix(trim, "type:") {
				curField.Type = valueAfter(trim, "type:")
				continue
			}
			if curField != nil && strings.HasPrefix(trim, "max:") {
				curField.Max, _ = strconv.Atoi(valueAfter(trim, "max:"))
			}
		}
	}
	flushMsg()
	flushEnum()
	return s, nil
}

func splitKV(s string) (string, string) {
	i := strings.IndexByte(s, ':')
	if i < 0 {
		return s, ""
	}
	return strings.TrimSpace(s[:i]), strings.TrimSpace(s[i+1:])
}

func valueAfter(s, prefix string) string {
	return strings.TrimSpace(strings.TrimPrefix(s, prefix))
}

func writeGo(dir string, s Schema) error {
	var b strings.Builder
	b.WriteString("// Code generated by proto/gen. DO NOT EDIT.\n")
	b.WriteString("package protocol\n\n")
	b.WriteString("const (\n")
	fmt.Fprintf(&b, "\tVersion uint16 = %d\n", s.Version)
	fmt.Fprintf(&b, "\tMaxPacketBytes = %d\n", s.MaxPacketBytes)
	b.WriteString(")\n\n")
	for _, e := range s.Enums {
		fmt.Fprintf(&b, "type %s uint8\n\nconst (\n", e.Name)
		for i, v := range e.Values {
			if i == 0 {
				fmt.Fprintf(&b, "\t%s%s %s = %d\n", e.Name, v, e.Name, i)
			} else {
				fmt.Fprintf(&b, "\t%s%s = %d\n", e.Name, v, i)
			}
		}
		b.WriteString(")\n\n")
	}
	b.WriteString("const (\n")
	for _, m := range s.Messages {
		fmt.Fprintf(&b, "\tMsg%s uint8 = %d\n", m.Name, m.ID)
	}
	b.WriteString(")\n\n")
	for _, m := range s.Messages {
		fmt.Fprintf(&b, "type %s struct {\n", m.Name)
		for _, f := range m.Fields {
			fmt.Fprintf(&b, "\t%s %s\n", f.Name, goType(f))
		}
		b.WriteString("}\n\n")
		fmt.Fprintf(&b, "func (m %s) Encode(w *Writer) {\n", m.Name)
		for _, f := range m.Fields {
			b.WriteString(goEncode(f))
		}
		b.WriteString("}\n\n")
		fmt.Fprintf(&b, "func Decode%s(r *Reader) (%s, bool) {\n", m.Name, m.Name)
		fmt.Fprintf(&b, "\tvar m %s\n", m.Name)
		for _, f := range m.Fields {
			b.WriteString(goDecode(f))
		}
		b.WriteString("\treturn m, true\n}\n\n")
	}
	formatted, err := format.Source([]byte(b.String()))
	if err != nil {
		return err
	}
	return os.WriteFile(filepath.Join(dir, "generated.go"), formatted, 0o644)
}

func goType(f Field) string {
	switch f.Type {
	case "u8":
		return "uint8"
	case "u16":
		return "uint16"
	case "u32":
		return "uint32"
	case "u64":
		return "uint64"
	case "i8":
		return "int8"
	case "i16":
		return "int16"
	case "i32":
		return "int32"
	case "str":
		return "string"
	default:
		return "uint32"
	}
}

func goEncode(f Field) string {
	switch f.Type {
	case "u8":
		return fmt.Sprintf("\tw.WriteBits(uint64(m.%s), 8)\n", f.Name)
	case "u16":
		return fmt.Sprintf("\tw.WriteBits(uint64(m.%s), 16)\n", f.Name)
	case "u32":
		return fmt.Sprintf("\tw.WriteBits(uint64(m.%s), 32)\n", f.Name)
	case "u64":
		return fmt.Sprintf("\tw.WriteBits(m.%s, 64)\n", f.Name)
	case "i8":
		return fmt.Sprintf("\tw.WriteBits(uint64(uint8(m.%s)), 8)\n", f.Name)
	case "i16":
		return fmt.Sprintf("\tw.WriteBits(uint64(uint16(m.%s)), 16)\n", f.Name)
	case "i32":
		return fmt.Sprintf("\tw.WriteBits(uint64(uint32(m.%s)), 32)\n", f.Name)
	case "str":
		max := f.Max
		if max == 0 {
			max = 64
		}
		return fmt.Sprintf("\tw.WriteString(m.%s, %d)\n", f.Name, max)
	default:
		return ""
	}
}

func goDecode(f Field) string {
	switch f.Type {
	case "u8":
		return fmt.Sprintf("\tif v, ok := r.ReadBits(8); !ok { return m, false } else { m.%s = uint8(v) }\n", f.Name)
	case "u16":
		return fmt.Sprintf("\tif v, ok := r.ReadBits(16); !ok { return m, false } else { m.%s = uint16(v) }\n", f.Name)
	case "u32":
		return fmt.Sprintf("\tif v, ok := r.ReadBits(32); !ok { return m, false } else { m.%s = uint32(v) }\n", f.Name)
	case "u64":
		return fmt.Sprintf("\tif v, ok := r.ReadBits(64); !ok { return m, false } else { m.%s = v }\n", f.Name)
	case "i8":
		return fmt.Sprintf("\tif v, ok := r.ReadBits(8); !ok { return m, false } else { m.%s = int8(uint8(v)) }\n", f.Name)
	case "i16":
		return fmt.Sprintf("\tif v, ok := r.ReadBits(16); !ok { return m, false } else { m.%s = int16(uint16(v)) }\n", f.Name)
	case "i32":
		return fmt.Sprintf("\tif v, ok := r.ReadBits(32); !ok { return m, false } else { m.%s = int32(uint32(v)) }\n", f.Name)
	case "str":
		max := f.Max
		if max == 0 {
			max = 64
		}
		return fmt.Sprintf("\tif v, ok := r.ReadString(%d); !ok { return m, false } else { m.%s = v }\n", max, f.Name)
	default:
		return ""
	}
}

func writeCS(dir string, s Schema) error {
	var b strings.Builder
	b.WriteString("// Code generated by proto/gen. DO NOT EDIT.\n")
	b.WriteString("namespace Game.Protocol\n{\n")
	fmt.Fprintf(&b, "    public static class ProtocolInfo\n    {\n        public const ushort Version = %d;\n        public const int MaxPacketBytes = %d;\n    }\n\n", s.Version, s.MaxPacketBytes)
	for _, e := range s.Enums {
		fmt.Fprintf(&b, "    public enum %s : byte\n    {\n", e.Name)
		for i, v := range e.Values {
			fmt.Fprintf(&b, "        %s = %d,\n", v, i)
		}
		b.WriteString("    }\n\n")
	}
	b.WriteString("    public static class MessageId\n    {\n")
	for _, m := range s.Messages {
		fmt.Fprintf(&b, "        public const byte %s = %d;\n", m.Name, m.ID)
	}
	b.WriteString("    }\n\n")
	for _, m := range s.Messages {
		fmt.Fprintf(&b, "    public struct %s\n    {\n", m.Name)
		for _, f := range m.Fields {
			fmt.Fprintf(&b, "        public %s %s;\n", csType(f), f.Name)
		}
		b.WriteString("\n        public void Encode(BitWriter w)\n        {\n")
		for _, f := range m.Fields {
			b.WriteString(csEncode(f))
		}
		b.WriteString("        }\n\n")
		fmt.Fprintf(&b, "        public static bool TryDecode(ref BitReader r, out %s m)\n        {\n            m = new %s();\n", m.Name, m.Name)
		for _, f := range m.Fields {
			b.WriteString(csDecode(f))
		}
		b.WriteString("            return true;\n        }\n    }\n\n")
	}
	b.WriteString("}\n")
	return os.WriteFile(filepath.Join(dir, "Messages.g.cs"), []byte(b.String()), 0o644)
}

func csType(f Field) string {
	switch f.Type {
	case "u8":
		return "byte"
	case "u16":
		return "ushort"
	case "u32":
		return "uint"
	case "u64":
		return "ulong"
	case "i8":
		return "sbyte"
	case "i16":
		return "short"
	case "i32":
		return "int"
	case "str":
		return "string"
	default:
		return "uint"
	}
}

func csEncode(f Field) string {
	switch f.Type {
	case "u8":
		return fmt.Sprintf("            w.WriteBits(%s, 8);\n", f.Name)
	case "u16":
		return fmt.Sprintf("            w.WriteBits(%s, 16);\n", f.Name)
	case "u32":
		return fmt.Sprintf("            w.WriteBits(%s, 32);\n", f.Name)
	case "u64":
		return fmt.Sprintf("            w.WriteBits(%s, 64);\n", f.Name)
	case "i8":
		return fmt.Sprintf("            w.WriteBits(unchecked((byte)%s), 8);\n", f.Name)
	case "i16":
		return fmt.Sprintf("            w.WriteBits(unchecked((ushort)%s), 16);\n", f.Name)
	case "i32":
		return fmt.Sprintf("            w.WriteBits(unchecked((uint)%s), 32);\n", f.Name)
	case "str":
		max := f.Max
		if max == 0 {
			max = 64
		}
		return fmt.Sprintf("            w.WriteString(%s, %d);\n", f.Name, max)
	default:
		return ""
	}
}

func csDecode(f Field) string {
	switch f.Type {
	case "u8":
		return fmt.Sprintf("            if (!r.TryReadBits(8, out var %sV)) { return false; } m.%s = (byte)%sV;\n", f.Name, f.Name, f.Name)
	case "u16":
		return fmt.Sprintf("            if (!r.TryReadBits(16, out var %sV)) { return false; } m.%s = (ushort)%sV;\n", f.Name, f.Name, f.Name)
	case "u32":
		return fmt.Sprintf("            if (!r.TryReadBits(32, out var %sV)) { return false; } m.%s = (uint)%sV;\n", f.Name, f.Name, f.Name)
	case "u64":
		return fmt.Sprintf("            if (!r.TryReadBits(64, out var %sV)) { return false; } m.%s = %sV;\n", f.Name, f.Name, f.Name)
	case "i8":
		return fmt.Sprintf("            if (!r.TryReadBits(8, out var %sV)) { return false; } m.%s = unchecked((sbyte)%sV);\n", f.Name, f.Name, f.Name)
	case "i16":
		return fmt.Sprintf("            if (!r.TryReadBits(16, out var %sV)) { return false; } m.%s = unchecked((short)%sV);\n", f.Name, f.Name, f.Name)
	case "i32":
		return fmt.Sprintf("            if (!r.TryReadBits(32, out var %sV)) { return false; } m.%s = unchecked((int)%sV);\n", f.Name, f.Name, f.Name)
	case "str":
		max := f.Max
		if max == 0 {
			max = 64
		}
		return fmt.Sprintf("            if (!r.TryReadString(%d, out m.%s)) { return false; }\n", max, f.Name)
	default:
		return ""
	}
}
