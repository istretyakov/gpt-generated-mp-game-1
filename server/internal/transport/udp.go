package transport

import (
	"net"
	"sync"
	"sync/atomic"
)

const maxDatagram = 1400

type Incoming struct {
	Addr *net.UDPAddr
	Data []byte
}

type UDP struct {
	conn    *net.UDPConn
	inbox   chan Incoming
	pool    sync.Pool
	Dropped atomic.Uint64
}

func Listen(addr string, inboxSize int) (*UDP, error) {
	ua, err := net.ResolveUDPAddr("udp", addr)
	if err != nil {
		return nil, err
	}
	c, err := net.ListenUDP("udp", ua)
	if err != nil {
		return nil, err
	}
	_ = c.SetReadBuffer(512 * 1024)
	_ = c.SetWriteBuffer(512 * 1024)
	u := &UDP{
		conn:  c,
		inbox: make(chan Incoming, inboxSize),
		pool: sync.Pool{New: func() any {
			b := make([]byte, maxDatagram)
			return b
		}},
	}
	go u.readLoop()
	return u, nil
}

func (u *UDP) LocalAddr() net.Addr {
	return u.conn.LocalAddr()
}

func (u *UDP) Inbox() <-chan Incoming {
	return u.inbox
}

func (u *UDP) Send(addr *net.UDPAddr, data []byte) error {
	_, err := u.conn.WriteToUDP(data, addr)
	return err
}

func (u *UDP) Close() error {
	return u.conn.Close()
}

func (u *UDP) readLoop() {
	for {
		buf := u.pool.Get().([]byte)
		n, addr, err := u.conn.ReadFromUDP(buf)
		if err != nil {
			u.pool.Put(buf)
			return
		}
		cp := make([]byte, n)
		copy(cp, buf[:n])
		u.pool.Put(buf)
		select {
		case u.inbox <- Incoming{Addr: addr, Data: cp}:
		default:
			u.Dropped.Add(1)
		}
	}
}
