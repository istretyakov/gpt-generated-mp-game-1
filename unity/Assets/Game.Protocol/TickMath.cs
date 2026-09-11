namespace Game.Protocol
{
    public static class TickMath
    {
        public static bool SeqGreater(ushort a, ushort b)
        {
            return (short)(a - b) > 0;
        }

        public static int SignedDelta(uint a, uint b)
        {
            return (int)(a - b);
        }

        public static bool TickGreater(uint a, uint b)
        {
            return (int)(a - b) > 0;
        }

        public static bool TickGreaterOrEqual(uint a, uint b)
        {
            return (int)(a - b) >= 0;
        }

        public static uint TickAdd(uint tick, int delta)
        {
            return (uint)(tick + (uint)delta);
        }

        public static int AbsDelta(uint a, uint b)
        {
            int d = SignedDelta(a, b);
            return d < 0 ? -d : d;
        }
    }
}
