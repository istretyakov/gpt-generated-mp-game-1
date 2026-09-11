using System.Collections.Generic;
using Game.Protocol;
using Game.Sim;

namespace Game.Net
{
    public sealed class PredictedSimulation
    {
        public const int Ring = 128;
        readonly Simulation _sim;
        readonly ushort _slot;
        readonly InputCommand[] _cmds = new InputCommand[Ring];
        readonly PlayerState[] _after = new PlayerState[Ring];
        readonly uint[] _ticks = new uint[Ring];
        readonly bool[] _filled = new bool[Ring];
        // Not readonly: SimInputSet is a struct; mutating a readonly field is discarded.
        SimInputSet _set = SimInputSet.Create();
        WorldState _tmp;
        readonly List<SimEvent> _discard = new List<SimEvent>(32);

        public PredictedSimulation(Simulation sim, ushort slot)
        {
            _sim = sim;
            _slot = slot;
            _tmp = WorldState.Create();
            _sim.PredictSlot = slot;
            _sim.ApplySeatButtons = false;
            _sim.ApplyDamage = false;
        }

        public Simulation Sim => _sim;
        public ushort Slot => _slot;
        public int ReplayedTicks { get; private set; }
        public int HardCorrections { get; private set; }
        public int SoftCorrections { get; private set; }
        public float LastCorrectionM { get; private set; }
        public float RenderOffX, RenderOffY, RenderOffZ;
        public float RenderOffYaw;
        public bool Passthrough;

        public PlayerState CurrentPlayer => _sim.State.Players[_slot];

        public void Spawn(SimVec3 pos, uint seed)
        {
            _sim.SpawnPlayer(_slot, pos, seed);
        }

        public void AlignTick(uint tick)
        {
            _sim.SaveTo(ref _tmp);
            _tmp.Tick = unchecked((int)tick);
            _sim.RestoreFrom(in _tmp);
        }

        public void Step(in InputCommand cmd)
        {
            _set.Clear();
            _set.Add(_slot, cmd);
            _sim.Step(in _set);
            uint inputTick = unchecked((uint)cmd.Tick);
            int i = (int)(inputTick % Ring);
            _cmds[i] = cmd;
            _ticks[i] = inputTick;
            _after[i] = _sim.State.Players[_slot];
            _filled[i] = true;
        }

        public void DrainPredicted(List<SimEvent> dst)
        {
            _sim.DrainEvents(dst);
        }

        public void DiscardEvents()
        {
            _sim.DrainEvents(_discard);
        }

        public bool TryGetAfter(uint inputTick, out PlayerState st, out InputCommand cmd)
        {
            int i = (int)(inputTick % Ring);
            if (_filled[i] && _ticks[i] == inputTick)
            {
                st = _after[i];
                cmd = _cmds[i];
                return true;
            }
            st = default;
            cmd = default;
            return false;
        }

        public void Reconcile(in SnapshotEntity server, uint ackedInputTick, uint serverTick, uint localTick)
        {
            if (Passthrough)
            {
                _sim.SaveTo(ref _tmp);
                var p = _tmp.Players[_slot];
                EntityMapper.ApplyToPlayer(in server, ref p);
                p.Hp = server.Hp;
                _tmp.Players[_slot] = p;
                _sim.RestoreFrom(in _tmp);
                LastCorrectionM = 0f;
                return;
            }

            if (!TryGetAfter(ackedInputTick, out var predicted, out _))
            {
                ApplyHard(in server, serverTick);
                return;
            }
            float posErr = EntityMapper.PosError(in predicted, in server);
            float velErr = EntityMapper.VelError(in predicted, in server);
            float yawErr = System.Math.Abs(EntityMapper.YawErrorDeg(in predicted, in server));
            LastCorrectionM = posErr;

            var cur = CurrentPlayer;

            if (posErr < 0.02f && velErr < 0.1f && yawErr < 0.5f)
            {
                _sim.SaveTo(ref _tmp);
                var p = _tmp.Players[_slot];
                p.Hp = server.Hp;
                _tmp.Players[_slot] = p;
                _sim.RestoreFrom(in _tmp);
                return;
            }

            int replay = TickMath.SignedDelta(localTick, ackedInputTick);
            if (replay < 0)
            {
                replay = 0;
            }
            if (posErr > 2f || (server.Flags & SnapshotFlags.EntTeleport) != 0 || replay > 32)
            {
                ApplyHard(in server, serverTick);
                HardCorrections++;
                RenderOffX = 0;
                RenderOffY = 0;
                RenderOffZ = 0;
                RenderOffYaw = 0;
                return;
            }

            float beforeX = cur.Position.X;
            float beforeY = cur.Position.Y;
            float beforeZ = cur.Position.Z;
            float beforeYaw = cur.Yaw;

            _sim.SaveTo(ref _tmp);
            var p0 = _tmp.Players[_slot];
            EntityMapper.ApplyToPlayer(in server, ref p0);
            EntityMapper.QuantizeInPlace(ref p0);
            p0.Hp = server.Hp;
            _tmp.Players[_slot] = p0;
            _tmp.Tick = unchecked((int)serverTick);
            _sim.RestoreFrom(in _tmp);

            _sim.EventsReplayed = true;
            ReplayedTicks = 0;
            uint t = serverTick;
            while (TickMath.TickGreater(localTick, t) && TickMath.SignedDelta(localTick, t) < 128)
            {
                int i = (int)(t % Ring);
                if (!_filled[i] || _ticks[i] != t)
                {
                    break;
                }
                Step(_cmds[i]);
                ReplayedTicks++;
                t++;
            }
            _sim.EventsReplayed = false;
            DiscardEvents();

            var after = CurrentPlayer;
            RenderOffX += after.Position.X - beforeX;
            RenderOffY += after.Position.Y - beforeY;
            RenderOffZ += after.Position.Z - beforeZ;
            RenderOffYaw += after.Yaw - beforeYaw;
            SoftCorrections++;
        }

        public void DecayOffset(float dt, float tau)
        {
            float k = (float)System.Math.Exp(-dt / tau);
            RenderOffX *= k;
            RenderOffY *= k;
            RenderOffZ *= k;
            RenderOffYaw *= k;
        }

        void ApplyHard(in SnapshotEntity server, uint serverTick)
        {
            _sim.SaveTo(ref _tmp);
            var p0 = _tmp.Players[_slot];
            if (!p0.Occupied)
            {
                _sim.SpawnPlayer(_slot, new SimVec3(server.PosX, server.PosY, server.PosZ), 1);
                _sim.SaveTo(ref _tmp);
                p0 = _tmp.Players[_slot];
            }
            EntityMapper.ApplyToPlayer(in server, ref p0);
            EntityMapper.QuantizeInPlace(ref p0);
            _tmp.Players[_slot] = p0;
            _sim.RestoreFrom(in _tmp);
        }

        public void ApplyVehicles(SnapshotReceiver recv)
        {
            _sim.SaveTo(ref _tmp);
            for (ushort slot = 0; slot < SimLimits.MaxVehicles; slot++)
            {
                ushort eid = SimLimits.VehicleEntityId(slot);
                if (eid >= recv.Occupied.Length || !recv.Occupied[eid])
                {
                    continue;
                }
                if (!_tmp.Vehicles[slot].Occupied)
                {
                    int i = 0;
                    while (i < _tmp.ActiveVehicleCount && _tmp.ActiveVehicleSlots[i] < slot)
                    {
                        i++;
                    }
                    if (i == _tmp.ActiveVehicleCount || _tmp.ActiveVehicleSlots[i] != slot)
                    {
                        for (int j = _tmp.ActiveVehicleCount; j > i; j--)
                        {
                            _tmp.ActiveVehicleSlots[j] = _tmp.ActiveVehicleSlots[j - 1];
                        }
                        _tmp.ActiveVehicleSlots[i] = slot;
                        _tmp.ActiveVehicleCount++;
                    }
                }
                var v = _tmp.Vehicles[slot];
                EntityMapper.ApplyToVehicle(in recv.Entities[eid], ref v);
                _tmp.Vehicles[slot] = v;
            }
            _sim.RestoreFrom(in _tmp);
        }

        public void RelinkLocalSeat()
        {
            _sim.SaveTo(ref _tmp);
            var p = _tmp.Players[_slot];
            for (ushort vs = 0; vs < SimLimits.MaxVehicles; vs++)
            {
                var v = _tmp.Vehicles[vs];
                if (!v.Occupied)
                {
                    continue;
                }
                bool dirty = false;
                if (v.Seat0 == _slot)
                {
                    v.Seat0 = SimLimits.NoSeat;
                    dirty = true;
                }
                if (v.Seat1 == _slot)
                {
                    v.Seat1 = SimLimits.NoSeat;
                    dirty = true;
                }
                if (v.Seat2 == _slot)
                {
                    v.Seat2 = SimLimits.NoSeat;
                    dirty = true;
                }
                if (v.Seat3 == _slot)
                {
                    v.Seat3 = SimLimits.NoSeat;
                    dirty = true;
                }
                if (dirty)
                {
                    _tmp.Vehicles[vs] = v;
                }
            }
            if (p.Occupied && p.SeatVehicleSlot != SimLimits.NoSeat && p.SeatVehicleSlot < SimLimits.MaxVehicles)
            {
                var v = _tmp.Vehicles[p.SeatVehicleSlot];
                if (v.Occupied)
                {
                    if (p.SeatIndex == 0)
                    {
                        v.Seat0 = _slot;
                    }
                    else if (p.SeatIndex == 1)
                    {
                        v.Seat1 = _slot;
                    }
                    else if (p.SeatIndex == 2)
                    {
                        v.Seat2 = _slot;
                    }
                    else if (p.SeatIndex == 3)
                    {
                        v.Seat3 = _slot;
                    }
                    _tmp.Vehicles[p.SeatVehicleSlot] = v;
                }
            }
            _sim.RestoreFrom(in _tmp);
        }
    }
}
