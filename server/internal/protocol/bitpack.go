package protocol

import "unicode/utf8"

// Writer packs bits LSB-first, little-endian (PROTO-003).
type Writer struct {
	Buf []byte
	Bit int
}

func NewWriter(buf []byte) *Writer {
	return &Writer{Buf: buf[:0], Bit: 0}
}

func (w *Writer) Reset(buf []byte) {
	w.Buf = buf[:0]
	w.Bit = 0
}

func (w *Writer) WriteBits(v uint64, bits int) {
	for i := 0; i < bits; i++ {
		byteIndex := w.Bit / 8
		if byteIndex >= len(w.Buf) {
			w.Buf = append(w.Buf, 0)
		}
		if (v>>uint(i))&1 == 1 {
			w.Buf[byteIndex] |= 1 << uint(w.Bit%8)
		}
		w.Bit++
	}
}

func (w *Writer) AlignByte() {
	if rem := w.Bit % 8; rem != 0 {
		w.WriteBits(0, 8-rem)
	}
}

func (w *Writer) WriteString(s string, max int) {
	s = TruncateUTF8Bytes(s, max)
	w.AlignByte()
	w.WriteBits(uint64(len(s)), 16)
	for i := 0; i < len(s); i++ {
		w.WriteBits(uint64(s[i]), 8)
	}
}

func (w *Writer) Bytes() []byte {
	n := (w.Bit + 7) / 8
	if n > len(w.Buf) {
		n = len(w.Buf)
	}
	return w.Buf[:n]
}

// Reader unpacks bits LSB-first.
type Reader struct {
	Buf []byte
	Bit int
}

func NewReader(buf []byte) *Reader {
	return &Reader{Buf: buf, Bit: 0}
}

func (r *Reader) ReadBits(bits int) (uint64, bool) {
	var v uint64
	for i := 0; i < bits; i++ {
		byteIndex := r.Bit / 8
		if byteIndex >= len(r.Buf) {
			return 0, false
		}
		if (r.Buf[byteIndex]>>uint(r.Bit%8))&1 == 1 {
			v |= 1 << uint(i)
		}
		r.Bit++
	}
	return v, true
}

func (r *Reader) AlignByte() {
	if rem := r.Bit % 8; rem != 0 {
		r.Bit += 8 - rem
	}
}

func (r *Reader) ReadString(max int) (string, bool) {
	r.AlignByte()
	n, ok := r.ReadBits(16)
	if !ok || int(n) > max {
		return "", false
	}
	b := make([]byte, int(n))
	for i := 0; i < int(n); i++ {
		ch, ok := r.ReadBits(8)
		if !ok {
			return "", false
		}
		b[i] = byte(ch)
	}
	if !utf8.Valid(b) {
		return "", false
	}
	return string(b), true
}

// TruncateUTF8Bytes cuts s to at most max bytes on a rune boundary (CHAT-033).
func TruncateUTF8Bytes(s string, max int) string {
	if max < 0 {
		return ""
	}
	if len(s) <= max {
		return s
	}
	b := 0
	for _, r := range s {
		sz := utf8.RuneLen(r)
		if sz < 0 {
			sz = 3
		}
		if b+sz > max {
			break
		}
		b += sz
	}
	return s[:b]
}

func SeqGreater(a, b uint16) bool {
	return int16(a-b) > 0
}
