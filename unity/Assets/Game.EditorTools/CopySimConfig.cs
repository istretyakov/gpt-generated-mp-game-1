using System.IO;
using UnityEditor;
using UnityEngine;

namespace Game.EditorTools
{
    public static class CopySimConfig
    {
        [MenuItem("Tools/Copy Sim Config")]
        public static void Run()
        {
            var projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            var src = Path.Combine(projectRoot, "sim-spec", "config");
            var dst = Path.Combine(Application.streamingAssetsPath, "sim-spec");
            Directory.CreateDirectory(dst);
            var copied = 0;
            foreach (var file in Directory.GetFiles(src, "*.json"))
            {
                var name = Path.GetFileName(file);
                var destPath = Path.Combine(dst, name);
                var incoming = File.ReadAllBytes(file);
                if (File.Exists(destPath))
                {
                    var existing = File.ReadAllBytes(destPath);
                    if (BytesEqual(existing, incoming))
                    {
                        continue;
                    }
                }
                File.WriteAllBytes(destPath, incoming);
                copied++;
            }
            if (copied > 0)
            {
                AssetDatabase.Refresh();
                Debug.Log("Copied " + copied + " sim-spec config file(s) to StreamingAssets.");
            }
        }

        static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
            {
                return false;
            }
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                {
                    return false;
                }
            }
            return true;
        }
    }
}
