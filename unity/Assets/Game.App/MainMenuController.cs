using Game.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.App
{
    public sealed class MainMenuController : MonoBehaviour
    {
        void Start()
        {
            var view = GetComponent<MainMenuView>();
            view.OnPlayLocal = PlayLocal;
            view.OnConnect = Connect;
            view.OnQuit = Quit;
        }

        void PlayLocal(byte skin)
        {
            LaunchRequest.Pending = new LaunchArgs { Mode = GameMode.SinglePlayer, Skin = skin };
            SceneManager.LoadScene("Game");
        }

        void Connect(string address, string nick, string password, byte skin)
        {
            LaunchRequest.Pending = new LaunchArgs
            {
                Mode = GameMode.NetworkClient,
                Address = address,
                Nickname = nick,
                Password = password,
                Skin = skin
            };
            SceneManager.LoadScene("Game");
        }

        static void Quit()
        {
            Application.Quit();
        }
    }
}
