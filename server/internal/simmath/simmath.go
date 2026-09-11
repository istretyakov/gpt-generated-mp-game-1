package simmath

import "math"

const Epsilon = float32(1e-6)

var (
	Pi      = math.Float32frombits(0x40490FDB)
	Tau     = math.Float32frombits(0x40C90FDB)
	HalfPi  = math.Float32frombits(0x3FC90FDB)
	Ln2     = math.Float32frombits(0x3F317218)
	InvLn2  = math.Float32frombits(0x3FB8AA3B)
	Deg2Rad = math.Float32frombits(0x3C8EFA35)
	Inv127  = math.Float32frombits(0x3C010204)
	Inv16777216 = math.Float32frombits(0x33800000)

	sinC3  = math.Float32frombits(0xB94CA1F9)
	sinC2  = math.Float32frombits(0x3C08839E)
	sinC1  = math.Float32frombits(0xBE2AAAA3)
	atanC8 = math.Float32frombits(0x3B3BD74A)
	atanC7 = math.Float32frombits(0xBC846E02)
	atanC6 = math.Float32frombits(0x3D2FC1FE)
	atanC5 = math.Float32frombits(0xBD9A3174)
	atanC4 = math.Float32frombits(0x3DDA3D83)
	atanC3 = math.Float32frombits(0xBE117FC7)
	atanC2 = math.Float32frombits(0x3E4C5522)
	atanC1 = math.Float32frombits(0xBEAAAA6C)
	expC5  = math.Float32frombits(0x3C088889)
	expC4  = math.Float32frombits(0x3D2AAAAB)
	expC3  = math.Float32frombits(0x3E2AAAAB)
	oneHalf = math.Float32frombits(0x3F000000)
	logC4  = math.Float32frombits(0x3E4CCCCD)
	logC3  = math.Float32frombits(0xBE800000)
	logC2  = math.Float32frombits(0x3EAAAAAB)
	negHalf = math.Float32frombits(0xBF000000)
)

type Vec3 struct {
	X, Y, Z float32
}

func BitsToFloat(bits uint32) float32 {
	return math.Float32frombits(bits)
}

//go:noinline
func Madd(a, b, c float32) float32 {
	t := a * b
	bits := math.Float32bits(t)
	t = math.Float32frombits(bits)
	return t + c
}

func FloatToBits(x float32) uint32 {
	return math.Float32bits(x)
}

func Abs(x float32) float32 {
	if x < 0 {
		return -x
	}
	return x
}

func Min(a, b float32) float32 {
	if a < b {
		return a
	}
	return b
}

func Max(a, b float32) float32 {
	if a > b {
		return a
	}
	return b
}

func Sign(x float32) float32 {
	if x > 0 {
		return 1
	}
	if x < 0 {
		return -1
	}
	return 0
}

func Clamp(x, lo, hi float32) float32 {
	if x < lo {
		return lo
	}
	if x > hi {
		return hi
	}
	return x
}

func Clamp01(x float32) float32 {
	return Clamp(x, 0, 1)
}

func Sqrt(x float32) float32 {
	if x <= 0 {
		return 0
	}
	i := math.Float32bits(x)
	i = (i >> 1) + 0x1FC00000
	y := math.Float32frombits(i)
	half := oneHalf
	t := x / y
	t = y + t
	y = t * half
	t = x / y
	t = y + t
	y = t * half
	t = x / y
	t = y + t
	y = t * half
	t = x / y
	t = y + t
	y = t * half
	return y
}

func Floor(x float32) float32 {
	if x >= 0 {
		return float32(int32(x))
	}
	t := float32(int32(x))
	if t == x {
		return t
	}
	return t - 1
}

func Mod(x, y float32) float32 {
	if Abs(y) < Epsilon {
		return 0
	}
	q := Floor(x / y)
	r := x - q*y
	return r
}

func Sin(x float32) float32 {
	y := Mod(x, Tau)
	if y < 0 {
		y = y + Tau
	}
	if y > Pi {
		y = y - Tau
	}
	if y > HalfPi {
		y = Pi - y
	} else if y < -HalfPi {
		y = -Pi - y
	}
	z := y * y
	p := sinC3
	p = Madd(p, z, sinC2)
	p = Madd(p, z, sinC1)
	p = p * z
	p = p * y
	p = p + y
	return p
}

func Cos(x float32) float32 {
	return Sin(x + HalfPi)
}

func Tan(x float32) float32 {
	s := Sin(x)
	c := Cos(x)
	if Abs(c) < Epsilon {
		return Sign(s) * (1 / Epsilon)
	}
	return s / c
}

func Atan(x float32) float32 {
	if x < 0 {
		return -atanPositive(-x)
	}
	return atanPositive(x)
}

func atanPositive(x float32) float32 {
	if x > 1 {
		inv := 1 / x
		a := atanPositiveLe1(inv)
		return HalfPi - a
	}
	return atanPositiveLe1(x)
}

func atanPositiveLe1(x float32) float32 {
	z := x * x
	p := atanC8
	p = Madd(p, z, atanC7)
	p = Madd(p, z, atanC6)
	p = Madd(p, z, atanC5)
	p = Madd(p, z, atanC4)
	p = Madd(p, z, atanC3)
	p = Madd(p, z, atanC2)
	p = Madd(p, z, atanC1)
	p = Madd(p, z, 1)
	return x * p
}

func Atan2(y, x float32) float32 {
	if Abs(x) < Epsilon {
		if y > Epsilon {
			return HalfPi
		}
		if y < -Epsilon {
			return -HalfPi
		}
		return 0
	}
	a := Atan(y / x)
	if x > 0 {
		return a
	}
	if y >= 0 {
		return a + Pi
	}
	return a - Pi
}

func Asin(x float32) float32 {
	c := Clamp(x, -1, 1)
	oneMinus := 1 - c
	onePlus := 1 + c
	prod := oneMinus * onePlus
	s := Sqrt(prod)
	return Atan2(c, s)
}

func Acos(x float32) float32 {
	c := Clamp(x, -1, 1)
	oneMinus := 1 - c
	onePlus := 1 + c
	prod := oneMinus * onePlus
	s := Sqrt(prod)
	return Atan2(s, c)
}

func Ldexp(x float32, n int) float32 {
	if x == 0 {
		return 0
	}
	bits := math.Float32bits(x)
	exp := int((bits>>23)&255) + n
	if exp <= 0 {
		return 0
	}
	if exp >= 255 {
		if x < 0 {
			return math.Float32frombits(0xFF800000)
		}
		return math.Float32frombits(0x7F800000)
	}
	mag := bits & 0x807FFFFF
	bits = mag | uint32(exp)<<23
	return math.Float32frombits(bits)
}

func Exp(x float32) float32 {
	if x > 80 {
		return math.Float32frombits(0x7F800000)
	}
	if x < -80 {
		return 0
	}
	n := Floor(x * InvLn2)
	nl := n * Ln2
	f := x - nl
	p := expC5
	p = Madd(p, f, expC4)
	p = Madd(p, f, expC3)
	p = Madd(p, f, oneHalf)
	p = Madd(p, f, 1)
	p = Madd(p, f, 1)
	ni := int(n)
	return Ldexp(p, ni)
}

func Log(x float32) float32 {
	if x <= Epsilon {
		return -87
	}
	bits := math.Float32bits(x)
	e := int((bits>>23)&255) - 127
	mant := bits & 0x7FFFFF
	packed := mant | 0x3F800000
	m := math.Float32frombits(packed)
	z := m - 1
	p := logC4
	p = Madd(p, z, logC3)
	p = Madd(p, z, logC2)
	p = Madd(p, z, negHalf)
	p = Madd(p, z, 1)
	p = p * z
	ef := float32(e)
	eLn2 := ef * Ln2
	return p + eLn2
}

func Pow(x, y float32) float32 {
	if x <= 0 {
		return 0
	}
	l := Log(x)
	m := y * l
	return Exp(m)
}

func Lerp(a, b, t float32) float32 {
	d := b - a
	return Madd(d, t, a)
}

func LerpVec(a, b Vec3, t float32) Vec3 {
	return Vec3{X: Lerp(a.X, b.X, t), Y: Lerp(a.Y, b.Y, t), Z: Lerp(a.Z, b.Z, t)}
}

func MoveTowards(a, b, maxDelta float32) float32 {
	d := b - a
	ad := Abs(d)
	if ad <= maxDelta {
		return b
	}
	return Madd(Sign(d), maxDelta, a)
}

func MoveTowardsVec(a, b Vec3, maxDelta float32) Vec3 {
	d := Sub(b, a)
	dist := Length(d)
	if dist <= maxDelta || dist < Epsilon {
		return b
	}
	s := maxDelta / dist
	return Add(a, Scale(d, s))
}

func Add(a, b Vec3) Vec3 {
	return Vec3{X: a.X + b.X, Y: a.Y + b.Y, Z: a.Z + b.Z}
}

func Sub(a, b Vec3) Vec3 {
	return Vec3{X: a.X - b.X, Y: a.Y - b.Y, Z: a.Z - b.Z}
}

func Scale(a Vec3, s float32) Vec3 {
	return Vec3{X: a.X * s, Y: a.Y * s, Z: a.Z * s}
}

func Dot(a, b Vec3) float32 {
	x := a.X * b.X
	y := a.Y * b.Y
	z := a.Z * b.Z
	s := x + y
	s = s + z
	return s
}

func LengthSq(a Vec3) float32 {
	return Dot(a, a)
}

func Length(a Vec3) float32 {
	return Sqrt(LengthSq(a))
}

func Normalize(a Vec3) Vec3 {
	ls := LengthSq(a)
	lim := Epsilon * Epsilon
	if ls < lim {
		return Vec3{}
	}
	inv := 1 / Sqrt(ls)
	return Scale(a, inv)
}

func Slerp(a, b Vec3, t float32) Vec3 {
	na := Normalize(a)
	nb := Normalize(b)
	d := Dot(na, nb)
	d = Clamp(d, -1, 1)
	theta := Acos(d)
	if Abs(theta) < Epsilon {
		return Normalize(LerpVec(na, nb, t))
	}
	st := Sin(theta)
	if Abs(st) < Epsilon {
		return Normalize(LerpVec(na, nb, t))
	}
	w0 := Sin((1-t)*theta) / st
	w1 := Sin(t*theta) / st
	r := Add(Scale(na, w0), Scale(nb, w1))
	return Normalize(r)
}

func YawFromQuant(q uint16) float32 {
	return float32(q) * (Tau / 65536)
}

func PitchFromQuant(q uint16) float32 {
	return float32(q)*(Pi/65535) - HalfPi
}

func DegToRad(deg float32) float32 {
	return deg * Deg2Rad
}

func HorizLength(v Vec3) float32 {
	x := v.X * v.X
	z := v.Z * v.Z
	s := x + z
	return Sqrt(s)
}

type Quat struct {
	X, Y, Z, W float32
}

func QuatIdentity() Quat {
	return Quat{W: 1}
}

func Cross(a, b Vec3) Vec3 {
	x := a.Y * b.Z
	x = x - a.Z*b.Y
	y := a.Z * b.X
	y = y - a.X*b.Z
	z := a.X * b.Y
	z = z - a.Y*b.X
	return Vec3{X: x, Y: y, Z: z}
}

func QuatMul(a, b Quat) Quat {
	x0 := a.W * b.X
	x1 := a.X * b.W
	x2 := a.Y * b.Z
	x3 := a.Z * b.Y
	x := x0 + x1
	x = x + x2
	x = x - x3
	y0 := a.W * b.Y
	y1 := a.Y * b.W
	y2 := a.Z * b.X
	y3 := a.X * b.Z
	y := y0 + y1
	y = y + y2
	y = y - y3
	z0 := a.W * b.Z
	z1 := a.Z * b.W
	z2 := a.X * b.Y
	z3 := a.Y * b.X
	z := z0 + z1
	z = z + z2
	z = z - z3
	w0 := a.W * b.W
	w1 := a.X * b.X
	w2 := a.Y * b.Y
	w3 := a.Z * b.Z
	w := w0 - w1
	w = w - w2
	w = w - w3
	return Quat{X: x, Y: y, Z: z, W: w}
}

func Rotate(q Quat, v Vec3) Vec3 {
	u := Vec3{X: q.X, Y: q.Y, Z: q.Z}
	t := Cross(u, v)
	t = Scale(t, 2)
	a := Scale(t, q.W)
	b := Cross(u, t)
	r := Add(v, a)
	r = Add(r, b)
	return r
}

func InverseRotate(q Quat, v Vec3) Vec3 {
	return Rotate(Quat{X: -q.X, Y: -q.Y, Z: -q.Z, W: q.W}, v)
}

func NormalizeQuat(q Quat) Quat {
	ls := q.X * q.X
	ls = ls + q.Y*q.Y
	ls = ls + q.Z*q.Z
	ls = ls + q.W*q.W
	lim := Epsilon * Epsilon
	if ls < lim {
		return QuatIdentity()
	}
	inv := 1 / Sqrt(ls)
	return Quat{X: q.X * inv, Y: q.Y * inv, Z: q.Z * inv, W: q.W * inv}
}

func IntegrateQuat(q Quat, omega Vec3, dt float32) Quat {
	wq := Quat{X: omega.X, Y: omega.Y, Z: omega.Z}
	dq := QuatMul(wq, q)
	h := dt * 0.5
	n := Quat{
		X: Madd(dq.X, h, q.X),
		Y: Madd(dq.Y, h, q.Y),
		Z: Madd(dq.Z, h, q.Z),
		W: Madd(dq.W, h, q.W),
	}
	return NormalizeQuat(n)
}

func SlerpQuat(a, b Quat, t float32) Quat {
	d := a.X * b.X
	d = d + a.Y*b.Y
	d = d + a.Z*b.Z
	d = d + a.W*b.W
	bb := b
	if d < 0 {
		bb = Quat{X: -b.X, Y: -b.Y, Z: -b.Z, W: -b.W}
		d = -d
	}
	if d > 0.9995 {
		l := Quat{
			X: Lerp(a.X, bb.X, t),
			Y: Lerp(a.Y, bb.Y, t),
			Z: Lerp(a.Z, bb.Z, t),
			W: Lerp(a.W, bb.W, t),
		}
		return NormalizeQuat(l)
	}
	d = Clamp(d, -1, 1)
	theta := Acos(d)
	st := Sin(theta)
	if Abs(st) < Epsilon {
		return NormalizeQuat(a)
	}
	w0 := Sin((1-t)*theta) / st
	w1 := Sin(t*theta) / st
	return NormalizeQuat(Quat{
		X: a.X*w0 + bb.X*w1,
		Y: a.Y*w0 + bb.Y*w1,
		Z: a.Z*w0 + bb.Z*w1,
		W: a.W*w0 + bb.W*w1,
	})
}

func YawFromQuat(q Quat) float32 {
	f := Rotate(q, Vec3{Z: 1})
	return Atan2(f.X, f.Z)
}

func QuatFromYaw(yaw float32) Quat {
	h := yaw * 0.5
	return Quat{Y: Sin(h), W: Cos(h)}
}

func AimDir(yaw, pitch float32) Vec3 {
	cp := Cos(pitch)
	sp := Sin(pitch)
	sy := Sin(yaw)
	cy := Cos(yaw)
	return Normalize(Vec3{X: sy * cp, Y: sp, Z: cy * cp})
}

func YawRotate(local Vec3, yaw float32) Vec3 {
	s := Sin(yaw)
	c := Cos(yaw)
	x := c * local.X
	x = Madd(s, local.Z, x)
	z := c * local.Z
	t := s * local.X
	z = z - t
	return Vec3{X: x, Y: local.Y, Z: z}
}

func YawToQuant(yaw float32) uint16 {
	t := yaw / Tau
	t = t - Floor(t)
	q := int(t*65536 + 0.5)
	return uint16(q & 65535)
}

func PitchToQuant(pitch float32) uint16 {
	n := (pitch + HalfPi) / Pi
	if n < 0 {
		n = 0
	}
	if n > 1 {
		n = 1
	}
	q := int(n*65535 + 0.5)
	if q < 0 {
		q = 0
	}
	if q > 65535 {
		q = 65535
	}
	return uint16(q)
}

func Hermite(p0, v0, p1, v1, t, dt float32) float32 {
	t2 := t * t
	t3 := t2 * t
	h00 := 2 * t3
	h00 = h00 - 3*t2
	h00 = h00 + 1
	h10 := t3
	h10 = h10 - 2*t2
	h10 = h10 + t
	h01 := -2 * t3
	h01 = h01 + 3*t2
	h11 := t3
	h11 = h11 - t2
	a := p0 * h00
	b := (v0 * dt) * h10
	c := p1 * h01
	d := (v1 * dt) * h11
	s := a + b
	s = s + c
	s = s + d
	return s
}

func HermiteVec(p0, v0, p1, v1 Vec3, t, dt float32) Vec3 {
	return Vec3{
		X: Hermite(p0.X, v0.X, p1.X, v1.X, t, dt),
		Y: Hermite(p0.Y, v0.Y, p1.Y, v1.Y, t, dt),
		Z: Hermite(p0.Z, v0.Z, p1.Z, v1.Z, t, dt),
	}
}
