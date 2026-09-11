using System;

namespace Game.Net
{
    public sealed class LoopbackTransport : ITransport
    {
        const int Pool = 256;
        const int Cap = 1200;
        readonly byte[][] _pool = new byte[Pool][];
        readonly int[] _len = new int[Pool];
        readonly int[] _ch = new int[Pool];
        int _r;
        int _w;
        int _q;
        LoopbackTransport _peer;
        TransportStats _stats;
        ConnectionState _state = ConnectionState.Connected;

        public LoopbackTransport()
        {
            for (int i = 0; i < Pool; i++)
            {
                _pool[i] = new byte[Cap];
            }
        }

        public static void CreatePair(out LoopbackTransport a, out LoopbackTransport b)
        {
            a = new LoopbackTransport();
            b = new LoopbackTransport();
            a._peer = b;
            b._peer = a;
        }

        public TransportStats Stats => _stats;
        public ConnectionState State => _state;

        public void SetState(ConnectionState state)
        {
            _state = state;
        }

        public void Send(int channel, ReadOnlySpan<byte> payload)
        {
            if (_peer == null)
            {
                return;
            }
            int n = payload.Length;
            if (n > Cap)
            {
                n = Cap;
            }
            int i = _peer._w;
            payload.Slice(0, n).CopyTo(_peer._pool[i]);
            _peer._len[i] = n;
            _peer._ch[i] = channel;
            _peer._w = (i + 1) % Pool;
            _peer._q++;
            _stats.PacketsOut++;
            _peer._stats.PacketsIn++;
        }

        public bool TryReceive(out int channel, out ReadOnlySpan<byte> payload)
        {
            if (_q <= 0)
            {
                channel = 0;
                payload = default;
                return false;
            }
            int i = _r;
            channel = _ch[i];
            payload = _pool[i].AsSpan(0, _len[i]);
            _r = (i + 1) % Pool;
            _q--;
            return true;
        }

        public void Close()
        {
            _q = 0;
            _state = ConnectionState.Disconnected;
            _peer = null;
        }
    }
}
