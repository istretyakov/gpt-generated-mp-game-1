using System;
using Game.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Input
{
    public sealed class LookInputConfig
    {
        public float MouseRadiansPerPixel = 0.0022f;
        public float GamepadRadiansPerSecond = 1.584f;
        public float MaxPitchRadians = 1.5f;
    }

    public sealed class InputCollector : IDisposable
    {
        readonly LookInputConfig _lookConfig;
        float _yaw;
        float _pitch;
        bool _jumpQueued;
        bool _reloadQueued;
        bool _interactQueued;
        bool _fireHeld;
        byte _weaponSlot;
        bool _handbrakeHeld;
        bool _switchQueued;
        bool _guiW, _guiA, _guiS, _guiD;
        bool _guiUp, _guiDown, _guiLeft, _guiRight;
        bool _guiShift, _guiSpace, _guiR, _guiCtrl;
        bool _guiEHeld, _guiQHeld;
        bool _disposed;
        bool _chatOpen;
        ushort _holdYawQ;
        ushort _holdPitchQ;
        InputActionMap _playerMap;
        InputActionMap _uiMap;
        InputAction _openChat;
        InputAction _openCmd;
        InputAction _submit;
        InputAction _cancel;

        public sbyte LastMoveX { get; private set; }
        public sbyte LastMoveY { get; private set; }
        public bool KeyboardReady { get; private set; }
        public bool ChatOpen => _chatOpen;
        public float LookYawRadians => _yaw;
        public float LookPitchRadians => _pitch;
        public bool OpenChatPressed { get; private set; }
        public bool OpenCommandPressed { get; private set; }
        public bool ChatSubmitPressed { get; private set; }
        public bool ChatCancelPressed { get; private set; }

        public InputCollector(LookInputConfig lookConfig = null)
        {
            _lookConfig = lookConfig ?? new LookInputConfig();
            ApplyPlayModeSettings();
            EnsureKeyboard();
            BuildMaps();
        }

        void BuildMaps()
        {
            _playerMap = new InputActionMap("Player");
            _openChat = _playerMap.AddAction("OpenChat", InputActionType.Button);
            _openChat.AddBinding("<Keyboard>/enter");
            _openChat.AddBinding("<Keyboard>/t");
            _openCmd = _playerMap.AddAction("OpenCommand", InputActionType.Button);
            _openCmd.AddBinding("<Keyboard>/slash");
            _uiMap = new InputActionMap("UI");
            _submit = _uiMap.AddAction("Submit", InputActionType.Button);
            _submit.AddBinding("<Keyboard>/enter");
            _cancel = _uiMap.AddAction("Cancel", InputActionType.Button);
            _cancel.AddBinding("<Keyboard>/escape");
            _playerMap.Enable();
            _uiMap.Disable();
        }

        public void SetChatOpen(bool open)
        {
            if (open == _chatOpen)
            {
                return;
            }
            _chatOpen = open;
            if (open)
            {
                _holdYawQ = QuantYaw16(_yaw);
                _holdPitchQ = QuantPitch16(_pitch);
                _jumpQueued = false;
                _reloadQueued = false;
                _interactQueued = false;
                _switchQueued = false;
                _fireHeld = false;
                _playerMap?.Disable();
                _uiMap?.Enable();
            }
            else
            {
                _uiMap?.Disable();
                _playerMap?.Enable();
            }
        }

        public void BeginFrame()
        {
            ApplyPlayModeSettings();
            var kb = EnsureKeyboard();
            KeyboardReady = kb != null && kb.enabled;
            OpenChatPressed = false;
            OpenCommandPressed = false;
            ChatSubmitPressed = false;
            ChatCancelPressed = false;
            if (_chatOpen)
            {
                ChatSubmitPressed = _submit != null && _submit.WasPressedThisFrame();
                ChatCancelPressed = _cancel != null && _cancel.WasPressedThisFrame();
                _jumpQueued = false;
                _reloadQueued = false;
                _fireHeld = false;
                return;
            }
            GUIUtility.keyboardControl = 0;
            OpenChatPressed = _openChat != null && _openChat.WasPressedThisFrame();
            OpenCommandPressed = _openCmd != null && _openCmd.WasPressedThisFrame();

            float lx = 0f;
            float ly = 0f;
            var mouse = Mouse.current;
            if (mouse != null && mouse.enabled)
            {
                var d = mouse.delta.ReadValue();
                lx += d.x;
                ly += d.y;
            }
            var pad = Gamepad.current;
            if (pad != null && pad.enabled)
            {
                var rs = pad.rightStick.ReadValue();
                float padScale = _lookConfig.GamepadRadiansPerSecond * Time.unscaledDeltaTime;
                _yaw += rs.x * padScale;
                _pitch += rs.y * padScale;
            }
            // Look is sampled once per render frame, even when no simulation tick runs.
            _yaw = Mathf.Repeat(_yaw + lx * _lookConfig.MouseRadiansPerPixel, 2f * Mathf.PI);
            _pitch = Mathf.Clamp(_pitch + ly * _lookConfig.MouseRadiansPerPixel,
                -_lookConfig.MaxPitchRadians, _lookConfig.MaxPitchRadians);

            _jumpQueued = KeyDown(kb, Key.Space) || _guiSpace || ButtonDown(pad, pad != null ? pad.buttonSouth : null);
            _reloadQueued = KeyDown(kb, Key.R) || _guiR;
            _interactQueued = _interactQueued || KeyDown(kb, Key.E);
            _switchQueued = _switchQueued || KeyDown(kb, Key.Q);
            _handbrakeHeld = _guiCtrl ||
                             (kb != null && (Held(kb, Key.LeftCtrl) || Held(kb, Key.RightCtrl))) ||
                             (pad != null && pad.enabled && pad.buttonEast.isPressed);
            _fireHeld = (mouse != null && mouse.leftButton.isPressed) ||
                        (pad != null && pad.enabled && pad.rightTrigger.isPressed);
            if (KeyDown(kb, Key.Digit1) || KeyDown(kb, Key.Numpad1)) { _weaponSlot = 0; }
            if (KeyDown(kb, Key.Digit2) || KeyDown(kb, Key.Numpad2)) { _weaponSlot = 1; }
            if (KeyDown(kb, Key.Digit3) || KeyDown(kb, Key.Numpad3)) { _weaponSlot = 2; }
            if (KeyDown(kb, Key.Digit4) || KeyDown(kb, Key.Numpad4)) { _weaponSlot = 3; }
        }

        public void NotifyImguiEvent(Event e)
        {
            if (e == null || !e.isKey)
            {
                return;
            }
            bool down = e.type == EventType.KeyDown;
            bool up = e.type == EventType.KeyUp;
            if (!down && !up)
            {
                return;
            }
            bool on = down;
            switch (e.keyCode)
            {
                case KeyCode.W: _guiW = on; break;
                case KeyCode.A: _guiA = on; break;
                case KeyCode.S: _guiS = on; break;
                case KeyCode.D: _guiD = on; break;
                case KeyCode.UpArrow: _guiUp = on; break;
                case KeyCode.DownArrow: _guiDown = on; break;
                case KeyCode.LeftArrow: _guiLeft = on; break;
                case KeyCode.RightArrow: _guiRight = on; break;
                case KeyCode.LeftShift:
                case KeyCode.RightShift: _guiShift = on; break;
                case KeyCode.Space: _guiSpace = on; break;
                case KeyCode.R: _guiR = on; break;
                case KeyCode.E:
                    if (down)
                    {
                        if (!_guiEHeld && !KeyboardReady)
                        {
                            _interactQueued = true;
                        }
                        _guiEHeld = true;
                    }
                    else
                    {
                        _guiEHeld = false;
                    }
                    break;
                case KeyCode.Q:
                    if (down)
                    {
                        if (!_guiQHeld && !KeyboardReady)
                        {
                            _switchQueued = true;
                        }
                        _guiQHeld = true;
                    }
                    else
                    {
                        _guiQHeld = false;
                    }
                    break;
                case KeyCode.LeftControl:
                case KeyCode.RightControl: _guiCtrl = on; break;
            }
        }

        public InputCommand Collect(int tick)
        {
            if (_chatOpen)
            {
                LastMoveX = 0;
                LastMoveY = 0;
                return new InputCommand(tick, 0, 0, _holdYawQ, _holdPitchQ, ButtonFlags.None, _weaponSlot);
            }
            float x = 0f;
            float y = 0f;
            var kb = Keyboard.current;
            if (kb != null && kb.enabled)
            {
                if (Held(kb, Key.A) || Held(kb, Key.LeftArrow) || _guiA || _guiLeft)
                {
                    x -= 1f;
                }
                if (Held(kb, Key.D) || Held(kb, Key.RightArrow) || _guiD || _guiRight)
                {
                    x += 1f;
                }
                if (Held(kb, Key.S) || Held(kb, Key.DownArrow) || _guiS || _guiDown)
                {
                    y -= 1f;
                }
                if (Held(kb, Key.W) || Held(kb, Key.UpArrow) || _guiW || _guiUp)
                {
                    y += 1f;
                }
            }
            else
            {
                if (_guiA || _guiLeft) { x -= 1f; }
                if (_guiD || _guiRight) { x += 1f; }
                if (_guiS || _guiDown) { y -= 1f; }
                if (_guiW || _guiUp) { y += 1f; }
            }
            var pad = Gamepad.current;
            if (pad != null && pad.enabled)
            {
                var st = pad.leftStick.ReadValue();
                if (st.sqrMagnitude > 0.04f)
                {
                    x = st.x;
                    y = st.y;
                }
            }

            ButtonFlags buttons = ButtonFlags.None;
            if ((kb != null && (Held(kb, Key.LeftShift) || Held(kb, Key.RightShift))) ||
                _guiShift ||
                (pad != null && pad.leftStickButton.isPressed))
            {
                buttons |= ButtonFlags.Sprint;
            }
            if (_jumpQueued)
            {
                buttons |= ButtonFlags.Jump;
                _jumpQueued = false;
            }
            if (_reloadQueued)
            {
                buttons |= ButtonFlags.Reload;
                _reloadQueued = false;
            }
            if (_interactQueued)
            {
                buttons |= ButtonFlags.Interact;
                _interactQueued = false;
            }
            if (_switchQueued)
            {
                buttons |= ButtonFlags.SwitchSeat;
                _switchQueued = false;
            }
            if (_handbrakeHeld)
            {
                buttons |= ButtonFlags.Handbrake;
            }
            if (_fireHeld)
            {
                buttons |= ButtonFlags.Fire;
            }

            LastMoveX = ToAxis(x);
            LastMoveY = ToAxis(y);
            var cmd = new InputCommand(tick, LastMoveX, LastMoveY, QuantYaw16(_yaw), QuantPitch16(_pitch), buttons, _weaponSlot);
            _holdYawQ = cmd.YawQ;
            _holdPitchQ = cmd.PitchQ;
            return cmd;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            _playerMap?.Disable();
            _uiMap?.Disable();
            _playerMap?.Dispose();
            _uiMap?.Dispose();
        }

        static Keyboard EnsureKeyboard()
        {
            var kb = Keyboard.current ?? InputSystem.GetDevice<Keyboard>();
            if (kb == null)
            {
                kb = InputSystem.AddDevice<Keyboard>();
            }
            if (kb != null && !kb.enabled)
            {
                InputSystem.EnableDevice(kb);
            }
            return kb;
        }

        static void ApplyPlayModeSettings()
        {
            var settings = InputSystem.settings;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.shortcutKeysConsumeInput = false;
#if UNITY_EDITOR
            settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
        }

        static bool Held(Keyboard kb, Key key)
        {
            var ctrl = kb[key];
            return ctrl != null && ctrl.isPressed;
        }

        static bool KeyDown(Keyboard kb, Key key)
        {
            if (kb == null)
            {
                return false;
            }
            var ctrl = kb[key];
            return ctrl != null && ctrl.wasPressedThisFrame;
        }

        static bool ButtonDown(Gamepad pad, InputControl control)
        {
            _ = pad;
            var button = control as UnityEngine.InputSystem.Controls.ButtonControl;
            return button != null && button.wasPressedThisFrame;
        }

        static sbyte ToAxis(float v)
        {
            if (v > 1f)
            {
                v = 1f;
            }
            if (v < -1f)
            {
                v = -1f;
            }
            return (sbyte)Mathf.RoundToInt(v * 127f);
        }

        static ushort QuantYaw16(float yaw)
        {
            float t = yaw / 6.283185307179586f;
            t -= (float)Math.Floor(t);
            return (ushort)((int)Math.Round(t * 65536f) & 65535);
        }

        static ushort QuantPitch16(float pitch)
        {
            float n = (pitch + 1.57079637f) / 3.14159274f;
            if (n < 0f)
            {
                n = 0f;
            }
            if (n > 1f)
            {
                n = 1f;
            }
            return (ushort)Math.Round(n * 65535f);
        }
    }
}
