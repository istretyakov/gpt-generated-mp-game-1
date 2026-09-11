namespace Game.Net
{
    public sealed class DiagnosticsState
    {
        public uint ServerTick;
        public uint LocalTick;
        public float RttMs;
        public float JitterMs;
        public float Loss;
        public int InterpBuffer;
        public int CorrectionsPerSec;
        public float CorrectionAvg;
        public int BytesIn;
        public int BytesOut;
        public int ReplayedTicks;
        public ConnectionState Connection;
        public string StatusText = "disconnected";
        public string RejectReason = "";
        public ushort ClientId;
        public ulong ConfigHash;
        public ulong MapHash;
        public int MoveX;
        public int MoveY;
        public bool KeyboardReady;
        public float PosX;
        public float PosZ;
        public float SpeedKmh;
        public float EngineRpm;
        public bool HitMarker;
        public byte Ammo;
        public byte WeaponId;
    }
}
