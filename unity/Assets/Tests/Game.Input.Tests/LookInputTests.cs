using Game.Input;
using Game.Sim;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Input.Tests
{
    public sealed class LookInputTests
    {
        [TestCase(120)]
        [TestCase(144)]
        [TestCase(240)]
        public void LookUpdatesEveryFrameAndRetainsMotionBetweenTicks(int fps)
        {
            var mouse = InputSystem.AddDevice<Mouse>();
            var config = new LookInputConfig { GamepadRadiansPerSecond = 0 };
            using var input = new InputCollector(config);
            try
            {
                float previous = 0;
                int ticks = 0;
                for (int frame = 1; frame <= fps; frame++)
                {
                    InputSystem.QueueDeltaStateEvent(mouse.delta, new Vector2(600f / fps, 60f / fps));
                    InputSystem.Update();
                    input.BeginFrame();
                    Assert.Greater(input.LookYawRadians, previous, "look must advance without a simulation tick");
                    previous = input.LookYawRadians;
                    if (frame * 60 / fps <= ticks) continue;
                    var command = input.Collect(ticks++);
                    Assert.That(SimMath.YawFromQuant(command.YawQ), Is.EqualTo(input.LookYawRadians).Within(0.0001));
                    Assert.That(SimMath.PitchFromQuant(command.PitchQ), Is.EqualTo(input.LookPitchRadians).Within(0.0001));
                    var second = input.Collect(ticks);
                    Assert.AreEqual(command.YawQ, second.YawQ, "catch-up ticks must not consume the mouse twice");
                }
                Assert.That(input.LookYawRadians, Is.EqualTo(600f * config.MouseRadiansPerPixel).Within(0.00001));
                Assert.That(input.LookPitchRadians, Is.EqualTo(60f * config.MouseRadiansPerPixel).Within(0.00001));
            }
            finally { InputSystem.RemoveDevice(mouse); }
        }

        [Test]
        public void ChatFreezesCurrentFrameAimAndDiscardsLookWhileTyping()
        {
            var mouse = InputSystem.AddDevice<Mouse>();
            using var input = new InputCollector(new LookInputConfig { GamepadRadiansPerSecond = 0 });
            try
            {
                InputSystem.QueueDeltaStateEvent(mouse.delta, new Vector2(10, 5));
                InputSystem.Update(); input.BeginFrame();
                float yaw = input.LookYawRadians;
                float pitch = input.LookPitchRadians;
                input.SetChatOpen(true);
                InputSystem.QueueDeltaStateEvent(mouse.delta, new Vector2(100, 100));
                InputSystem.Update(); input.BeginFrame();
                var held = input.Collect(1);
                Assert.AreEqual(yaw, input.LookYawRadians);
                Assert.AreEqual(pitch, input.LookPitchRadians);
                Assert.That(SimMath.YawFromQuant(held.YawQ), Is.EqualTo(yaw).Within(0.0001));
                input.SetChatOpen(false);
                InputSystem.Update(); input.BeginFrame();
                Assert.AreEqual(yaw, input.LookYawRadians, "typing must not queue a later camera jump");
            }
            finally { InputSystem.RemoveDevice(mouse); }
        }

        [Test]
        public void MouseUpRaisesAimAndPitchIsClamped()
        {
            var mouse = InputSystem.AddDevice<Mouse>();
            var config = new LookInputConfig { GamepadRadiansPerSecond = 0 };
            using var input = new InputCollector(config);
            try
            {
                InputSystem.QueueDeltaStateEvent(mouse.delta, new Vector2(0, 10000));
                InputSystem.Update(); input.BeginFrame();
                Assert.AreEqual(config.MaxPitchRadians, input.LookPitchRadians);
                Assert.Greater(SimMath.AimDir(0, input.LookPitchRadians).Y, 0);
                InputSystem.QueueDeltaStateEvent(mouse.delta, new Vector2(0, -20000));
                InputSystem.Update(); input.BeginFrame();
                Assert.AreEqual(-config.MaxPitchRadians, input.LookPitchRadians);
            }
            finally { InputSystem.RemoveDevice(mouse); }
        }
    }
}
