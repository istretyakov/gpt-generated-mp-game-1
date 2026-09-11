using System;
using System.Collections.Generic;
using Game.Protocol;

namespace Game.Net
{
    public sealed class FramedTransport : ITransport
    {
        readonly ITransport _inner;
        readonly ulong _sessionId;
        readonly byte[] _key;
        readonly ReliableSender _relSend = new ReliableSender();
        readonly ReliableReceiver _relRecv = new ReliableReceiver();
        readonly List<byte[]> _relPending = new List<byte[]>();
        readonly List<byte[]> _relDelivered = new List<byte[]>();
        readonly Queue<byte[]> _relOut = new Queue<byte[]>();
        ushort _outSeq;
        ushort _lastIn;
        bool _hasIn;
        ConnectionState _state = ConnectionState.Connected;
        byte[] _unrel;

        public FramedTransport(ITransport inner, ulong sessionId, byte[] key)
        {
            _inner = inner;
            _sessionId = sessionId;
            _key = key;
        }

        public TransportStats Stats => _inner.Stats;

        public ConnectionState State => _state;

        public void Send(int channel, ReadOnlySpan<byte> payload)
        {
            if (channel == Envelope.ChannelReliable)
            {
                _relSend.Enqueue(payload);
                FlushReliable();
                return;
            }
            var pkt = Envelope.EncodePacket(_sessionId, _outSeq, _lastIn, 0, channel, payload, _key);
            _outSeq++;
            _inner.Send(channel, pkt);
            FlushReliable();
        }

        void FlushReliable()
        {
            _relSend.CollectPending(_relPending);
            for (int i = 0; i < _relPending.Count; i++)
            {
                var pkt = Envelope.EncodePacket(_sessionId, _outSeq, _lastIn, 0, Envelope.ChannelReliable, _relPending[i], _key);
                _outSeq++;
                _inner.Send(Envelope.ChannelReliable, pkt);
            }
        }

        public bool TryReceive(out int channel, out ReadOnlySpan<byte> payload)
        {
            if (_relOut.Count > 0)
            {
                channel = Envelope.ChannelReliable;
                payload = _relOut.Dequeue();
                return true;
            }
            while (_inner.TryReceive(out _, out var dgram))
            {
                if (Envelope.IsHandshake(dgram))
                {
                    continue;
                }
                if (!Envelope.TryDecodePacket(dgram, _key, out var sid, out var seq, out var ack, out var ackBits, out var ch, out var body))
                {
                    continue;
                }
                if (sid != _sessionId)
                {
                    continue;
                }
                _relSend.OnAck(ack, ackBits);
                if (_hasIn && !Envelope.SeqGreater(seq, _lastIn) && seq != _lastIn && ch == Envelope.ChannelUnreliable)
                {
                    continue;
                }
                if (!_hasIn || Envelope.SeqGreater(seq, _lastIn) || seq == _lastIn)
                {
                    _lastIn = seq;
                    _hasIn = true;
                }
                if (ch == Envelope.ChannelReliable)
                {
                    _relDelivered.Clear();
                    _relRecv.Push(body, _relDelivered);
                    for (int i = 0; i < _relDelivered.Count; i++)
                    {
                        _relOut.Enqueue(_relDelivered[i]);
                    }
                    if (_relOut.Count > 0)
                    {
                        channel = Envelope.ChannelReliable;
                        payload = _relOut.Dequeue();
                        return true;
                    }
                    continue;
                }
                channel = ch;
                _unrel = body;
                payload = _unrel;
                return true;
            }
            channel = 0;
            payload = default;
            return false;
        }

        public void Close()
        {
            _state = ConnectionState.Disconnected;
            _inner.Close();
        }
    }
}
