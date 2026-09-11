using Game.Input;
using Game.Net;
using Game.Protocol;
using UnityEngine;

namespace Game.UI
{
    public sealed class ChatView : MonoBehaviour
    {
        ChatClient _chat;
        InputCollector _input;
        ITimeSource _time;
        bool _open;
        string _draft = "";
        int _visible = 8;
        float _fadeS = 10f;
        bool _seedSlash;
        bool _wantFocus;
        CursorLockMode _savedLock;
        bool _savedVisible = true;
        GUIStyle _lineStyle;
        GUIStyle _fieldStyle;
        Texture2D _bg;
        int _built;
        int _openedFrame;

        public void Initialize(ChatClient chat, InputCollector input, ITimeSource time)
        {
            _chat = chat;
            _input = input;
            _time = time;
        }

        public bool IsOpen => _open;

        void OnGUI()
        {
            if (_chat == null || !_chat.Enabled)
            {
                return;
            }
            EnsureStyles();
            HandleKeys();
            float w = 420f;
            float lineH = 18f;
            int show = _open ? Mathf.Min(_chat.Count, 16) : Mathf.Min(_chat.Count, _visible);
            float h = show * lineH + (_open ? 28f : 0f) + 8f;
            var rect = new Rect(8, Screen.height - h - 12, w, h);
            GUI.DrawTexture(rect, _bg);
            double now = _time != null ? _time.Seconds : 0;
            int start = _chat.Count - show;
            for (int i = 0; i < show; i++)
            {
                var line = _chat.LineAt(start + i);
                if (!_open)
                {
                    if (now - line.ReceivedAt > _fadeS)
                    {
                        continue;
                    }
                }
                GUI.color = ColorFor(in line);
                GUI.Label(new Rect(rect.x + 6, rect.y + 4 + i * lineH, w - 12, lineH), line.Display ?? "", _lineStyle);
            }
            GUI.color = Color.white;
            if (_open)
            {
                if (_seedSlash)
                {
                    _draft = "/";
                    _seedSlash = false;
                }
                var e = Event.current;
                if (Time.frameCount == _openedFrame &&
                    (e.type == EventType.KeyDown || e.type == EventType.KeyUp))
                {
                    e.Use();
                }
                GUI.SetNextControlName("ChatField");
                _draft = GUI.TextField(new Rect(rect.x + 6, rect.yMax - 26, w - 12, 22), _draft ?? "", 200, _fieldStyle);
                if (_wantFocus)
                {
                    GUI.FocusControl("ChatField");
                    if (Time.frameCount != _openedFrame &&
                        GUI.GetNameOfFocusedControl() == "ChatField")
                    {
                        _wantFocus = false;
                    }
                }
            }
        }

        void HandleKeys()
        {
            if (_input == null)
            {
                return;
            }
            if (!_open)
            {
                if (_input.OpenCommandPressed)
                {
                    Open(true);
                }
                else if (_input.OpenChatPressed)
                {
                    Open(false);
                }
                return;
            }
            if (_input.ChatCancelPressed)
            {
                Close();
                return;
            }
            if (_input.ChatSubmitPressed && Time.frameCount != _openedFrame)
            {
                Submit();
                Close();
            }
        }

        void Submit()
        {
            var text = _draft ?? "";
            _draft = "";
            if (_chat.TrySubmit(text, out _))
            {
                _chat.Dirty = true;
            }
        }

        void Open(bool slash)
        {
            _open = true;
            _openedFrame = Time.frameCount;
            _seedSlash = slash;
            _wantFocus = true;
            _savedLock = Cursor.lockState;
            _savedVisible = Cursor.visible;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            _input?.SetChatOpen(true);
        }

        void Close()
        {
            _open = false;
            _draft = "";
            _wantFocus = false;
            GUI.FocusControl(null);
            Cursor.lockState = _savedLock;
            Cursor.visible = _savedVisible;
            _input?.SetChatOpen(false);
        }

        static Color ColorFor(in ChatLine line)
        {
            if (line.IsSystem)
            {
                return new Color(1f, 0.75f, 0.35f);
            }
            if (line.Scope == ChatScope.Local)
            {
                return new Color(0.85f, 1f, 0.45f);
            }
            if (line.Scope == ChatScope.Whisper)
            {
                return new Color(0.95f, 0.55f, 1f);
            }
            return Color.white;
        }

        void EnsureStyles()
        {
            if (_built != 0)
            {
                return;
            }
            _built = 1;
            _bg = new Texture2D(1, 1);
            _bg.SetPixel(0, 0, new Color(0, 0, 0, 0.45f));
            _bg.Apply();
            _lineStyle = new GUIStyle(GUI.skin.label) { richText = false, fontSize = 13, clipping = TextClipping.Clip };
            _fieldStyle = new GUIStyle(GUI.skin.textField) { richText = false, fontSize = 13 };
        }
    }
}
