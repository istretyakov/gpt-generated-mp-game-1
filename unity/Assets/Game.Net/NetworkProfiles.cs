namespace Game.Net
{
    public static class NetworkProfiles
    {
        public static NetworkEmulationParams Lan => new NetworkEmulationParams();

        public static NetworkEmulationParams Good => new NetworkEmulationParams
        {
            DelayMs = 20f,
            JitterMs = 5f,
            Loss = 0.002f
        };

        public static NetworkEmulationParams Typical => new NetworkEmulationParams
        {
            DelayMs = 45f,
            JitterMs = 15f,
            Loss = 0.01f
        };

        public static NetworkEmulationParams Bad => new NetworkEmulationParams
        {
            DelayMs = 90f,
            JitterMs = 40f,
            Loss = 0.03f,
            Reorder = 0.02f
        };

        public static NetworkEmulationParams Awful => new NetworkEmulationParams
        {
            DelayMs = 150f,
            JitterMs = 80f,
            Loss = 0.08f,
            Reorder = 0.05f,
            Duplicate = 0.01f,
            BurstLossMax = 4
        };

        public static NetworkEmulationParams Spiky => new NetworkEmulationParams
        {
            DelayMs = 30f,
            Loss = 0.02f,
            SpikeEveryS = 5f,
            SpikeDelayMs = 200f
        };
    }
}
