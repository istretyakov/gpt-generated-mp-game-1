using UnityEditor;

namespace Game.EditorTools
{
    [InitializeOnLoad]
    static class AutoBuildIfMissing
    {
        static AutoBuildIfMissing()
        {
            EditorApplication.delayCall += RunOnce;
        }

        static void RunOnce()
        {
            CopySimConfig.Run();
            if (System.IO.File.Exists("Assets/Scenes/Game.unity"))
            {
                return;
            }
            BuildScenes.BuildAll();
        }
    }
}
