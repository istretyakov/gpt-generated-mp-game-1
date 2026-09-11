package protocol

func TickDelta(a, b uint32) int32 {
	return int32(a - b)
}

func TickGreater(a, b uint32) bool {
	return int32(a-b) > 0
}

func TickAbsDelta(a, b uint32) int32 {
	d := TickDelta(a, b)
	if d < 0 {
		return -d
	}
	return d
}
