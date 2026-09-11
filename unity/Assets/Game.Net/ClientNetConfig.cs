using Game.Sim.Data;

namespace Game.Net
{
    // Net presentation/prediction knobs. Chosen in bootstrap, not by gameplay mode checks (ARCH-008).
    public readonly struct ClientNetConfig
    {
        public readonly int TickHz;
        public readonly uint InitialLeadTicks;
        public readonly int InterpolationDelayTicks;
        public readonly bool AdaptiveInterpolation;
        public readonly bool TimeDilation;
        public readonly bool PredictionPassthrough;

        public ClientNetConfig(
            int tickHz,
            uint initialLeadTicks,
            int interpolationDelayTicks,
            bool adaptiveInterpolation,
            bool timeDilation,
            bool predictionPassthrough)
        {
            TickHz = tickHz > 0 ? tickHz : 60;
            InitialLeadTicks = initialLeadTicks;
            InterpolationDelayTicks = interpolationDelayTicks;
            AdaptiveInterpolation = adaptiveInterpolation;
            TimeDilation = timeDilation;
            PredictionPassthrough = predictionPassthrough;
        }

        public static ClientNetConfig Multiplayer(SimConfig cfg)
        {
            int hz = cfg != null && cfg.TickHz > 0 ? cfg.TickHz : 60;
            return new ClientNetConfig(hz, 8, 4, true, true, false);
        }

        public static ClientNetConfig Loopback(SimConfig cfg)
        {
            int hz = cfg != null && cfg.TickHz > 0 ? cfg.TickHz : 60;
            return new ClientNetConfig(hz, 2, 0, false, false, true);
        }
    }
}
