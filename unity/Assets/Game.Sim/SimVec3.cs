namespace Game.Sim
{
    public struct SimVec3
    {
        public float X;
        public float Y;
        public float Z;

        public SimVec3(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }
    }

    public struct SimQuat
    {
        public float X;
        public float Y;
        public float Z;
        public float W;

        public SimQuat(float x, float y, float z, float w)
        {
            X = x;
            Y = y;
            Z = z;
            W = w;
        }

        public static SimQuat Identity => new SimQuat(0f, 0f, 0f, 1f);
    }
}
