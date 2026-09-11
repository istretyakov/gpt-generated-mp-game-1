package sim

import "mpgame/server/internal/simmath"

func rayCapsule(ro, rd simmath.Vec3, maxDist float32, pa, pb simmath.Vec3, ra float32) (float32, bool) {
	if maxDist < simmath.Epsilon || ra < simmath.Epsilon {
		return 2, false
	}
	ba := simmath.Sub(pb, pa)
	oa := simmath.Sub(ro, pa)
	baba := simmath.Dot(ba, ba)
	bard := simmath.Dot(ba, rd)
	baoa := simmath.Dot(ba, oa)
	rdoa := simmath.Dot(rd, oa)
	oaoa := simmath.Dot(oa, oa)
	a := baba
	a = a - bard*bard
	b := baba * rdoa
	b = b - baoa*bard
	c := baba * oaoa
	c = c - baoa*baoa
	ra2 := ra * ra
	c = c - ra2*baba
	t := float32(-1)
	if a > simmath.Epsilon {
		h := b * b
		h = h - a*c
		if h >= 0 {
			sh := simmath.Sqrt(h)
			t = -b
			t = t - sh
			t = t / a
			y := baoa
			y = y + t*bard
			if y > 0 && y < baba {
				return acceptT(t, maxDist)
			}
		}
	}
	oc := oa
	if baoa+t*bard > baba {
		oc = simmath.Sub(ro, pb)
	}
	b = simmath.Dot(rd, oc)
	c = simmath.Dot(oc, oc)
	c = c - ra2
	hs := b * b
	hs = hs - c
	if hs > 0 {
		t = -b
		t = t - simmath.Sqrt(hs)
		return acceptT(t, maxDist)
	}
	return 2, false
}

func raySphere(ro, rd simmath.Vec3, maxDist float32, c simmath.Vec3, ra float32) (float32, bool) {
	oc := simmath.Sub(ro, c)
	b := simmath.Dot(rd, oc)
	q := simmath.Dot(oc, oc)
	q = q - ra*ra
	h := b * b
	h = h - q
	if h < 0 {
		return 2, false
	}
	t := -b
	t = t - simmath.Sqrt(h)
	return acceptT(t, maxDist)
}

func rayObb(ro, rd simmath.Vec3, maxDist float32, center simmath.Vec3, q simmath.Quat, half simmath.Vec3) (float32, bool) {
	o := simmath.InverseRotate(q, simmath.Sub(ro, center))
	d := simmath.InverseRotate(q, rd)
	tmin := float32(0)
	tmax := maxDist
	ok := true
	tmin, tmax, ok = slab(o.X, d.X, half.X, tmin, tmax)
	if !ok {
		return 2, false
	}
	tmin, tmax, ok = slab(o.Y, d.Y, half.Y, tmin, tmax)
	if !ok {
		return 2, false
	}
	tmin, tmax, ok = slab(o.Z, d.Z, half.Z, tmin, tmax)
	if !ok {
		return 2, false
	}
	if tmin > maxDist || tmax < 0 {
		return 2, false
	}
	t := tmin
	if t < 0 {
		t = tmax
	}
	return acceptT(t, maxDist)
}

func rayAabb(ro, rd simmath.Vec3, maxDist float32, center, half simmath.Vec3) (float32, bool) {
	o := simmath.Sub(ro, center)
	tmin := float32(0)
	tmax := maxDist
	ok := true
	tmin, tmax, ok = slab(o.X, rd.X, half.X, tmin, tmax)
	if !ok {
		return 2, false
	}
	tmin, tmax, ok = slab(o.Y, rd.Y, half.Y, tmin, tmax)
	if !ok {
		return 2, false
	}
	tmin, tmax, ok = slab(o.Z, rd.Z, half.Z, tmin, tmax)
	if !ok {
		return 2, false
	}
	if tmin > maxDist || tmax < 0 {
		return 2, false
	}
	t := tmin
	if t < 0 {
		t = tmax
	}
	return acceptT(t, maxDist)
}

func slab(o, d, h, tmin, tmax float32) (float32, float32, bool) {
	if simmath.Abs(d) < simmath.Epsilon {
		return tmin, tmax, o >= -h && o <= h
	}
	inv := 1 / d
	t1 := (-h - o) * inv
	t2 := (h - o) * inv
	if t1 > t2 {
		t1, t2 = t2, t1
	}
	if t1 > tmin {
		tmin = t1
	}
	if t2 < tmax {
		tmax = t2
	}
	return tmin, tmax, tmin <= tmax
}

func acceptT(t, maxDist float32) (float32, bool) {
	if t < 0 || t > maxDist {
		return 2, false
	}
	return t / maxDist, true
}
