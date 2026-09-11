package sim

import "mpgame/server/internal/simmath"

type Plane struct {
	Nx, Ny, Nz, D float32
}

type HitInfo struct {
	Hit        bool
	T          float32
	Nx, Ny, Nz float32
	PlaneIndex int
}

type CollisionWorld struct {
	PlaneCount int
	Planes     [MaxPlanes]Plane
}

func FlatGround() CollisionWorld {
	var w CollisionWorld
	w.AddPlane(0, 1, 0, 0)
	return w
}

func SlopeAlongZ(angleDeg float32) CollisionWorld {
	var w CollisionWorld
	rad := simmath.DegToRad(angleDeg)
	ny := simmath.Cos(rad)
	nz := -simmath.Sin(rad)
	w.AddPlane(0, ny, nz, 0)
	return w
}

func (w *CollisionWorld) AddPlane(nx, ny, nz, d float32) {
	n := simmath.Normalize(simmath.Vec3{X: nx, Y: ny, Z: nz})
	w.Planes[w.PlaneCount] = Plane{Nx: n.X, Ny: n.Y, Nz: n.Z, D: d}
	w.PlaneCount++
}

func FlatGroundWithWallZ(z float32) CollisionWorld {
	w := FlatGround()
	w.AddPlane(0, 0, -1, -z)
	return w
}

func (w *CollisionWorld) Raycast(origin, dir simmath.Vec3, maxDist float32) HitInfo {
	best := HitInfo{T: 2}
	dl := simmath.Length(dir)
	if dl < simmath.Epsilon || maxDist < simmath.Epsilon {
		return best
	}
	nd := simmath.Scale(dir, 1/dl)
	disp := simmath.Scale(nd, maxDist)
	for i := 0; i < w.PlaneCount; i++ {
		p := w.Planes[i]
		pn := simmath.Vec3{X: p.Nx, Y: p.Ny, Z: p.Nz}
		denom := simmath.Dot(pn, disp)
		if denom >= -simmath.Epsilon {
			continue
		}
		sd := simmath.Dot(pn, origin)
		sd = sd - p.D
		t := -sd / denom
		if t >= 0 && t <= 1 && t < best.T {
			best.Hit = true
			best.T = t
			best.Nx = p.Nx
			best.Ny = p.Ny
			best.Nz = p.Nz
			best.PlaneIndex = i
		}
	}
	return best
}

func (w *CollisionWorld) SweepCapsule(pos, disp simmath.Vec3, radius, height float32) HitInfo {
	best := HitInfo{T: 2}
	halfH := height * 0.5
	inner := halfH - radius
	if inner < 0 {
		inner = 0
	}
	for i := 0; i < w.PlaneCount; i++ {
		p := w.Planes[i]
		var cy float32
		if p.Ny >= 0 {
			cy = pos.Y - inner
		} else {
			cy = pos.Y + inner
		}
		support := simmath.Vec3{X: pos.X, Y: cy, Z: pos.Z}
		pn := simmath.Vec3{X: p.Nx, Y: p.Ny, Z: p.Nz}
		sd := simmath.Dot(pn, support)
		sd = sd - p.D
		denom := simmath.Dot(pn, disp)
		hit := false
		t := float32(0)
		if sd < radius {
			hit = true
			t = 0
		} else if denom < -simmath.Epsilon {
			t = (radius - sd) / denom
			if t >= 0 && t <= 1 {
				hit = true
			}
		}
		if hit && t < best.T {
			best.Hit = true
			best.T = t
			best.Nx = p.Nx
			best.Ny = p.Ny
			best.Nz = p.Nz
			best.PlaneIndex = i
		}
	}
	return best
}

func (w *CollisionWorld) Depenetrate(pos *simmath.Vec3, radius, height float32) {
	halfH := height * 0.5
	inner := halfH - radius
	if inner < 0 {
		inner = 0
	}
	for pass := 0; pass < 2; pass++ {
		for i := 0; i < w.PlaneCount; i++ {
			p := w.Planes[i]
			var cy float32
			if p.Ny >= 0 {
				cy = pos.Y - inner
			} else {
				cy = pos.Y + inner
			}
			support := simmath.Vec3{X: pos.X, Y: cy, Z: pos.Z}
			pn := simmath.Vec3{X: p.Nx, Y: p.Ny, Z: p.Nz}
			sd := simmath.Dot(pn, support)
			sd = sd - p.D
			pen := radius - sd
			if pen > 0 {
				*pos = simmath.Add(*pos, simmath.Scale(pn, pen))
			}
		}
	}
}
