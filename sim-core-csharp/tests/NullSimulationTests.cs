using Game.Sim;
using NUnit.Framework;

namespace Game.Sim.StandaloneTests
{
    public sealed class NullSimulationTests
    {
        [Test]
        public void StepsAdvanceTick()
        {
            var sim = new NullSimulation();
            var inputs = new SimInputSet();
            sim.Step(in inputs);
            sim.Step(in inputs);
            Assert.AreEqual(2, sim.Tick);
        }
    }
}
