using Game.Input;
using Game.Net;
using Game.Presentation;
using Game.Sim;
using Game.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.App
{
    public sealed class NetworkClientBootstrap : MonoBehaviour
    {
        UdpTransport _udp;
        ITransport _pipe;
        SimulatedNetworkTransport _emuPipe;
        HandshakeClient _hs;
        ClientSession _session;
        DiagnosticsState _diag;
        StopwatchTimeSource _time;
        LaunchArgs _args;
        NetworkEmulationParams _emu;
        bool _viewsReady;
        InputCollector _input;
        ChatView _chatView;
        PresentationRoot _presenter;
        readonly PresentEntity[] _present = new PresentEntity[128];

        public void Initialize(LaunchArgs args)
        {
            _args = args;
            _input = new InputCollector();
            StartSession();
            if (!_viewsReady)
            {
                _presenter = gameObject.AddComponent<PresentationRoot>();
                _presenter.Initialize();
                var overlay = gameObject.AddComponent<DiagnosticsOverlay>();
                overlay.Initialize(_diag, _emu, ApplyEmu, _input);
                _viewsReady = true;
            }
        }

        void StartSession()
        {
            var cfg = SimConfigFiles.Load();
            if (_diag == null)
            {
                _diag = new DiagnosticsState();
            }
            _diag.ServerTick = 0;
            _diag.RejectReason = "";
            _diag.ConfigHash = cfg.Hash;
            _diag.MapHash = Game.Sim.Data.ConfigHash.MapHash(_args.MapName);
            _time = new StopwatchTimeSource();
            _udp = new UdpTransport();
            ParseAddress(_args.Address, out var host, out var port);
            _udp.Connect(host, port);
            _emuPipe = new SimulatedNetworkTransport(_udp, _time, _emu);
            _pipe = _emuPipe;
            _hs = new HandshakeClient(_udp, cfg, _args.Nickname, _args.Password, _args.MapName, _diag, _time, _pipe, _args.Skin);
            _hs.DriveKeepalive = true;
            _session = null;
            _hs.Begin();
        }

        void ApplyEmu(NetworkEmulationParams p)
        {
            _emu = p;
            if (_emuPipe != null)
            {
                _emuPipe.Params = p;
            }
        }

        void Update()
        {
            if (_hs == null)
            {
                return;
            }
            if (_session == null)
            {
                _hs.Update();
                if (_hs.IsConnected)
                {
                    BeginPlay();
                }
            }
            else
            {
                _input.BeginFrame();
                _presenter.SetLook(_input.LookYawRadians, _input.LookPitchRadians);
                _session.Update();
                ApplyViews();
            }
            var st = _pipe != null ? _pipe.Stats : default;
            _diag.BytesIn = st.BytesIn;
            _diag.BytesOut = st.BytesOut;
            if (_session == null)
            {
                _diag.RttMs = st.RttMs;
                _diag.JitterMs = st.JitterMs;
                _diag.Loss = st.Loss;
            }
        }

        void BeginPlay()
        {
            _hs.DriveKeepalive = false;
            var cfg = SimConfigFiles.Load();
            var framed = new FramedTransport(_pipe, _hs.SessionId, _hs.SessionKey);
            var sim = new Simulation(cfg, CollisionWorld.FlatGround());
            _session = new ClientSession(framed, _time, sim, _diag.ClientId, _diag, cfg, ClientNetConfig.Multiplayer(cfg));
            _session.BuildInput = t => _input.Collect(unchecked((int)t));
            _session.Chat.RegisterSelf(_diag.ClientId, _args.Nickname);
            _session.Start(_diag.ServerTick, new SimVec3(0f, 0.9f, 0f), 1);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (_chatView == null)
            {
                _chatView = gameObject.AddComponent<ChatView>();
            }
            _chatView.Initialize(_session.Chat, _input, _time);
        }

        void ApplyViews()
        {
            if (_presenter == null || _session == null)
            {
                return;
            }
            var f = _session.Views;
            int n = f.Count;
            for (int i = 0; i < n; i++)
            {
                var e = f.Entities[i];
                _present[i] = new PresentEntity
                {
                    Slot = e.Slot,
                    Skin = _session.SkinForSlot(e.Slot),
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
            _presenter.Apply(_present, n);
            for (int i = 0; i < _session.FxCount; i++)
            {
                _presenter.Fx.Push(in _session.FxEvents[i], _session.FxInstant[i]);
            }
            _session.ClearFx();
            _presenter.Fx.Tick(_session.Views.RenderTick, _session.Predicted.Slot, _present, n, Time.deltaTime);
        }

        void OnGUI()
        {
            if (GUI.Button(new Rect(Screen.width - 160, 12, 148, 28), "Disconnect"))
            {
                DisconnectToMenu();
            }
            if (_diag != null && (_diag.Connection == ConnectionState.Rejected ||
                                  _diag.Connection == ConnectionState.Disconnected))
            {
                if (GUI.Button(new Rect(Screen.width - 160, 48, 148, 28), "Reconnect"))
                {
                    Reconnect();
                }
            }
        }

        void Reconnect()
        {
            _hs?.Disconnect();
            _session = null;
            StartSession();
        }

        void DisconnectToMenu()
        {
            _hs?.Disconnect();
            SceneManager.LoadScene("MainMenu");
        }

        void OnDestroy()
        {
            _hs?.Disconnect();
            _input?.Dispose();
        }

        static void ParseAddress(string address, out string host, out int port)
        {
            host = "127.0.0.1";
            port = 7777;
            if (string.IsNullOrEmpty(address))
            {
                return;
            }
            var idx = address.LastIndexOf(':');
            if (idx <= 0)
            {
                host = address;
                return;
            }
            host = address.Substring(0, idx);
            if (!int.TryParse(address.Substring(idx + 1), out port))
            {
                port = 7777;
            }
        }
    }
}
