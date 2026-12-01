using Game.Input;
using Game.Net;
using Game.Presentation;
using Game.Sim;
using Game.Sim.Data;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Playmode.Tests
{
    public sealed class CameraLookTests
    {
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void CameraFollowsFrameLookBetweenSimulationTicks(int mode)
        {
            var root = new GameObject("CameraLookTest");
            bool hadCamera = Camera.main != null;
            bool hadLight = Object.FindAnyObjectByType<Light>() != null;
            var mouse = InputSystem.AddDevice<Mouse>();
            using var input = new InputCollector(new LookInputConfig { GamepadRadiansPerSecond = 0 });
            try
            {
                var presentation = root.AddComponent<PresentationRoot>();
                presentation.Initialize();
                var cfg = SimConfigLoader.CreateDefault();
                var time = new ManualTimeSource();
                LoopbackTransport.CreatePair(out var a, out var b);
                ITransport transport = mode == 2 ? new SimulatedNetworkTransport(a, time,
                    new NetworkEmulationParams { DelayMs = 75, JitterMs = 30, Loss = 0.03f }, 31) : a;
                var spawn = new SimVec3(0, 0.9f, 0);
                var host = new SimulationHost(new Simulation(cfg, CollisionWorld.FlatGround()), time, new DiagnosticsState(), cfg);
                host.AttachClient(b, 0, spawn, 1);
                var client = new ClientSession(transport, time, new Simulation(cfg, CollisionWorld.FlatGround()), 0,
                    new DiagnosticsState(), cfg, mode == 0 ? ClientNetConfig.Loopback(cfg) : ClientNetConfig.Multiplayer(cfg));
                client.Start(0, spawn, 1);
                client.BuildInput = t => input.Collect((int)t);
                var entities = new PresentEntity[1];
                var camera = Camera.main.transform;
                Quaternion previous = camera.rotation;
                int noTickFrames = 0;
                for (int frame = 0; frame < 144; frame++)
                {
                    InputSystem.QueueDeltaStateEvent(mouse.delta, new Vector2(2, 0.5f));
                    InputSystem.Update(); input.BeginFrame();
                    time.Seconds = (frame + 1) / 144.0;
                    uint beforeTick = client.Clock.LocalTick;
                    if (mode == 0) client.UpdateWithLocalAuthority(host.Update);
                    else { client.Update(); host.Update(); }
                    if (beforeTick == client.Clock.LocalTick) noTickFrames++;
                    var state = client.LocalPlayer;
                    entities[0] = new PresentEntity { Slot = 0, Visible = true, Local = true,
                        Position = new Vector3(state.Position.X, state.Position.Y, state.Position.Z), Yaw = state.Yaw };
                    presentation.SetLook(input.LookYawRadians, input.LookPitchRadians);
                    presentation.Apply(entities, 1);
                    presentation.PresentCamera();
                    var aim = SimMath.AimDir(input.LookYawRadians, input.LookPitchRadians);
                    Assert.Less(Vector3.Distance(camera.forward, new Vector3(aim.X, aim.Y, aim.Z)), 0.00001f);
                    if (frame > 0) Assert.Greater(Quaternion.Angle(previous, camera.rotation), 0.1f);
                    previous = camera.rotation;
                }
                Assert.Greater(noTickFrames, 60, "test must include frames without a simulation tick");
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                Object.DestroyImmediate(root);
                if (!hadCamera && Camera.main != null) Object.DestroyImmediate(Camera.main.gameObject);
                if (!hadLight)
                {
                    var light = Object.FindAnyObjectByType<Light>();
                    if (light != null) Object.DestroyImmediate(light.gameObject);
                }
            }
        }
    }
}
