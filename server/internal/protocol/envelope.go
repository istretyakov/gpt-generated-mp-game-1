package protocol

import (
	"crypto/hmac"
	"crypto/sha256"
	"encoding/binary"
)

const (
	HandshakeMagic0   = 'G'
	HandshakeMagic1   = 'M'
	ChannelUnreliable = 0
	ChannelReliable   = 1
	MacSize           = 8
	HeaderSize        = 8 + 2 + 2 + 4 + 1 // sessionId + seq + ack + ackBits + channelCount
)

// EncodeHandshake writes a raw pre-session datagram: magic + msgId + payload.
func EncodeHandshake(dst []byte, msgID uint8, payload []byte) []byte {
	n := 3 + len(payload)
	if cap(dst) < n {
		dst = make([]byte, n)
	} else {
		dst = dst[:n]
	}
	dst[0] = HandshakeMagic0
	dst[1] = HandshakeMagic1
	dst[2] = msgID
	copy(dst[3:], payload)
	return dst
}

func IsHandshake(p []byte) bool {
	return len(p) >= 3 && p[0] == HandshakeMagic0 && p[1] == HandshakeMagic1
}

func DecodeHandshake(p []byte) (msgID uint8, payload []byte, ok bool) {
	if !IsHandshake(p) {
		return 0, nil, false
	}
	return p[2], p[3:], true
}

// Packet is the framed game datagram (docs/architecture/protocol.md, section 2 + 8-byte MAC, PROTO-062).
type Packet struct {
	SessionID    uint64
	Sequence     uint16
	Ack          uint16
	AckBits      uint32
	ChannelCount uint8
	Channels     []ChannelBlob
}

type ChannelBlob struct {
	Channel uint8
	Payload []byte
}

func EncodePacket(dst []byte, pkt Packet, key []byte) []byte {
	need := HeaderSize
	for _, c := range pkt.Channels {
		need += 1 + 2 + len(c.Payload)
	}
	need += MacSize
	if cap(dst) < need {
		dst = make([]byte, need)
	} else {
		dst = dst[:need]
	}
	off := 0
	binary.LittleEndian.PutUint64(dst[off:], pkt.SessionID)
	off += 8
	binary.LittleEndian.PutUint16(dst[off:], pkt.Sequence)
	off += 2
	binary.LittleEndian.PutUint16(dst[off:], pkt.Ack)
	off += 2
	binary.LittleEndian.PutUint32(dst[off:], pkt.AckBits)
	off += 4
	dst[off] = uint8(len(pkt.Channels))
	off++
	for _, c := range pkt.Channels {
		dst[off] = c.Channel
		off++
		binary.LittleEndian.PutUint16(dst[off:], uint16(len(c.Payload)))
		off += 2
		copy(dst[off:], c.Payload)
		off += len(c.Payload)
	}
	mac := TruncatedMAC(key, dst[:off])
	copy(dst[off:], mac)
	return dst[:off+MacSize]
}

func DecodePacket(src []byte, key []byte) (Packet, bool) {
	if len(src) < HeaderSize+MacSize {
		return Packet{}, false
	}
	body := src[:len(src)-MacSize]
	mac := src[len(src)-MacSize:]
	if key != nil && !hmac.Equal(mac, TruncatedMAC(key, body)) {
		return Packet{}, false
	}
	var p Packet
	off := 0
	p.SessionID = binary.LittleEndian.Uint64(body[off:])
	off += 8
	p.Sequence = binary.LittleEndian.Uint16(body[off:])
	off += 2
	p.Ack = binary.LittleEndian.Uint16(body[off:])
	off += 2
	p.AckBits = binary.LittleEndian.Uint32(body[off:])
	off += 4
	p.ChannelCount = body[off]
	off++
	p.Channels = make([]ChannelBlob, 0, p.ChannelCount)
	for i := 0; i < int(p.ChannelCount); i++ {
		if off+3 > len(body) {
			return Packet{}, false
		}
		ch := body[off]
		off++
		ln := int(binary.LittleEndian.Uint16(body[off:]))
		off += 2
		if off+ln > len(body) {
			return Packet{}, false
		}
		p.Channels = append(p.Channels, ChannelBlob{Channel: ch, Payload: body[off : off+ln]})
		off += ln
	}
	return p, true
}

func TruncatedMAC(key, data []byte) []byte {
	h := hmac.New(sha256.New, key)
	_, _ = h.Write(data)
	sum := h.Sum(nil)
	out := make([]byte, MacSize)
	copy(out, sum[:MacSize])
	return out
}

func PasswordMAC(password string, challenge uint64) uint64 {
	if password == "" {
		return 0
	}
	var buf [8]byte
	binary.LittleEndian.PutUint64(buf[:], challenge)
	h := hmac.New(sha256.New, []byte(password))
	_, _ = h.Write(buf[:])
	sum := h.Sum(nil)
	return binary.LittleEndian.Uint64(sum[:8])
}

func SessionKeyBytes(k0, k1 uint64) []byte {
	key := make([]byte, 16)
	binary.LittleEndian.PutUint64(key[0:8], k0)
	binary.LittleEndian.PutUint64(key[8:16], k1)
	return key
}
