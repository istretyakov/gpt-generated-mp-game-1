using System;
using System.Collections.Generic;
using Game.Protocol;
using Game.Sim;
using Game.Sim.Data;

namespace Game.Net
{
    // C# authority host for loopback single-player and PlayMode tests (ARCH-010).
    public sealed class SimulationHost
    {
        public struct Bind
        {
            public ITransport Transport;
            public ushort Slot;
            public InputJitterBuffer Inputs;
            public SnapshotHistory History;
            public uint AckSnapshot;
            public uint LastAppliedInput;
            public int SkipSnapshots;
        }

        readonly ISimulation _sim;
        readonly Simulation _worldSim;
        readonly ITimeSource _time;
        readonly DiagnosticsState _diag;
        readonly double _dt;
        readonly int _snapEvery;
        readonly bool _replicate;
        readonly Bind[] _clients = new Bind[SimLimits.MaxPlayers];
        readonly bool[] _hasClient = new bool[SimLimits.MaxPlayers];
        readonly byte[] _skins = new byte[SimLimits.MaxPlayers];
        // Not readonly: SimInputSet is a struct; mutating a readonly field is discarded.
        SimInputSet _inputs = SimInputSet.Create();
        readonly Replicator _rep = new Replicator();
        readonly WireInput[] _wire = new WireInput[4];
        readonly byte[] _recvCopy = new byte[1200];
        readonly List<SimEvent> _evList = new List<SimEvent>(64);
        readonly SimEvent[] _evArr = new SimEvent[64];
        readonly BitWriter _evW = new BitWriter(512);
        readonly ChatHost _chat = new ChatHost(new ChatHostConfig());
        readonly List<(ushort from, ChatSend msg)> _pendingChat = new List<(ushort, ChatSend)>();
        readonly string[] _nicks = new string[SimLimits.MaxPlayers];
        WorldState _world;
        double _acc;
        double _last;
        int _pace;

        public SimulationHost(ISimulation sim, ITimeSource time, DiagnosticsState diag, int tickHz)
        {
            _sim = sim;
            _worldSim = null;
            _time = time;
            _diag = diag;
            _replicate = false;
            int hz = tickHz > 0 ? tickHz : 60;
            _dt = 1.0 / hz;
            _snapEvery = int.MaxValue;
            _last = time.Seconds;
            if (_diag != null)
            {
                _diag.Connection = ConnectionState.Connected;
                _diag.StatusText = "connected (loopback)";
            }
        }

        public SimulationHost(Simulation sim, ITimeSource time, DiagnosticsState diag, SimConfig cfg)
        {
            _sim = sim;
            _worldSim = sim;
            _time = time;
            _diag = diag;
            _replicate = true;
            int hz = cfg.TickHz > 0 ? cfg.TickHz : 60;
            int shz = cfg.SnapshotHz > 0 ? cfg.SnapshotHz : 30;
            _dt = 1.0 / hz;
            _snapEvery = Math.Max(1, hz / shz);
            _world = WorldState.Create();
            _last = time.Seconds;
            if (_diag != null)
            {
                _diag.Connection = ConnectionState.Connected;
                _diag.StatusText = "connected (loopback)";
            }
        }

        public ISimulation Core => _sim;
        public Simulation Sim => _worldSim;
        public int StarvedTicks { get; private set; }
        public int ExecutedTicks { get; private set; }
        public int LateInputs { get; private set; }
        public int FullSnapshots { get; private set; }
        public uint Tick => unchecked((uint)_sim.Tick);

        public void SetTick(uint tick)
        {
            if (_worldSim == null)
            {
                return;
            }
            _worldSim.SaveTo(ref _world);
            _world.Tick = unchecked((int)tick);
            _worldSim.RestoreFrom(in _world);
        }

        public void AttachClient(ITransport transport, ushort slot, SimVec3 spawn, uint seed, string nickname = "player", byte skin = 0)
        {
            if (_worldSim == null)
            {
                return;
            }
            _worldSim.SpawnPlayer(slot, spawn, seed);
            if (slot < _nicks.Length)
            {
                _nicks[slot] = nickname ?? "player";
            }
            _last = _time.Seconds;
            _acc = 0;
            _clients[slot] = new Bind
            {
                Transport = transport,
                Slot = slot,
                Inputs = new InputJitterBuffer(),
                History = new SnapshotHistory()
            };
            _hasClient[slot] = true;
            _skins[slot] = AppearanceCodec.IsValid(skin) ? skin : (byte)SkinId.Aang;
            for (ushort i = 0; i < _clients.Length; i++)
            {
                if (!_hasClient[i]) continue;
                transport.Send(1, AppearanceCodec.Encode(i, _skins[i]));
                if (i != slot) _clients[i].Transport.Send(1, AppearanceCodec.Encode(slot, _skins[slot]));
            }
            _chat.Join(slot, nickname);
            _chat.BroadcastPlayerList(slot);
            _chat.AnnounceJoin(slot);
        }

        public void SkipSnapshots(ushort slot, int n)
        {
            if (_hasClient[slot])
            {
                var b = _clients[slot];
                b.SkipSnapshots = n;
                _clients[slot] = b;
            }
        }

        public void Update()
        {
            var now = _time.Seconds;
            _acc += now - _last;
            _last = now;
            Pump();
        }

        public void StepForDuration(double seconds)
        {
            _acc += seconds;
            Pump();
        }

        public void TickOnce()
        {
            if (!_replicate)
            {
                _inputs.Clear();
                _sim.Step(in _inputs);
                ExecutedTicks++;
                if (_diag != null)
                {
                    _diag.ServerTick = unchecked((uint)_sim.Tick);
                    _diag.LocalTick = unchecked((uint)_sim.Tick);
                }
                return;
            }

            Drain();
            uint tick = unchecked((uint)_sim.Tick);
            _inputs.Clear();
            for (ushort s = 0; s < SimLimits.MaxPlayers; s++)
            {
                if (!_hasClient[s])
                {
                    continue;
                }
                var b = _clients[s];
                bool has = b.Inputs.TryTake(tick, out var cmd, out _, out var coast);
                if (coast || !has)
                {
                    if (coast && !b.Inputs.HasLast)
                    {
                        StarvedTicks++;
                    }
                    continue;
                }
                cmd = new InputCommand(unchecked((int)tick), cmd.MoveX, cmd.MoveY, cmd.YawQ, cmd.PitchQ, cmd.Buttons, cmd.WeaponSlot);
                _inputs.Add(s, cmd);
                b.LastAppliedInput = tick;
                _clients[s] = b;
            }
            _sim.Step(in _inputs);
            ExecutedTicks++;
            _worldSim.SaveTo(ref _world);
            WriteHistoryQuantized();
            _worldSim.HitboxHist.Store(in _world);
            ProcessChat();
            SendSimEvents();
            if ((int)(_sim.Tick % _snapEvery) == 0)
            {
                SendSnapshots();
            }
            FlushChat();
            if (_diag != null)
            {
                _diag.ServerTick = unchecked((uint)_sim.Tick);
            }
        }

        void Pump()
        {
            int n = 0;
            while (_acc >= _dt && n < 8)
            {
                TickOnce();
                _acc -= _dt;
                n++;
            }
            if (_acc >= _dt)
            {
                _acc %= _dt;
            }
        }

        void Drain()
        {
            for (ushort s = 0; s < SimLimits.MaxPlayers; s++)
            {
                if (!_hasClient[s])
                {
                    continue;
                }
                var b = _clients[s];
                while (b.Transport.TryReceive(out var ch, out var payload))
                {
                    if (ch != 0)
                    {
                        if (payload.Length > 0 && payload[0] == MessageId.ChatSend)
                        {
                            int nChat = Math.Min(payload.Length, _recvCopy.Length);
                            payload.Slice(0, nChat).CopyTo(_recvCopy);
                            var cr = new BitReader(_recvCopy, nChat);
                            cr.TryReadBits(8, out _);
                            if (ChatSend.TryDecode(ref cr, out var cs))
                            {
                                _pendingChat.Add((s, cs));
                            }
                        }
                        continue;
                    }
                    int n = Math.Min(payload.Length, _recvCopy.Length);
                    payload.Slice(0, n).CopyTo(_recvCopy);
                    var r = new BitReader(_recvCopy, n);
                    if (!InputPayload.TryReadMessage(ref r, out var header, _wire, out var count))
                    {
                        b.Inputs.InvalidCount++;
                        continue;
                    }
                    b.AckSnapshot = header.AckSnapshotTick;
                    if (_worldSim != null)
                    {
                        byte dly = header.InterpDelayTicks;
                        if (dly > 20)
                        {
                            dly = 20;
                        }
                        _worldSim.InterpDelay[s] = dly;
                        float rttMs = b.Transport.Stats.RttMs;
                        if (rttMs < 0f)
                        {
                            rttMs = 0f;
                        }
                        int hz = _worldSim.Config.TickHz > 0 ? _worldSim.Config.TickHz : 60;
                        _worldSim.RttTicks[s] = (ushort)(rttMs * hz / 1000f);
                    }
                    uint st = unchecked((uint)_sim.Tick);
                    for (int i = 0; i < count; i++)
                    {
                        uint t = header.FirstTick + (uint)i;
                        var w = _wire[i];
                        var cmd = new InputCommand(unchecked((int)t), w.MoveX, w.MoveY, w.YawQ, w.PitchQ, (ButtonFlags)w.Buttons, w.WeaponSlot);
                        b.Inputs.Push(cmd, st);
                    }
                }
                LateInputs = b.Inputs.LateCount;
                _clients[s] = b;
            }
        }

        void SendSnapshots()
        {
            int started = _pace;
            for (int k = 0; k < SimLimits.MaxPlayers; k++)
            {
                ushort s = (ushort)((started + k) % SimLimits.MaxPlayers);
                if (!_hasClient[s])
                {
                    continue;
                }
                var b = _clients[s];
                if (b.SkipSnapshots > 0)
                {
                    b.SkipSnapshots--;
                    _clients[s] = b;
                    continue;
                }
                sbyte health = (sbyte)b.Inputs.FutureDepth(unchecked((uint)_sim.Tick));
                bool forceFull = b.AckSnapshot == 0 || !b.History.Contains(b.AckSnapshot);
                if (forceFull)
                {
                    FullSnapshots++;
                }
                var payload = _rep.Encode(in _world, s, b.LastAppliedInput, health, b.AckSnapshot, b.History, forceFull);
                b.Transport.Send(0, payload);
                _clients[s] = b;
            }
            _pace++;
        }

        void WriteHistoryQuantized()
        {
            for (int a = 0; a < _world.ActivePlayerCount; a++)
            {
                ushort slot = _world.ActivePlayerSlots[a];
                var p = _world.Players[slot];
                p.Position = new SimVec3(Quantize.SnapPosX(p.Position.X), Quantize.SnapPosY(p.Position.Y), Quantize.SnapPosZ(p.Position.Z));
                _world.Players[slot] = p;
            }
        }

        void SendSimEvents()
        {
            _worldSim.DrainEvents(_evList);
            int n = _evList.Count;
            if (n <= 0)
            {
                return;
            }
            if (n > _evArr.Length)
            {
                n = _evArr.Length;
            }
            for (int i = 0; i < n; i++)
            {
                _evArr[i] = _evList[i];
            }
            for (ushort s = 0; s < SimLimits.MaxPlayers; s++)
            {
                if (!_hasClient[s])
                {
                    continue;
                }
                var b = _clients[s];
                _evW.Reset();
                EventsPayload.Write(_evW, _evArr, n, false);
                b.Transport.Send(0, _evW.WrittenSpan());
                _evW.Reset();
                EventsPayload.Write(_evW, _evArr, n, true);
                b.Transport.Send(1, _evW.WrittenSpan());
            }
        }

        void ProcessChat()
        {
            uint tick = unchecked((uint)_sim.Tick);
            for (ushort s = 0; s < SimLimits.MaxPlayers; s++)
            {
                if (!_hasClient[s])
                {
                    continue;
                }
                var p = _world.Players[s];
                _chat.SetPos(s, p.Position.X, p.Position.Y, p.Position.Z, p.Occupied);
            }
            for (int i = 0; i < _pendingChat.Count; i++)
            {
                _chat.HandleSend(_pendingChat[i].from, _pendingChat[i].msg, tick);
            }
            _pendingChat.Clear();
        }

        void FlushChat()
        {
            int budget = _chat.Config.BytesPerTick;
            for (ushort s = 0; s < SimLimits.MaxPlayers; s++)
            {
                if (!_hasClient[s])
                {
                    continue;
                }
                var msgs = _chat.Flush(s, budget);
                var b = _clients[s];
                for (int i = 0; i < msgs.Count; i++)
                {
                    b.Transport.Send(1, msgs[i]);
                }
            }
        }
    }
}
