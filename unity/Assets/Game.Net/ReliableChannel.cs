using System;
using System.Collections.Generic;
using Game.Protocol;

namespace Game.Net
{
    // Sliding-window reliable ordered channel (NET-061). Mirrors server/internal/transport.
    public sealed class ReliableSender
    {
        const int Window = 512;
        readonly Slot[] _slots = new Slot[Window];
        ushort _nextSend;
        ushort _nextAck;
        int _count;

        struct Slot
        {
            public bool Used;
            public ushort Seq;
            public byte[] Payload;
        }

        public bool Enqueue(ReadOnlySpan<byte> payload)
        {
            if (_count >= Window)
            {
                return false;
            }
            int idx = _nextSend % Window;
            var cp = payload.ToArray();
            _slots[idx] = new Slot { Used = true, Seq = _nextSend, Payload = cp };
            _nextSend++;
            _count++;
            return true;
        }

        public void CollectPending(List<byte[]> dst)
        {
            dst.Clear();
            ushort seq = _nextAck;
            for (int i = 0; i < _count; i++)
            {
                int idx = seq % Window;
                var sl = _slots[idx];
                if (!sl.Used)
                {
                    break;
                }
                var framed = new byte[2 + sl.Payload.Length];
                framed[0] = (byte)sl.Seq;
                framed[1] = (byte)(sl.Seq >> 8);
                Buffer.BlockCopy(sl.Payload, 0, framed, 2, sl.Payload.Length);
                dst.Add(framed);
                seq++;
            }
        }

        public void OnAck(ushort ack, uint ackBits)
        {
            while (_count > 0 && (Envelope.SeqGreater(ack, _nextAck) || ack == _nextAck))
            {
                Clear(_nextAck);
                if (_nextAck == ack)
                {
                    _nextAck++;
                    break;
                }
                _nextAck++;
            }
            for (int i = 0; i < 32; i++)
            {
                if ((ackBits & (1u << i)) == 0)
                {
                    continue;
                }
                Clear((ushort)(ack - (i + 1)));
            }
        }

        public int InFlight => _count;

        void Clear(ushort seq)
        {
            int idx = seq % Window;
            if (_slots[idx].Used && _slots[idx].Seq == seq)
            {
                _slots[idx] = default;
                if (_count > 0)
                {
                    _count--;
                }
            }
        }
    }

    public sealed class ReliableReceiver
    {
        readonly Dictionary<ushort, byte[]> _hold = new Dictionary<ushort, byte[]>();
        readonly int _holdMax;
        ushort _next;

        public ReliableReceiver(int holdMax = 64)
        {
            _holdMax = holdMax;
        }

        public void Push(ReadOnlySpan<byte> payload, List<byte[]> delivered)
        {
            if (payload.Length < 2)
            {
                return;
            }
            ushort seq = (ushort)(payload[0] | (payload[1] << 8));
            var body = payload.Slice(2).ToArray();
            if (!Envelope.SeqGreater(seq, _next) && seq != _next)
            {
                return;
            }
            if (seq != _next)
            {
                if (_hold.Count >= _holdMax)
                {
                    return;
                }
                _hold[seq] = body;
                return;
            }
            delivered.Add(body);
            _next++;
            while (_hold.TryGetValue(_next, out var held))
            {
                _hold.Remove(_next);
                delivered.Add(held);
                _next++;
            }
        }
    }
}
