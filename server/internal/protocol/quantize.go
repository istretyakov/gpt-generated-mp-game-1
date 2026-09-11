package protocol

import "math"

const (
	Tau     = float32(6.283185307179586)
	Pi      = float32(3.14159274)
	HalfPi  = float32(1.57079637)
	PosXzB  = 18
	PosYB   = 16
	PosXzCB = 12
	VelB    = 14
	YawB    = 12
	PitchB  = 10
	HpB     = 7
	MoveB   = 3
	SeatB   = 3

	PosScale       = float32(128)
	PosCoarseScale = float32(16)
	VelScale       = float32(64)
	WorldHalfXZ    = float32(1024)
	WorldHalfY     = float32(256)
	VelRange       = float32(128)
)

func clampU(v, max int) uint32 {
	if v < 0 {
		return 0
	}
	if v > max {
		return uint32(max)
	}
	return uint32(v)
}

func QuantPosXZ(x float32) uint32 {
	return clampU(int(math.Round(float64((x+WorldHalfXZ)*PosScale))), (1<<PosXzB)-1)
}

func DequantPosXZ(q uint32) float32 {
	return float32(q)/PosScale - WorldHalfXZ
}

func QuantPosXZCoarse(x float32) uint32 {
	return clampU(int(math.Round(float64((x+WorldHalfXZ)*PosCoarseScale))), (1<<PosXzCB)-1)
}

func DequantPosXZCoarse(q uint32) float32 {
	return float32(q)/PosCoarseScale - WorldHalfXZ
}

func QuantPosY(y float32) uint32 {
	return clampU(int(math.Round(float64((y+WorldHalfY)*PosScale))), (1<<PosYB)-1)
}

func DequantPosY(q uint32) float32 {
	return float32(q)/PosScale - WorldHalfY
}

func QuantVel(v float32) uint32 {
	return clampU(int(math.Round(float64((v+VelRange)*VelScale))), (1<<VelB)-1)
}

func DequantVel(q uint32) float32 {
	return float32(q)/VelScale - VelRange
}

func QuantYaw12(yaw float32) uint32 {
	t := float64(yaw / Tau)
	t -= math.Floor(t)
	return uint32(int(math.Round(t*4096))) & 4095
}

func DequantYaw12(q uint32) float32 {
	return float32(q) * (Tau / 4096)
}

func QuantPitch10(p float32) uint32 {
	n := (p + HalfPi) / Pi
	return clampU(int(math.Round(float64(n*1023))), 1023)
}

func DequantPitch10(q uint32) float32 {
	return float32(q)*(Pi/1023) - HalfPi
}

func QuantHp(hp float32) uint32 {
	v := int(math.Round(float64(hp)))
	if v < 0 {
		v = 0
	}
	if v > 100 {
		v = 100
	}
	return uint32(v)
}

func QuantTime8(s float32) uint32 {
	return clampU(int(math.Round(float64(s*1000))), 255)
}

func DequantTime8(q uint32) float32 {
	return float32(q) / 1000
}

func QuantSpeed14(s float32) uint32 {
	if s < 0 {
		s = 0
	}
	return clampU(int(math.Round(float64(s*VelScale))), (1<<VelB)-1)
}

func DequantSpeed14(q uint32) float32 {
	return float32(q) / VelScale
}

func SnapPosX(x float32) float32 { return DequantPosXZ(QuantPosXZ(x)) }
func SnapPosY(y float32) float32 { return DequantPosY(QuantPosY(y)) }
func SnapPosZ(z float32) float32 { return DequantPosXZ(QuantPosXZ(z)) }
func SnapVel(v float32) float32  { return DequantVel(QuantVel(v)) }
func SnapYaw(y float32) float32  { return DequantYaw12(QuantYaw12(y)) }

const (
	AngVelB     = 11
	QuatCompB   = 11
	SteerB      = 8
	VehHpB      = 8
	VehSlotB    = 6
	AngVelRange = float32(16)
	AngVelScale = float32(32)
	QuatMaxComp = float32(0.70710678)
	SteerMaxDeg = float32(40)
)

func QuantAngVel(w float32) uint32 {
	return clampU(int(math.Round(float64((w+AngVelRange)*AngVelScale))), (1<<AngVelB)-1)
}

func DequantAngVel(q uint32) float32 {
	return float32(q)/AngVelScale - AngVelRange
}

func QuantSteer8(rad float32) uint32 {
	deg := rad * (180 / Pi)
	n := (deg + SteerMaxDeg) * 2
	return clampU(int(math.Round(float64(n))), 160)
}

func DequantSteer8(q uint32) float32 {
	deg := float32(q)*0.5 - SteerMaxDeg
	return deg * (Pi / 180)
}

func QuantVehHp(hp float32) uint32 {
	v := int(math.Round(float64(hp / 4)))
	if v < 0 {
		v = 0
	}
	if v > 250 {
		v = 250
	}
	return uint32(v)
}

func DequantVehHp(q uint32) float32 {
	return float32(q) * 4
}

func QuantQuatST(x, y, z, w float32) (idx, a, b, c uint32) {
	ax, ay, az, aw := abs32(x), abs32(y), abs32(z), abs32(w)
	id := 3
	m := aw
	if ax > m {
		m = ax
		id = 0
	}
	if ay > m {
		m = ay
		id = 1
	}
	if az > m {
		id = 2
	}
	if (id == 0 && x < 0) || (id == 1 && y < 0) || (id == 2 && z < 0) || (id == 3 && w < 0) {
		x, y, z, w = -x, -y, -z, -w
	}
	idx = uint32(id)
	switch id {
	case 0:
		a, b, c = mapQuat(y), mapQuat(z), mapQuat(w)
	case 1:
		a, b, c = mapQuat(x), mapQuat(z), mapQuat(w)
	case 2:
		a, b, c = mapQuat(x), mapQuat(y), mapQuat(w)
	default:
		a, b, c = mapQuat(x), mapQuat(y), mapQuat(z)
	}
	return
}

func DequantQuatST(idx, a, b, c uint32) (x, y, z, w float32) {
	u, v, t := unmapQuat(a), unmapQuat(b), unmapQuat(c)
	s := 1 - u*u - v*v - t*t
	if s < 0 {
		s = 0
	}
	m := float32(math.Sqrt(float64(s)))
	switch idx {
	case 0:
		return m, u, v, t
	case 1:
		return u, m, v, t
	case 2:
		return u, v, m, t
	default:
		return u, v, t, m
	}
}

func mapQuat(v float32) uint32 {
	n := (v + QuatMaxComp) / (2 * QuatMaxComp)
	return clampU(int(math.Round(float64(n*2047))), 2047)
}

func unmapQuat(q uint32) float32 {
	return float32(q)/2047*(2*QuatMaxComp) - QuatMaxComp
}

func abs32(x float32) float32 {
	if x < 0 {
		return -x
	}
	return x
}
