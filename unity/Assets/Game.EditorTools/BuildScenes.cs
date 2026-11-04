using System.Collections.Generic;
using Game.App;
using Game.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.EditorTools
{
    public static class BuildScenes
    {
        [MenuItem("Tools/Build Scene/Boot")]
        public static void BuildBoot()
        {
            var scene = EnsureScene("Assets/Scenes/Boot.unity");
            var go = FindOrCreate(scene, "Boot");
            EnsureComponent<BootLoader>(go);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        [MenuItem("Tools/Build Scene/MainMenu")]
        public static void BuildMainMenu()
        {
            var scene = EnsureScene("Assets/Scenes/MainMenu.unity");
            var go = FindOrCreate(scene, "MainMenu");
            EnsureComponent<MainMenuView>(go);
            EnsureComponent<MainMenuController>(go);
            EnsureCamera(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        [MenuItem("Tools/Build Scene/Game")]
        public static void BuildGame()
        {
            var scene = EnsureScene("Assets/Scenes/Game.unity");
            var go = FindOrCreate(scene, "GameBootstrap");
            EnsureComponent<GameBootstrap>(go);
            EnsureCamera(scene);
            var floor = FindOrCreate(scene, "Ground");
            var t = floor.transform;
            t.position = new Vector3(0f, -0.05f, 0f);
            t.localScale = new Vector3(40f, 0.1f, 40f);
            if (floor.GetComponent<MeshFilter>() == null)
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.GetComponent<Transform>();
                var mf = cube.GetComponent<MeshFilter>();
                var mr = cube.GetComponent<MeshRenderer>();
                var dstMf = floor.AddComponent<MeshFilter>();
                dstMf.sharedMesh = mf.sharedMesh;
                var dstMr = floor.AddComponent<MeshRenderer>();
                dstMr.sharedMaterial = mr.sharedMaterial;
                Object.DestroyImmediate(cube);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        [MenuItem("Tools/Build Scene/All")]
        public static void BuildAll()
        {
            EnsureUrp.Run();
            CopySimConfig.Run();
            BuildAangCharacter.BuildAll();
            BuildAppaVehicle.Build();
            BuildBoot();
            BuildMainMenu();
            BuildGame();
            var scenes = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene("Assets/Scenes/Boot.unity", true),
                new EditorBuildSettingsScene("Assets/Scenes/MainMenu.unity", true),
                new EditorBuildSettingsScene("Assets/Scenes/Game.unity", true)
            };
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
        }

        public static void BuildAllCli()
        {
            BuildAll();
        }

        static Scene EnsureScene(string path)
        {
            var dir = System.IO.Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                System.IO.Directory.CreateDirectory(dir);
            }
            var scene = File.ExistsAt(path)
                ? EditorSceneManager.OpenScene(path, OpenSceneMode.Single)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (!File.ExistsAt(path))
            {
                EditorSceneManager.SaveScene(scene, path);
                scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            }
            return scene;
        }

        static GameObject FindOrCreate(Scene scene, string name)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == name)
                {
                    return root;
                }
            }
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, scene);
            return go;
        }

        static T EnsureComponent<T>(GameObject go) where T : Component
        {
            var c = go.GetComponent<T>();
            return c != null ? c : go.AddComponent<T>();
        }

        static void EnsureCamera(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.GetComponent<Camera>() != null)
                {
                    return;
                }
            }
            var cam = new GameObject("Main Camera");
            cam.tag = "MainCamera";
            var c = cam.AddComponent<Camera>();
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = new Color(0.15f, 0.18f, 0.22f);
            cam.AddComponent<AudioListener>();
            cam.transform.position = new Vector3(0f, 8f, -12f);
            cam.transform.LookAt(Vector3.zero);
            SceneManager.MoveGameObjectToScene(cam, scene);
        }

        static class File
        {
            public static bool ExistsAt(string path) => System.IO.File.Exists(path);
        }
    }
}
