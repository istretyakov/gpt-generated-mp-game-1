package sim

type Config struct {
	TickHz                    int
	SnapshotHz                int
	GravityMs2                float32
	MaxPlayers                int
	CapsuleRadiusM            float32
	CapsuleHeightM            float32
	WalkSpeedMs               float32
	RunSpeedMs                float32
	SprintSpeedMs             float32
	GroundAccelMs2            float32
	AirAccelMs2               float32
	GroundFriction1S          float32
	JumpSpeedMs               float32
	CoyoteTimeS               float32
	JumpBufferS               float32
	MaxSlopeDeg               float32
	StepOffsetM               float32
	GroundSnapM               float32
	GroundSnapMaxDownSpeedMs  float32
	FallDamageSpeedMs         float32
	FallDamagePerMs           float32
	CollideAndSlideIters      int
	AirSpeedGain              float32
	SkinWidthM                float32
	WalkStickThreshold        float32
	IdleSpeedMs               float32
	MaxHp                     float32

	VehMassKg                 float32
	VehComX                   float32
	VehComY                   float32
	VehComZ                   float32
	VehHalfX                  float32
	VehHalfY                  float32
	VehHalfZ                  float32
	VehWheelbaseM             float32
	VehTrackM                 float32
	VehWheelAttachY           float32
	VehSuspRestM              float32
	VehSuspStiffness          float32
	VehSuspDamper             float32
	VehWheelRadiusM           float32
	VehSteerMax0Deg           float32
	VehSteerMax120Deg         float32
	VehSteerSpeed             float32
	VehThrustN                float32
	VehMaxSpeedMs             float32
	VehBrakeN                 float32
	VehHandbrakeN             float32
	VehMuLong                 float32
	VehMuLat                  float32
	VehSlipPeak               float32
	VehSlipPlateau            float32
	VehAeroDrag               float32
	VehAeroDownforce          float32
	VehAntiRoll               float32
	VehSubsteps               int
	VehRestitution            float32
	VehFriction               float32
	VehMaxHp                  float32
	VehExplodeRadiusM         float32
	VehExplodeDamage          float32
	VehEnterSpeedMs           float32
	VehExitSpeedMs            float32
	VehExitDamage             float32
	VehInteractRangeM         float32
	VehYawInertiaScale        float32
	VehSleepSpeedMs           float32
	VehCoastDamp              float32
	VehCollisionDamageSpeed   float32
	VehCollisionDamagePerMs   float32
	Seat0X, Seat0Y, Seat0Z    float32
	Seat1X, Seat1Y, Seat1Z    float32
	Seat2X, Seat2Y, Seat2Z    float32
	Seat3X, Seat3Y, Seat3Z    float32
	Enter0X, Enter0Y, Enter0Z float32
	Enter1X, Enter1Y, Enter1Z float32
	Enter2X, Enter2Y, Enter2Z float32
	Enter3X, Enter3Y, Enter3Z float32
	Exit0X, Exit0Y, Exit0Z    float32
	Exit1X, Exit1Y, Exit1Z    float32
	Exit2X, Exit2Y, Exit2Z    float32
	Exit3X, Exit3Y, Exit3Z    float32

	WpnDamage         [4]float32
	WpnRpm            [4]float32
	WpnMag            [4]int
	WpnRangeM         [4]float32
	WpnSpreadMinDeg   [4]float32
	WpnSpreadMaxDeg   [4]float32
	WpnPellets        [4]int
	WpnReloadS        [4]float32
	WpnProjectile     [4]int
	WpnProjSpeed      [4]float32
	WpnExplodeRadiusM [4]float32
	WpnExplodeDamage  [4]float32
	HbHeadY, HbHeadR, HbHeadH float32
	HbTorsoY, HbTorsoR, HbTorsoH float32
	HbArmX, HbArmY, HbArmR, HbArmH float32
	HbLegX, HbLegY, HbLegR, HbLegH float32
	MulHead, MulTorso, MulLimb, MulWheel float32
	MuzzleY, MuzzleFwd float32
	PassengerFireDeg  float32
	MaxRewindTicks    int
	FalloffStart      float32
	FalloffMin        float32
	BloomShots        int
	PropMaxHp         float32
}

func DefaultConfig() Config {
	c := Config{
		TickHz:                   60,
		SnapshotHz:               30,
		GravityMs2:               -20,
		MaxPlayers:               16,
		CapsuleRadiusM:           0.35,
		CapsuleHeightM:           1.8,
		WalkSpeedMs:              1.8,
		RunSpeedMs:               4.5,
		SprintSpeedMs:            7,
		GroundAccelMs2:           28,
		AirAccelMs2:              6,
		GroundFriction1S:         12,
		JumpSpeedMs:              5.2,
		CoyoteTimeS:              0.1,
		JumpBufferS:              0.12,
		MaxSlopeDeg:              50,
		StepOffsetM:              0.4,
		GroundSnapM:              0.25,
		GroundSnapMaxDownSpeedMs: 6,
		FallDamageSpeedMs:        6,
		FallDamagePerMs:          8,
		CollideAndSlideIters:     4,
		AirSpeedGain:             0.15,
		SkinWidthM:               0.02,
		WalkStickThreshold:       0.4,
		IdleSpeedMs:              0.15,
		MaxHp:                    100,
		VehMassKg:                1400,
		VehComY:                  -0.25,
		VehComZ:                  0.05,
		VehHalfX:                 0.90,
		VehHalfY:                 0.55,
		VehHalfZ:                 2.20,
		VehWheelbaseM:            2.70,
		VehTrackM:                1.52,
		VehWheelAttachY:          -0.25,
		VehSuspRestM:             0.30,
		VehSuspStiffness:         35000,
		VehSuspDamper:            4500,
		VehWheelRadiusM:          0.34,
		VehSteerMax0Deg:          34,
		VehSteerMax120Deg:        8,
		VehSteerSpeed:            3.5,
		VehThrustN:               8000,
		VehMaxSpeedMs:            55,
		VehBrakeN:                12000,
		VehHandbrakeN:            8000,
		VehMuLong:                1.6,
		VehMuLat:                 1.35,
		VehSlipPeak:              0.12,
		VehSlipPlateau:           0.35,
		VehAeroDrag:              0.42,
		VehAeroDownforce:         0.15,
		VehAntiRoll:              12000,
		VehSubsteps:              2,
		VehRestitution:           0.1,
		VehFriction:              0.4,
		VehMaxHp:                 1000,
		VehExplodeRadiusM:        6,
		VehExplodeDamage:         120,
		VehEnterSpeedMs:          2,
		VehExitSpeedMs:           8,
		VehExitDamage:            15,
		VehInteractRangeM:        2.5,
		VehYawInertiaScale:       0.8,
		VehSleepSpeedMs:          0.15,
		VehCoastDamp:             0.4,
		VehCollisionDamageSpeed:  8,
		VehCollisionDamagePerMs:  15,
		Seat0X:                   -0.40,
		Seat0Y:                   0.12,
		Seat0Z:                   0.20,
		Seat1X:                   0.40,
		Seat1Y:                   0.12,
		Seat1Z:                   0.20,
		Seat2X:                   -0.40,
		Seat2Y:                   0.12,
		Seat2Z:                   -0.75,
		Seat3X:                   0.40,
		Seat3Y:                   0.12,
		Seat3Z:                   -0.75,
		Enter0X:                  -1.20,
		Enter0Z:                  0.20,
		Enter1X:                  1.20,
		Enter1Z:                  0.20,
		Enter2X:                  -1.20,
		Enter2Z:                  -0.75,
		Enter3X:                  1.20,
		Enter3Z:                  -0.75,
		Exit0X:                   -1.35,
		Exit0Y:                   0.10,
		Exit0Z:                   0.20,
		Exit1X:                   1.35,
		Exit1Y:                   0.10,
		Exit1Z:                   0.20,
		Exit2X:                   -1.35,
		Exit2Y:                   0.10,
		Exit2Z:                   -0.75,
		Exit3X:                   1.35,
		Exit3Y:                   0.10,
		Exit3Z:                   -0.75,
	}
	applyWeaponDefaults(&c)
	return c
}

func ConfigFromJSON(json string) Config {
	c := DefaultConfig()
	if v := readI(json, "tick_hz"); v != 0 {
		c.TickHz = v
	}
	if v := readI(json, "snapshot_hz"); v != 0 {
		c.SnapshotHz = v
	}
	if v := readF(json, "gravity_m_s2"); v != 0 {
		c.GravityMs2 = v
	}
	if v := readI(json, "max_players"); v != 0 {
		c.MaxPlayers = v
	}
	if v := readF(json, "capsule_radius_m"); v != 0 {
		c.CapsuleRadiusM = v
	}
	if v := readF(json, "capsule_height_m"); v != 0 {
		c.CapsuleHeightM = v
	}
	if v := readF(json, "walk_speed_m_s"); v != 0 {
		c.WalkSpeedMs = v
	}
	if v := readF(json, "run_speed_m_s"); v != 0 {
		c.RunSpeedMs = v
	}
	if v := readF(json, "sprint_speed_m_s"); v != 0 {
		c.SprintSpeedMs = v
	}
	if v := readF(json, "ground_accel_m_s2"); v != 0 {
		c.GroundAccelMs2 = v
	}
	if v := readF(json, "air_accel_m_s2"); v != 0 {
		c.AirAccelMs2 = v
	}
	if v := readF(json, "ground_friction_1_s"); v != 0 {
		c.GroundFriction1S = v
	}
	if v := readF(json, "jump_speed_m_s"); v != 0 {
		c.JumpSpeedMs = v
	}
	if v := readF(json, "coyote_time_s"); v != 0 {
		c.CoyoteTimeS = v
	}
	if v := readF(json, "jump_buffer_s"); v != 0 {
		c.JumpBufferS = v
	}
	if v := readF(json, "max_slope_deg"); v != 0 {
		c.MaxSlopeDeg = v
	}
	if v := readF(json, "step_offset_m"); v != 0 {
		c.StepOffsetM = v
	}
	if v := readF(json, "ground_snap_m"); v != 0 {
		c.GroundSnapM = v
	}
	if v := readF(json, "ground_snap_max_down_speed_m_s"); v != 0 {
		c.GroundSnapMaxDownSpeedMs = v
	}
	if v := readF(json, "fall_damage_speed_m_s"); v != 0 {
		c.FallDamageSpeedMs = v
	}
	if v := readF(json, "fall_damage_per_m_s"); v != 0 {
		c.FallDamagePerMs = v
	}
	if v := readI(json, "collide_and_slide_iters"); v != 0 {
		c.CollideAndSlideIters = v
	}
	if v := readF(json, "air_speed_gain"); v != 0 {
		c.AirSpeedGain = v
	}
	if v := readF(json, "skin_width_m"); v != 0 {
		c.SkinWidthM = v
	}
	if v := readF(json, "walk_stick_threshold"); v != 0 {
		c.WalkStickThreshold = v
	}
	if v := readF(json, "idle_speed_m_s"); v != 0 {
		c.IdleSpeedMs = v
	}
	if v := readF(json, "max_hp"); v != 0 {
		c.MaxHp = v
	}
	return c
}

func ApplyVehicleJSON(c *Config, json string) {
	if json == "" {
		return
	}
	setF := func(key string, dst *float32) {
		if hasKey(json, key) {
			*dst = readF(json, key)
		}
	}
	setI := func(key string, dst *int) {
		if hasKey(json, key) {
			*dst = readI(json, key)
		}
	}
	setF("mass_kg", &c.VehMassKg)
	setF("com_x", &c.VehComX)
	setF("com_y", &c.VehComY)
	setF("com_z", &c.VehComZ)
	setF("half_x", &c.VehHalfX)
	setF("half_y", &c.VehHalfY)
	setF("half_z", &c.VehHalfZ)
	setF("wheelbase_m", &c.VehWheelbaseM)
	setF("track_m", &c.VehTrackM)
	setF("wheel_attach_y", &c.VehWheelAttachY)
	setF("suspension_rest_m", &c.VehSuspRestM)
	setF("suspension_stiffness", &c.VehSuspStiffness)
	setF("suspension_damper", &c.VehSuspDamper)
	setF("wheel_radius_m", &c.VehWheelRadiusM)
	setF("steer_max_deg_0", &c.VehSteerMax0Deg)
	setF("steer_max_deg_120", &c.VehSteerMax120Deg)
	setF("steer_speed_1_s", &c.VehSteerSpeed)
	setF("thrust_n", &c.VehThrustN)
	setF("max_speed_m_s", &c.VehMaxSpeedMs)
	setF("brake_n", &c.VehBrakeN)
	setF("handbrake_n", &c.VehHandbrakeN)
	setF("mu_long", &c.VehMuLong)
	setF("mu_lat", &c.VehMuLat)
	setF("slip_peak", &c.VehSlipPeak)
	setF("slip_plateau", &c.VehSlipPlateau)
	setF("aero_drag", &c.VehAeroDrag)
	setF("aero_downforce", &c.VehAeroDownforce)
	setF("anti_roll_n_m", &c.VehAntiRoll)
	setI("substeps", &c.VehSubsteps)
	setF("restitution", &c.VehRestitution)
	setF("friction", &c.VehFriction)
	setF("max_hp_vehicle", &c.VehMaxHp)
	setF("explode_radius_m", &c.VehExplodeRadiusM)
	setF("explode_damage", &c.VehExplodeDamage)
	setF("enter_speed_m_s", &c.VehEnterSpeedMs)
	setF("exit_speed_m_s", &c.VehExitSpeedMs)
	setF("exit_damage", &c.VehExitDamage)
	setF("interact_range_m", &c.VehInteractRangeM)
	setF("yaw_inertia_scale", &c.VehYawInertiaScale)
	setF("sleep_speed_m_s", &c.VehSleepSpeedMs)
	setF("coast_damp_1_s", &c.VehCoastDamp)
	setF("collision_damage_speed_m_s", &c.VehCollisionDamageSpeed)
	setF("collision_damage_per_m_s", &c.VehCollisionDamagePerMs)
	setF("seat0_x", &c.Seat0X)
	setF("seat0_y", &c.Seat0Y)
	setF("seat0_z", &c.Seat0Z)
	setF("seat1_x", &c.Seat1X)
	setF("seat1_y", &c.Seat1Y)
	setF("seat1_z", &c.Seat1Z)
	setF("seat2_x", &c.Seat2X)
	setF("seat2_y", &c.Seat2Y)
	setF("seat2_z", &c.Seat2Z)
	setF("seat3_x", &c.Seat3X)
	setF("seat3_y", &c.Seat3Y)
	setF("seat3_z", &c.Seat3Z)
	setF("enter0_x", &c.Enter0X)
	setF("enter0_y", &c.Enter0Y)
	setF("enter0_z", &c.Enter0Z)
	setF("enter1_x", &c.Enter1X)
	setF("enter1_y", &c.Enter1Y)
	setF("enter1_z", &c.Enter1Z)
	setF("enter2_x", &c.Enter2X)
	setF("enter2_y", &c.Enter2Y)
	setF("enter2_z", &c.Enter2Z)
	setF("enter3_x", &c.Enter3X)
	setF("enter3_y", &c.Enter3Y)
	setF("enter3_z", &c.Enter3Z)
	setF("exit0_x", &c.Exit0X)
	setF("exit0_y", &c.Exit0Y)
	setF("exit0_z", &c.Exit0Z)
	setF("exit1_x", &c.Exit1X)
	setF("exit1_y", &c.Exit1Y)
	setF("exit1_z", &c.Exit1Z)
	setF("exit2_x", &c.Exit2X)
	setF("exit2_y", &c.Exit2Y)
	setF("exit2_z", &c.Exit2Z)
	setF("exit3_x", &c.Exit3X)
	setF("exit3_y", &c.Exit3Y)
	setF("exit3_z", &c.Exit3Z)
}

func applyWeaponDefaults(c *Config) {
	c.WpnDamage = [4]float32{20, 24, 9, 150}
	c.WpnRpm = [4]float32{300, 600, 70, 30}
	c.WpnMag = [4]int{12, 30, 6, 1}
	c.WpnRangeM = [4]float32{80, 150, 25, 200}
	c.WpnSpreadMinDeg = [4]float32{0.4, 0.6, 4, 0.2}
	c.WpnSpreadMaxDeg = [4]float32{0.4, 2.5, 4, 0.2}
	c.WpnPellets = [4]int{1, 1, 8, 1}
	c.WpnReloadS = [4]float32{1.8, 2.4, 3.2, 3.5}
	c.WpnProjectile = [4]int{0, 0, 0, 1}
	c.WpnProjSpeed = [4]float32{0, 0, 0, 40}
	c.WpnExplodeRadiusM = [4]float32{0, 0, 0, 5}
	c.WpnExplodeDamage = [4]float32{0, 0, 0, 150}
	c.HbHeadY, c.HbHeadR, c.HbHeadH = 0.72, 0.12, 0.28
	c.HbTorsoY, c.HbTorsoR, c.HbTorsoH = 0.12, 0.22, 0.55
	c.HbArmX, c.HbArmY, c.HbArmR, c.HbArmH = 0.32, 0.18, 0.08, 0.50
	c.HbLegX, c.HbLegY, c.HbLegR, c.HbLegH = 0.11, -0.52, 0.10, 0.72
	c.MulHead, c.MulTorso, c.MulLimb, c.MulWheel = 2, 1, 0.75, 0.5
	c.MuzzleY, c.MuzzleFwd = 0.62, 0.35
	c.PassengerFireDeg = 75
	c.MaxRewindTicks = 15
	c.FalloffStart = 0.5
	c.FalloffMin = 0.4
	c.BloomShots = 10
	c.PropMaxHp = 80
}

func ApplyWeaponJSON(c *Config, json string) {
	if json == "" {
		return
	}
	setF := func(key string, dst *float32) {
		if hasKey(json, key) {
			*dst = readF(json, key)
		}
	}
	setI := func(key string, dst *int) {
		if hasKey(json, key) {
			*dst = readI(json, key)
		}
	}
	for i := 0; i < 4; i++ {
		p := "wpn" + itoa(i) + "_"
		setF(p+"damage", &c.WpnDamage[i])
		setF(p+"rpm", &c.WpnRpm[i])
		setI(p+"mag", &c.WpnMag[i])
		setF(p+"range_m", &c.WpnRangeM[i])
		setF(p+"spread_min_deg", &c.WpnSpreadMinDeg[i])
		setF(p+"spread_max_deg", &c.WpnSpreadMaxDeg[i])
		setI(p+"pellets", &c.WpnPellets[i])
		setF(p+"reload_s", &c.WpnReloadS[i])
		setI(p+"projectile", &c.WpnProjectile[i])
		setF(p+"proj_speed", &c.WpnProjSpeed[i])
		setF(p+"explode_radius_m", &c.WpnExplodeRadiusM[i])
		setF(p+"explode_damage", &c.WpnExplodeDamage[i])
	}
	setF("hb_head_y", &c.HbHeadY)
	setF("hb_head_r", &c.HbHeadR)
	setF("hb_head_h", &c.HbHeadH)
	setF("hb_torso_y", &c.HbTorsoY)
	setF("hb_torso_r", &c.HbTorsoR)
	setF("hb_torso_h", &c.HbTorsoH)
	setF("hb_arm_x", &c.HbArmX)
	setF("hb_arm_y", &c.HbArmY)
	setF("hb_arm_r", &c.HbArmR)
	setF("hb_arm_h", &c.HbArmH)
	setF("hb_leg_x", &c.HbLegX)
	setF("hb_leg_y", &c.HbLegY)
	setF("hb_leg_r", &c.HbLegR)
	setF("hb_leg_h", &c.HbLegH)
	setF("mul_head", &c.MulHead)
	setF("mul_torso", &c.MulTorso)
	setF("mul_limb", &c.MulLimb)
	setF("mul_wheel", &c.MulWheel)
	setF("muzzle_y", &c.MuzzleY)
	setF("muzzle_fwd", &c.MuzzleFwd)
	setF("passenger_fire_deg", &c.PassengerFireDeg)
	setI("max_rewind_ticks", &c.MaxRewindTicks)
	setF("falloff_start", &c.FalloffStart)
	setF("falloff_min", &c.FalloffMin)
	setI("bloom_shots", &c.BloomShots)
	setF("prop_max_hp", &c.PropMaxHp)
}

func itoa(i int) string {
	return string(rune('0' + i))
}
