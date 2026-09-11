using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace Game.Sim.Tests
{
    public sealed class AsmdefGuardTests
    {
        [Test]
        public void GameSimHasNoUnityEngineUsing()
        {
            var dir = Path.Combine(Application.dataPath, "Game.Sim");
            foreach (var file in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
            {
                var text = File.ReadAllText(file);
                Assert.That(text, Does.Not.Contain("using UnityEngine"), file);
            }
        }

        [Test]
        public void GameSimHasNoEngineReferences()
        {
            var path = Path.Combine(Application.dataPath, "Game.Sim", "Game.Sim.asmdef");
            var json = File.ReadAllText(path);
            Assert.That(json, Does.Contain("\"noEngineReferences\": true"));
        }

        [Test]
        public void GameSimDataHasNoEngineReferences()
        {
            var path = Path.Combine(Application.dataPath, "Game.Sim.Data", "Game.Sim.Data.asmdef");
            var json = File.ReadAllText(path);
            Assert.That(json, Does.Contain("\"noEngineReferences\": true"));
        }

        [Test]
        public void GameSimDoesNotReferenceChat()
        {
            var dir = Path.Combine(Application.dataPath, "Game.Sim");
            foreach (var file in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
            {
                var text = File.ReadAllText(file);
                Assert.That(text, Does.Not.Contain("ChatSend"), file);
                Assert.That(text, Does.Not.Contain("ChatClient"), file);
                Assert.That(text, Does.Not.Contain("Game.Net.Chat"), file);
            }
        }

        [Test]
        public void NullSimulationTicks()
        {
            var sim = new Game.Sim.NullSimulation();
            var inputs = new Game.Sim.SimInputSet();
            sim.Step(in inputs);
            Assert.AreEqual(1, sim.Tick);
        }
    }
}
