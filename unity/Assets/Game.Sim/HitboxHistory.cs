namespace Game.Sim
{
    public sealed class HitboxHistory
    {
        public struct Frame
        {
            public uint Tick;
            public bool Valid;
            public bool[] POcc;
            public bool[] PDead;
            public SimVec3[] PPos;
            public float[] PYaw;
            public bool[] VOcc;
            public SimVec3[] VPos;
            public SimQuat[] VOri;
            public bool[] ROcc;
            public SimVec3[] RPos;
            public SimVec3[] RHalf;
        }

        readonly Frame[] _frames = new Frame[SimLimits.HitboxHistoryCap];
        int _head;
        int _n;

        public HitboxHistory()
        {
            for (int i = 0; i < _frames.Length; i++)
            {
                _frames[i] = NewFrame();
            }
        }

        static Frame NewFrame()
        {
            return new Frame
            {
                POcc = new bool[SimLimits.MaxPlayers],
                PDead = new bool[SimLimits.MaxPlayers],
                PPos = new SimVec3[SimLimits.MaxPlayers],
                PYaw = new float[SimLimits.MaxPlayers],
                VOcc = new bool[SimLimits.MaxVehicles],
                VPos = new SimVec3[SimLimits.MaxVehicles],
                VOri = new SimQuat[SimLimits.MaxVehicles],
                ROcc = new bool[SimLimits.MaxProps],
                RPos = new SimVec3[SimLimits.MaxProps],
                RHalf = new SimVec3[SimLimits.MaxProps]
            };
        }

        public void Store(in WorldState w)
        {
            Frame f = _frames[_head];
            f.Tick = unchecked((uint)w.Tick);
            f.Valid = true;
            for (int i = 0; i < SimLimits.MaxPlayers; i++)
            {
                var p = w.Players[i];
                f.POcc[i] = p.Occupied;
                f.PDead[i] = p.MoveState == MoveState.Dead || p.Hp <= 0f;
                f.PPos[i] = p.Position;
                f.PYaw[i] = p.Yaw;
            }
            for (int i = 0; i < SimLimits.MaxVehicles; i++)
            {
                var v = w.Vehicles[i];
                f.VOcc[i] = v.Occupied;
                f.VPos[i] = v.Position;
                f.VOri[i] = v.Orientation;
            }
            for (int i = 0; i < SimLimits.MaxProps; i++)
            {
                var r = w.Props[i];
                f.ROcc[i] = r.Occupied;
                f.RPos[i] = r.Position;
                f.RHalf[i] = r.Half;
            }
            _frames[_head] = f;
            _head = (_head + 1) % SimLimits.HitboxHistoryCap;
            if (_n < SimLimits.HitboxHistoryCap)
            {
                _n++;
            }
        }

        public bool TryGet(uint tick, out Frame frame)
        {
            for (int i = 0; i < _frames.Length; i++)
            {
                Frame f = _frames[i];
                if (f.Valid && f.Tick == tick)
                {
                    frame = f;
                    return true;
                }
            }
            frame = default;
            return false;
        }
    }
}
