using System.Collections.Generic;

namespace Game.Sim
{
    public sealed class NullSimulation : ISimulation
    {
        int _tick;

        public int Tick => _tick;

        public void Step(in SimInputSet inputs)
        {
            _ = inputs;
            _tick++;
        }

        public void SaveTo(ref WorldState dst)
        {
            dst.Tick = _tick;
        }

        public void RestoreFrom(in WorldState src)
        {
            _tick = src.Tick;
        }

        public void DrainEvents(List<SimEvent> dst)
        {
            dst.Clear();
        }
    }
}
