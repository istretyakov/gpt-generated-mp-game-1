using System;
using Game.Input;
using Game.Net;
using UnityEngine;

namespace Game.App
{
    public sealed class DiagnosticsOverlay : MonoBehaviour
    {
        DiagnosticsState _diag;
        InputCollector _inputKeys;
        bool _visible = true;
        NetworkEmulationParams _emu;
        bool _emuVisible;
        Action<NetworkEmulationParams> _onEmu;

        public void Initialize(DiagnosticsState diag, NetworkEmulationParams emu, Action<NetworkEmulationParams> onEmu, InputCollector input = null)
        {
            _diag = diag;
            _emu = emu;
            _onEmu = onEmu;
            _inputKeys = input;
        }

        void OnGUI()
        {
            var e = Event.current;
            _inputKeys?.NotifyImguiEvent(e);
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.F3)
            {
                _visible = !_visible;
                e.Use();
            }
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.F4)
            {
                _emuVisible = !_emuVisible;
                e.Use();
            }
            if (_diag == null)
            {
                return;
            }
            if (_diag.HitMarker)
            {
                float cx = Screen.width * 0.5f;
                float cy = Screen.height * 0.5f;
                GUI.color = Color.red;
                GUI.Label(new Rect(cx - 8, cy - 8, 20, 20), "X");
                GUI.color = Color.white;
            }
            if (_visible)
            {
                GUI.Box(new Rect(8, 8, 360, 250), "F3 diagnostics");
            string io = _diag.StatusText != null && _diag.StatusText.IndexOf("loopback", StringComparison.Ordinal) >= 0
                ? "in/out: loopback"
                : "in/out: " + _diag.BytesIn + " / " + _diag.BytesOut + " B";
            GUI.Label(new Rect(16, 32, 340, 200),
                    "state: " + _diag.StatusText + "\n" +
                    "serverTick: " + _diag.ServerTick + "  localTick: " + _diag.LocalTick + "\n" +
                    "clientId: " + _diag.ClientId + "\n" +
                    "rtt: " + _diag.RttMs.ToString("0.0") + " ms  jitter: " + _diag.JitterMs.ToString("0.0") + "\n" +
                    "loss: " + _diag.Loss.ToString("0.000") + "  interp: " + _diag.InterpBuffer + "\n" +
                    "corrections/s: " + _diag.CorrectionsPerSec + "  avg: " + _diag.CorrectionAvg.ToString("0.000") + " m\n" +
                    "replayed: " + _diag.ReplayedTicks + "\n" +
                    io + "\n" +
                    "kb: " + (_diag.KeyboardReady ? "ok" : "missing") +
                    "  move: " + _diag.MoveX + "," + _diag.MoveY +
                    "  pos: " + _diag.PosX.ToString("0.00") + "," + _diag.PosZ.ToString("0.00") + "\n" +
                    "speed: " + _diag.SpeedKmh.ToString("0") + " km/h  rpm: " + _diag.EngineRpm.ToString("0") + "\n" +
                    "wpn: " + _diag.WeaponId + "  ammo: " + _diag.Ammo + (_diag.HitMarker ? "  HIT" : "") + "\n" +
                    "reject: " + _diag.RejectReason);
            }
            if (_emuVisible)
            {
                GUI.Box(new Rect(8, 230, 360, 220), "F4 network emulation");
                GUI.Label(new Rect(16, 254, 80, 20), "delay");
                _emu.DelayMs = GUI.HorizontalSlider(new Rect(100, 258, 240, 20), _emu.DelayMs, 0, 300);
                GUI.Label(new Rect(16, 278, 80, 20), "jitter");
                _emu.JitterMs = GUI.HorizontalSlider(new Rect(100, 282, 240, 20), _emu.JitterMs, 0, 80);
                GUI.Label(new Rect(16, 302, 80, 20), "loss");
                _emu.Loss = GUI.HorizontalSlider(new Rect(100, 306, 240, 20), _emu.Loss, 0, 0.2f);
                if (GUI.Button(new Rect(16, 330, 50, 22), "LAN"))
                {
                    _emu = NetworkProfiles.Lan;
                    _onEmu?.Invoke(_emu);
                }
                if (GUI.Button(new Rect(70, 330, 50, 22), "Bad"))
                {
                    _emu = NetworkProfiles.Bad;
                    _onEmu?.Invoke(_emu);
                }
                if (GUI.Button(new Rect(124, 330, 60, 22), "Awful"))
                {
                    _emu = NetworkProfiles.Awful;
                    _onEmu?.Invoke(_emu);
                }
                if (GUI.Button(new Rect(188, 330, 60, 22), "Spiky"))
                {
                    _emu = NetworkProfiles.Spiky;
                    _onEmu?.Invoke(_emu);
                }
                if (GUI.Button(new Rect(16, 360, 160, 24), "Apply"))
                {
                    _onEmu?.Invoke(_emu);
                }
                GUI.Label(new Rect(184, 362, 160, 20),
                    ((int)_emu.DelayMs) + "ms / " + (_emu.Loss * 100f).ToString("0.0") + "%");
            }
        }
    }
}
