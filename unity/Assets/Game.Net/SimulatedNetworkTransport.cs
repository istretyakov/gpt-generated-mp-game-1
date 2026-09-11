using System;
using System.Collections.Generic;

namespace Game.Net
{
    public struct NetworkEmulationParams
    {
        public float DelayMs;
        public float JitterMs;
        public float Loss;
        public float Duplicate;
        public float Reorder;
        public int BurstLossMax;
        public float SpikeEveryS;
        public float SpikeDelayMs;
    }

    public sealed class SimulatedNetworkTransport : ITransport
    {
        readonly ITransport _inner;
        readonly ITimeSource _time;
        readonly List<Scheduled> _outQ = new List<Scheduled>();
        readonly List<Scheduled> _inQ = new List<Scheduled>();
        readonly Random _rng;
        NetworkEmulationParams _p;
        int _burstLeft;

        struct Scheduled
        {
            public double At;
            public int Channel;
            public byte[] Data;
        }

        public SimulatedNetworkTransport(ITransport inner, ITimeSource time, NetworkEmulationParams p, int seed = 1)
        {
            _inner = inner;
            _time = time;
            _p = p;
            _rng = new Random(seed);
        }

        public NetworkEmulationParams Params
        {
            get => _p;
            set => _p = value;
        }

        public TransportStats Stats
        {
            get
            {
                var s = _inner.Stats;
                s.Loss = _p.Loss;
                s.JitterMs = _p.JitterMs;
                s.RttMs = _p.DelayMs * 2f;
                return s;
            }
        }

        public ConnectionState State => _inner.State;

        public void Send(int channel, ReadOnlySpan<byte> payload)
        {
            if (ShouldDrop())
            {
                return;
            }
            Enqueue(_outQ, channel, payload);
            if (_rng.NextDouble() < _p.Duplicate)
            {
                Enqueue(_outQ, channel, payload);
            }
        }

        bool ShouldDrop()
        {
            if (_burstLeft > 0)
            {
                _burstLeft--;
                return true;
            }
            if (_rng.NextDouble() < _p.Loss)
            {
                if (_p.BurstLossMax > 1)
                {
                    _burstLeft = _rng.Next(0, _p.BurstLossMax);
                }
                return true;
            }
            return false;
        }

        float CurrentDelayMs()
        {
            float d = _p.DelayMs;
            if (_p.SpikeEveryS > 0f && _p.SpikeDelayMs > 0f)
            {
                double phase = _time.Seconds % _p.SpikeEveryS;
                if (phase < 0.25)
                {
                    d = _p.SpikeDelayMs;
                }
            }
            return d;
        }

        void Enqueue(List<Scheduled> q, int channel, ReadOnlySpan<byte> payload)
        {
            double d = CurrentDelayMs() / 1000.0;
            if (_p.JitterMs > 0)
            {
                d += (_rng.NextDouble() * 2.0 - 1.0) * (_p.JitterMs / 1000.0);
                if (d < 0)
                {
                    d = 0;
                }
            }
            if (_rng.NextDouble() < _p.Reorder)
            {
                d += CurrentDelayMs() / 2000.0;
            }
            q.Add(new Scheduled
            {
                At = _time.Seconds + d,
                Channel = channel,
                Data = payload.ToArray()
            });
            FlushList(q);
        }

        void FlushList(List<Scheduled> q)
        {
            if (q != _outQ)
            {
                return;
            }
            FlushOut();
        }

        public bool TryReceive(out int channel, out ReadOnlySpan<byte> payload)
        {
            FlushOut();
            while (_inner.TryReceive(out var ch, out var p))
            {
                Enqueue(_inQ, ch, p);
            }
            double now = _time.Seconds;
            for (int i = 0; i < _inQ.Count; i++)
            {
                if (_inQ[i].At <= now)
                {
                    channel = _inQ[i].Channel;
                    payload = _inQ[i].Data;
                    _inQ.RemoveAt(i);
                    return true;
                }
            }
            channel = 0;
            payload = default;
            return false;
        }

        public void Close()
        {
            _outQ.Clear();
            _inQ.Clear();
            _inner.Close();
        }

        void FlushOut()
        {
            double now = _time.Seconds;
            for (int i = 0; i < _outQ.Count;)
            {
                if (_outQ[i].At <= now)
                {
                    _inner.Send(_outQ[i].Channel, _outQ[i].Data);
                    _outQ.RemoveAt(i);
                }
                else
                {
                    i++;
                }
            }
        }
    }
}
