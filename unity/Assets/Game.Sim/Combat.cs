using Game.Sim.Data;

namespace Game.Sim
{
    public sealed partial class Simulation
    {
        public bool ApplyDamage = true;
        public bool EventsReplayed;
        public HitboxHistory HitboxHist = new HitboxHistory();
        public readonly byte[] InterpDelay = new byte[SimLimits.MaxPlayers];
        public readonly ushort[] RttTicks = new ushort[SimLimits.MaxPlayers];
        public int LagCompRejected;

        struct TraceHit
        {
            public bool Hit;
            public float T;
            public HitZone Zone;
            public byte Kind; // 0 world 1 player 2 vehicle 3 prop
            public ushort Slot;
            public SimVec3 Pos;
            public SimVec3 N;
        }

        public void SpawnProp(ushort slot, SimVec3 position, SimVec3 half, float hp)
        {
            if (slot >= SimLimits.MaxProps)
            {
                return;
            }
            ref PropState r = ref _state.Props[slot];
            if (r.Occupied)
            {
                DespawnProp(slot);
                r = ref _state.Props[slot];
            }
            ushort gen = (ushort)(r.Generation + 1);
            if (gen == 0)
            {
                gen = 1;
            }
            r = default;
            r.Occupied = true;
            r.Generation = gen;
            r.Id = new EntityId(SimLimits.PropEntityId(slot), gen);
            r.Position = position;
            r.Half = half;
            r.Hp = hp > 0f ? hp : _cfg.PropMaxHp;
            InsertActiveGeneric(ref _state.ActivePropCount, _state.ActivePropSlots, slot, SimLimits.MaxProps);
        }

        public void DespawnProp(ushort slot)
        {
            if (slot >= SimLimits.MaxProps)
            {
                return;
            }
            ref PropState r = ref _state.Props[slot];
            if (!r.Occupied)
            {
                return;
            }
            ushort gen = r.Generation;
            r = default;
            r.Generation = gen;
            RemoveActiveGeneric(ref _state.ActivePropCount, _state.ActivePropSlots, slot);
        }

        void StepCombat()
        {
            for (int a = 0; a < _state.ActivePlayerCount; a++)
            {
                ushort slot = _state.ActivePlayerSlots[a];
                InputCommand cmd = default;
                bool has = _hasInput[slot];
                if (has)
                {
                    cmd = _cmdBySlot[slot];
                }
                StepWeapon(slot, cmd, has);
            }
            StepProjectiles();
        }

        void StepWeapon(ushort slot, InputCommand cmd, bool has)
        {
            ref PlayerState p = ref _state.Players[slot];
            if (!p.Occupied || p.MoveState == MoveState.Dead || p.Hp <= 0f)
            {
                return;
            }
            if (p.FireCooldown > 0)
            {
                p.FireCooldown--;
            }
            if (p.ReloadRemain > 0)
            {
                p.ReloadRemain--;
                if (p.ReloadRemain == 0)
                {
                    SetAmmo(ref p, p.WeaponId, (byte)_cfg.WpnMag[p.WeaponId]);
                }
            }
            if (p.BloomShots > 0 && (!has || (cmd.Buttons & ButtonFlags.Fire) == 0))
            {
                p.BloomShots--;
            }
            if (has)
            {
                byte w = cmd.WeaponSlot;
                if (w > 3)
                {
                    w = 3;
                }
                if (w != p.WeaponId)
                {
                    p.WeaponId = w;
                    p.ReloadRemain = 0;
                    p.BloomShots = 0;
                }
            }
            if (!has)
            {
                return;
            }
            if ((cmd.Buttons & ButtonFlags.Reload) != 0 && p.ReloadRemain == 0)
            {
                byte mag = (byte)_cfg.WpnMag[p.WeaponId];
                if (GetAmmo(in p, p.WeaponId) < mag)
                {
                    StartReload(ref p);
                }
            }
            if ((cmd.Buttons & ButtonFlags.Fire) == 0)
            {
                return;
            }
            if (!CanFireFromSeat(in p))
            {
                return;
            }
            if (p.ReloadRemain > 0 || p.FireCooldown > 0)
            {
                return;
            }
            byte ammo = GetAmmo(in p, p.WeaponId);
            if (ammo == 0)
            {
                StartReload(ref p);
                return;
            }
            FireWeapon(slot, ref p, cmd);
        }

        bool CanFireFromSeat(in PlayerState p)
        {
            if (p.SeatVehicleSlot == SimLimits.NoSeat)
            {
                return true;
            }
            if (p.SeatIndex == 0)
            {
                return false;
            }
            ushort vs = p.SeatVehicleSlot;
            if (vs >= SimLimits.MaxVehicles || !_state.Vehicles[vs].Occupied)
            {
                return true;
            }
            SimVec3 aim = SimMath.AimDir(p.Yaw, p.Pitch);
            aim = new SimVec3(aim.X, 0f, aim.Z);
            aim = SimMath.Normalize(aim);
            SimVec3 vfwd = SimMath.Rotate(_state.Vehicles[vs].Orientation, UnitZ);
            vfwd = new SimVec3(vfwd.X, 0f, vfwd.Z);
            vfwd = SimMath.Normalize(vfwd);
            SimVec3 vright = SimMath.Rotate(_state.Vehicles[vs].Orientation, UnitX);
            vright = new SimVec3(vright.X, 0f, vright.Z);
            vright = SimMath.Normalize(vright);
            float side = SimMath.Abs(SimMath.Dot(aim, vright));
            float lim = SimMath.Cos(SimMath.DegToRad(_cfg.PassengerFireDeg));
            _ = vfwd;
            return side >= lim;
        }

        void StartReload(ref PlayerState p)
        {
            int w = p.WeaponId;
            float s = _cfg.WpnReloadS[w];
            int ticks = (int)(s / _dt + 0.999f);
            if (ticks < 1)
            {
                ticks = 1;
            }
            p.ReloadRemain = (ushort)ticks;
        }

        void FireWeapon(ushort slot, ref PlayerState p, in InputCommand cmd)
        {
            int w = p.WeaponId;
            byte ammo = GetAmmo(in p, p.WeaponId);
            ammo--;
            SetAmmo(ref p, p.WeaponId, ammo);
            int rpm = (int)_cfg.WpnRpm[w];
            if (rpm < 1)
            {
                rpm = 1;
            }
            int hz = _cfg.TickHz > 0 ? _cfg.TickHz : 60;
            int cd = (hz * 60 + rpm - 1) / rpm;
            p.FireCooldown = (ushort)cd;
            p.ShotIndex++;
            if (p.BloomShots < 255)
            {
                p.BloomShots++;
            }
            SimVec3 origin = Muzzle(in p);
            SimVec3 aim = SimMath.AimDir(p.Yaw, p.Pitch);
            PushCombat(SimEventKind.Shot, slot, 0, 0f, (byte)w, 0, p.ShotIndex, origin, aim);
            if (_cfg.WpnProjectile[w] != 0)
            {
                if (ApplyDamage)
                {
                    SpawnProjectile(slot, p.ShotIndex, (byte)w, origin, SimMath.Scale(aim, _cfg.WpnProjSpeed[w]));
                }
                return;
            }
            int pellets = _cfg.WpnPellets[w];
            if (pellets < 1)
            {
                pellets = 1;
            }
            uint rewind = ResolveRewind(slot, unchecked((uint)cmd.Tick));
            for (int i = 0; i < pellets; i++)
            {
                SimVec3 dir = SpreadDir(aim, slot, p.ShotIndex, (uint)i, w, p.BloomShots);
                TraceHit hit = TraceShot(origin, dir, _cfg.WpnRangeM[w], slot, rewind);
                if (!hit.Hit)
                {
                    continue;
                }
                if (!ApplyDamage)
                {
                    continue;
                }
                PushCombat(SimEventKind.Impact, slot, hit.Slot, 0f, (byte)w, (byte)hit.Zone, p.ShotIndex, hit.Pos, hit.N);
                float dmg = HitscanDamage(w, hit.T * _cfg.WpnRangeM[w], hit.Zone);
                ApplyTraceDamage(slot, in hit, dmg, (byte)w, p.ShotIndex);
            }
        }

        uint ResolveRewind(ushort shooter, uint shotTick)
        {
            uint cur = unchecked((uint)_state.Tick);
            uint maxR = (uint)_cfg.MaxRewindTicks;
            if (maxR < 1)
            {
                maxR = 15;
            }
            uint interp = InterpDelay[shooter];
            if (interp > 20)
            {
                interp = 20;
            }
            uint rttHalf = (uint)((RttTicks[shooter] + 1) / 2);
            uint lag = interp + rttHalf;
            uint est = cur;
            if (cur > lag)
            {
                est = cur - lag;
            }
            else
            {
                est = 0;
            }
            uint claimed = shotTick;
            if (shotTick > lag)
            {
                claimed = shotTick - lag;
            }
            else
            {
                claimed = 0;
            }
            uint use = claimed;
            int d = (int)claimed - (int)est;
            if (d < 0)
            {
                d = -d;
            }
            if (d > 5)
            {
                use = est;
                LagCompRejected++;
            }
            if (cur > maxR && use < cur - maxR)
            {
                use = cur - maxR;
            }
            if (use > cur)
            {
                use = cur;
            }
            return use;
        }

        SimVec3 SpreadDir(SimVec3 aim, ushort slot, uint shotIndex, uint pellet, int weapon, byte bloom)
        {
            float smin = SimMath.DegToRad(_cfg.WpnSpreadMinDeg[weapon]);
            float smax = SimMath.DegToRad(_cfg.WpnSpreadMaxDeg[weapon]);
            float t = 0f;
            int bs = _cfg.BloomShots;
            if (bs < 1)
            {
                bs = 1;
            }
            if (bloom > 1)
            {
                t = (bloom - 1) / (float)bs;
                if (t > 1f)
                {
                    t = 1f;
                }
            }
            float spread = SimMath.Lerp(smin, smax, t);
            ulong seed = (ulong)_state.Players[slot].PlayerSeed * 0x9E3779B97F4A7C15UL;
            seed = seed + shotIndex;
            var rng = Pcg32.Seed(seed, pellet + 1UL);
            float u = rng.NextFloat01();
            float v = rng.NextFloat01();
            float az = v * SimMath.Tau;
            float r = SimMath.Tan(spread) * SimMath.Sqrt(u);
            SimVec3 up = SimMath.Abs(aim.Y) > 0.9f ? UnitX : UnitY;
            SimVec3 right = SimMath.Normalize(SimMath.Cross(up, aim));
            up = SimMath.Cross(aim, right);
            SimVec3 off = SimMath.Add(SimMath.Scale(right, SimMath.Cos(az) * r), SimMath.Scale(up, SimMath.Sin(az) * r));
            return SimMath.Normalize(SimMath.Add(aim, off));
        }

        SimVec3 Muzzle(in PlayerState p)
        {
            SimVec3 fwd = SimMath.AimDir(p.Yaw, p.Pitch);
            SimVec3 o = p.Position;
            o.Y = o.Y + _cfg.MuzzleY;
            return SimMath.Add(o, SimMath.Scale(fwd, _cfg.MuzzleFwd));
        }

        TraceHit TraceShot(SimVec3 origin, SimVec3 dir, float range, ushort shooter, uint rewind)
        {
            TraceHit best = default;
            best.T = 2f;
            SimVec3 nd = SimMath.Normalize(dir);
            HitInfo world = _world.Raycast(origin, nd, range);
            if (world.Hit && world.T < best.T)
            {
                best.Hit = true;
                best.T = world.T;
                best.Kind = 0;
                best.Zone = HitZone.World;
                best.N = new SimVec3(world.Nx, world.Ny, world.Nz);
                best.Pos = SimMath.Add(origin, SimMath.Scale(nd, world.T * range));
            }
            bool useHist = rewind < unchecked((uint)_state.Tick);
            HitboxHistory.Frame frame = default;
            if (useHist)
            {
                useHist = HitboxHist.TryGet(rewind, out frame);
            }
            TracePlayers(origin, nd, range, shooter, useHist, frame, ref best);
            TraceVehicles(origin, nd, range, useHist, frame, ref best);
            TraceProps(origin, nd, range, useHist, frame, ref best);
            return best;
        }

        void TracePlayers(SimVec3 origin, SimVec3 nd, float range, ushort shooter, bool useHist, HitboxHistory.Frame frame, ref TraceHit best)
        {
            for (int i = 0; i < SimLimits.MaxPlayers; i++)
            {
                if (i == shooter)
                {
                    continue;
                }
                SimVec3 pos;
                float yaw;
                bool occ;
                bool dead;
                if (useHist)
                {
                    occ = frame.POcc[i];
                    dead = frame.PDead[i];
                    pos = frame.PPos[i];
                    yaw = frame.PYaw[i];
                }
                else
                {
                    ref PlayerState p = ref _state.Players[i];
                    occ = p.Occupied;
                    dead = p.MoveState == MoveState.Dead || p.Hp <= 0f;
                    pos = p.Position;
                    yaw = p.Yaw;
                }
                if (!occ || dead)
                {
                    continue;
                }
                TryPlayerHitboxes(origin, nd, range, pos, yaw, (ushort)i, ref best);
            }
        }

        void TryPlayerHitboxes(SimVec3 origin, SimVec3 nd, float range, SimVec3 pos, float yaw, ushort slot, ref TraceHit best)
        {
            ConsiderCap(origin, nd, range, pos, yaw, new SimVec3(0f, _cfg.HbHeadY, 0f), _cfg.HbHeadH, _cfg.HbHeadR, HitZone.Head, slot, ref best);
            ConsiderCap(origin, nd, range, pos, yaw, new SimVec3(0f, _cfg.HbTorsoY, 0f), _cfg.HbTorsoH, _cfg.HbTorsoR, HitZone.Torso, slot, ref best);
            ConsiderCap(origin, nd, range, pos, yaw, new SimVec3(-_cfg.HbArmX, _cfg.HbArmY, 0f), _cfg.HbArmH, _cfg.HbArmR, HitZone.Limb, slot, ref best);
            ConsiderCap(origin, nd, range, pos, yaw, new SimVec3(_cfg.HbArmX, _cfg.HbArmY, 0f), _cfg.HbArmH, _cfg.HbArmR, HitZone.Limb, slot, ref best);
            ConsiderCap(origin, nd, range, pos, yaw, new SimVec3(-_cfg.HbLegX, _cfg.HbLegY, 0f), _cfg.HbLegH, _cfg.HbLegR, HitZone.Limb, slot, ref best);
            ConsiderCap(origin, nd, range, pos, yaw, new SimVec3(_cfg.HbLegX, _cfg.HbLegY, 0f), _cfg.HbLegH, _cfg.HbLegR, HitZone.Limb, slot, ref best);
        }

        void ConsiderCap(SimVec3 origin, SimVec3 nd, float range, SimVec3 pos, float yaw, SimVec3 local, float height, float rad, HitZone zone, ushort slot, ref TraceHit best)
        {
            SimVec3 c = SimMath.Add(pos, SimMath.YawRotate(local, yaw));
            float hh = height * 0.5f;
            SimVec3 a = new SimVec3(c.X, c.Y - hh, c.Z);
            SimVec3 b = new SimVec3(c.X, c.Y + hh, c.Z);
            if (!Hitboxes.RayCapsule(origin, nd, range, a, b, rad, out float t))
            {
                return;
            }
            if (t >= best.T)
            {
                return;
            }
            best.Hit = true;
            best.T = t;
            best.Kind = 1;
            best.Slot = slot;
            best.Zone = zone;
            best.Pos = SimMath.Add(origin, SimMath.Scale(nd, t * range));
            best.N = SimMath.Normalize(SimMath.Sub(best.Pos, c));
        }

        void TraceVehicles(SimVec3 origin, SimVec3 nd, float range, bool useHist, HitboxHistory.Frame frame, ref TraceHit best)
        {
            SimVec3 half = new SimVec3(_cfg.VehHalfX, _cfg.VehHalfY, _cfg.VehHalfZ);
            for (int i = 0; i < SimLimits.MaxVehicles; i++)
            {
                SimVec3 pos;
                SimQuat ori;
                bool occ;
                if (useHist)
                {
                    occ = frame.VOcc[i];
                    pos = frame.VPos[i];
                    ori = frame.VOri[i];
                }
                else
                {
                    ref VehicleState v = ref _state.Vehicles[i];
                    occ = v.Occupied;
                    pos = v.Position;
                    ori = v.Orientation;
                }
                if (!occ)
                {
                    continue;
                }
                if (Hitboxes.RayObb(origin, nd, range, pos, ori, half, out float t) && t < best.T)
                {
                    best.Hit = true;
                    best.T = t;
                    best.Kind = 2;
                    best.Slot = (ushort)i;
                    best.Zone = HitZone.VehicleBody;
                    best.Pos = SimMath.Add(origin, SimMath.Scale(nd, t * range));
                    best.N = SimMath.Rotate(ori, UnitY);
                }
                for (int w = 0; w < 4; w++)
                {
                    SimVec3 wp = SimMath.Add(pos, SimMath.Rotate(ori, WheelLocal(w)));
                    if (Hitboxes.RaySphere(origin, nd, range, wp, _cfg.VehWheelRadiusM, out float tw) && tw < best.T)
                    {
                        best.Hit = true;
                        best.T = tw;
                        best.Kind = 2;
                        best.Slot = (ushort)i;
                        best.Zone = HitZone.VehicleWheel;
                        best.Pos = SimMath.Add(origin, SimMath.Scale(nd, tw * range));
                        best.N = SimMath.Normalize(SimMath.Sub(best.Pos, wp));
                    }
                }
            }
        }

        void TraceProps(SimVec3 origin, SimVec3 nd, float range, bool useHist, HitboxHistory.Frame frame, ref TraceHit best)
        {
            for (int i = 0; i < SimLimits.MaxProps; i++)
            {
                SimVec3 pos;
                SimVec3 half;
                bool occ;
                if (useHist)
                {
                    occ = frame.ROcc != null && frame.ROcc[i];
                    pos = frame.RPos[i];
                    half = frame.RHalf[i];
                }
                else
                {
                    ref PropState r = ref _state.Props[i];
                    occ = r.Occupied;
                    pos = r.Position;
                    half = r.Half;
                }
                if (!occ)
                {
                    continue;
                }
                if (!Hitboxes.RayAabb(origin, nd, range, pos, half, out float t) || t >= best.T)
                {
                    continue;
                }
                best.Hit = true;
                best.T = t;
                best.Kind = 3;
                best.Slot = (ushort)i;
                best.Zone = HitZone.Prop;
                best.Pos = SimMath.Add(origin, SimMath.Scale(nd, t * range));
                best.N = UnitY;
            }
        }

        float HitscanDamage(int weapon, float dist, HitZone zone)
        {
            float range = _cfg.WpnRangeM[weapon];
            float dmg = _cfg.WpnDamage[weapon];
            float start = _cfg.FalloffStart * range;
            if (dist > start && range > SimMath.Epsilon)
            {
                float u = (dist - start) / (range - start);
                if (u > 1f)
                {
                    u = 1f;
                }
                float s = 1f - u;
                s = s + u * _cfg.FalloffMin;
                dmg = dmg * s;
            }
            if (zone == HitZone.Head)
            {
                dmg = dmg * _cfg.MulHead;
            }
            else if (zone == HitZone.Limb)
            {
                dmg = dmg * _cfg.MulLimb;
            }
            else if (zone == HitZone.VehicleWheel)
            {
                dmg = dmg * _cfg.MulWheel;
            }
            return dmg;
        }

        void ApplyTraceDamage(ushort shooter, in TraceHit hit, float dmg, byte weapon, uint shotIndex)
        {
            if (hit.Kind == 1)
            {
                HurtPlayer(hit.Slot, dmg, shooter, weapon, hit.Zone, shotIndex);
            }
            else if (hit.Kind == 2)
            {
                DamageVehicle(hit.Slot, dmg);
                PushCombat(SimEventKind.HitConfirm, shooter, SimLimits.VehicleEntityId(hit.Slot), dmg, weapon, (byte)hit.Zone, shotIndex, hit.Pos, hit.N);
            }
            else if (hit.Kind == 3)
            {
                HurtProp(hit.Slot, dmg);
                PushCombat(SimEventKind.HitConfirm, shooter, SimLimits.PropEntityId(hit.Slot), dmg, weapon, (byte)HitZone.Prop, shotIndex, hit.Pos, hit.N);
            }
        }

        void HurtPlayer(ushort slot, float dmg, ushort shooter, byte weapon, HitZone zone, uint shotIndex)
        {
            ref PlayerState p = ref _state.Players[slot];
            if (!p.Occupied || p.Hp <= 0f)
            {
                return;
            }
            p.Hp = p.Hp - dmg;
            PushCombat(SimEventKind.HitConfirm, shooter, slot, dmg, weapon, (byte)zone, shotIndex, p.Position, UnitY);
            if (p.Hp <= 0f)
            {
                p.Hp = 0f;
                p.MoveState = MoveState.Dead;
                p.Velocity = new SimVec3(0f, 0f, 0f);
                if (p.SeatVehicleSlot != SimLimits.NoSeat)
                {
                    TryExitVehicle(slot);
                }
                PushCombat(SimEventKind.Died, slot, shooter, 0f, weapon, (byte)zone, shotIndex, p.Position, default);
            }
        }

        void HurtProp(ushort slot, float dmg)
        {
            if (slot >= SimLimits.MaxProps)
            {
                return;
            }
            ref PropState r = ref _state.Props[slot];
            if (!r.Occupied)
            {
                return;
            }
            r.Hp = r.Hp - dmg;
            if (r.Hp <= 0f)
            {
                r.Hp = 0f;
                PushCombat(SimEventKind.PropDestroyed, slot, 0, 0f, 0, (byte)HitZone.Prop, 0, r.Position, default);
                DespawnProp(slot);
            }
        }

        void SpawnProjectile(ushort shooter, uint shotIndex, byte weapon, SimVec3 pos, SimVec3 vel)
        {
            ushort slot = 0xFFFF;
            for (ushort i = 0; i < SimLimits.MaxProjectiles; i++)
            {
                if (!_state.Projectiles[i].Occupied)
                {
                    slot = i;
                    break;
                }
            }
            if (slot == 0xFFFF)
            {
                return;
            }
            ref ProjectileState pr = ref _state.Projectiles[slot];
            ushort gen = (ushort)(pr.Generation + 1);
            if (gen == 0)
            {
                gen = 1;
            }
            pr = default;
            pr.Occupied = true;
            pr.Generation = gen;
            pr.Id = new EntityId(SimLimits.ProjectileEntityId(slot), gen);
            pr.Shooter = shooter;
            pr.ShotIndex = shotIndex;
            pr.WeaponId = weapon;
            pr.Position = pos;
            pr.Velocity = vel;
            pr.LifeTicks = 300;
            InsertActiveGeneric(ref _state.ActiveProjectileCount, _state.ActiveProjectileSlots, slot, SimLimits.MaxProjectiles);
        }

        void DespawnProjectile(ushort slot)
        {
            ref ProjectileState pr = ref _state.Projectiles[slot];
            if (!pr.Occupied)
            {
                return;
            }
            ushort gen = pr.Generation;
            pr = default;
            pr.Generation = gen;
            RemoveActiveGeneric(ref _state.ActiveProjectileCount, _state.ActiveProjectileSlots, slot);
        }

        void StepProjectiles()
        {
            for (int a = _state.ActiveProjectileCount - 1; a >= 0; a--)
            {
                ushort slot = _state.ActiveProjectileSlots[a];
                ref ProjectileState pr = ref _state.Projectiles[slot];
                if (!pr.Occupied)
                {
                    continue;
                }
                if (pr.LifeTicks == 0)
                {
                    DespawnProjectile(slot);
                    continue;
                }
                pr.LifeTicks--;
                SimVec3 disp = SimMath.Scale(pr.Velocity, _dt);
                float dist = SimMath.Length(disp);
                SimVec3 nd = dist > SimMath.Epsilon ? SimMath.Scale(disp, 1f / dist) : UnitZ;
                TraceHit hit = TraceShot(pr.Position, nd, dist < SimMath.Epsilon ? SimMath.Epsilon : dist, pr.Shooter, unchecked((uint)_state.Tick));
                if (hit.Hit)
                {
                    SimVec3 at = hit.Pos;
                    ExplodeAt(at, _cfg.WpnExplodeRadiusM[pr.WeaponId], _cfg.WpnExplodeDamage[pr.WeaponId], pr.Shooter, pr.WeaponId, pr.ShotIndex);
                    DespawnProjectile(slot);
                    continue;
                }
                pr.Position = SimMath.Add(pr.Position, disp);
            }
        }

        void ExplodeAt(SimVec3 c, float radius, float dmg0, ushort shooter, byte weapon, uint shotIndex)
        {
            PushCombat(SimEventKind.Explosion, shooter, 0, radius, weapon, 0, shotIndex, c, default);
            if (!ApplyDamage || radius < SimMath.Epsilon)
            {
                return;
            }
            for (int a = 0; a < _state.ActivePlayerCount; a++)
            {
                ushort ps = _state.ActivePlayerSlots[a];
                ref PlayerState p = ref _state.Players[ps];
                if (!p.Occupied || p.Hp <= 0f)
                {
                    continue;
                }
                float dist = SimMath.Length(SimMath.Sub(p.Position, c));
                if (dist > radius)
                {
                    continue;
                }
                float t = 1f - dist / radius;
                HurtPlayer(ps, dmg0 * t, shooter, weapon, HitZone.Torso, shotIndex);
            }
            for (int a = 0; a < _state.ActiveVehicleCount; a++)
            {
                ushort vs = _state.ActiveVehicleSlots[a];
                ref VehicleState v = ref _state.Vehicles[vs];
                float dist = SimMath.Length(SimMath.Sub(v.Position, c));
                if (dist > radius)
                {
                    continue;
                }
                float t = 1f - dist / radius;
                DamageVehicle(vs, dmg0 * t);
            }
            for (int a = _state.ActivePropCount - 1; a >= 0; a--)
            {
                ushort rs = _state.ActivePropSlots[a];
                ref PropState r = ref _state.Props[rs];
                float dist = SimMath.Length(SimMath.Sub(r.Position, c));
                if (dist > radius)
                {
                    continue;
                }
                float t = 1f - dist / radius;
                HurtProp(rs, dmg0 * t);
            }
        }

        static byte GetAmmo(in PlayerState p, byte w)
        {
            if (w == 1)
            {
                return p.Ammo1;
            }
            if (w == 2)
            {
                return p.Ammo2;
            }
            if (w == 3)
            {
                return p.Ammo3;
            }
            return p.Ammo0;
        }

        static void SetAmmo(ref PlayerState p, byte w, byte n)
        {
            if (w == 1)
            {
                p.Ammo1 = n;
            }
            else if (w == 2)
            {
                p.Ammo2 = n;
            }
            else if (w == 3)
            {
                p.Ammo3 = n;
            }
            else
            {
                p.Ammo0 = n;
            }
        }

        void PushCombat(SimEventKind kind, ushort slot, ushort target, float amount, byte weapon, byte zone, uint shotIndex, SimVec3 o, SimVec3 d)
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
                Target = target,
                Amount = amount,
                Weapon = weapon,
                Zone = zone,
                ShotIndex = shotIndex,
                Ox = o.X,
                Oy = o.Y,
                Oz = o.Z,
                Dx = d.X,
                Dy = d.Y,
                Dz = d.Z,
                Replayed = EventsReplayed
            };
            _eventCount++;
        }

        void InsertActiveGeneric(ref int count, ushort[] slots, ushort slot, int max)
        {
            int i = 0;
            while (i < count && slots[i] < slot)
            {
                i++;
            }
            if (i < count && slots[i] == slot)
            {
                return;
            }
            if (count >= max)
            {
                return;
            }
            for (int j = count; j > i; j--)
            {
                slots[j] = slots[j - 1];
            }
            slots[i] = slot;
            count++;
        }

        void RemoveActiveGeneric(ref int count, ushort[] slots, ushort slot)
        {
            int i = 0;
            while (i < count && slots[i] != slot)
            {
                i++;
            }
            if (i >= count)
            {
                return;
            }
            for (int j = i; j < count - 1; j++)
            {
                slots[j] = slots[j + 1];
            }
            count--;
        }
    }
}
