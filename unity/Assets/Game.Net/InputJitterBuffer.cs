using Game.Protocol;
using Game.Sim;

namespace Game.Net
{
    public sealed class InputJitterBuffer
    {
        const int Cap = 64;
        readonly uint[] _ticks = new uint[Cap];
        readonly InputCommand[] _cmds = new InputCommand[Cap];
        readonly bool[] _filled = new bool[Cap];
        public InputCommand Last;
        public bool HasLast;
        public int StarvedRun;
        public int LateCount;
        public int InvalidCount;
        public int TargetDepth = 2;
        public int Window = 30;

        public void Push(in InputCommand cmd, uint serverTick)
        {
            int tick = cmd.Tick;
            uint ut = unchecked((uint)tick);
            int delta = TickMath.SignedDelta(ut, serverTick);
            if (delta < -Window || delta > Window)
            {
                InvalidCount++;
                return;
            }
            if (TickMath.TickGreater(serverTick, ut))
            {
                LateCount++;
                return;
            }
            int i = (int)(ut % Cap);
            _ticks[i] = ut;
            _cmds[i] = cmd;
            _filled[i] = true;
            Last = cmd;
            HasLast = true;
        }

        public int FutureDepth(uint serverTick)
        {
            int n = 0;
            for (int i = 0; i < Cap; i++)
            {
                if (_filled[i] && TickMath.TickGreater(_ticks[i], serverTick))
                {
                    n++;
                }
            }
            return n;
        }

        public bool TryTake(uint tick, out InputCommand cmd, out bool extrapolated, out bool coast)
        {
            extrapolated = false;
            coast = false;
            int i = (int)(tick % Cap);
            if (_filled[i] && _ticks[i] == tick)
            {
                cmd = _cmds[i];
                _filled[i] = false;
                StarvedRun = 0;
                Last = cmd;
                HasLast = true;
                return true;
            }
            StarvedRun++;
            if (StarvedRun >= 3 || !HasLast)
            {
                cmd = default;
                coast = true;
                return false;
            }
            cmd = RepeatHeld(Last);
            extrapolated = true;
            return true;
        }

        public static InputCommand RepeatHeld(in InputCommand last)
        {
            var buttons = (ButtonFlags)((ushort)last.Buttons & ~InputPayload.OneShotMask);
            return new InputCommand(last.Tick, last.MoveX, last.MoveY, last.YawQ, last.PitchQ, buttons, last.WeaponSlot);
        }
    }
}
