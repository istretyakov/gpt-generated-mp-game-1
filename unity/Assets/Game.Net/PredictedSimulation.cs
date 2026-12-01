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
        readonly VehicleState[] _vehicleAfter = new VehicleState[Ring];
        readonly ClientNetConfig _net;
        readonly uint[] _ticks = new uint[Ring];
        readonly bool[] _filled = new bool[Ring];
        // Not readonly: SimInputSet is a struct; mutating a readonly field is discarded.
        SimInputSet _set = SimInputSet.Create();
        WorldState _tmp;
        readonly List<SimEvent> _discard = new List<SimEvent>(32);

        public PredictedSimulation(Simulation sim, ushort slot)
            : this(sim, slot, ClientNetConfig.Multiplayer(sim.Config)) { }

        public PredictedSimulation(Simulation sim, ushort slot, ClientNetConfig net)
        {
            _net = net;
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
        public SimVec3 VehicleRenderOffset { get; private set; }
        public SimQuat VehicleRotationOffset { get; private set; } = SimQuat.Identity;
        public SimQuat VehicleRenderOrientation(in VehicleState vehicle)
            => SimMath.QuatMul(VehicleRotationOffset, vehicle.Orientation);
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
            var player = _after[i];
            _vehicleAfter[i] = IsDriver(in player) ? _sim.State.Vehicles[player.SeatVehicleSlot] : default;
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

        public void Reconcile(in SnapshotEntity server, uint ackedInputTick, uint serverTick, uint localTick, SnapshotReceiver snapshots)
        {
            var cur = CurrentPlayer;
            bool wasDriver = IsDriver(in cur);
            var beforeVehicle = wasDriver ? _sim.State.Vehicles[cur.SeatVehicleSlot] : default;
            ushort vehicleId = wasDriver ? SimLimits.VehicleEntityId(cur.SeatVehicleSlot) : SimLimits.NoSeat;
            bool sameDriver = wasDriver && beforeVehicle.Occupied && server.SeatIndex == 0 &&
                server.SeatVehicleSlot == cur.SeatVehicleSlot && snapshots.Occupied[vehicleId] &&
                snapshots.Entities[vehicleId].Generation == beforeVehicle.Generation;
            ApplyVehicles(snapshots, sameDriver && !Passthrough ? cur.SeatVehicleSlot : SimLimits.NoSeat);
            if (Passthrough)
            {
                _sim.SaveTo(ref _tmp);
                var p = _tmp.Players[_slot];
                EntityMapper.ApplyToPlayer(in server, ref p);
                p.Hp = server.Hp;
                _tmp.Players[_slot] = p;
                _sim.RestoreFrom(in _tmp);
                LastCorrectionM = 0f;
                ResetVehicleOffset();
                return;
            }

            bool hasPredicted = TryGetAfter(ackedInputTick, out var predicted, out _);
            if (!hasPredicted && !sameDriver)
            {
                // An expired acknowledged command has no comparable predicted state.
                // Preserve the existing authoritative fallback instead of comparing a default player.
                ApplyHard(in server, serverTick);
                RelinkLocalSeat();
                ResetVehicleOffset();
                LastCorrectionM = 0f;
                return;
            }
            float posErr = EntityMapper.PosError(in predicted, in server);
            float velErr = EntityMapper.VelError(in predicted, in server);
            float yawErr = System.Math.Abs(EntityMapper.YawErrorDeg(in predicted, in server));
            float rotationError = 0f;
            bool vehicleHard = false;
            if (sameDriver)
            {
                // A snapshot describes world state at serverTick; the input at serverTick-1 produced it.
                uint inputTick = unchecked(serverTick - 1);
                int vi = (int)(inputTick % Ring);
                var saved = _vehicleAfter[vi];
                var authoritative = snapshots.Entities[vehicleId];
                hasPredicted = _filled[vi] && _ticks[vi] == inputTick && saved.Occupied &&
                    _after[vi].SeatVehicleSlot == cur.SeatVehicleSlot && saved.Generation == authoritative.Generation;
                posErr = SimMath.Length(SimMath.Sub(saved.Position, new SimVec3(authoritative.PosX, authoritative.PosY, authoritative.PosZ)));
                velErr = SimMath.Length(SimMath.Sub(saved.Velocity, new SimVec3(authoritative.VelX, authoritative.VelY, authoritative.VelZ)));
                rotationError = RotationError(saved.Orientation,
                    new SimQuat(authoritative.Qx, authoritative.Qy, authoritative.Qz, authoritative.Qw));
                vehicleHard = (authoritative.Flags & (SnapshotFlags.EntHardCorrection | SnapshotFlags.EntTeleport)) != 0;
                yawErr = 0;
                if (!hasPredicted)
                {
                    // Missing history requires a restore/replay; only the resulting correction
                    // can be compared with the current vehicle to decide whether to snap.
                    posErr = 0f;
                    velErr = 0f;
                    rotationError = 0f;
                }
            }
            LastCorrectionM = posErr;

            bool sameSeat = server.SeatIndex == 4 ? cur.SeatVehicleSlot == SimLimits.NoSeat :
                cur.SeatIndex == server.SeatIndex && cur.SeatVehicleSlot == server.SeatVehicleSlot;
            if (hasPredicted && sameSeat && !vehicleHard && (server.Flags & SnapshotFlags.EntTeleport) == 0 &&
                posErr < _net.PositionCorrectionTolerance && velErr < _net.VelocityCorrectionTolerance &&
                yawErr < 0.5f && rotationError < _net.RotationCorrectionToleranceRadians)
            {
                _sim.SaveTo(ref _tmp);
                var p = _tmp.Players[_slot];
                p.Hp = server.Hp;
                _tmp.Players[_slot] = p;
                _sim.RestoreFrom(in _tmp);
                return;
            }

            int replay = TickMath.SignedDelta(localTick, serverTick);
            if (replay < 0)
            {
                replay = 0;
            }
            if (posErr > _net.HardCorrectionDistance || (server.Flags & SnapshotFlags.EntTeleport) != 0 || replay > _net.MaxReplayTicks)
            {
                ApplyVehicles(snapshots);
                ApplyHard(in server, serverTick);
                AlignTick(localTick);
                RelinkLocalSeat();
                HardCorrections++;
                RenderOffX = 0;
                RenderOffY = 0;
                RenderOffZ = 0;
                RenderOffYaw = 0;
                ResetVehicleOffset();
                return;
            }

            float beforeX = cur.Position.X;
            float beforeY = cur.Position.Y;
            float beforeZ = cur.Position.Z;
            float beforeYaw = cur.Yaw;

            ApplyVehicles(snapshots);
            _sim.SaveTo(ref _tmp);
            var p0 = _tmp.Players[_slot];
            EntityMapper.ApplyToPlayer(in server, ref p0);
            EntityMapper.QuantizeInPlace(ref p0);
            p0.Hp = server.Hp;
            _tmp.Players[_slot] = p0;
            _tmp.Tick = unchecked((int)serverTick);
            _sim.RestoreFrom(in _tmp);
            RelinkLocalSeat();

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
            if (sameDriver && IsDriver(in after))
            {
                var afterVehicle = _sim.State.Vehicles[after.SeatVehicleSlot];
                var delta = SimMath.Sub(afterVehicle.Position, beforeVehicle.Position);
                if (SimMath.Length(delta) > _net.HardCorrectionDistance ||
                    RotationError(beforeVehicle.Orientation, afterVehicle.Orientation) > _net.HardCorrectionAngleRadians)
                    ResetVehicleOffset();
                else
                {
                    VehicleRenderOffset = SimMath.Add(VehicleRenderOffset, delta);
                    SimQuat renderedBefore = SimMath.QuatMul(VehicleRotationOffset, beforeVehicle.Orientation);
                    SimQuat q = afterVehicle.Orientation;
                    VehicleRotationOffset = SimMath.NormalizeQuat(SimMath.QuatMul(renderedBefore, new SimQuat(-q.X, -q.Y, -q.Z, q.W)));
                }
            }
            else ResetVehicleOffset();
            SoftCorrections++;
        }

        static bool IsDriver(in PlayerState player) => player.Occupied && player.SeatIndex == 0 &&
            player.SeatVehicleSlot < SimLimits.MaxVehicles;

        static float RotationError(in SimQuat a, in SimQuat b)
        {
            double normA = a.X * a.X + a.Y * a.Y + a.Z * a.Z + a.W * a.W;
            double normB = b.X * b.X + b.Y * b.Y + b.Z * b.Z + b.W * b.W;
            if (normA <= 0 || normB <= 0) return float.MaxValue;
            double dot = System.Math.Abs(a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W) / System.Math.Sqrt(normA * normB);
            return (float)(2 * System.Math.Acos(System.Math.Min(1, dot)));
        }

        void ResetVehicleOffset()
        {
            VehicleRenderOffset = default;
            VehicleRotationOffset = SimQuat.Identity;
        }

        public void DecayOffset(float dt, float tau)
        {
            float k = (float)System.Math.Exp(-dt / tau);
            RenderOffX *= k;
            RenderOffY *= k;
            RenderOffZ *= k;
            RenderOffYaw *= k;
            float vehicleK = (float)System.Math.Exp(-dt / _net.VehicleCorrectionSeconds);
            VehicleRenderOffset = new SimVec3(VehicleRenderOffset.X * vehicleK, VehicleRenderOffset.Y * vehicleK, VehicleRenderOffset.Z * vehicleK);
            VehicleRotationOffset = SimMath.SlerpQuat(VehicleRotationOffset, SimQuat.Identity, 1f - vehicleK);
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

        public void ApplyVehicles(SnapshotReceiver recv, ushort preserveVehicle = SimLimits.NoSeat)
        {
            _sim.SaveTo(ref _tmp);
            for (ushort slot = 0; slot < SimLimits.MaxVehicles; slot++)
            {
                ushort eid = SimLimits.VehicleEntityId(slot);
                if (eid >= recv.Occupied.Length || !recv.Occupied[eid])
                {
                    continue;
                }
                if (slot == preserveVehicle)
                {
                    var predicted = _tmp.Vehicles[slot];
                    predicted.Hp = recv.Entities[eid].VehHp > 0f ? recv.Entities[eid].VehHp : recv.Entities[eid].Hp;
                    _tmp.Vehicles[slot] = predicted;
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
