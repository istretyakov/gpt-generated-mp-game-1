using System;
using Game.Protocol;

namespace Game.Net
{
    public sealed class NetworkClock
    {
        readonly double _dt;
        readonly ClientNetConfig _cfg;
        readonly float[] _rttWin = new float[64];
        readonly double[] _rttAt = new double[64];
        readonly float[] _arrivals = new float[128];
        int _rttN;
        int _arrN;
        double _lastArrival = -1;
        double _last;
        double _acc;
        double _lastInterpShrink;
        int _lossRun;
        int _lossPeak;
        double _renderTime;
        double _renderAt;
        double _snapshotTime;
        double _snapshotAt;
        bool _hasRenderSnapshot;

        public NetworkClock(int tickHz)
            : this(new ClientNetConfig(tickHz, 8, 4, true, true, false))
        {
        }

        public NetworkClock(ClientNetConfig cfg)
        {
            _cfg = cfg;
            int hz = cfg.TickHz > 0 ? cfg.TickHz : 60;
            _dt = 1.0 / hz;
            TickHz = hz;
            TickScale = 1f;
            InterpDelayTicks = cfg.InterpolationDelayTicks;
        }

        public int TickHz { get; }
        public uint LocalTick;
        public uint LastServerTick;
        public float TickScale { get; private set; }
        public int InterpDelayTicks { get; private set; }
        public float MinRttS { get; private set; }
        public float EwmaRttS { get; private set; }
        public bool HasRtt { get; private set; }
        public sbyte LastBufferHealth { get; private set; }
        public uint RenderTick { get; private set; }
        public float RenderFraction { get; private set; }

        public void Init(uint serverTick, double now)
        {
            LastServerTick = serverTick;
            LocalTick = serverTick + _cfg.InitialLeadTicks;
            _last = now;
            _acc = 0;
            TickScale = 1f;
            _renderTime = serverTick - (double)InterpDelayTicks;
            _renderAt = now;
            _hasRenderSnapshot = false;
            SetRenderParts();
        }

        public void SampleRtt(float rttS, double now)
        {
            if (rttS <= 0f)
            {
                return;
            }
            int i = _rttN % _rttWin.Length;
            _rttWin[i] = rttS;
            _rttAt[i] = now;
            _rttN++;
            float min = rttS;
            int cap = Math.Min(_rttN, _rttWin.Length);
            for (int k = 0; k < cap; k++)
            {
                if (now - _rttAt[k] <= 1.0 && _rttWin[k] < min)
                {
                    min = _rttWin[k];
                }
            }
            MinRttS = min;
            if (!HasRtt)
            {
                EwmaRttS = min;
                HasRtt = true;
            }
            else
            {
                EwmaRttS = EwmaRttS * 0.9f + min * 0.1f;
            }
        }

        public void OnSnapshot(uint serverTick, sbyte bufferHealth, double now, bool lost)
        {
            if (!_hasRenderSnapshot)
            {
                _snapshotTime = serverTick;
                _renderTime = _snapshotTime - InterpDelayTicks;
                _renderAt = now;
                _hasRenderSnapshot = true;
            }
            else
            {
                _snapshotTime += TickMath.SignedDelta(serverTick, LastServerTick);
            }
            _snapshotAt = now;
            LastServerTick = serverTick;
            LastBufferHealth = bufferHealth;
            if (_lastArrival >= 0)
            {
                float interval = (float)(now - _lastArrival);
                _arrivals[_arrN % _arrivals.Length] = interval;
                _arrN++;
            }
            _lastArrival = now;
            if (lost)
            {
                _lossRun++;
                if (_lossRun > _lossPeak)
                {
                    _lossPeak = _lossRun;
                }
            }
            else
            {
                _lossRun = 0;
            }
            UpdateInterp(now);
            UpdateDilation(bufferHealth);
        }

        // Presentation advances independently of packet arrivals and prediction time dilation.
        public void AdvanceRender(double now)
        {
            double elapsed = Math.Max(0, now - _renderAt);
            _renderAt = now;
            if (_hasRenderSnapshot)
            {
                double target = _snapshotTime + Math.Max(0, now - _snapshotAt) / _dt - InterpDelayTicks;
                double errorSeconds = (target - (_renderTime + elapsed / _dt)) * _dt;
                double correction = Math.Max(-_cfg.RenderClockMaxRateCorrection,
                    Math.Min(_cfg.RenderClockMaxRateCorrection, errorSeconds / _cfg.RenderClockCorrectionSeconds));
                double next = _renderTime + elapsed / _dt * (1 + correction);
                double limit = _snapshotTime + Math.Min(_cfg.MaxExtrapolationSeconds, 3.0 / _cfg.SnapshotHz) / _dt;
                _renderTime = Math.Max(_renderTime, Math.Min(next, limit));
            }
            SetRenderParts();
        }

        void SetRenderParts()
        {
            double whole = Math.Floor(_renderTime);
            RenderTick = unchecked((uint)(long)whole);
            RenderFraction = (float)(_renderTime - whole);
        }

        public int ConsumeTicks(double now, int maxTicks)
        {
            _acc += (now - _last) * TickScale;
            _last = now;
            int n = 0;
            while (_acc >= _dt && n < maxTicks)
            {
                _acc -= _dt;
                n++;
            }
            if (n == maxTicks && _acc >= _dt)
            {
                _acc = 0;
            }
            return n;
        }

        public uint ServerTickEstimate
        {
            get
            {
                float rtt = HasRtt ? MinRttS : 0f;
                int add = (int)Math.Ceiling((rtt * 0.5f + InterpDelayTicks * (float)_dt) / _dt);
                return unchecked((uint)(LastServerTick + add));
            }
        }

        void UpdateDilation(sbyte health)
        {
            if (!_cfg.TimeDilation)
            {
                TickScale = 1f;
                return;
            }
            int desiredLead = 2;
            int est = TickMath.SignedDelta(LocalTick, LastServerTick);
            if (est > 15 || est < -15)
            {
                LocalTick = LastServerTick + (uint)desiredLead;
                TickScale = 1f;
                return;
            }
            float scale = 1f;
            if (health < 1)
            {
                scale = est < -8 ? 1.05f : 1.02f;
            }
            else if (health > 3)
            {
                scale = 0.98f;
            }
            else if (health < 2)
            {
                scale = 1.02f;
            }
            else if (health > 2)
            {
                scale = 0.99f;
            }
            TickScale = scale;
        }

        void UpdateInterp(double now)
        {
            if (!_cfg.AdaptiveInterpolation)
            {
                InterpDelayTicks = _cfg.InterpolationDelayTicks;
                return;
            }
            float snapDt = 2f * (float)_dt;
            float p95 = P95();
            float lossMargin = snapDt * _lossPeak;
            float delayS = 1.5f * snapDt + p95 + lossMargin;
            if (delayS < 0.05f)
            {
                delayS = 0.05f;
            }
            if (delayS > 0.25f)
            {
                delayS = 0.25f;
            }
            int ticks = Math.Max(1, (int)Math.Ceiling(delayS / _dt));
            if (ticks > InterpDelayTicks)
            {
                InterpDelayTicks = ticks;
                return;
            }
            if (ticks < InterpDelayTicks && now - _lastInterpShrink >= 2.0)
            {
                int step = Math.Max(1, (int)Math.Floor(0.01 / _dt));
                InterpDelayTicks = Math.Max(ticks, InterpDelayTicks - step);
                _lastInterpShrink = now;
            }
        }

        float P95()
        {
            int n = Math.Min(_arrN, _arrivals.Length);
            if (n < 4)
            {
                return 0.02f;
            }
            float m = 0;
            for (int i = 0; i < n; i++)
            {
                if (_arrivals[i] > m)
                {
                    m = _arrivals[i];
                }
            }
            return m * 0.95f;
        }
    }
}
