namespace Game.Sim
{
    public struct Pcg32
    {
        public ulong State;
        public ulong Inc;

        public static Pcg32 Seed(ulong seed, ulong stream)
        {
            var rng = new Pcg32
            {
                State = 0UL,
                Inc = (stream << 1) | 1UL
            };
            rng.NextU32();
            rng.State += seed;
            rng.NextU32();
            return rng;
        }

        public uint NextU32()
        {
            ulong old = State;
            State = old * 6364136223846793005UL + Inc;
            uint xorshifted = (uint)(((old >> 18) ^ old) >> 27);
            int rot = (int)(old >> 59);
            return (xorshifted >> rot) | (xorshifted << ((-rot) & 31));
        }

        public float NextFloat01()
        {
            uint bits = NextU32() >> 8;
            return bits * SimMath.Inv16777216;
        }
    }
}
