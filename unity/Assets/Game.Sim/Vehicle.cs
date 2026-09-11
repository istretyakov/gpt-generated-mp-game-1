namespace Game.Sim
{
    public sealed partial class Simulation
    {
        public bool ApplySeatButtons = true;
        public ushort PredictSlot = SimLimits.NoSeat;

        static readonly SimVec3 UnitX = new SimVec3(1f, 0f, 0f);
        static readonly SimVec3 UnitY = new SimVec3(0f, 1f, 0f);
        static readonly SimVec3 UnitZ = new SimVec3(0f, 0f, 1f);

        public float VehicleRestY()
        {
            float y = -_cfg.VehWheelAttachY;
            y = y + _cfg.VehSuspRestM;
            y = y + _cfg.VehWheelRadiusM;
            return y;
        }

        public void SpawnVehicle(ushort slot, SimVec3 position, float yaw)
        {
            if (slot >= SimLimits.MaxVehicles)
            {
                return;
            }
            ref VehicleState v = ref _state.Vehicles[slot];
            if (v.Occupied)
            {
                DespawnVehicle(slot);
                v = ref _state.Vehicles[slot];
            }
            ushort gen = (ushort)(v.Generation + 1);
            if (gen == 0)
            {
                gen = 1;
            }
            v = default;
            v.Occupied = true;
            v.Generation = gen;
            v.Id = new EntityId(SimLimits.VehicleEntityId(slot), gen);
            v.Position = position;
            v.Orientation = SimMath.QuatFromYaw(yaw);
            v.Hp = _cfg.VehMaxHp;
            v.Seat0 = SimLimits.NoSeat;
            v.Seat1 = SimLimits.NoSeat;
            v.Seat2 = SimLimits.NoSeat;
            v.Seat3 = SimLimits.NoSeat;
            InsertActiveVehicle(slot);
        }

        public void DespawnVehicle(ushort slot)
        {
            if (slot >= SimLimits.MaxVehicles)
            {
                return;
            }
            ref VehicleState v = ref _state.Vehicles[slot];
            if (!v.Occupied)
            {
                return;
            }
            EjectAll(slot, false);
            ushort gen = v.Generation;
            v = default;
            v.Generation = gen;
            RemoveActiveVehicle(slot);
        }

        public bool TryEnterVehicle(ushort playerSlot, ushort vehicleSlot, byte seatHint)
        {
            if (playerSlot >= SimLimits.MaxPlayers || vehicleSlot >= SimLimits.MaxVehicles)
            {
                return false;
            }
            ref PlayerState p = ref _state.Players[playerSlot];
            ref VehicleState v = ref _state.Vehicles[vehicleSlot];
            if (!p.Occupied || !v.Occupied || p.Hp <= 0f || p.MoveState == MoveState.Dead)
            {
                return false;
            }
            if (p.SeatVehicleSlot != SimLimits.NoSeat)
            {
                return false;
            }
            float speed = SimMath.Length(v.Velocity);
            if (speed > _cfg.VehEnterSpeedMs)
            {
                return false;
            }
            int best = -1;
            float bestD = _cfg.VehInteractRangeM;
            int start = seatHint <= 3 ? seatHint : 0;
            for (int k = 0; k < 4; k++)
            {
                int i = (start + k) % 4;
                if (GetSeat(in v, i) != SimLimits.NoSeat)
                {
                    continue;
                }
                if (i == 0 && p.BlockDriverSeat)
                {
                    continue;
                }
                SimVec3 enter = WorldPoint(in v, EnterLocal(i));
                SimVec3 d = SimMath.Sub(p.Position, enter);
                float dist = SimMath.Length(d);
                if (dist <= bestD)
                {
                    bestD = dist;
                    best = i;
                }
            }
            if (best < 0)
            {
                return false;
            }
            SetSeat(ref v, best, playerSlot);
            p.SeatVehicleSlot = vehicleSlot;
            p.SeatIndex = (byte)best;
            p.MoveState = MoveState.Seated;
            p.Velocity = v.Velocity;
            SnapPlayerToSeat(ref p, in v);
            v.Sleeping = false;
            PushEvent(SimEventKind.SeatChanged, playerSlot, best);
            return true;
        }

        public bool TryExitVehicle(ushort playerSlot)
        {
            if (playerSlot >= SimLimits.MaxPlayers)
            {
                return false;
            }
            ref PlayerState p = ref _state.Players[playerSlot];
            if (p.SeatVehicleSlot == SimLimits.NoSeat)
            {
                return false;
            }
            ushort vs = p.SeatVehicleSlot;
            int seat = p.SeatIndex;
            ref VehicleState v = ref _state.Vehicles[vs];
            float speed = SimMath.Length(v.Velocity);
            SimVec3 exit = WorldPoint(in v, ExitLocal(seat));
            SetSeat(ref v, seat, SimLimits.NoSeat);
            p.SeatVehicleSlot = SimLimits.NoSeat;
            p.SeatIndex = 4;
            p.Position = exit;
            p.Grounded = true;
            if (speed > _cfg.VehExitSpeedMs)
            {
                p.Hp = p.Hp - _cfg.VehExitDamage;
                p.BlockDriverSeat = true;
                SimVec3 side = SimMath.Rotate(v.Orientation, new SimVec3(seat == 1 || seat == 3 ? 1f : -1f, 0.2f, 0f));
                p.Velocity = SimMath.Add(v.Velocity, SimMath.Scale(SimMath.Normalize(side), 4f));
                PushEvent(SimEventKind.ExitDamage, playerSlot, _cfg.VehExitDamage);
                if (p.Hp <= 0f)
                {
                    p.Hp = 0f;
                    p.MoveState = MoveState.Dead;
                    PushEvent(SimEventKind.Died, playerSlot, 0f);
                }
            }
            else
            {
                p.Velocity = new SimVec3(0f, 0f, 0f);
                p.MoveState = MoveState.Idle;
            }
            PushEvent(SimEventKind.SeatChanged, playerSlot, 4);
            return true;
        }

        public bool TrySwitchSeat(ushort playerSlot, byte target)
        {
            if (playerSlot >= SimLimits.MaxPlayers || target > 3)
            {
                return false;
            }
            ref PlayerState p = ref _state.Players[playerSlot];
            if (p.SeatVehicleSlot == SimLimits.NoSeat)
            {
                return false;
            }
            ref VehicleState v = ref _state.Vehicles[p.SeatVehicleSlot];
            if (GetSeat(in v, target) != SimLimits.NoSeat)
            {
                return false;
            }
            if (target == 0 && p.BlockDriverSeat)
            {
                return false;
            }
            SetSeat(ref v, p.SeatIndex, SimLimits.NoSeat);
            SetSeat(ref v, target, playerSlot);
            p.SeatIndex = target;
            SnapPlayerToSeat(ref p, in v);
            PushEvent(SimEventKind.SeatChanged, playerSlot, target);
            return true;
        }

        void ProcessSeatButtons()
        {
            if (!ApplySeatButtons)
            {
                return;
            }
            for (int a = 0; a < _state.ActivePlayerCount; a++)
            {
                ushort slot = _state.ActivePlayerSlots[a];
                if (!_hasInput[slot])
                {
                    continue;
                }
                InputCommand cmd = _cmdBySlot[slot];
                if ((cmd.Buttons & ButtonFlags.Interact) != 0)
                {
                    ref PlayerState p = ref _state.Players[slot];
                    if (p.SeatVehicleSlot != SimLimits.NoSeat)
                    {
                        TryExitVehicle(slot);
                    }
                    else
                    {
                        TryEnterNearest(slot);
                    }
                }
                if ((cmd.Buttons & ButtonFlags.SwitchSeat) != 0)
                {
                    ref PlayerState p = ref _state.Players[slot];
                    if (p.SeatVehicleSlot != SimLimits.NoSeat)
                    {
                        byte next = (byte)((p.SeatIndex + 1) % 4);
                        for (int k = 0; k < 4; k++)
                        {
                            if (TrySwitchSeat(slot, next))
                            {
                                break;
                            }
                            next = (byte)((next + 1) % 4);
                        }
                    }
                }
            }
        }

        void TryEnterNearest(ushort playerSlot)
        {
            ref PlayerState p = ref _state.Players[playerSlot];
            float best = _cfg.VehInteractRangeM;
            int bestV = -1;
            for (int a = 0; a < _state.ActiveVehicleCount; a++)
            {
                ushort vs = _state.ActiveVehicleSlots[a];
                ref VehicleState v = ref _state.Vehicles[vs];
                if (!v.Occupied)
                {
                    continue;
                }
                for (int i = 0; i < 4; i++)
                {
                    SimVec3 enter = WorldPoint(in v, EnterLocal(i));
                    float d = SimMath.Length(SimMath.Sub(p.Position, enter));
                    if (d < best)
                    {
                        best = d;
                        bestV = vs;
                    }
                }
            }
            if (bestV >= 0)
            {
                TryEnterVehicle(playerSlot, (ushort)bestV, 0);
            }
        }

        void StepVehicles()
        {
            for (int a = 0; a < _state.ActiveVehicleCount; a++)
            {
                ushort slot = _state.ActiveVehicleSlots[a];
                ref VehicleState v = ref _state.Vehicles[slot];
                v.HardCorrection = false;
            }
            int n = _state.ActiveVehicleCount;
            for (int a = 0; a < n; a++)
            {
                ushort slot = _state.ActiveVehicleSlots[a];
                StepVehicle(slot);
            }
            for (int a = 0; a < n; a++)
            {
                for (int b = a + 1; b < n; b++)
                {
                    CollideVehicles(_state.ActiveVehicleSlots[a], _state.ActiveVehicleSlots[b]);
                }
            }
        }

        void StepVehicle(ushort slot)
        {
            ref VehicleState v = ref _state.Vehicles[slot];
            if (!v.Occupied || v.Hp <= 0f)
            {
                return;
            }
            ushort driver = GetSeat(in v, 0);
            bool hasDriver = driver != SimLimits.NoSeat;
            float throttle = 0f;
            float steerIn = 0f;
            bool handbrake = false;
            bool brakePedal = false;
            if (hasDriver && _hasInput[driver])
            {
                InputCommand cmd = _cmdBySlot[driver];
                steerIn = cmd.MoveX * SimMath.Inv127;
                float my = cmd.MoveY * SimMath.Inv127;
                if (my > 0f)
                {
                    throttle = my;
                }
                else if (my < 0f)
                {
                    brakePedal = true;
                    float fwd = SimMath.Dot(v.Velocity, SimMath.Rotate(v.Orientation, UnitZ));
                    if (fwd < 1f)
                    {
                        throttle = my;
                        brakePedal = false;
                    }
                }
                handbrake = (cmd.Buttons & ButtonFlags.Handbrake) != 0;
                v.Sleeping = false;
            }
            if (!hasDriver)
            {
                float spd = SimMath.Length(v.Velocity);
                float om = SimMath.Length(v.AngularVelocity);
                if (v.Sleeping && spd < _cfg.VehSleepSpeedMs && om < 0.2f)
                {
                    return;
                }
            }

            int steps = _cfg.VehSubsteps;
            if (steps < 1)
            {
                steps = 2;
            }
            float h = _dt / steps;
            for (int s = 0; s < steps; s++)
            {
                IntegrateVehicle(ref v, h, throttle, steerIn, brakePedal, handbrake, !hasDriver);
                CollideVehicleWorld(ref v, slot);
            }

            float fs = SimMath.Abs(SimMath.Dot(v.Velocity, SimMath.Rotate(v.Orientation, UnitZ)));
            float rpm = 800f;
            rpm = SimMath.Madd(fs / _cfg.VehMaxSpeedMs, 5200f, rpm);
            v.EngineRpm = rpm;
            if (!hasDriver)
            {
                float spd = SimMath.Length(v.Velocity);
                float om = SimMath.Length(v.AngularVelocity);
                if (spd < _cfg.VehSleepSpeedMs && om < 0.2f)
                {
                    v.Sleeping = true;
                    v.Velocity = new SimVec3(0f, 0f, 0f);
                    v.AngularVelocity = new SimVec3(0f, 0f, 0f);
                }
            }
        }

        void IntegrateVehicle(ref VehicleState v, float dt, float throttle, float steerIn, bool brakePedal, bool handbrake, bool coast)
        {
            float mass = _cfg.VehMassKg;
            BodyInertia(out float ixx, out float iyy, out float izz);
            SimQuat q = v.Orientation;
            SimVec3 fwd = SimMath.Rotate(q, UnitZ);
            SimVec3 up = SimMath.Rotate(q, UnitY);
            SimVec3 comLocal = new SimVec3(_cfg.VehComX, _cfg.VehComY, _cfg.VehComZ);
            SimVec3 com = SimMath.Add(v.Position, SimMath.Rotate(q, comLocal));

            SimVec3 force = new SimVec3(0f, 0f, 0f);
            SimVec3 torque = new SimVec3(0f, 0f, 0f);

            // 1. Gravity at COM.
            force.Y = SimMath.Madd(mass, _cfg.GravityMs2, force.Y);

            float speed = SimMath.Length(v.Velocity);
            float maxSteer0 = SimMath.DegToRad(_cfg.VehSteerMax0Deg);
            float maxSteer1 = SimMath.DegToRad(_cfg.VehSteerMax120Deg);
            float kmh = speed * 3.6f;
            float steerT = SimMath.Clamp01(kmh / 120f);
            float maxSteer = SimMath.Lerp(maxSteer0, maxSteer1, steerT);
            float steerTarget = steerIn * maxSteer;
            v.SteerAngle = SimMath.MoveTowards(v.SteerAngle, steerTarget, _cfg.VehSteerSpeed * maxSteer0 * dt);

            float[] travel = _wTravel;
            float[] load = _wLoad;
            bool[] contact = _wContact;
            SimVec3[] wpos = _wPos;
            SimVec3[] wfwd = _wFwd;
            SimVec3[] wright = _wRight;

            // 2. Suspension FL, FR, RL, RR.
            for (int i = 0; i < 4; i++)
            {
                SimVec3 local = WheelLocal(i);
                SimVec3 wp = SimMath.Add(v.Position, SimMath.Rotate(q, local));
                wpos[i] = wp;
                float steer = (i < 2) ? v.SteerAngle : 0f;
                SimVec3 lf = new SimVec3(SimMath.Sin(steer), 0f, SimMath.Cos(steer));
                SimVec3 lr = new SimVec3(SimMath.Cos(steer), 0f, -SimMath.Sin(steer));
                wfwd[i] = SimMath.Rotate(q, lf);
                wright[i] = SimMath.Rotate(q, lr);
                float rayLen = _cfg.VehSuspRestM + _cfg.VehWheelRadiusM + 0.05f;
                HitInfo hit = _world.Raycast(wp, SimMath.Scale(up, -1f), rayLen);
                if (!hit.Hit)
                {
                    travel[i] = 0f;
                    load[i] = 0f;
                    contact[i] = false;
                    continue;
                }
                float dist = hit.T * rayLen;
                float susp = dist - _cfg.VehWheelRadiusM;
                if (susp < 0f)
                {
                    susp = 0f;
                }
                float compression = _cfg.VehSuspRestM - susp;
                if (compression < 0f)
                {
                    travel[i] = 0f;
                    load[i] = 0f;
                    contact[i] = false;
                    continue;
                }
                SimVec3 r = SimMath.Sub(wp, com);
                SimVec3 velAt = SimMath.Add(v.Velocity, SimMath.Cross(v.AngularVelocity, r));
                float compVel = -SimMath.Dot(velAt, up);
                float spring = _cfg.VehSuspStiffness * compression;
                float damper = _cfg.VehSuspDamper * compVel;
                float f = spring + damper;
                if (f < 0f)
                {
                    f = 0f;
                }
                travel[i] = compression;
                load[i] = f;
                contact[i] = true;
                AddForceAt(ref force, ref torque, com, wp, SimMath.Scale(up, f));
            }
            v.WheelTravel0 = travel[0];
            v.WheelTravel1 = travel[1];
            v.WheelTravel2 = travel[2];
            v.WheelTravel3 = travel[3];

            float rollF = (travel[0] - travel[1]) * _cfg.VehAntiRoll;
            if (contact[0] && contact[1])
            {
                AddForceAt(ref force, ref torque, com, wpos[0], SimMath.Scale(up, rollF));
                AddForceAt(ref force, ref torque, com, wpos[1], SimMath.Scale(up, -rollF));
            }
            float rollR = (travel[2] - travel[3]) * _cfg.VehAntiRoll;
            if (contact[2] && contact[3])
            {
                AddForceAt(ref force, ref torque, com, wpos[2], SimMath.Scale(up, rollR));
                AddForceAt(ref force, ref torque, com, wpos[3], SimMath.Scale(up, -rollR));
            }

            float thrust = 0f;
            if (throttle > 0f)
            {
                float t = 1f - speed / _cfg.VehMaxSpeedMs;
                if (t < 0f)
                {
                    t = 0f;
                }
                thrust = _cfg.VehThrustN * throttle * t;
            }
            else if (throttle < 0f)
            {
                float t = 1f - speed / (_cfg.VehMaxSpeedMs * 0.4f);
                if (t < 0f)
                {
                    t = 0f;
                }
                thrust = _cfg.VehThrustN * 0.4f * throttle * t;
            }

            // 3. Tires FL, FR, RL, RR.
            for (int i = 0; i < 4; i++)
            {
                if (!contact[i] || load[i] <= SimMath.Epsilon)
                {
                    continue;
                }
                SimVec3 r = SimMath.Sub(wpos[i], com);
                SimVec3 velAt = SimMath.Add(v.Velocity, SimMath.Cross(v.AngularVelocity, r));
                float vLong = SimMath.Dot(velAt, wfwd[i]);
                float vLat = SimMath.Dot(velAt, wright[i]);
                float slipLong = SimMath.Abs(vLong) / SimMath.Max(speed, 2f);
                float slipLat = SimMath.Abs(vLat) / SimMath.Max(speed, 2f);
                float shapeL = SlipShape(slipLong);
                float shapeS = SlipShape(slipLat);
                float fLatMax = _cfg.VehMuLat * load[i] * shapeS;
                float fLongMax = _cfg.VehMuLong * load[i] * shapeL;
                float fLat = -vLat * (load[i] / SimMath.Max(speed, 4f)) * 4f;
                fLat = SimMath.Clamp(fLat, -fLatMax, fLatMax);

                float fLong = 0f;
                bool rear = i >= 2;
                if (rear)
                {
                    fLong = fLong + thrust * 0.5f;
                }
                float brake = 0f;
                if (brakePedal)
                {
                    brake = brake + _cfg.VehBrakeN * 0.25f;
                }
                if (handbrake && rear)
                {
                    brake = brake + _cfg.VehHandbrakeN * 0.5f;
                }
                if (coast)
                {
                    brake = brake + _cfg.VehBrakeN * 0.02f;
                }
                if (brake > 0f)
                {
                    fLong = fLong - SimMath.Sign(vLong) * brake;
                }
                fLong = SimMath.Clamp(fLong, -fLongMax, fLongMax);

                float nx = fLong / SimMath.Max(fLongMax, SimMath.Epsilon);
                float ny = fLat / SimMath.Max(fLatMax, SimMath.Epsilon);
                float mag = SimMath.Sqrt(nx * nx + ny * ny);
                if (mag > 1f)
                {
                    float inv = 1f / mag;
                    fLong = fLong * inv;
                    fLat = fLat * inv;
                }
                SimVec3 ft = SimMath.Add(SimMath.Scale(wfwd[i], fLong), SimMath.Scale(wright[i], fLat));
                AddForceAt(ref force, ref torque, com, wpos[i], ft);
            }

            // 4. Thrust already applied at rear tires.

            // 5. Aero.
            float v2 = speed * speed;
            if (speed > SimMath.Epsilon)
            {
                SimVec3 dragDir = SimMath.Scale(v.Velocity, -1f / speed);
                force = SimMath.Add(force, SimMath.Scale(dragDir, _cfg.VehAeroDrag * v2));
            }
            force = SimMath.Add(force, SimMath.Scale(up, -_cfg.VehAeroDownforce * v2));

            if (coast)
            {
                float damp = 1f - _cfg.VehCoastDamp * dt;
                if (damp < 0f)
                {
                    damp = 0f;
                }
                v.Velocity = SimMath.Scale(v.Velocity, damp);
                v.AngularVelocity = SimMath.Scale(v.AngularVelocity, damp);
            }

            SimVec3 acc = SimMath.Scale(force, 1f / mass);
            SimVec3 tauBody = SimMath.InverseRotate(q, torque);
            SimVec3 alphaBody = new SimVec3(tauBody.X / ixx, tauBody.Y / iyy, tauBody.Z / izz);
            SimVec3 alpha = SimMath.Rotate(q, alphaBody);

            v.Velocity = SimMath.Add(v.Velocity, SimMath.Scale(acc, dt));
            v.AngularVelocity = SimMath.Add(v.AngularVelocity, SimMath.Scale(alpha, dt));
            v.Position = SimMath.Add(v.Position, SimMath.Scale(v.Velocity, dt));
            v.Orientation = SimMath.IntegrateQuat(v.Orientation, v.AngularVelocity, dt);
        }

        void CollideVehicleWorld(ref VehicleState v, ushort slot)
        {
            SimQuat q = v.Orientation;
            SimVec3 ax = SimMath.Rotate(q, UnitX);
            SimVec3 ay = SimMath.Rotate(q, UnitY);
            SimVec3 az = SimMath.Rotate(q, UnitZ);
            SimVec3 hx = SimMath.Scale(ax, _cfg.VehHalfX);
            SimVec3 hy = SimMath.Scale(ay, _cfg.VehHalfY);
            SimVec3 hz = SimMath.Scale(az, _cfg.VehHalfZ);
            SimVec3 com = SimMath.Add(v.Position, SimMath.Rotate(q, new SimVec3(_cfg.VehComX, _cfg.VehComY, _cfg.VehComZ)));
            BodyInertia(out float ixx, out float iyy, out float izz);
            for (int i = 0; i < _world.PlaneCount; i++)
            {
                SimPlane p = _world.Planes[i];
                SimVec3 n = new SimVec3(p.Nx, p.Ny, p.Nz);
                SimVec3 support = v.Position;
                if (SimMath.Dot(ax, n) > 0f)
                {
                    support = SimMath.Sub(support, hx);
                }
                else
                {
                    support = SimMath.Add(support, hx);
                }
                if (SimMath.Dot(ay, n) > 0f)
                {
                    support = SimMath.Sub(support, hy);
                }
                else
                {
                    support = SimMath.Add(support, hy);
                }
                if (SimMath.Dot(az, n) > 0f)
                {
                    support = SimMath.Sub(support, hz);
                }
                else
                {
                    support = SimMath.Add(support, hz);
                }
                float sd = SimMath.Dot(n, support) - p.D;
                if (sd >= 0f)
                {
                    continue;
                }
                float pen = -sd;
                v.Position = SimMath.Add(v.Position, SimMath.Scale(n, pen));
                com = SimMath.Add(com, SimMath.Scale(n, pen));
                support = SimMath.Add(support, SimMath.Scale(n, pen));
                SimVec3 r = SimMath.Sub(support, com);
                SimVec3 vel = SimMath.Add(v.Velocity, SimMath.Cross(v.AngularVelocity, r));
                float vn = SimMath.Dot(vel, n);
                if (vn < 0f)
                {
                    ApplyImpulse(ref v, com, r, n, vn, ixx, iyy, izz);
                    float closing = -vn;
                    if (closing > _cfg.VehCollisionDamageSpeed)
                    {
                        float dmg = (closing - _cfg.VehCollisionDamageSpeed) * _cfg.VehCollisionDamagePerMs;
                        DamageVehicle(slot, dmg);
                    }
                }
            }
        }

        void CollideVehicles(ushort a, ushort b)
        {
            ref VehicleState va = ref _state.Vehicles[a];
            ref VehicleState vb = ref _state.Vehicles[b];
            if (!va.Occupied || !vb.Occupied)
            {
                return;
            }
            if (!ObbOverlap(in va, in vb, out SimVec3 n, out float pen, out _))
            {
                return;
            }
            float ax = SimMath.Abs(n.X);
            float ay = SimMath.Abs(n.Y);
            float az = SimMath.Abs(n.Z);
            if (az >= ax && az >= ay)
            {
                n = new SimVec3(0f, 0f, SimMath.Sign(n.Z));
            }
            else if (ax >= ay)
            {
                n = new SimVec3(SimMath.Sign(n.X), 0f, 0f);
            }
            else
            {
                n = new SimVec3(0f, SimMath.Sign(n.Y), 0f);
            }
            bool soft = false;
            if (PredictSlot != SimLimits.NoSeat)
            {
                ushort da = GetSeat(in va, 0);
                ushort db = GetSeat(in vb, 0);
                if ((da != PredictSlot && da != SimLimits.NoSeat) || (db != PredictSlot && db != SimLimits.NoSeat))
                {
                    soft = true;
                }
            }
            if (soft)
            {
                float vn = SimMath.Dot(SimMath.Sub(va.Velocity, vb.Velocity), n);
                if (vn < 0f && GetSeat(in va, 0) == PredictSlot)
                {
                    va.Velocity = SimMath.Sub(va.Velocity, SimMath.Scale(n, vn * 0.5f));
                }
                if (vn > 0f && GetSeat(in vb, 0) == PredictSlot)
                {
                    vb.Velocity = SimMath.Add(vb.Velocity, SimMath.Scale(n, vn * 0.5f));
                }
                return;
            }
            float half = pen * 0.5f;
            va.Position = SimMath.Add(va.Position, SimMath.Scale(n, half));
            vb.Position = SimMath.Sub(vb.Position, SimMath.Scale(n, half));
            SimVec3 rel = SimMath.Sub(va.Velocity, vb.Velocity);
            float vn2 = SimMath.Dot(rel, n);
            if (vn2 >= 0f)
            {
                return;
            }
            float e = _cfg.VehRestitution;
            float invM = 1f / _cfg.VehMassKg;
            float k = invM;
            k = k + invM;
            float onePe = 1f;
            onePe = onePe + e;
            float j = -onePe;
            j = j * vn2;
            j = j / k;
            SimVec3 imp = SimMath.Scale(n, j);
            va.Velocity = SimMath.Add(va.Velocity, SimMath.Scale(imp, invM));
            vb.Velocity = SimMath.Sub(vb.Velocity, SimMath.Scale(imp, invM));
            SimVec3 vt = SimMath.Sub(rel, SimMath.Scale(n, vn2));
            float vtLen = SimMath.Length(vt);
            if (vtLen > SimMath.Epsilon)
            {
                float jtMax = _cfg.VehFriction * SimMath.Abs(j);
                float jt = vtLen / k;
                if (jt > jtMax)
                {
                    jt = jtMax;
                }
                SimVec3 tdir = SimMath.Scale(vt, -1f / vtLen);
                SimVec3 fimp = SimMath.Scale(tdir, jt);
                va.Velocity = SimMath.Add(va.Velocity, SimMath.Scale(fimp, invM));
                vb.Velocity = SimMath.Sub(vb.Velocity, SimMath.Scale(fimp, invM));
            }
            va.HardCorrection = true;
            vb.HardCorrection = true;
            va.Sleeping = false;
            vb.Sleeping = false;
            float closing = -vn2;
            if (closing > _cfg.VehCollisionDamageSpeed)
            {
                float dmg = (closing - _cfg.VehCollisionDamageSpeed) * _cfg.VehCollisionDamagePerMs;
                DamageVehicle(a, dmg);
                DamageVehicle(b, dmg);
            }
        }

        bool ObbOverlap(in VehicleState a, in VehicleState b, out SimVec3 n, out float pen, out SimVec3 point)
        {
            n = new SimVec3(0f, 1f, 0f);
            pen = 0f;
            point = a.Position;
            SimVec3[] axA = _obbA;
            SimVec3[] axB = _obbB;
            axA[0] = SimMath.Rotate(a.Orientation, UnitX);
            axA[1] = SimMath.Rotate(a.Orientation, UnitY);
            axA[2] = SimMath.Rotate(a.Orientation, UnitZ);
            axB[0] = SimMath.Rotate(b.Orientation, UnitX);
            axB[1] = SimMath.Rotate(b.Orientation, UnitY);
            axB[2] = SimMath.Rotate(b.Orientation, UnitZ);
            SimVec3 ha = new SimVec3(_cfg.VehHalfX, _cfg.VehHalfY, _cfg.VehHalfZ);
            SimVec3 hb = ha;
            SimVec3 d = SimMath.Sub(b.Position, a.Position);
            float best = 1e9f;
            SimVec3 bestN = n;
            for (int i = 0; i < 3; i++)
            {
                if (!TestAxis(axA[i], d, axA, ha, axB, hb, ref best, ref bestN))
                {
                    return false;
                }
                if (!TestAxis(axB[i], d, axA, ha, axB, hb, ref best, ref bestN))
                {
                    return false;
                }
            }
            for (int i = 0; i < 3; i++)
            {
                for (int j = 0; j < 3; j++)
                {
                    SimVec3 c = SimMath.Cross(axA[i], axB[j]);
                    if (SimMath.LengthSq(c) < 1e-8f)
                    {
                        continue;
                    }
                    c = SimMath.Normalize(c);
                    if (!TestAxis(c, d, axA, ha, axB, hb, ref best, ref bestN))
                    {
                        return false;
                    }
                }
            }
            if (SimMath.Dot(bestN, d) < 0f)
            {
                bestN = SimMath.Scale(bestN, -1f);
            }
            n = bestN;
            pen = best;
            point = SimMath.Add(a.Position, SimMath.Scale(d, 0.5f));
            return true;
        }

        static bool TestAxis(in SimVec3 axis, in SimVec3 d, SimVec3[] axA, SimVec3 ha, SimVec3[] axB, SimVec3 hb, ref float best, ref SimVec3 bestN)
        {
            float a0 = SimMath.Abs(SimMath.Dot(axA[0], axis));
            a0 = a0 * ha.X;
            float a1 = SimMath.Abs(SimMath.Dot(axA[1], axis));
            a1 = a1 * ha.Y;
            float a2 = SimMath.Abs(SimMath.Dot(axA[2], axis));
            a2 = a2 * ha.Z;
            float ra = a0;
            ra = ra + a1;
            ra = ra + a2;
            float b0 = SimMath.Abs(SimMath.Dot(axB[0], axis));
            b0 = b0 * hb.X;
            float b1 = SimMath.Abs(SimMath.Dot(axB[1], axis));
            b1 = b1 * hb.Y;
            float b2 = SimMath.Abs(SimMath.Dot(axB[2], axis));
            b2 = b2 * hb.Z;
            float rb = b0;
            rb = rb + b1;
            rb = rb + b2;
            float dist = SimMath.Abs(SimMath.Dot(d, axis));
            float o = ra;
            o = o + rb;
            o = o - dist;
            if (o < 0f)
            {
                return false;
            }
            if (o < best)
            {
                best = o;
                bestN = axis;
            }
            return true;
        }

        void ApplyImpulse(ref VehicleState v, SimVec3 com, SimVec3 r, SimVec3 n, float vn, float ixx, float iyy, float izz)
        {
            float e = _cfg.VehRestitution;
            float invM = 1f / _cfg.VehMassKg;
            SimVec3 rn = SimMath.Cross(r, n);
            SimVec3 tb = SimMath.InverseRotate(v.Orientation, rn);
            tb = new SimVec3(tb.X / ixx, tb.Y / iyy, tb.Z / izz);
            SimVec3 tw = SimMath.Rotate(v.Orientation, tb);
            SimVec3 kterm = SimMath.Cross(tw, r);
            float k = invM + SimMath.Dot(n, kterm);
            if (k < SimMath.Epsilon)
            {
                return;
            }
            float j = -(1f + e) * vn / k;
            SimVec3 imp = SimMath.Scale(n, j);
            v.Velocity = SimMath.Add(v.Velocity, SimMath.Scale(imp, invM));
            SimVec3 tau = SimMath.Cross(r, imp);
            SimVec3 ab = SimMath.InverseRotate(v.Orientation, tau);
            ab = new SimVec3(ab.X / ixx, ab.Y / iyy, ab.Z / izz);
            v.AngularVelocity = SimMath.Add(v.AngularVelocity, SimMath.Rotate(v.Orientation, ab));
            SimVec3 vt = SimMath.Sub(SimMath.Add(v.Velocity, SimMath.Cross(v.AngularVelocity, r)), SimMath.Scale(n, SimMath.Dot(SimMath.Add(v.Velocity, SimMath.Cross(v.AngularVelocity, r)), n)));
            float vtLen = SimMath.Length(vt);
            if (vtLen > SimMath.Epsilon)
            {
                SimVec3 tdir = SimMath.Scale(vt, -1f / vtLen);
                float jtMax = _cfg.VehFriction * SimMath.Abs(j);
                float jt = vtLen / invM;
                if (jt > jtMax)
                {
                    jt = jtMax;
                }
                SimVec3 fimp = SimMath.Scale(tdir, jt);
                v.Velocity = SimMath.Add(v.Velocity, SimMath.Scale(fimp, invM));
                SimVec3 tauf = SimMath.Cross(r, fimp);
                SimVec3 af = SimMath.InverseRotate(v.Orientation, tauf);
                af = new SimVec3(af.X / ixx, af.Y / iyy, af.Z / izz);
                v.AngularVelocity = SimMath.Add(v.AngularVelocity, SimMath.Rotate(v.Orientation, af));
            }
            v.Sleeping = false;
        }

        void DamageVehicle(ushort slot, float dmg)
        {
            ref VehicleState v = ref _state.Vehicles[slot];
            if (!v.Occupied)
            {
                return;
            }
            v.Hp = v.Hp - dmg;
            if (v.Hp <= 0f)
            {
                v.Hp = 0f;
                ExplodeVehicle(slot);
            }
        }

        void ExplodeVehicle(ushort slot)
        {
            ref VehicleState v = ref _state.Vehicles[slot];
            SimVec3 c = v.Position;
            float radius = _cfg.VehExplodeRadiusM;
            for (int a = 0; a < _state.ActivePlayerCount; a++)
            {
                ushort ps = _state.ActivePlayerSlots[a];
                ref PlayerState p = ref _state.Players[ps];
                if (!p.Occupied || p.Hp <= 0f)
                {
                    continue;
                }
                SimVec3 d = SimMath.Sub(p.Position, c);
                float dist = SimMath.Length(d);
                if (dist > radius)
                {
                    continue;
                }
                float t = 1f - dist / radius;
                if (t < 0f)
                {
                    t = 0f;
                }
                float dmg = _cfg.VehExplodeDamage * t;
                p.Hp = p.Hp - dmg;
                if (p.Hp <= 0f)
                {
                    p.Hp = 0f;
                    p.MoveState = MoveState.Dead;
                    p.SeatVehicleSlot = SimLimits.NoSeat;
                    PushEvent(SimEventKind.Died, ps, 0f);
                }
            }
            PushEvent(SimEventKind.VehicleDestroyed, slot, 0f);
            DespawnVehicle(slot);
        }

        void EjectAll(ushort vehicleSlot, bool damage)
        {
            ref VehicleState v = ref _state.Vehicles[vehicleSlot];
            for (int i = 0; i < 4; i++)
            {
                ushort p = GetSeat(in v, i);
                if (p == SimLimits.NoSeat)
                {
                    continue;
                }
                _state.Players[p].SeatVehicleSlot = SimLimits.NoSeat;
                _state.Players[p].SeatIndex = 4;
                _state.Players[p].Position = WorldPoint(in v, ExitLocal(i));
                if (damage)
                {
                    _state.Players[p].BlockDriverSeat = true;
                }
            }
        }

        void SyncSeatedPlayers()
        {
            for (int a = 0; a < _state.ActivePlayerCount; a++)
            {
                ushort slot = _state.ActivePlayerSlots[a];
                ref PlayerState p = ref _state.Players[slot];
                if (p.SeatVehicleSlot == SimLimits.NoSeat)
                {
                    continue;
                }
                ushort vs = p.SeatVehicleSlot;
                if (vs >= SimLimits.MaxVehicles || !_state.Vehicles[vs].Occupied)
                {
                    continue;
                }
                ref VehicleState v = ref _state.Vehicles[vs];
                SnapPlayerToSeat(ref p, in v);
                p.MoveState = MoveState.Seated;
                if (p.Grounded && p.BlockDriverSeat)
                {
                    p.BlockDriverSeat = false;
                }
            }
        }

        void SnapPlayerToSeat(ref PlayerState p, in VehicleState v)
        {
            p.Position = WorldPoint(in v, SeatLocal(p.SeatIndex));
            SimVec3 r = SimMath.Sub(p.Position, v.Position);
            p.Velocity = SimMath.Add(v.Velocity, SimMath.Cross(v.AngularVelocity, r));
            p.Grounded = true;
        }

        static void AddForceAt(ref SimVec3 force, ref SimVec3 torque, SimVec3 com, SimVec3 point, SimVec3 f)
        {
            force = SimMath.Add(force, f);
            SimVec3 r = SimMath.Sub(point, com);
            torque = SimMath.Add(torque, SimMath.Cross(r, f));
        }

        float SlipShape(float slip)
        {
            float peak = _cfg.VehSlipPeak;
            float plat = _cfg.VehSlipPlateau;
            if (slip <= peak)
            {
                return slip / SimMath.Max(peak, SimMath.Epsilon);
            }
            if (slip <= plat)
            {
                return 1f;
            }
            float t = (slip - plat) / SimMath.Max(plat, SimMath.Epsilon);
            t = SimMath.Clamp01(t);
            return 1f - 0.3f * t;
        }

        void BodyInertia(out float ixx, out float iyy, out float izz)
        {
            float m = _cfg.VehMassKg;
            float w = _cfg.VehHalfX * 2f;
            float h = _cfg.VehHalfY * 2f;
            float l = _cfg.VehHalfZ * 2f;
            float k = m / 12f;
            ixx = k * (h * h + l * l);
            iyy = k * (w * w + l * l) * _cfg.VehYawInertiaScale;
            izz = k * (w * w + h * h);
        }

        SimVec3 WheelLocal(int i)
        {
            float x = _cfg.VehTrackM * 0.5f;
            float z = _cfg.VehWheelbaseM * 0.5f;
            float y = _cfg.VehWheelAttachY;
            if (i == 0)
            {
                return new SimVec3(-x, y, z);
            }
            if (i == 1)
            {
                return new SimVec3(x, y, z);
            }
            if (i == 2)
            {
                return new SimVec3(-x, y, -z);
            }
            return new SimVec3(x, y, -z);
        }

        SimVec3 SeatLocal(int i)
        {
            if (i == 0)
            {
                return new SimVec3(_cfg.Seat0X, _cfg.Seat0Y, _cfg.Seat0Z);
            }
            if (i == 1)
            {
                return new SimVec3(_cfg.Seat1X, _cfg.Seat1Y, _cfg.Seat1Z);
            }
            if (i == 2)
            {
                return new SimVec3(_cfg.Seat2X, _cfg.Seat2Y, _cfg.Seat2Z);
            }
            return new SimVec3(_cfg.Seat3X, _cfg.Seat3Y, _cfg.Seat3Z);
        }

        SimVec3 EnterLocal(int i)
        {
            if (i == 0)
            {
                return new SimVec3(_cfg.Enter0X, _cfg.Enter0Y, _cfg.Enter0Z);
            }
            if (i == 1)
            {
                return new SimVec3(_cfg.Enter1X, _cfg.Enter1Y, _cfg.Enter1Z);
            }
            if (i == 2)
            {
                return new SimVec3(_cfg.Enter2X, _cfg.Enter2Y, _cfg.Enter2Z);
            }
            return new SimVec3(_cfg.Enter3X, _cfg.Enter3Y, _cfg.Enter3Z);
        }

        SimVec3 ExitLocal(int i)
        {
            if (i == 0)
            {
                return new SimVec3(_cfg.Exit0X, _cfg.Exit0Y, _cfg.Exit0Z);
            }
            if (i == 1)
            {
                return new SimVec3(_cfg.Exit1X, _cfg.Exit1Y, _cfg.Exit1Z);
            }
            if (i == 2)
            {
                return new SimVec3(_cfg.Exit2X, _cfg.Exit2Y, _cfg.Exit2Z);
            }
            return new SimVec3(_cfg.Exit3X, _cfg.Exit3Y, _cfg.Exit3Z);
        }

        static SimVec3 WorldPoint(in VehicleState v, SimVec3 local)
        {
            return SimMath.Add(v.Position, SimMath.Rotate(v.Orientation, local));
        }

        public static ushort GetSeat(in VehicleState v, int i)
        {
            if (i == 0)
            {
                return v.Seat0;
            }
            if (i == 1)
            {
                return v.Seat1;
            }
            if (i == 2)
            {
                return v.Seat2;
            }
            return v.Seat3;
        }

        static void SetSeat(ref VehicleState v, int i, ushort player)
        {
            if (i == 0)
            {
                v.Seat0 = player;
            }
            else if (i == 1)
            {
                v.Seat1 = player;
            }
            else if (i == 2)
            {
                v.Seat2 = player;
            }
            else
            {
                v.Seat3 = player;
            }
        }

        void InsertActiveVehicle(ushort slot)
        {
            int i = 0;
            while (i < _state.ActiveVehicleCount && _state.ActiveVehicleSlots[i] < slot)
            {
                i++;
            }
            if (i < _state.ActiveVehicleCount && _state.ActiveVehicleSlots[i] == slot)
            {
                return;
            }
            for (int j = _state.ActiveVehicleCount; j > i; j--)
            {
                _state.ActiveVehicleSlots[j] = _state.ActiveVehicleSlots[j - 1];
            }
            _state.ActiveVehicleSlots[i] = slot;
            _state.ActiveVehicleCount++;
        }

        void RemoveActiveVehicle(ushort slot)
        {
            int i = 0;
            while (i < _state.ActiveVehicleCount && _state.ActiveVehicleSlots[i] != slot)
            {
                i++;
            }
            if (i >= _state.ActiveVehicleCount)
            {
                return;
            }
            for (int j = i; j < _state.ActiveVehicleCount - 1; j++)
            {
                _state.ActiveVehicleSlots[j] = _state.ActiveVehicleSlots[j + 1];
            }
            _state.ActiveVehicleCount--;
        }
    }
}
