using System;
using Game.Protocol;
using UnityEngine;

namespace Game.UI
{
    public sealed class MainMenuView : MonoBehaviour
    {
        public Action<byte> OnPlayLocal;
        public Action<string, string, string, byte> OnConnect;
        public Action OnQuit;

        string _address = "127.0.0.1:7777";
        string _nick = "player";
        string _password = "";
        string _status = "";
        readonly string[] _skinNames = { "Аанг", "Сокка", "Катара" };
        int _selectedSkin;
        public byte SelectedSkin => (byte)_selectedSkin;

        public void SelectSkin(byte skin)
        {
            _selectedSkin = AppearanceCodec.IsValid(skin) ? skin : (byte)SkinId.Aang;
            PlayerPrefs.SetInt("character_skin", _selectedSkin);
            PlayerPrefs.Save();
        }

        void Awake()
        {
            _address = PlayerPrefs.GetString("last_server", _address);
            _nick = PlayerPrefs.GetString("last_nick", _nick);
            int savedSkin = PlayerPrefs.GetInt("character_skin", (byte)SkinId.Aang);
            _selectedSkin = savedSkin >= 0 && savedSkin < _skinNames.Length ? savedSkin : (byte)SkinId.Aang;
        }

        public void SetStatus(string status)
        {
            _status = status ?? "";
        }

        void OnGUI()
        {
            const int w = 420;
            var x = (Screen.width - w) / 2;
            var y = 80;
            GUI.Box(new Rect(x - 16, y - 16, w + 32, 450), "");
            GUI.Label(new Rect(x, y, w, 28), "Avatar — Multiplayer");
            y += 36;
            GUI.Label(new Rect(x, y, w, 24), "Скин персонажа");
            y += 26;
            int selected = GUI.SelectionGrid(new Rect(x, y, w, 36), _selectedSkin, _skinNames, _skinNames.Length);
            if (selected != _selectedSkin) SelectSkin((byte)selected);
            y += 48;
            if (GUI.Button(new Rect(x, y, w, 36), "Играть локально"))
            {
                OnPlayLocal?.Invoke(SelectedSkin);
            }
            y += 48;
            GUI.Label(new Rect(x, y, w, 20), "Connect by IP");
            y += 22;
            _address = GUI.TextField(new Rect(x, y, w, 24), _address);
            y += 28;
            GUI.Label(new Rect(x, y, 80, 20), "Nick");
            _nick = GUI.TextField(new Rect(x + 80, y, w - 80, 24), _nick);
            y += 28;
            GUI.Label(new Rect(x, y, 80, 20), "Password");
            _password = GUI.PasswordField(new Rect(x + 80, y, w - 80, 24), _password, '*');
            y += 32;
            if (GUI.Button(new Rect(x, y, w, 36), "Connect"))
            {
                PlayerPrefs.SetString("last_server", _address);
                PlayerPrefs.SetString("last_nick", _nick);
                PlayerPrefs.Save();
                OnConnect?.Invoke(_address, _nick, _password, SelectedSkin);
            }
            y += 48;
            if (GUI.Button(new Rect(x, y, w, 28), "Quit"))
            {
                OnQuit?.Invoke();
            }
            y += 36;
            GUI.Label(new Rect(x, y, w, 40), _status);
        }
    }
}
