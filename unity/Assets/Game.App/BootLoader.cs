using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.App
{
    public sealed class BootLoader : MonoBehaviour
    {
        void Start()
        {
            Application.runInBackground = true;
            SceneManager.LoadScene("MainMenu");
        }
    }
}
