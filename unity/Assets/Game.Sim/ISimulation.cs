using System.Collections.Generic;

namespace Game.Sim
{
    public interface ISimulation
    {
        int Tick { get; }
        void Step(in SimInputSet inputs);
        void SaveTo(ref WorldState dst);
        void RestoreFrom(in WorldState src);
        void DrainEvents(List<SimEvent> dst);
    }
}
