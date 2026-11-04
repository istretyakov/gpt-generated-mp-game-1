using System;
using System.Collections.Generic;
using Game.Protocol;
using Game.Sim;
using Game.Sim.Data;

namespace Game.Net
{
    public sealed class ClientSession
    {
        readonly ITransport _transport;
        readonly ITimeSource _time;
        readonly DiagnosticsState _diag;
        readonly NetworkClock _clock;
        readonly PredictedSimulation _pred;
        readonly SnapshotReceiver _recv = new SnapshotReceiver();
        readonly EntityInterpolator _interp = new EntityInterpolator();
        readonly SnapshotMessage _snap = new SnapshotMessage();
        readonly BitWriter _send = new BitWriter(256);
        readonly byte[] _recvCopy = new byte[1200];
        readonly WireInput[] _wire = new WireInput[4];
        readonly InputCommand[] _recent = new InputCommand[4];
        int _recentN;
        readonly double[] _sendAt = new double[128];
        readonly uint[] _sendTick = new uint[128];
        double _corrWindowStart;
        int _corrCount;
        float _corrSum;
        uint _lastSnapTick;
        bool _hasSnapTick;
        readonly byte[] _skins = new byte[SimLimits.MaxPlayers];

        public byte SkinForSlot(int slot) => slot >= 0 && slot < _skins.Length ? _skins[slot] : (byte)SkinId.Aang;

        public ClientSession(ITransport transport, ITimeSource time, Simulation sim, ushort localSlot,
            DiagnosticsState diag, SimConfig cfg, ClientNetConfig net)
        {
            _transport = transport;
            _time = time;
            _diag = diag;
            _pred = new PredictedSimulation(sim, localSlot);
            _pred.Passthrough = net.PredictionPassthrough;
            _clock = new NetworkClock(net);
            Views = new NetViewFrame();
            Chat = new ChatClient(transport, time);
            Chat.SetLocalId(localSlot);
            _ = cfg;
        }

        void PushFx(in SimEvent e, bool instant)
        {
            if (FxCount >= FxEvents.Length)
            {
                return;
            }
            FxEvents[FxCount] = e;
            FxInstant[FxCount] = instant;
            FxCount++;
        }

        public void ClearFx()
        {
            FxCount = 0;
        }

        public NetViewFrame Views { get; }
        public PredictedSimulation Predicted => _pred;
        public NetworkClock Clock => _clock;
        public SnapshotReceiver Receiver => _recv;
        public EntityInterpolator Interpolator => _interp;
        public Func<uint, InputCommand> BuildInput;
        public ChatClient Chat;
        public bool FreezeAck;
        public uint FrozenAckTick;
        public int HardCorrections => _pred.HardCorrections;
        public int SoftCorrections => _pred.SoftCorrections;
        public bool LastSnapshotFull => _recv.LastWasFull;

        public void Start(uint serverTick, SimVec3 spawn, uint seed)
        {
            _clock.Init(serverTick, _time.Seconds);
            _pred.Spawn(spawn, seed);
            _pred.AlignTick(serverTick);
            _diag.Connection = ConnectionState.Connected;
            _diag.StatusText = "connected";
        }

        public void Update()
        {
            DrainIncoming();
            SimulateLocalTicks();
            FinishFrame();
        }

        // Loopback host: send/predict, then authority ticks, then apply snapshots this frame.
        public void UpdateWithLocalAuthority(Action authorityPump)
        {
            SimulateLocalTicks();
            authorityPump?.Invoke();
            DrainIncoming();
            FinishFrame();
        }

        void SimulateLocalTicks()
        {
            int ticks = _clock.ConsumeTicks(_time.Seconds, 8);
            for (int i = 0; i < ticks; i++)
            {
                uint t = _clock.LocalTick;
                InputCommand cmd = BuildInput != null
                    ? BuildInput(t)
                    : new InputCommand(unchecked((int)t), 0, 0, 0, 0, ButtonFlags.None);
                cmd = new InputCommand(unchecked((int)t), cmd.MoveX, cmd.MoveY, cmd.YawQ, cmd.PitchQ, cmd.Buttons, cmd.WeaponSlot);
                PushRecent(cmd);
                SendInputs();
                InputCommand pred = cmd;
                if (!_pred.Passthrough)
                {
                    pred = new InputCommand(unchecked((int)t), cmd.MoveX, cmd.MoveY, cmd.YawQ, cmd.PitchQ,
                        cmd.Buttons & ~(ButtonFlags.Interact | ButtonFlags.SwitchSeat), cmd.WeaponSlot);
                }
                _pred.Step(pred);
                _pred.DrainPredicted(_predEv);
                for (int k = 0; k < _predEv.Count; k++)
                {
                    var pe = _predEv[k];
                    if (pe.Replayed)
                    {
                        continue;
                    }
                    if (pe.Kind == SimEventKind.Shot)
                    {
                        PushFx(in pe, true);
                    }
                }
                _clock.LocalTick++;
            }
        }

        void FinishFrame()
        {
            float dt = 1f / 60f;
            float err = Math.Abs(_pred.RenderOffX) + Math.Abs(_pred.RenderOffY) + Math.Abs(_pred.RenderOffZ);
            float tau = 0.1f;
            if (err > 1f)
            {
                tau = 0.05f;
            }
            _pred.DecayOffset(dt, tau);
            if (HitMarkerUntil > 0f)
            {
                HitMarkerUntil -= dt;
                if (HitMarkerUntil < 0f)
                {
                    HitMarkerUntil = 0f;
                }
            }
            if (_diag != null)
            {
                _diag.HitMarker = HitMarkerUntil > 0f;
                _diag.Ammo = LocalPlayer.Ammo0;
                if (LocalPlayer.WeaponId == 1) _diag.Ammo = LocalPlayer.Ammo1;
                if (LocalPlayer.WeaponId == 2) _diag.Ammo = LocalPlayer.Ammo2;
                if (LocalPlayer.WeaponId == 3) _diag.Ammo = LocalPlayer.Ammo3;
                _diag.WeaponId = LocalPlayer.WeaponId;
            }
            BuildViews();
            UpdateDiag();
        }

        public PlayerState LocalPlayer => _pred.CurrentPlayer;

        readonly SimEvent[] _evScratch = new SimEvent[32];
        readonly List<SimEvent> _predEv = new List<SimEvent>(32);
        public readonly SimEvent[] FxEvents = new SimEvent[64];
        public readonly bool[] FxInstant = new bool[64];
        public int FxCount;
        public float HitMarkerUntil;
        public int ConfirmedHits;

        void DrainIncoming()
        {
            while (_transport.TryReceive(out var ch, out var payload))
            {
                if (payload.Length <= 0)
                {
                    continue;
                }
                int n = Math.Min(payload.Length, _recvCopy.Length);
                payload.Slice(0, n).CopyTo(_recvCopy);
                var r = new BitReader(_recvCopy, n);
                if (!r.TryReadBits(8, out var mid))
                {
                    continue;
                }
                r = new BitReader(_recvCopy, n);
                if (ch == 1 && mid == MessageId.PlayerLeft)
                {
                    r.TryReadBits(8, out _);
                    if (PlayerLeft.TryDecode(ref r, out var left) && left.ClientId < _skins.Length)
                        _skins[left.ClientId] = (byte)SkinId.Aang;
                    r = new BitReader(_recvCopy, n);
                }
                if (ch == 1 && mid == MessageId.PlayerAppearance)
                {
                    r.TryReadBits(8, out _);
                    if (PlayerAppearance.TryDecode(ref r, out var appearance) &&
                        appearance.ClientId < _skins.Length && AppearanceCodec.IsValid(appearance.Skin))
                    {
                        _skins[appearance.ClientId] = appearance.Skin;
                    }
                    continue;
                }
                if (mid == MessageId.GameEvents)
                {
                    if (EventsPayload.TryRead(ref r, _evScratch, out var ec))
                    {
                        for (int i = 0; i < ec; i++)
                        {
                            var ev = _evScratch[i];
                            if (ev.Kind == SimEventKind.HitConfirm && ev.Slot == _pred.Slot)
                            {
                                ConfirmedHits++;
                                HitMarkerUntil = 0.25f;
                            }
                            if (ev.Kind == SimEventKind.Shot && ev.Slot == _pred.Slot)
                            {
                                continue;
                            }
                            PushFx(in ev, ev.Kind == SimEventKind.HitConfirm && ev.Slot == _pred.Slot);
                        }
                    }
                    _ = ch;
                    continue;
                }
                if (ch == 1 || mid == MessageId.ChatMessage || mid == MessageId.ChatSystem ||
                    mid == MessageId.PlayerList || mid == MessageId.PlayerJoined || mid == MessageId.PlayerLeft)
                {
                    Chat?.HandlePayload(new ReadOnlySpan<byte>(_recvCopy, 0, n));
                    continue;
                }
                if (ch != 0)
                {
                    continue;
                }
                if (!SnapshotPayload.TryReadMessage(ref r, _snap))
                {
                    continue;
                }
                bool lost = _hasSnapTick && TickMath.SignedDelta(_snap.ServerTick, _lastSnapTick) > 3;
                if (!_recv.Apply(_snap))
                {
                    continue;
                }
                _hasSnapTick = true;
                _lastSnapTick = _snap.ServerTick;
                _clock.OnSnapshot(_snap.ServerTick, _snap.InputBufferHealth, _time.Seconds, lost);
                SampleRtt(_snap.AckedInputTick);
                for (int i = 0; i < SimLimits.MaxEntities; i++)
                {
                    if (_recv.Occupied[i])
                    {
                        _interp.Push(_snap.ServerTick, in _recv.Entities[i]);
                    }
                }
                for (int i = 0; i < _snap.RemovedCount; i++)
                {
                    _interp.MarkRemoved(_snap.Removed[i].EntityId, _snap.ServerTick);
                }
                if (_recv.Occupied[_pred.Slot])
                {
                    var local = _recv.Entities[_pred.Slot];
                    _pred.ApplyVehicles(_recv);
                    _pred.Reconcile(in local, _snap.AckedInputTick, _snap.ServerTick, _clock.LocalTick);
                    _pred.RelinkLocalSeat();
                    if (LocalVehicleHard())
                    {
                        _pred.DecayOffset(1f / 60f, 0.05f);
                    }
                    NoteCorrection(_pred.LastCorrectionM);
                }
            }
        }

        void SampleRtt(uint acked)
        {
            for (int i = 0; i < _sendTick.Length; i++)
            {
                if (_sendTick[i] == acked && _sendAt[i] > 0)
                {
                    float rtt = (float)(_time.Seconds - _sendAt[i]);
                    _clock.SampleRtt(rtt, _time.Seconds);
                    break;
                }
            }
        }

        void PushRecent(in InputCommand cmd)
        {
            if (_recentN < 4)
            {
                _recent[_recentN++] = cmd;
                return;
            }
            _recent[0] = _recent[1];
            _recent[1] = _recent[2];
            _recent[2] = _recent[3];
            _recent[3] = cmd;
        }

        void SendInputs()
        {
            int count = _recentN < 3 ? _recentN : 3;
            if (count < 1)
            {
                return;
            }
            int start = _recentN - count;
            uint first = unchecked((uint)_recent[start].Tick);
            for (int i = 0; i < count; i++)
            {
                var c = _recent[start + i];
                _wire[i] = new WireInput
                {
                    MoveX = c.MoveX,
                    MoveY = c.MoveY,
                    YawQ = c.YawQ,
                    PitchQ = c.PitchQ,
                    Buttons = (ushort)c.Buttons,
                    WeaponSlot = c.WeaponSlot
                };
            }
            uint ack = FreezeAck ? FrozenAckTick : _recv.LastTick;
            var header = new ClientInput
            {
                FirstTick = first,
                Count = (byte)count,
                AckSnapshotTick = ack,
                InterpDelayTicks = (byte)_clock.InterpDelayTicks,
                ClientTimeMs = (ushort)((_time.Seconds * 1000.0) % 65536.0)
            };
            _send.Reset();
            InputPayload.WriteMessage(_send, in header, _wire, count);
            _transport.Send(0, _send.WrittenSpan());
            int si = (int)(first % _sendAt.Length);
            _sendAt[si] = _time.Seconds;
            _sendTick[si] = first;
        }

        void BuildViews()
        {
            Views.Clear();
            uint render = unchecked((uint)(_clock.LastServerTick - (uint)_clock.InterpDelayTicks));
            Views.RenderTick = render;
            var local = _pred.CurrentPlayer;
            if (local.Occupied)
            {
                Views.Add(new NetViewEntity
                {
                    Slot = _pred.Slot,
                    Visible = true,
                    IsLocal = true,
                    X = local.Position.X - _pred.RenderOffX,
                    Y = local.Position.Y - _pred.RenderOffY,
                    Z = local.Position.Z - _pred.RenderOffZ,
                    Yaw = local.Yaw - _pred.RenderOffYaw,
                    VelX = local.Velocity.X,
                    VelY = local.Velocity.Y,
                    VelZ = local.Velocity.Z,
                    MoveState = (byte)local.MoveState,
                    SeatIndex = local.SeatIndex,
                    SeatVehicleSlot = local.SeatVehicleSlot
                });
            }
            var lp = _pred.CurrentPlayer;
            if (lp.Occupied && lp.SeatVehicleSlot != SimLimits.NoSeat && lp.SeatIndex == 0)
            {
                var veh = _pred.Sim.State.Vehicles[lp.SeatVehicleSlot];
                if (veh.Occupied)
                {
                    Views.Add(new NetViewEntity
                    {
                        Slot = SimLimits.VehicleEntityId(lp.SeatVehicleSlot),
                        Visible = true,
                        IsLocal = true,
                        IsVehicle = true,
                        X = veh.Position.X - _pred.RenderOffX,
                        Y = veh.Position.Y - _pred.RenderOffY,
                        Z = veh.Position.Z - _pred.RenderOffZ,
                        Yaw = SimMath.YawFromQuat(veh.Orientation) - _pred.RenderOffYaw,
                        Qx = veh.Orientation.X,
                        Qy = veh.Orientation.Y,
                        Qz = veh.Orientation.Z,
                        Qw = veh.Orientation.W,
                        VelX = veh.Velocity.X,
                        VelY = veh.Velocity.Y,
                        VelZ = veh.Velocity.Z,
                        Steer = veh.SteerAngle
                    });
                }
            }
            for (ushort s = 0; s < SimLimits.MaxEntities; s++)
            {
                if (s == _pred.Slot)
                {
                    continue;
                }
                if (lp.Occupied && lp.SeatIndex == 0 && lp.SeatVehicleSlot != SimLimits.NoSeat &&
                    s == SimLimits.VehicleEntityId(lp.SeatVehicleSlot))
                {
                    continue;
                }
                if (_interp.TrySample(s, render, 0f, out var v))
                {
                    Views.Add(in v);
                }
            }
        }

        void NoteCorrection(float m)
        {
            if (m < 0.02f)
            {
                return;
            }
            double now = _time.Seconds;
            if (now - _corrWindowStart >= 1.0)
            {
                _corrWindowStart = now;
                _corrCount = 0;
                _corrSum = 0;
            }
            _corrCount++;
            _corrSum += m;
        }

        void UpdateDiag()
        {
            _diag.LocalTick = _clock.LocalTick;
            _diag.ServerTick = _clock.LastServerTick;
            _diag.RttMs = _clock.EwmaRttS * 1000f;
            _diag.JitterMs = _transport.Stats.JitterMs;
            _diag.Loss = _transport.Stats.Loss;
            _diag.InterpBuffer = _clock.InterpDelayTicks;
            _diag.CorrectionsPerSec = _corrCount;
            _diag.CorrectionAvg = _corrCount > 0 ? _corrSum / _corrCount : 0f;
            _diag.ReplayedTicks = _pred.ReplayedTicks;
            _diag.BytesIn = _transport.Stats.BytesIn;
            _diag.BytesOut = _transport.Stats.BytesOut;
        }

        bool LocalVehicleHard()
        {
            var p = _pred.CurrentPlayer;
            if (p.SeatVehicleSlot == SimLimits.NoSeat)
            {
                return false;
            }
            ushort eid = SimLimits.VehicleEntityId(p.SeatVehicleSlot);
            return eid < _recv.Occupied.Length && _recv.Occupied[eid] &&
                   (_recv.Entities[eid].Flags & SnapshotFlags.EntHardCorrection) != 0;
        }
    }
}
