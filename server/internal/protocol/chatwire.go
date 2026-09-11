package protocol

const NoneClientId uint16 = 0xFFFF

func EncodeWithID(id uint8, encode func(w *Writer)) []byte {
	w := NewWriter(make([]byte, 0, 256))
	w.WriteBits(uint64(id), 8)
	encode(w)
	return w.Bytes()
}

func EncodeChatSend(m ChatSend) []byte {
	return EncodeWithID(MsgChatSend, m.Encode)
}

func EncodeChatMessage(m ChatMessage) []byte {
	return EncodeWithID(MsgChatMessage, m.Encode)
}

func EncodeChatSystem(m ChatSystem) []byte {
	return EncodeWithID(MsgChatSystem, m.Encode)
}

func EncodePlayerJoined(m PlayerJoined) []byte {
	return EncodeWithID(MsgPlayerJoined, m.Encode)
}

func EncodePlayerLeft(m PlayerLeft) []byte {
	return EncodeWithID(MsgPlayerLeft, m.Encode)
}

func EncodePlayerList(ids []uint16, nicks []string) []byte {
	n := len(ids)
	if n > 255 {
		n = 255
	}
	w := NewWriter(make([]byte, 0, 32+n*32))
	w.WriteBits(uint64(MsgPlayerList), 8)
	PlayerList{Count: uint8(n)}.Encode(w)
	for i := 0; i < n; i++ {
		w.WriteBits(uint64(ids[i]), 16)
		nick := ""
		if i < len(nicks) {
			nick = nicks[i]
		}
		w.WriteString(nick, 24)
	}
	return w.Bytes()
}

func DecodePlayerListBody(r *Reader, ids []uint16, nicks []string) (int, bool) {
	h, ok := DecodePlayerList(r)
	if !ok {
		return 0, false
	}
	n := int(h.Count)
	if n > len(ids) || n > len(nicks) {
		return 0, false
	}
	for i := 0; i < n; i++ {
		id, ok := r.ReadBits(16)
		if !ok {
			return 0, false
		}
		nick, ok := r.ReadString(24)
		if !ok {
			return 0, false
		}
		ids[i] = uint16(id)
		nicks[i] = nick
	}
	return n, true
}
