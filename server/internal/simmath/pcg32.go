package simmath

type PCG32 struct {
	State uint64
	Inc   uint64
}

func SeedPCG(seed, stream uint64) PCG32 {
	rng := PCG32{
		State: 0,
		Inc:   (stream << 1) | 1,
	}
	rng.NextU32()
	rng.State += seed
	rng.NextU32()
	return rng
}

func (r *PCG32) NextU32() uint32 {
	old := r.State
	r.State = old*6364136223846793005 + r.Inc
	xorshifted := uint32(((old >> 18) ^ old) >> 27)
	rot := int(old >> 59)
	return (xorshifted >> rot) | (xorshifted << ((-rot) & 31))
}

func (r *PCG32) NextFloat01() float32 {
	bits := r.NextU32() >> 8
	return float32(bits) * Inv16777216
}
