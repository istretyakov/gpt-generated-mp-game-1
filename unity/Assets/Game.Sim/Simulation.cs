using Game.Sim.Data;

namespace Game.Sim
{
    public sealed partial class Simulation : ISimulation
    {
        readonly SimConfig _cfg;
        readonly CollisionWorld _world;
        readonly float _dt;
        readonly float _cosMaxSlope;
        readonly SimEvent[] _events = new SimEvent[SimLimits.MaxEventsPerTick];
        readonly ushort[] _sortSlots = new ushort[SimLimits.MaxPlayers];
        readonly InputCommand[] _sortCmds = new InputCommand[SimLimits.MaxPlayers];
        readonly bool[] _hasInput = new bool[SimLimits.MaxPlayers];
        readonly InputCommand[] _cmdBySlot = new InputCommand[SimLimits.MaxPlayers];
        readonly float[] _wTravel = new float[4];
        readonly float[] _wLoad = new float[4];
        readonly bool[] _wContact = new bool[4];
        readonly SimVec3[] _wPos = new SimVec3[4];
        readonly SimVec3[] _wFwd = new SimVec3[4];
        readonly SimVec3[] _wRight = new SimVec3[4];
        readonly SimVec3[] _obbA = new SimVec3[3];
        readonly SimVec3[] _obbB = new SimVec3[3];
        int _eventCount;
        WorldState _state;

        public Simulation(SimConfig cfg, CollisionWorld world)
        {
            _cfg = cfg;
            _world = world ?? CollisionWorld.FlatGround();
            int hz = cfg.TickHz > 0 ? cfg.TickHz : 60;
            _dt = 1f / hz;
            _cosMaxSlope = SimMath.Cos(SimMath.DegToRad(cfg.MaxSlopeDeg));
            _state = WorldState.Create();
            _state.WorldRng = Pcg32.Seed(0xC0FFEEUL, 1UL);
        }

        public int Tick => _state.Tick;

        public WorldState State => _state;

        public CollisionWorld World => _world;

        public SimConfig Config => _cfg;

        public void SpawnPlayer(ushort slot, SimVec3 position, uint playerSeed)
        {
            if (slot >= SimLimits.MaxPlayers)
            {
                return;
            }
            ref PlayerState p = ref _state.Players[slot];
            if (p.Occupied)
            {
                DespawnPlayer(slot);
            }
            ushort gen = (ushort)(p.Generation + 1);
            if (gen == 0)
            {
                gen = 1;
            }
            p = default;
            p.Occupied = true;
            p.Id = new EntityId(slot, gen);
            p.Generation = gen;
            p.Position = position;
            p.Hp = _cfg.MaxHp;
            p.SeatVehicleSlot = SimLimits.NoSeat;
            p.PlayerSeed = playerSeed;
            p.MoveState = MoveState.Idle;
            p.WeaponId = 0;
            p.Ammo0 = (byte)_cfg.WpnMag[0];
            p.Ammo1 = (byte)_cfg.WpnMag[1];
            p.Ammo2 = (byte)_cfg.WpnMag[2];
            p.Ammo3 = (byte)_cfg.WpnMag[3];
            InsertActiveSlot(slot);
        }

        public void DespawnPlayer(ushort slot)
        {
            if (slot >= SimLimits.MaxPlayers)
            {
                return;
            }
            ref PlayerState p = ref _state.Players[slot];
            if (!p.Occupied)
            {
                return;
            }
            ushort gen = p.Generation;
            p = default;
            p.Generation = gen;
            RemoveActiveSlot(slot);
        }

        public void Step(in SimInputSet inputs)
        {
            _eventCount = 0;
            for (int i = 0; i < SimLimits.MaxPlayers; i++)
            {
                _hasInput[i] = false;
            }

            // 1. Apply inputs, sorted by Slot (SIM-011, SIM-012).
            int n = inputs.Count;
            if (n > SimLimits.MaxPlayers)
            {
                n = SimLimits.MaxPlayers;
            }
            if (n > 0 && inputs.Slots != null && inputs.Commands != null)
            {
                for (int i = 0; i < n; i++)
                {
                    _sortSlots[i] = inputs.Slots[i];
                    _sortCmds[i] = inputs.Commands[i];
                }
                for (int i = 1; i < n; i++)
                {
                    ushort s = _sortSlots[i];
                    InputCommand c = _sortCmds[i];
                    int j = i - 1;
                    while (j >= 0 && _sortSlots[j] > s)
                    {
                        _sortSlots[j + 1] = _sortSlots[j];
                        _sortCmds[j + 1] = _sortCmds[j];
                        j--;
                    }
                    _sortSlots[j + 1] = s;
                    _sortCmds[j + 1] = c;
                }
                for (int i = 0; i < n; i++)
                {
                    ushort slot = _sortSlots[i];
                    if (slot >= SimLimits.MaxPlayers)
                    {
                        continue;
                    }
                    _hasInput[slot] = true;
                    _cmdBySlot[slot] = _sortCmds[i];
                }
            }

            ProcessSeatButtons();
            StepVehicles();

            // 3. Characters by increasing Slot.
            for (int a = 0; a < _state.ActivePlayerCount; a++)
            {
                ushort slot = _state.ActivePlayerSlots[a];
                InputCommand cmd = default;
                bool has = _hasInput[slot];
                if (has)
                {
                    cmd = _cmdBySlot[slot];
                }
                StepCharacter(slot, cmd, has);
            }

            SyncSeatedPlayers();

            // 4-6. Weapons, projectiles, damage (SIM-011).
            StepCombat();

            // 8. Tick++
            _state.Tick++;
        }

        public void SaveTo(ref WorldState dst)
        {
            dst.CopyFrom(in _state);
        }

        public void RestoreFrom(in WorldState src)
        {
            _state.CopyFrom(in src);
        }

        public void DrainEvents(System.Collections.Generic.List<SimEvent> dst)
        {
            dst.Clear();
            for (int i = 0; i < _eventCount; i++)
            {
                dst.Add(_events[i]);
            }
            _eventCount = 0;
        }

        void InsertActiveSlot(ushort slot)
        {
            int i = 0;
            while (i < _state.ActivePlayerCount && _state.ActivePlayerSlots[i] < slot)
            {
                i++;
            }
            if (i < _state.ActivePlayerCount && _state.ActivePlayerSlots[i] == slot)
            {
                return;
            }
            for (int j = _state.ActivePlayerCount; j > i; j--)
            {
                _state.ActivePlayerSlots[j] = _state.ActivePlayerSlots[j - 1];
            }
            _state.ActivePlayerSlots[i] = slot;
            _state.ActivePlayerCount++;
        }

        void RemoveActiveSlot(ushort slot)
        {
            int i = 0;
            while (i < _state.ActivePlayerCount && _state.ActivePlayerSlots[i] != slot)
            {
                i++;
            }
            if (i >= _state.ActivePlayerCount)
            {
                return;
            }
            for (int j = i; j < _state.ActivePlayerCount - 1; j++)
            {
                _state.ActivePlayerSlots[j] = _state.ActivePlayerSlots[j + 1];
            }
            _state.ActivePlayerCount--;
        }

        void PushEvent(SimEventKind kind, ushort slot, float amount)
        {
            if (_eventCount >= SimLimits.MaxEventsPerTick)
            {
                return;
            }
            _events[_eventCount] = new SimEvent
            {
                Kind = kind,
                Tick = _state.Tick,
                Slot = slot,
                Amount = amount,
                Replayed = EventsReplayed
            };
            _eventCount++;
        }

        void StepCharacter(ushort slot, InputCommand cmd, bool hasInput)
        {
            ref PlayerState p = ref _state.Players[slot];
            if (!p.Occupied)
            {
                return;
            }
            if (p.MoveState == MoveState.Dead || p.Hp <= 0f)
            {
                p.MoveState = MoveState.Dead;
                p.Velocity = new SimVec3(0f, 0f, 0f);
                return;
            }
            if (hasInput)
            {
                p.Yaw = SimMath.YawFromQuant(cmd.YawQ);
                p.Pitch = SimMath.PitchFromQuant(cmd.PitchQ);
                if ((cmd.Buttons & ButtonFlags.Jump) != 0)
                {
                    p.JumpBufferS = _cfg.JumpBufferS;
                }
            }
            if (p.SeatVehicleSlot != SimLimits.NoSeat)
            {
                p.MoveState = MoveState.Seated;
                return;
            }

            bool wasGrounded = p.Grounded;
            bool wantsJump = p.JumpBufferS > 0f;
            if (wantsJump && (p.Grounded || p.CoyoteS > 0f))
            {
                p.Velocity.Y = _cfg.JumpSpeedMs;
                p.Grounded = false;
                p.CoyoteS = 0f;
                p.JumpBufferS = 0f;
                p.TakeoffHoriz = SimMath.HorizLength(p.Velocity);
            }

            p.Velocity.Y = SimMath.Madd(_cfg.GravityMs2, _dt, p.Velocity.Y);

            float stickX = 0f;
            float stickY = 0f;
            bool sprint = false;
            bool crouch = false;
            if (hasInput)
            {
                stickX = cmd.MoveX * SimMath.Inv127;
                stickY = cmd.MoveY * SimMath.Inv127;
                sprint = (cmd.Buttons & ButtonFlags.Sprint) != 0;
                crouch = (cmd.Buttons & ButtonFlags.Crouch) != 0;
            }
            float magSq = stickX * stickX + stickY * stickY;
            float mag = SimMath.Sqrt(magSq);
            if (mag > 1f)
            {
                float inv = 1f / mag;
                stickX = stickX * inv;
                stickY = stickY * inv;
                mag = 1f;
            }

            float yaw = p.Yaw;
            float s = SimMath.Sin(yaw);
            float c = SimMath.Cos(yaw);
            float fwdX = s;
            float fwdZ = c;
            float rightX = c;
            float rightZ = -s;
            float side = fwdX * stickY;
            float wishX = SimMath.Madd(rightX, stickX, side);
            side = fwdZ * stickY;
            float wishZ = SimMath.Madd(rightZ, stickX, side);
            SimVec3 wishDir = SimMath.Normalize(new SimVec3(wishX, 0f, wishZ));

            float wishSpeed = 0f;
            byte gait = 0;
            if (mag > SimMath.Epsilon)
            {
                if (crouch)
                {
                    wishSpeed = _cfg.WalkSpeedMs * mag;
                    gait = 1;
                }
                else if (sprint && stickY > 0f && p.Grounded)
                {
                    wishSpeed = _cfg.SprintSpeedMs * mag;
                    gait = 3;
                }
                else if (mag < _cfg.WalkStickThreshold)
                {
                    wishSpeed = _cfg.WalkSpeedMs * mag;
                    gait = 1;
                }
                else
                {
                    wishSpeed = _cfg.RunSpeedMs * mag;
                    gait = 2;
                }
            }
            p.Gait = gait;

            SimVec3 hvel = new SimVec3(p.Velocity.X, 0f, p.Velocity.Z);
            if (p.Grounded && wishSpeed < SimMath.Epsilon)
            {
                float nf = 1f - _cfg.GroundFriction1S * _dt;
                if (nf < 0f)
                {
                    nf = 0f;
                }
                hvel = SimMath.Scale(hvel, nf);
            }
            else
            {
                float accel = p.Grounded ? _cfg.GroundAccelMs2 : _cfg.AirAccelMs2;
                SimVec3 wishVel = SimMath.Scale(wishDir, wishSpeed);
                float maxD = accel * _dt;
                hvel = SimMath.MoveTowards(hvel, wishVel, maxD);
            }

            if (!p.Grounded)
            {
                float h = SimMath.HorizLength(hvel);
                float limit = p.TakeoffHoriz * (1f + _cfg.AirSpeedGain);
                if (h > limit)
                {
                    if (h > SimMath.Epsilon)
                    {
                        float sc = limit / h;
                        hvel = SimMath.Scale(hvel, sc);
                    }
                    else
                    {
                        hvel = new SimVec3(0f, 0f, 0f);
                    }
                }
            }

            p.Velocity.X = hvel.X;
            p.Velocity.Z = hvel.Z;

            float fallVelY = p.Velocity.Y;
            SimVec3 disp = SimMath.Scale(p.Velocity, _dt);
            MoveAndSlide(ref p, disp);

            bool nowGrounded = ProbeGround(ref p, fallVelY);
            if (wasGrounded && !nowGrounded && p.CoyoteS <= 0f)
            {
                p.CoyoteS = _cfg.CoyoteTimeS;
            }
            if (nowGrounded)
            {
                p.CoyoteS = 0f;
            }
            else if (p.CoyoteS > 0f)
            {
                p.CoyoteS = p.CoyoteS - _dt;
                if (p.CoyoteS < 0f)
                {
                    p.CoyoteS = 0f;
                }
            }
            if (p.JumpBufferS > 0f)
            {
                p.JumpBufferS = p.JumpBufferS - _dt;
                if (p.JumpBufferS < 0f)
                {
                    p.JumpBufferS = 0f;
                }
            }

            if (!wasGrounded && nowGrounded)
            {
                float impact = -fallVelY;
                if (impact > _cfg.FallDamageSpeedMs)
                {
                    float dmg = (impact - _cfg.FallDamageSpeedMs) * _cfg.FallDamagePerMs;
                    p.Hp = p.Hp - dmg;
                    PushEvent(SimEventKind.FallDamage, slot, dmg);
                    if (p.Hp <= 0f)
                    {
                        p.Hp = 0f;
                        p.MoveState = MoveState.Dead;
                        p.Velocity = new SimVec3(0f, 0f, 0f);
                        p.Grounded = nowGrounded;
                        PushEvent(SimEventKind.Died, slot, 0f);
                        return;
                    }
                }
                PushEvent(SimEventKind.Landed, slot, impact);
            }

            p.Grounded = nowGrounded;
            if (nowGrounded && p.Velocity.Y < 0f)
            {
                p.Velocity.Y = 0f;
            }

            if (!p.Grounded)
            {
                p.MoveState = MoveState.Airborne;
            }
            else
            {
                float hs = SimMath.HorizLength(p.Velocity);
                if (hs < _cfg.IdleSpeedMs)
                {
                    p.MoveState = MoveState.Idle;
                }
                else if (p.Gait == 3)
                {
                    p.MoveState = MoveState.Sprint;
                }
                else if (p.Gait == 1)
                {
                    p.MoveState = MoveState.Walk;
                }
                else
                {
                    p.MoveState = MoveState.Run;
                }
            }
        }

        void MoveAndSlide(ref PlayerState p, SimVec3 disp)
        {
            int iters = _cfg.CollideAndSlideIters;
            if (iters < 1)
            {
                iters = 4;
            }
            float radius = _cfg.CapsuleRadiusM;
            float height = _cfg.CapsuleHeightM;
            for (int i = 0; i < iters; i++)
            {
                float remLen = SimMath.Length(disp);
                if (remLen < SimMath.Epsilon)
                {
                    break;
                }
                if (TryStep(ref p, disp, remLen))
                {
                    break;
                }
                HitInfo hit = _world.SweepCapsule(p.Position, disp, radius, height);
                if (!hit.Hit)
                {
                    p.Position = SimMath.Add(p.Position, disp);
                    break;
                }
                float t = hit.T;
                float skinFrac = _cfg.SkinWidthM / remLen;
                float moveT = t - skinFrac;
                if (moveT < 0f)
                {
                    moveT = 0f;
                }
                p.Position = SimMath.Add(p.Position, SimMath.Scale(disp, moveT));
                _world.Depenetrate(ref p.Position, radius, height);
                SimVec3 n = SimMath.Normalize(new SimVec3(hit.Nx, hit.Ny, hit.Nz));
                SimVec3 remaining = SimMath.Scale(disp, 1f - t);
                float vn = SimMath.Dot(remaining, n);
                if (vn < 0f)
                {
                    remaining = SimMath.Sub(remaining, SimMath.Scale(n, vn));
                }
                float velN = SimMath.Dot(p.Velocity, n);
                if (velN < 0f)
                {
                    p.Velocity = SimMath.Sub(p.Velocity, SimMath.Scale(n, velN));
                }
                disp = remaining;
            }
            _world.Depenetrate(ref p.Position, radius, height);
        }

        bool TryStep(ref PlayerState p, SimVec3 disp, float remLen)
        {
            if (!p.Grounded)
            {
                return false;
            }
            SimVec3 horiz = new SimVec3(disp.X, 0f, disp.Z);
            float hlen = SimMath.Length(horiz);
            if (hlen < SimMath.Epsilon)
            {
                return false;
            }
            HitInfo wall = _world.SweepCapsule(p.Position, horiz, _cfg.CapsuleRadiusM, _cfg.CapsuleHeightM);
            if (!wall.Hit || wall.Ny >= _cosMaxSlope)
            {
                return false;
            }
            if (wall.T > 0.2f)
            {
                return false;
            }
            SimVec3 up = new SimVec3(0f, _cfg.StepOffsetM, 0f);
            HitInfo upHit = _world.SweepCapsule(p.Position, up, _cfg.CapsuleRadiusM, _cfg.CapsuleHeightM);
            if (upHit.Hit && upHit.T < 1f)
            {
                return false;
            }
            SimVec3 stepped = SimMath.Add(p.Position, up);
            HitInfo fwd = _world.SweepCapsule(stepped, horiz, _cfg.CapsuleRadiusM, _cfg.CapsuleHeightM);
            float ft = 1f;
            if (fwd.Hit)
            {
                ft = fwd.T;
            }
            if (ft <= 0.05f)
            {
                return false;
            }
            stepped = SimMath.Add(stepped, SimMath.Scale(horiz, ft));
            SimVec3 down = new SimVec3(0f, -(_cfg.StepOffsetM + _cfg.GroundSnapM), 0f);
            HitInfo downHit = _world.SweepCapsule(stepped, down, _cfg.CapsuleRadiusM, _cfg.CapsuleHeightM);
            if (!downHit.Hit || downHit.Ny < _cosMaxSlope)
            {
                return false;
            }
            float skinFrac = 0f;
            float dl = SimMath.Length(down);
            if (dl > SimMath.Epsilon)
            {
                skinFrac = _cfg.SkinWidthM / dl;
            }
            float dt = downHit.T - skinFrac;
            if (dt < 0f)
            {
                dt = 0f;
            }
            p.Position = SimMath.Add(stepped, SimMath.Scale(down, dt));
            _world.Depenetrate(ref p.Position, _cfg.CapsuleRadiusM, _cfg.CapsuleHeightM);
            _ = remLen;
            return true;
        }

        bool ProbeGround(ref PlayerState p, float velY)
        {
            float snap = _cfg.GroundSnapM;
            if (velY < -_cfg.GroundSnapMaxDownSpeedMs)
            {
                snap = _cfg.SkinWidthM;
            }
            if (velY > SimMath.Epsilon && !p.Grounded)
            {
                return false;
            }
            SimVec3 down = new SimVec3(0f, -(snap + _cfg.SkinWidthM), 0f);
            HitInfo hit = _world.SweepCapsule(p.Position, down, _cfg.CapsuleRadiusM, _cfg.CapsuleHeightM);
            if (!hit.Hit || hit.Ny < _cosMaxSlope)
            {
                return false;
            }
            float dl = SimMath.Length(down);
            float skinFrac = 0f;
            if (dl > SimMath.Epsilon)
            {
                skinFrac = _cfg.SkinWidthM / dl;
            }
            float t = hit.T - skinFrac;
            if (t < 0f)
            {
                t = 0f;
            }
            p.Position = SimMath.Add(p.Position, SimMath.Scale(down, t));
            _world.Depenetrate(ref p.Position, _cfg.CapsuleRadiusM, _cfg.CapsuleHeightM);
            return true;
        }
    }
}
