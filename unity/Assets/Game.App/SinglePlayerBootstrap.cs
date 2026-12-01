using Game.Input;
using Game.Net;
using Game.Presentation;
using Game.Sim;
using Game.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.App
{
    public sealed class SinglePlayerBootstrap : MonoBehaviour
    {
        SimulationHost _host;
        ClientSession _client;
        DiagnosticsState _diag;
        StopwatchTimeSource _time;
        InputCollector _input;
        ChatView _chatView;
        PresentationRoot _presenter;
        readonly PresentEntity[] _present = new PresentEntity[128];

        public DiagnosticsState Diagnostics => _diag;
        public ClientSession Client => _client;
        public SimulationHost Host => _host;

        public void Initialize(byte skin = 0)
        {
            var cfg = SimConfigFiles.Load();
            _diag = new DiagnosticsState();
            _time = new StopwatchTimeSource();
            _input = new InputCollector();
            LoopbackTransport.CreatePair(out var a, out var b);
            var simServer = new Simulation(cfg, CollisionWorld.FlatGround());
            var simClient = new Simulation(cfg, CollisionWorld.FlatGround());
            _host = new SimulationHost(simServer, _time, _diag, cfg);
            var spawn = new SimVec3(0f, 0.9f, 0f);
            _host.AttachClient(b, 0, spawn, 1, "player", skin);
            _client = new ClientSession(a, _time, simClient, 0, _diag, cfg, ClientNetConfig.Loopback(cfg));
            _client.BuildInput = t => _input.Collect(unchecked((int)t));
            _client.Chat.RegisterSelf(0, "player");
            _client.Start(0, spawn, 1);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            _chatView = gameObject.AddComponent<ChatView>();
            _chatView.Initialize(_client.Chat, _input, _time);
            float sedanY = _host.Sim.VehicleRestY();
            var sedanPos = new SimVec3(6f, sedanY, 4f);
            _host.Sim.SpawnVehicle(0, sedanPos, 0f);
            _client.Predicted.Sim.SpawnVehicle(0, sedanPos, 0f);
            _diag.StatusText = "connected (loopback)";
            _presenter = gameObject.AddComponent<PresentationRoot>();
            _presenter.Initialize();
            var overlay = gameObject.AddComponent<DiagnosticsOverlay>();
            overlay.Initialize(_diag, default, _ => { }, _input);
        }

        void OnDestroy()
        {
            _input?.Dispose();
        }

        void Update()
        {
            if (_client == null || _host == null)
            {
                return;
            }
            _input.BeginFrame();
            _presenter.SetLook(_input.LookYawRadians, _input.LookPitchRadians);
            _client.UpdateWithLocalAuthority(() => _host.Update());
            _diag.MoveX = _input.LastMoveX;
            _diag.MoveY = _input.LastMoveY;
            _diag.KeyboardReady = _input.KeyboardReady;
            var lp = _client.LocalPlayer;
            _diag.PosX = lp.Position.X;
            _diag.PosZ = lp.Position.Z;
            _diag.SpeedKmh = SimMath.Length(lp.Velocity) * 3.6f;
            if (lp.SeatVehicleSlot != SimLimits.NoSeat)
            {
                _diag.EngineRpm = _client.Predicted.Sim.State.Vehicles[lp.SeatVehicleSlot].EngineRpm;
            }
            if (_presenter == null)
            {
                return;
            }
            var f = _client.Views;
            for (int i = 0; i < f.Count; i++)
            {
                var e = f.Entities[i];
                _present[i] = new PresentEntity
                {
                    Slot = e.Slot,
                    Skin = _client.SkinForSlot(e.Slot),
                    Visible = e.Visible,
                    Local = e.IsLocal,
                    Position = new Vector3(e.X, e.Y, e.Z),
                    Yaw = e.Yaw,
                    IsVehicle = e.IsVehicle,
                    IsProjectile = e.IsProjectile,
                    IsProp = e.IsProp,
                    Qx = e.Qx,
                    Qy = e.Qy,
                    Qz = e.Qz,
                    Qw = e.Qw,
                    VelX = e.VelX,
                    VelY = e.VelY,
                    VelZ = e.VelZ,
                    SeatIndex = e.SeatIndex,
                    SeatVehicleSlot = e.SeatVehicleSlot,
                    MoveState = e.MoveState
                };
            }
            _presenter.Apply(_present, f.Count);
            for (int i = 0; i < _client.FxCount; i++)
            {
                _presenter.Fx.Push(in _client.FxEvents[i], _client.FxInstant[i]);
            }
            _client.ClearFx();
            _presenter.Fx.Tick(_client.Views.RenderTick, 0, _present, f.Count, Time.deltaTime);
        }

        void OnGUI()
        {
            _input?.NotifyImguiEvent(Event.current);
            if (GUI.Button(new Rect(Screen.width - 160, 12, 148, 28), "Disconnect"))
            {
                SceneManager.LoadScene("MainMenu");
            }
        }
    }
}
