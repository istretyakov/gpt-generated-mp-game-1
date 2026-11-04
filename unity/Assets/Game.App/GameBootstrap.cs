using UnityEngine;

namespace Game.App
{
    public sealed class GameBootstrap : MonoBehaviour
    {
        void Start()
        {
            Application.runInBackground = true;
            var args = LaunchRequest.Pending ?? new LaunchArgs { Mode = GameMode.SinglePlayer };
            LaunchRequest.Pending = null;
            if (args.Mode == GameMode.NetworkClient)
            {
                var net = gameObject.AddComponent<NetworkClientBootstrap>();
                net.Initialize(args);
                return;
            }
            var sp = gameObject.AddComponent<SinglePlayerBootstrap>();
            sp.Initialize(args.Skin);
        }
    }
}
