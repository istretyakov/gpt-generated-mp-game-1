package session

import (
	"log/slog"
	"net"
	"os"
	"testing"
	"time"

	"mpgame/server/internal/protocol"
	"mpgame/server/internal/transport"
)

func TestHandshakeAcceptAndRejectVersion(t *testing.T) {
	udp, err := transport.Listen("127.0.0.1:0", 32)
	if err != nil {
		t.Fatal(err)
	}
	defer udp.Close()
	log := slog.New(slog.NewTextHandler(os.Stdout, nil))
	hub := NewHub(log, Settings{
		ProtocolVersion: protocol.Version,
		ConfigHash:      1,
		MapHash:         2,
		MaxPlayers:      2,
		Timeout:         time.Second,
	}, udp)
	go func() {
		for in := range udp.Inbox() {
			hub.Handle(time.Now(), in)
		}
	}()

	srvAddr := udp.LocalAddr().(*net.UDPAddr)
	cli, err := net.DialUDP("udp", nil, srvAddr)
	if err != nil {
		t.Fatal(err)
	}
	defer cli.Close()
	_ = cli.SetReadDeadline(time.Now().Add(2 * time.Second))

	req := protocol.ConnectRequest{
		ProtocolVersion: protocol.Version,
		ConfigHash:      1,
		MapHash:         2,
		ClientNonce:     9,
		Nickname:        "p1",
	}
	w := protocol.NewWriter(nil)
	req.Encode(w)
	if _, err := cli.Write(protocol.EncodeHandshake(nil, protocol.MsgConnectRequest, w.Bytes())); err != nil {
		t.Fatal(err)
	}
	buf := make([]byte, 512)
	n, err := cli.Read(buf)
	if err != nil {
		t.Fatal(err)
	}
	id, payload, ok := protocol.DecodeHandshake(buf[:n])
	if !ok || id != protocol.MsgConnectChallenge {
		t.Fatalf("want challenge got id=%d ok=%v", id, ok)
	}
	ch, ok := protocol.DecodeConnectChallenge(protocol.NewReader(payload))
	if !ok {
		t.Fatal("challenge decode")
	}
	resp := protocol.ConnectResponse{
		Skin:            uint8(protocol.SkinIdKatara),
		Challenge:       ch.Challenge,
		ProtocolVersion: protocol.Version,
		ConfigHash:      1,
		MapHash:         2,
		Nickname:        "p1",
	}
	w = protocol.NewWriter(nil)
	resp.Encode(w)
	if _, err := cli.Write(protocol.EncodeHandshake(nil, protocol.MsgConnectResponse, w.Bytes())); err != nil {
		t.Fatal(err)
	}
	n, err = cli.Read(buf)
	if err != nil {
		t.Fatal(err)
	}
	id, payload, ok = protocol.DecodeHandshake(buf[:n])
	if !ok || id != protocol.MsgConnectAccept {
		t.Fatalf("want accept id=%d", id)
	}
	acc, ok := protocol.DecodeConnectAccept(protocol.NewReader(payload))
	if !ok || acc.SessionId == 0 {
		t.Fatalf("accept %+v ok=%v", acc, ok)
	}
	if peers := hub.Connected(); len(peers) != 1 || peers[0].Skin != uint8(protocol.SkinIdKatara) {
		t.Fatal("validated skin was not retained for replication")
	}

	// version mismatch reject
	cli2, err := net.DialUDP("udp", nil, srvAddr)
	if err != nil {
		t.Fatal(err)
	}
	defer cli2.Close()
	_ = cli2.SetReadDeadline(time.Now().Add(2 * time.Second))
	bad := req
	bad.ProtocolVersion = protocol.Version + 1
	w = protocol.NewWriter(nil)
	bad.Encode(w)
	_, _ = cli2.Write(protocol.EncodeHandshake(nil, protocol.MsgConnectRequest, w.Bytes()))
	n, err = cli2.Read(buf)
	if err != nil {
		t.Fatal(err)
	}
	id, payload, ok = protocol.DecodeHandshake(buf[:n])
	if !ok || id != protocol.MsgConnectReject {
		t.Fatalf("want reject id=%d", id)
	}
	rej, ok := protocol.DecodeConnectReject(protocol.NewReader(payload))
	if !ok || protocol.RejectReason(rej.Reason) != protocol.RejectReasonProtocolMismatch {
		t.Fatalf("reject %+v", rej)
	}
}

func TestChallengeNotLargerThanRequest(t *testing.T) {
	req := protocol.ConnectRequest{
		ProtocolVersion: protocol.Version,
		ConfigHash:      1,
		MapHash:         2,
		ClientNonce:     9,
		Nickname:        "p",
	}
	w := protocol.NewWriter(nil)
	req.Encode(w)
	reqBytes := protocol.EncodeHandshake(nil, protocol.MsgConnectRequest, w.Bytes())
	cw := protocol.NewWriter(nil)
	protocol.ConnectChallenge{Challenge: 1}.Encode(cw)
	chBytes := protocol.EncodeHandshake(nil, protocol.MsgConnectChallenge, cw.Bytes())
	if len(chBytes) > len(reqBytes) {
		t.Fatalf("PROTO-061 challenge %d > request %d", len(chBytes), len(reqBytes))
	}
}
