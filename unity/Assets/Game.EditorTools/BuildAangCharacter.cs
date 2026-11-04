using UnityEditor;
using UnityEngine;

namespace Game.EditorTools
{
    public static class BuildAangCharacter
    {
        const string SourcePath = "Assets/Art/Characters/Aang/Source/Aang.obj";
        // Presentation dimensions match the existing capsule; simulation is unchanged.
        const float VisualHeight = 1.8f;
        const float FootOffset = -0.9f;

        [MenuItem("Tools/Build Prefabs/Aang Character")]
        public static void Build()
        {
            BuildCharacter("Aang", SourcePath, "Assets/Art/Characters/Aang/Source/tex1_256x256_m_691320a5623e7c99_14.png");
        }

        [MenuItem("Tools/Build Prefabs/All Character Skins")]
        public static void BuildAll()
        {
            Build();
            BuildCharacter("Sokka", "Assets/Art/Characters/Sokka/Source/Sokka.obj", "Assets/Art/Characters/Sokka/Source/RVAE78_5c099a79_14.png");
            BuildCharacter("Katara", "Assets/Art/Characters/Katara/Source/Katara.obj", "Assets/Art/Characters/Katara/Source/tex1_256x256_m_11d8f6d556bf7a3d_14.png");
        }

        static void BuildCharacter(string name, string sourcePath, string texturePath)
        {
            string materialPath = "Assets/Art/Characters/" + name + "/" + name + ".mat";
            string prefabPath = "Assets/Resources/Characters/" + name + ".prefab";
            System.IO.Directory.CreateDirectory("Assets/Resources/Characters");
            AssetDatabase.Refresh();
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
            if (source == null) throw new System.InvalidOperationException("Character source is missing: " + sourcePath);
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, materialPath);
            }
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            if (texture == null) throw new System.InvalidOperationException("Character texture is missing: " + texturePath);
            material.SetTexture("_BaseMap", texture);
            material.SetTextureScale("_BaseMap", Vector2.one);
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Smoothness", 0f);
            EditorUtility.SetDirty(material);
            var root = new GameObject(name);
            try
            {
                var visual = Object.Instantiate(source, root.transform);
                visual.name = "Visual";
                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(sourcePath))
                {
                    if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                    {
                        clip.SampleAnimation(visual, 0f);
                        break;
                    }
                }
                foreach (var animator in visual.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(animator);
                foreach (var collider in visual.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(collider);
                foreach (var body in visual.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(body);
                var renderers = visual.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0) throw new System.InvalidOperationException("Aang has no renderers.");
                var bounds = renderers[0].bounds;
                foreach (var renderer in renderers)
                {
                    bounds.Encapsulate(renderer.bounds);
                    var materials = renderer.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++) materials[i] = material;
                    renderer.sharedMaterials = materials;
                }
                if (bounds.size.y <= 0f) throw new System.InvalidOperationException("Aang has empty bounds.");
                float scale = VisualHeight / bounds.size.y;
                visual.transform.localScale *= scale;
                visual.transform.localPosition = new Vector3(-bounds.center.x * scale, FootOffset - bounds.min.y * scale, -bounds.center.z * scale);
                if (name == "Aang") BuildAangRig.Build(root, visual);
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                AssetDatabase.SaveAssets();
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
