using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace Game.Net
{
    public sealed class UdpTransport : ITransport
    {
        readonly ConcurrentQueue<byte[]> _recv = new ConcurrentQueue<byte[]>();
        UdpClient _udp;
        Thread _thread;
        volatile bool _run;
        IPEndPoint _remote;
        ConnectionState _state = ConnectionState.Disconnected;
        TransportStats _stats;
        int _bytesIn;
        int _bytesOut;
        int _packetsIn;
        int _packetsOut;

        public TransportStats Stats
        {
            get
            {
                var s = _stats;
                s.BytesIn = _bytesIn;
                s.BytesOut = _bytesOut;
                s.PacketsIn = _packetsIn;
                s.PacketsOut = _packetsOut;
                return s;
            }
        }

        public ConnectionState State => _state;

        public void SetState(ConnectionState state)
        {
            _state = state;
        }

        public void SetRtt(float ms)
        {
            _stats.RttMs = ms;
        }

        public void Connect(string host, int port)
        {
            Close();
            _remote = new IPEndPoint(IPAddress.Parse(host), port);
            _udp = new UdpClient(0);
            var sock = _udp.Client;
            sock.ReceiveBufferSize = 512 * 1024;
            sock.SendBufferSize = 512 * 1024;
            try
            {
                sock.DontFragment = true;
            }
            catch (SocketException)
            {
            }
            _run = true;
            _state = ConnectionState.Connecting;
            _thread = new Thread(RecvLoop) { IsBackground = true, Name = "udp-recv" };
            _thread.Start();
        }

        public void SendRaw(ReadOnlySpan<byte> datagram)
        {
            if (_udp == null || _remote == null)
            {
                return;
            }
            var data = datagram.ToArray();
            _udp.Send(data, data.Length, _remote);
            Interlocked.Add(ref _bytesOut, data.Length);
            Interlocked.Increment(ref _packetsOut);
        }

        public void Send(int channel, ReadOnlySpan<byte> payload)
        {
            _ = channel;
            SendRaw(payload);
        }

        public bool TryReceive(out int channel, out ReadOnlySpan<byte> payload)
        {
            if (_recv.TryDequeue(out var data))
            {
                channel = 0;
                payload = data;
                return true;
            }
            channel = 0;
            payload = default;
            return false;
        }

        public void Close()
        {
            _run = false;
            try
            {
                _udp?.Close();
            }
            catch (SocketException)
            {
            }
            _udp = null;
            _state = ConnectionState.Disconnected;
            while (_recv.TryDequeue(out _))
            {
            }
        }

        void RecvLoop()
        {
            var any = new IPEndPoint(IPAddress.Any, 0);
            while (_run)
            {
                try
                {
                    var data = _udp.Receive(ref any);
                    Interlocked.Add(ref _bytesIn, data.Length);
                    Interlocked.Increment(ref _packetsIn);
                    _recv.Enqueue(data);
                }
                catch (SocketException)
                {
                    if (!_run)
                    {
                        return;
                    }
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
            }
        }
    }
}
