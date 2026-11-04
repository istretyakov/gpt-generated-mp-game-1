package session

import (
	"io"
	"log/slog"
	"mpgame/server/internal/protocol"
	"mpgame/server/internal/transport"
	"net"
	"testing"
	"time"
)

func TestUnknownSkinRejectedBeforeAllocatingPlayer(t *testing.T) {
	udp, err := transport.Listen("127.0.0.1:0", 32)
	if err != nil {
		t.Fatal(err)
	}
	defer udp.Close()
	client, err := net.ListenUDP("udp", &net.UDPAddr{IP: net.ParseIP("127.0.0.1")})
	if err != nil {
		t.Fatal(err)
	}
	defer client.Close()
	hub := NewHub(slog.New(slog.NewTextHandler(io.Discard, nil)), Settings{ProtocolVersion: protocol.Version, MaxPlayers: 2}, udp)
	for _, skin := range []uint8{3, 255} {
		addr := client.LocalAddr().(*net.UDPAddr)
		key := addr.String()
		hub.peers[key] = &Peer{Addr: addr, State: StateChallenged, Challenge: 9}
		w := protocol.NewWriter(nil)
		protocol.ConnectResponse{Challenge: 9, PasswordMac: protocol.PasswordMAC("", 9), ProtocolVersion: protocol.Version, Skin: skin}.Encode(w)
		hub.onResponse(time.Now(), key, addr, w.Bytes())
		if hub.ConnectedCount() != 0 || hub.slots[0] || hub.peers[key] != nil {
			t.Fatal("invalid appearance allocated a player")
		}
		_ = client.SetReadDeadline(time.Now().Add(time.Second))
		var buf [256]byte
		n, err := client.Read(buf[:])
		if err != nil {
			t.Fatal(err)
		}
		id, payload, ok := protocol.DecodeHandshake(buf[:n])
		if !ok || id != protocol.MsgConnectReject {
			t.Fatal("expected rejection")
		}
		reject, ok := protocol.DecodeConnectReject(protocol.NewReader(payload))
		if !ok || reject.Reason != uint8(protocol.RejectReasonMalformed) {
			t.Fatal("expected malformed skin rejection")
		}
	}
}
