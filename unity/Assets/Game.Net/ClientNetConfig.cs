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
        public readonly int SnapshotHz;
        public readonly double MaxExtrapolationSeconds;
        public readonly double RenderClockCorrectionSeconds;
        public readonly double RenderClockMaxRateCorrection;
        public readonly float PositionCorrectionTolerance;
        public readonly float VelocityCorrectionTolerance;
        public readonly float RotationCorrectionToleranceRadians;
        public readonly float HardCorrectionDistance;
        public readonly float HardCorrectionAngleRadians;
        public readonly int MaxReplayTicks;
        public readonly float VehicleCorrectionSeconds;

        public ClientNetConfig(
            int tickHz,
            uint initialLeadTicks,
            int interpolationDelayTicks,
            bool adaptiveInterpolation,
            bool timeDilation,
            bool predictionPassthrough,
            int snapshotHz = 30,
            double maxExtrapolationSeconds = 0.1,
            double renderClockCorrectionSeconds = 0.5,
            double renderClockMaxRateCorrection = 0.05)
        {
            TickHz = tickHz > 0 ? tickHz : 60;
            InitialLeadTicks = initialLeadTicks;
            InterpolationDelayTicks = interpolationDelayTicks;
            AdaptiveInterpolation = adaptiveInterpolation;
            TimeDilation = timeDilation;
            PredictionPassthrough = predictionPassthrough;
            PositionCorrectionTolerance = 0.02f;
            VelocityCorrectionTolerance = 0.1f;
            RotationCorrectionToleranceRadians = 0.008726646f;
            HardCorrectionDistance = 2f;
            HardCorrectionAngleRadians = 0.5235988f;
            MaxReplayTicks = 32;
            VehicleCorrectionSeconds = 0.15f;
            SnapshotHz = snapshotHz > 0 ? snapshotHz : 30;
            MaxExtrapolationSeconds = maxExtrapolationSeconds;
            RenderClockCorrectionSeconds = renderClockCorrectionSeconds;
            RenderClockMaxRateCorrection = renderClockMaxRateCorrection;
        }

        public static ClientNetConfig Multiplayer(SimConfig cfg)
        {
            int hz = cfg != null && cfg.TickHz > 0 ? cfg.TickHz : 60;
            return new ClientNetConfig(hz, 8, 4, true, true, false, cfg != null ? cfg.SnapshotHz : 30);
        }

        public static ClientNetConfig Loopback(SimConfig cfg)
        {
            int hz = cfg != null && cfg.TickHz > 0 ? cfg.TickHz : 60;
            return new ClientNetConfig(hz, 2, 0, false, false, true, cfg != null ? cfg.SnapshotHz : 30);
        }
    }
}
