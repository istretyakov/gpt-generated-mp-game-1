using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Game.Sim.Data
{
    public static class SimConfigLoader
    {
        public static SimConfig FromSimJson(string json, ulong hash)
        {
            var cfg = new SimConfig
            {
                TickHz = ReadInt(json, "tick_hz", 60),
                SnapshotHz = ReadInt(json, "snapshot_hz", 30),
                GravityMs2 = ReadFloat(json, "gravity_m_s2", -20f),
                MaxPlayers = ReadInt(json, "max_players", 16),
                Hash = hash,
                CapsuleRadiusM = ReadFloat(json, "capsule_radius_m", 0.35f),
                CapsuleHeightM = ReadFloat(json, "capsule_height_m", 1.8f),
                WalkSpeedMs = ReadFloat(json, "walk_speed_m_s", 1.8f),
                RunSpeedMs = ReadFloat(json, "run_speed_m_s", 4.5f),
                SprintSpeedMs = ReadFloat(json, "sprint_speed_m_s", 7.0f),
                GroundAccelMs2 = ReadFloat(json, "ground_accel_m_s2", 28f),
                AirAccelMs2 = ReadFloat(json, "air_accel_m_s2", 6f),
                GroundFriction1S = ReadFloat(json, "ground_friction_1_s", 12f),
                JumpSpeedMs = ReadFloat(json, "jump_speed_m_s", 5.2f),
                CoyoteTimeS = ReadFloat(json, "coyote_time_s", 0.1f),
                JumpBufferS = ReadFloat(json, "jump_buffer_s", 0.12f),
                MaxSlopeDeg = ReadFloat(json, "max_slope_deg", 50f),
                StepOffsetM = ReadFloat(json, "step_offset_m", 0.4f),
                GroundSnapM = ReadFloat(json, "ground_snap_m", 0.25f),
                GroundSnapMaxDownSpeedMs = ReadFloat(json, "ground_snap_max_down_speed_m_s", 6f),
                FallDamageSpeedMs = ReadFloat(json, "fall_damage_speed_m_s", 6f),
                FallDamagePerMs = ReadFloat(json, "fall_damage_per_m_s", 8f),
                CollideAndSlideIters = ReadInt(json, "collide_and_slide_iters", 4),
                AirSpeedGain = ReadFloat(json, "air_speed_gain", 0.15f),
                SkinWidthM = ReadFloat(json, "skin_width_m", 0.02f),
                WalkStickThreshold = ReadFloat(json, "walk_stick_threshold", 0.4f),
                IdleSpeedMs = ReadFloat(json, "idle_speed_m_s", 0.15f),
                MaxHp = ReadFloat(json, "max_hp", 100f)
            };
            ApplyVehicleDefaults(cfg);
            ApplyWeaponDefaults(cfg);
            return cfg;
        }

        public static void ApplyVehiclesJson(SimConfig cfg, string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return;
            }
            ApplyVehicleFields(cfg, json);
        }

        public static void ApplyVehicleDefaults(SimConfig cfg)
        {
            ApplyVehicleFields(cfg, "{}");
        }

        public static void ApplyWeaponsJson(SimConfig cfg, string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return;
            }
            ApplyWeaponFields(cfg, json);
        }

        public static void ApplyWeaponDefaults(SimConfig cfg)
        {
            ApplyWeaponFields(cfg, "{}");
        }

        static void ApplyWeaponFields(SimConfig cfg, string json)
        {
            EnsureWeaponArrays(cfg);
            ApplyWeaponSlot(cfg, json, 0, 20f, 300f, 12, 80f, 0.4f, 0.4f, 1, 1.8f, 0, 0f, 0f, 0f);
            ApplyWeaponSlot(cfg, json, 1, 24f, 600f, 30, 150f, 0.6f, 2.5f, 1, 2.4f, 0, 0f, 0f, 0f);
            ApplyWeaponSlot(cfg, json, 2, 9f, 70f, 6, 25f, 4f, 4f, 8, 3.2f, 0, 0f, 0f, 0f);
            ApplyWeaponSlot(cfg, json, 3, 150f, 30f, 1, 200f, 0.2f, 0.2f, 1, 3.5f, 1, 40f, 5f, 150f);
            cfg.HbHeadY = ReadFloat(json, "hb_head_y", cfg.HbHeadY != 0f ? cfg.HbHeadY : 0.72f);
            cfg.HbHeadR = ReadFloat(json, "hb_head_r", cfg.HbHeadR != 0f ? cfg.HbHeadR : 0.12f);
            cfg.HbHeadH = ReadFloat(json, "hb_head_h", cfg.HbHeadH != 0f ? cfg.HbHeadH : 0.28f);
            cfg.HbTorsoY = ReadFloat(json, "hb_torso_y", cfg.HbTorsoY != 0f ? cfg.HbTorsoY : 0.12f);
            cfg.HbTorsoR = ReadFloat(json, "hb_torso_r", cfg.HbTorsoR != 0f ? cfg.HbTorsoR : 0.22f);
            cfg.HbTorsoH = ReadFloat(json, "hb_torso_h", cfg.HbTorsoH != 0f ? cfg.HbTorsoH : 0.55f);
            cfg.HbArmX = ReadFloat(json, "hb_arm_x", cfg.HbArmX != 0f ? cfg.HbArmX : 0.32f);
            cfg.HbArmY = ReadFloat(json, "hb_arm_y", cfg.HbArmY != 0f ? cfg.HbArmY : 0.18f);
            cfg.HbArmR = ReadFloat(json, "hb_arm_r", cfg.HbArmR != 0f ? cfg.HbArmR : 0.08f);
            cfg.HbArmH = ReadFloat(json, "hb_arm_h", cfg.HbArmH != 0f ? cfg.HbArmH : 0.50f);
            cfg.HbLegX = ReadFloat(json, "hb_leg_x", cfg.HbLegX != 0f ? cfg.HbLegX : 0.11f);
            cfg.HbLegY = ReadFloat(json, "hb_leg_y", cfg.HbLegY != 0f ? cfg.HbLegY : -0.52f);
            cfg.HbLegR = ReadFloat(json, "hb_leg_r", cfg.HbLegR != 0f ? cfg.HbLegR : 0.10f);
            cfg.HbLegH = ReadFloat(json, "hb_leg_h", cfg.HbLegH != 0f ? cfg.HbLegH : 0.72f);
            cfg.MulHead = ReadFloat(json, "mul_head", cfg.MulHead != 0f ? cfg.MulHead : 2f);
            cfg.MulTorso = ReadFloat(json, "mul_torso", cfg.MulTorso != 0f ? cfg.MulTorso : 1f);
            cfg.MulLimb = ReadFloat(json, "mul_limb", cfg.MulLimb != 0f ? cfg.MulLimb : 0.75f);
            cfg.MulWheel = ReadFloat(json, "mul_wheel", cfg.MulWheel != 0f ? cfg.MulWheel : 0.5f);
            cfg.MuzzleY = ReadFloat(json, "muzzle_y", cfg.MuzzleY != 0f ? cfg.MuzzleY : 0.62f);
            cfg.MuzzleFwd = ReadFloat(json, "muzzle_fwd", cfg.MuzzleFwd != 0f ? cfg.MuzzleFwd : 0.35f);
            cfg.PassengerFireDeg = ReadFloat(json, "passenger_fire_deg", cfg.PassengerFireDeg != 0f ? cfg.PassengerFireDeg : 75f);
            cfg.MaxRewindTicks = ReadInt(json, "max_rewind_ticks", cfg.MaxRewindTicks != 0 ? cfg.MaxRewindTicks : 15);
            cfg.FalloffStart = ReadFloat(json, "falloff_start", cfg.FalloffStart != 0f ? cfg.FalloffStart : 0.5f);
            cfg.FalloffMin = ReadFloat(json, "falloff_min", cfg.FalloffMin != 0f ? cfg.FalloffMin : 0.4f);
            cfg.BloomShots = ReadInt(json, "bloom_shots", cfg.BloomShots != 0 ? cfg.BloomShots : 10);
            cfg.PropMaxHp = ReadFloat(json, "prop_max_hp", cfg.PropMaxHp != 0f ? cfg.PropMaxHp : 80f);
        }

        static void EnsureWeaponArrays(SimConfig cfg)
        {
            if (cfg.WpnDamage == null || cfg.WpnDamage.Length < 4)
            {
                cfg.WpnDamage = new float[4];
                cfg.WpnRpm = new float[4];
                cfg.WpnMag = new int[4];
                cfg.WpnRangeM = new float[4];
                cfg.WpnSpreadMinDeg = new float[4];
                cfg.WpnSpreadMaxDeg = new float[4];
                cfg.WpnPellets = new int[4];
                cfg.WpnReloadS = new float[4];
                cfg.WpnProjectile = new int[4];
                cfg.WpnProjSpeed = new float[4];
                cfg.WpnExplodeRadiusM = new float[4];
                cfg.WpnExplodeDamage = new float[4];
            }
        }

        static void ApplyWeaponSlot(SimConfig cfg, string json, int i, float dmg, float rpm, int mag, float range,
            float smin, float smax, int pellets, float reload, int proj, float spd, float er, float ed)
        {
            string p = "wpn" + i + "_";
            cfg.WpnDamage[i] = ReadFloat(json, p + "damage", cfg.WpnDamage[i] != 0f ? cfg.WpnDamage[i] : dmg);
            cfg.WpnRpm[i] = ReadFloat(json, p + "rpm", cfg.WpnRpm[i] != 0f ? cfg.WpnRpm[i] : rpm);
            cfg.WpnMag[i] = ReadInt(json, p + "mag", cfg.WpnMag[i] != 0 ? cfg.WpnMag[i] : mag);
            cfg.WpnRangeM[i] = ReadFloat(json, p + "range_m", cfg.WpnRangeM[i] != 0f ? cfg.WpnRangeM[i] : range);
            cfg.WpnSpreadMinDeg[i] = ReadFloat(json, p + "spread_min_deg", cfg.WpnSpreadMinDeg[i] != 0f ? cfg.WpnSpreadMinDeg[i] : smin);
            cfg.WpnSpreadMaxDeg[i] = ReadFloat(json, p + "spread_max_deg", cfg.WpnSpreadMaxDeg[i] != 0f ? cfg.WpnSpreadMaxDeg[i] : smax);
            cfg.WpnPellets[i] = ReadInt(json, p + "pellets", cfg.WpnPellets[i] != 0 ? cfg.WpnPellets[i] : pellets);
            cfg.WpnReloadS[i] = ReadFloat(json, p + "reload_s", cfg.WpnReloadS[i] != 0f ? cfg.WpnReloadS[i] : reload);
            if (HasKey(json, p + "projectile") || i == 3)
            {
                int def = cfg.WpnProjectile[i] != 0 ? cfg.WpnProjectile[i] : proj;
                cfg.WpnProjectile[i] = ReadInt(json, p + "projectile", def);
                if (!HasKey(json, p + "projectile") && i == 3)
                {
                    cfg.WpnProjectile[i] = proj;
                }
            }
            cfg.WpnProjSpeed[i] = ReadFloat(json, p + "proj_speed", cfg.WpnProjSpeed[i] != 0f ? cfg.WpnProjSpeed[i] : spd);
            cfg.WpnExplodeRadiusM[i] = ReadFloat(json, p + "explode_radius_m", cfg.WpnExplodeRadiusM[i] != 0f ? cfg.WpnExplodeRadiusM[i] : er);
            cfg.WpnExplodeDamage[i] = ReadFloat(json, p + "explode_damage", cfg.WpnExplodeDamage[i] != 0f ? cfg.WpnExplodeDamage[i] : ed);
        }

        static bool HasKey(string json, string key)
        {
            return json.IndexOf("\"" + key + "\"", StringComparison.Ordinal) >= 0;
        }

        static void ApplyVehicleFields(SimConfig cfg, string json)
        {
            cfg.VehMassKg = ReadFloat(json, "mass_kg", cfg.VehMassKg != 0f ? cfg.VehMassKg : 1400f);
            cfg.VehComX = ReadFloatOr(json, "com_x", cfg.VehComX, 0f);
            cfg.VehComY = ReadFloat(json, "com_y", cfg.VehComY != 0f ? cfg.VehComY : -0.25f);
            cfg.VehComZ = ReadFloat(json, "com_z", cfg.VehComZ != 0f ? cfg.VehComZ : 0.05f);
            cfg.VehHalfX = ReadFloat(json, "half_x", cfg.VehHalfX != 0f ? cfg.VehHalfX : 0.90f);
            cfg.VehHalfY = ReadFloat(json, "half_y", cfg.VehHalfY != 0f ? cfg.VehHalfY : 0.55f);
            cfg.VehHalfZ = ReadFloat(json, "half_z", cfg.VehHalfZ != 0f ? cfg.VehHalfZ : 2.20f);
            cfg.VehWheelbaseM = ReadFloat(json, "wheelbase_m", cfg.VehWheelbaseM != 0f ? cfg.VehWheelbaseM : 2.70f);
            cfg.VehTrackM = ReadFloat(json, "track_m", cfg.VehTrackM != 0f ? cfg.VehTrackM : 1.52f);
            cfg.VehWheelAttachY = ReadFloat(json, "wheel_attach_y", cfg.VehWheelAttachY != 0f ? cfg.VehWheelAttachY : -0.25f);
            cfg.VehSuspRestM = ReadFloat(json, "suspension_rest_m", cfg.VehSuspRestM != 0f ? cfg.VehSuspRestM : 0.30f);
            cfg.VehSuspStiffness = ReadFloat(json, "suspension_stiffness", cfg.VehSuspStiffness != 0f ? cfg.VehSuspStiffness : 35000f);
            cfg.VehSuspDamper = ReadFloat(json, "suspension_damper", cfg.VehSuspDamper != 0f ? cfg.VehSuspDamper : 4500f);
            cfg.VehWheelRadiusM = ReadFloat(json, "wheel_radius_m", cfg.VehWheelRadiusM != 0f ? cfg.VehWheelRadiusM : 0.34f);
            cfg.VehSteerMax0Deg = ReadFloat(json, "steer_max_deg_0", cfg.VehSteerMax0Deg != 0f ? cfg.VehSteerMax0Deg : 34f);
            cfg.VehSteerMax120Deg = ReadFloat(json, "steer_max_deg_120", cfg.VehSteerMax120Deg != 0f ? cfg.VehSteerMax120Deg : 8f);
            cfg.VehSteerSpeed = ReadFloat(json, "steer_speed_1_s", cfg.VehSteerSpeed != 0f ? cfg.VehSteerSpeed : 3.5f);
            cfg.VehThrustN = ReadFloat(json, "thrust_n", cfg.VehThrustN != 0f ? cfg.VehThrustN : 8000f);
            cfg.VehMaxSpeedMs = ReadFloat(json, "max_speed_m_s", cfg.VehMaxSpeedMs != 0f ? cfg.VehMaxSpeedMs : 55f);
            cfg.VehBrakeN = ReadFloat(json, "brake_n", cfg.VehBrakeN != 0f ? cfg.VehBrakeN : 12000f);
            cfg.VehHandbrakeN = ReadFloat(json, "handbrake_n", cfg.VehHandbrakeN != 0f ? cfg.VehHandbrakeN : 8000f);
            cfg.VehMuLong = ReadFloat(json, "mu_long", cfg.VehMuLong != 0f ? cfg.VehMuLong : 1.6f);
            cfg.VehMuLat = ReadFloat(json, "mu_lat", cfg.VehMuLat != 0f ? cfg.VehMuLat : 1.35f);
            cfg.VehSlipPeak = ReadFloat(json, "slip_peak", cfg.VehSlipPeak != 0f ? cfg.VehSlipPeak : 0.12f);
            cfg.VehSlipPlateau = ReadFloat(json, "slip_plateau", cfg.VehSlipPlateau != 0f ? cfg.VehSlipPlateau : 0.35f);
            cfg.VehAeroDrag = ReadFloat(json, "aero_drag", cfg.VehAeroDrag != 0f ? cfg.VehAeroDrag : 0.42f);
            cfg.VehAeroDownforce = ReadFloat(json, "aero_downforce", cfg.VehAeroDownforce != 0f ? cfg.VehAeroDownforce : 0.15f);
            cfg.VehAntiRoll = ReadFloat(json, "anti_roll_n_m", cfg.VehAntiRoll != 0f ? cfg.VehAntiRoll : 12000f);
            cfg.VehSubsteps = ReadInt(json, "substeps", cfg.VehSubsteps != 0 ? cfg.VehSubsteps : 2);
            cfg.VehRestitution = ReadFloat(json, "restitution", cfg.VehRestitution != 0f ? cfg.VehRestitution : 0.1f);
            cfg.VehFriction = ReadFloat(json, "friction", cfg.VehFriction != 0f ? cfg.VehFriction : 0.4f);
            cfg.VehMaxHp = ReadFloat(json, "max_hp_vehicle", cfg.VehMaxHp != 0f ? cfg.VehMaxHp : 1000f);
            cfg.VehExplodeRadiusM = ReadFloat(json, "explode_radius_m", cfg.VehExplodeRadiusM != 0f ? cfg.VehExplodeRadiusM : 6f);
            cfg.VehExplodeDamage = ReadFloat(json, "explode_damage", cfg.VehExplodeDamage != 0f ? cfg.VehExplodeDamage : 120f);
            cfg.VehEnterSpeedMs = ReadFloat(json, "enter_speed_m_s", cfg.VehEnterSpeedMs != 0f ? cfg.VehEnterSpeedMs : 2f);
            cfg.VehExitSpeedMs = ReadFloat(json, "exit_speed_m_s", cfg.VehExitSpeedMs != 0f ? cfg.VehExitSpeedMs : 8f);
            cfg.VehExitDamage = ReadFloat(json, "exit_damage", cfg.VehExitDamage != 0f ? cfg.VehExitDamage : 15f);
            cfg.VehInteractRangeM = ReadFloat(json, "interact_range_m", cfg.VehInteractRangeM != 0f ? cfg.VehInteractRangeM : 2.5f);
            cfg.VehYawInertiaScale = ReadFloat(json, "yaw_inertia_scale", cfg.VehYawInertiaScale != 0f ? cfg.VehYawInertiaScale : 0.8f);
            cfg.VehSleepSpeedMs = ReadFloat(json, "sleep_speed_m_s", cfg.VehSleepSpeedMs != 0f ? cfg.VehSleepSpeedMs : 0.15f);
            cfg.VehCoastDamp = ReadFloat(json, "coast_damp_1_s", cfg.VehCoastDamp != 0f ? cfg.VehCoastDamp : 0.4f);
            cfg.VehCollisionDamageSpeed = ReadFloat(json, "collision_damage_speed_m_s", cfg.VehCollisionDamageSpeed != 0f ? cfg.VehCollisionDamageSpeed : 8f);
            cfg.VehCollisionDamagePerMs = ReadFloat(json, "collision_damage_per_m_s", cfg.VehCollisionDamagePerMs != 0f ? cfg.VehCollisionDamagePerMs : 15f);
            cfg.Seat0X = ReadFloatOr(json, "seat0_x", cfg.Seat0X, -0.40f);
            cfg.Seat0Y = ReadFloat(json, "seat0_y", cfg.Seat0Y != 0f ? cfg.Seat0Y : 0.12f);
            cfg.Seat0Z = ReadFloat(json, "seat0_z", cfg.Seat0Z != 0f ? cfg.Seat0Z : 0.20f);
            cfg.Seat1X = ReadFloat(json, "seat1_x", cfg.Seat1X != 0f ? cfg.Seat1X : 0.40f);
            cfg.Seat1Y = ReadFloat(json, "seat1_y", cfg.Seat1Y != 0f ? cfg.Seat1Y : 0.12f);
            cfg.Seat1Z = ReadFloat(json, "seat1_z", cfg.Seat1Z != 0f ? cfg.Seat1Z : 0.20f);
            cfg.Seat2X = ReadFloatOr(json, "seat2_x", cfg.Seat2X, -0.40f);
            cfg.Seat2Y = ReadFloat(json, "seat2_y", cfg.Seat2Y != 0f ? cfg.Seat2Y : 0.12f);
            cfg.Seat2Z = ReadFloat(json, "seat2_z", cfg.Seat2Z != 0f ? cfg.Seat2Z : -0.75f);
            cfg.Seat3X = ReadFloat(json, "seat3_x", cfg.Seat3X != 0f ? cfg.Seat3X : 0.40f);
            cfg.Seat3Y = ReadFloat(json, "seat3_y", cfg.Seat3Y != 0f ? cfg.Seat3Y : 0.12f);
            cfg.Seat3Z = ReadFloat(json, "seat3_z", cfg.Seat3Z != 0f ? cfg.Seat3Z : -0.75f);
            cfg.Enter0X = ReadFloat(json, "enter0_x", cfg.Enter0X != 0f ? cfg.Enter0X : -1.20f);
            cfg.Enter0Y = ReadFloatOr(json, "enter0_y", cfg.Enter0Y, 0f);
            cfg.Enter0Z = ReadFloat(json, "enter0_z", cfg.Enter0Z != 0f ? cfg.Enter0Z : 0.20f);
            cfg.Enter1X = ReadFloat(json, "enter1_x", cfg.Enter1X != 0f ? cfg.Enter1X : 1.20f);
            cfg.Enter1Y = ReadFloatOr(json, "enter1_y", cfg.Enter1Y, 0f);
            cfg.Enter1Z = ReadFloat(json, "enter1_z", cfg.Enter1Z != 0f ? cfg.Enter1Z : 0.20f);
            cfg.Enter2X = ReadFloat(json, "enter2_x", cfg.Enter2X != 0f ? cfg.Enter2X : -1.20f);
            cfg.Enter2Y = ReadFloatOr(json, "enter2_y", cfg.Enter2Y, 0f);
            cfg.Enter2Z = ReadFloat(json, "enter2_z", cfg.Enter2Z != 0f ? cfg.Enter2Z : -0.75f);
            cfg.Enter3X = ReadFloat(json, "enter3_x", cfg.Enter3X != 0f ? cfg.Enter3X : 1.20f);
            cfg.Enter3Y = ReadFloatOr(json, "enter3_y", cfg.Enter3Y, 0f);
            cfg.Enter3Z = ReadFloat(json, "enter3_z", cfg.Enter3Z != 0f ? cfg.Enter3Z : -0.75f);
            cfg.Exit0X = ReadFloat(json, "exit0_x", cfg.Exit0X != 0f ? cfg.Exit0X : -1.35f);
            cfg.Exit0Y = ReadFloat(json, "exit0_y", cfg.Exit0Y != 0f ? cfg.Exit0Y : 0.10f);
            cfg.Exit0Z = ReadFloat(json, "exit0_z", cfg.Exit0Z != 0f ? cfg.Exit0Z : 0.20f);
            cfg.Exit1X = ReadFloat(json, "exit1_x", cfg.Exit1X != 0f ? cfg.Exit1X : 1.35f);
            cfg.Exit1Y = ReadFloat(json, "exit1_y", cfg.Exit1Y != 0f ? cfg.Exit1Y : 0.10f);
            cfg.Exit1Z = ReadFloat(json, "exit1_z", cfg.Exit1Z != 0f ? cfg.Exit1Z : 0.20f);
            cfg.Exit2X = ReadFloat(json, "exit2_x", cfg.Exit2X != 0f ? cfg.Exit2X : -1.35f);
            cfg.Exit2Y = ReadFloat(json, "exit2_y", cfg.Exit2Y != 0f ? cfg.Exit2Y : 0.10f);
            cfg.Exit2Z = ReadFloat(json, "exit2_z", cfg.Exit2Z != 0f ? cfg.Exit2Z : -0.75f);
            cfg.Exit3X = ReadFloat(json, "exit3_x", cfg.Exit3X != 0f ? cfg.Exit3X : 1.35f);
            cfg.Exit3Y = ReadFloat(json, "exit3_y", cfg.Exit3Y != 0f ? cfg.Exit3Y : 0.10f);
            cfg.Exit3Z = ReadFloat(json, "exit3_z", cfg.Exit3Z != 0f ? cfg.Exit3Z : -0.75f);
        }

        static float ReadFloatOr(string json, string key, float current, float fallback)
        {
            var s = ReadNumberToken(json, key);
            if (s != null && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
            {
                return v;
            }
            return current != 0f ? current : fallback;
        }

        public static SimConfig CreateDefault()
        {
            return FromSimJson("{}", 0);
        }

        public static byte[] NormalizeJson(string json)
        {
            // M0: strip ASCII whitespace. Server also sorts object keys; keep files pre-sorted.
            var sb = new StringBuilder(json.Length);
            bool inStr = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '"' && (i == 0 || json[i - 1] != '\\'))
                {
                    inStr = !inStr;
                }
                if (!inStr && (c == ' ' || c == '\n' || c == '\r' || c == '\t'))
                {
                    continue;
                }
                sb.Append(c);
            }
            return Encoding.UTF8.GetBytes(sb.ToString());
        }

        public static ulong HashConfigFiles(IReadOnlyList<(string name, string json)> files)
        {
            var blobs = new List<(string name, byte[] normalizedJson)>(files.Count);
            for (int i = 0; i < files.Count; i++)
            {
                blobs.Add((files[i].name, NormalizeJson(files[i].json)));
            }
            return ConfigHash.HashNamedBlobs(blobs);
        }

        static int ReadInt(string json, string key, int fallback)
        {
            var s = ReadNumberToken(json, key);
            return s != null && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)
                ? v
                : fallback;
        }

        static float ReadFloat(string json, string key, float fallback)
        {
            var s = ReadNumberToken(json, key);
            return s != null && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
                ? v
                : fallback;
        }

        static string ReadNumberToken(string json, string key)
        {
            var needle = "\"" + key + "\"";
            var i = json.IndexOf(needle, StringComparison.Ordinal);
            if (i < 0)
            {
                return null;
            }
            i = json.IndexOf(':', i);
            if (i < 0)
            {
                return null;
            }
            i++;
            while (i < json.Length && char.IsWhiteSpace(json[i]))
            {
                i++;
            }
            var start = i;
            while (i < json.Length && (char.IsDigit(json[i]) || json[i] == '-' || json[i] == '.'))
            {
                i++;
            }
            return json.Substring(start, i - start);
        }
    }
}
