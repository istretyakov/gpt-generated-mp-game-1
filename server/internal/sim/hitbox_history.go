package sim

import "mpgame/server/internal/simmath"

type HitboxFrame struct {
	Tick  uint32
	Valid bool
	POcc  [MaxPlayers]bool
	PDead [MaxPlayers]bool
	PPos  [MaxPlayers]simmath.Vec3
	PYaw  [MaxPlayers]float32
	VOcc  [MaxVehicles]bool
	VPos  [MaxVehicles]simmath.Vec3
	VOri  [MaxVehicles]simmath.Quat
	ROcc  [MaxProps]bool
	RPos  [MaxProps]simmath.Vec3
	RHalf [MaxProps]simmath.Vec3
}

type HitboxHistory struct {
	frames [HitboxHistoryCap]HitboxFrame
	head   int
	n      int
}

func (h *HitboxHistory) Store(w WorldState) {
	f := &h.frames[h.head]
	f.Tick = w.Tick
	f.Valid = true
	for i := 0; i < MaxPlayers; i++ {
		p := w.Players[i]
		f.POcc[i] = p.Occupied
		f.PDead[i] = p.MoveState == MoveDead || p.Hp <= 0
		f.PPos[i] = p.Position
		f.PYaw[i] = p.Yaw
	}
	for i := 0; i < MaxVehicles; i++ {
		v := w.Vehicles[i]
		f.VOcc[i] = v.Occupied
		f.VPos[i] = v.Position
		f.VOri[i] = v.Orientation
	}
	for i := 0; i < MaxProps; i++ {
		r := w.Props[i]
		f.ROcc[i] = r.Occupied
		f.RPos[i] = r.Position
		f.RHalf[i] = r.Half
	}
	h.head = (h.head + 1) % HitboxHistoryCap
	if h.n < HitboxHistoryCap {
		h.n++
	}
}

func (h *HitboxHistory) TryGet(tick uint32) (HitboxFrame, bool) {
	for i := 0; i < HitboxHistoryCap; i++ {
		if h.frames[i].Valid && h.frames[i].Tick == tick {
			return h.frames[i], true
		}
	}
	return HitboxFrame{}, false
}
