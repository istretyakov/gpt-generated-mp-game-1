using UnityEditor;
using UnityEngine;

namespace Game.EditorTools
{
    public static class BuildAppaVehicle
    {
        const string SourcePath = "Assets/Art/Vehicles/Appa/Source/Appa.obj";
        const string PrefabPath = "Assets/Resources/Vehicles/Appa.prefab";
        // Agoro's group illustration: Appa including horns is roughly 2.5 character heights.
        // See Art/Vehicles/Appa/SCALE.md for pixel measurements and perspective limits.
        const float CharacterHeight = 1.8f;
        const float AppaHeightInCharacters = 2.5f;
        const float PreviousVisualLength = 4.4f;
        const float CameraDistanceInLengths = 1.5f;
        const float CameraHeightInHeights = 1.2f;
        const float CameraTargetInHeights = 0.7f;
        // Visual offsets only; authoritative vehicle shape and seats are unchanged.
        const float FootOffset = -0.89f;
        const float RiderOriginHeight = 1.95f;
        const float SeatSide = 0.40f;
        const float FrontSeatZ = 0.20f;
        const float RearSeatZ = -0.75f;

        [MenuItem("Tools/Build Prefabs/Appa Vehicle")]
        public static void Build()
        {
            System.IO.Directory.CreateDirectory("Assets/Resources/Vehicles");
            AssetDatabase.Refresh();
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePath);
            if (source == null) throw new System.InvalidOperationException("Appa OBJ is missing.");
            var body = Material("AppaBody", "RVAE78_6244d6e2_14.png");
            var saddle = Material("AppaSaddle", "RVAE78_61037c13_14.png");
            var root = new GameObject("Appa");
            try
            {
                var visual = Object.Instantiate(source, root.transform);
                visual.name = "Visual";
                foreach (var collider in visual.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(collider);
                foreach (var rigidbody in visual.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(rigidbody);
                foreach (var animator in visual.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(animator);
                var renderers = visual.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0) throw new System.InvalidOperationException("Appa has no renderers.");
                var bounds = renderers[0].bounds;
                foreach (var renderer in renderers)
                {
                    bounds.Encapsulate(renderer.bounds);
                    var materials = renderer.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++)
                    {
                        if (materials[i].name.EndsWith("lambert2SG")) materials[i] = saddle;
                        else if (materials[i].name.EndsWith("lambert3SG")) materials[i] = body;
                        else throw new System.InvalidOperationException("Unexpected Appa material: " + materials[i].name);
                    }
                    renderer.sharedMaterials = materials;
                }
                if (bounds.size.z <= 0f) throw new System.InvalidOperationException("Appa has empty bounds.");
                float targetHeight = CharacterHeight * AppaHeightInCharacters;
                float scale = targetHeight / bounds.size.y;
                float visualLength = bounds.size.z * scale;
                float enlargement = visualLength / PreviousVisualLength;
                visual.transform.localScale *= scale;
                visual.transform.localPosition = new Vector3(-bounds.center.x * scale, FootOffset - bounds.min.y * scale, -bounds.center.z * scale);
                var seats = new GameObject("Seats");
                seats.transform.SetParent(root.transform, false);
                for (int i = 0; i < 4; i++)
                {
                    var seat = new GameObject("Seat_" + i);
                    seat.transform.SetParent(seats.transform, false);
                    float characterHalfHeight = CharacterHeight * 0.5f;
                    float riderY = FootOffset + (RiderOriginHeight - characterHalfHeight - FootOffset) * enlargement + characterHalfHeight;
                    seat.transform.localPosition = new Vector3((i % 2 == 0 ? -SeatSide : SeatSide) * enlargement,
                        riderY, (i < 2 ? FrontSeatZ : RearSeatZ) * enlargement);
                }
                var cameraPosition = new GameObject("CameraPosition");
                cameraPosition.transform.SetParent(root.transform, false);
                cameraPosition.transform.localPosition = new Vector3(0f, targetHeight * CameraHeightInHeights, -visualLength * CameraDistanceInLengths);
                var cameraTarget = new GameObject("CameraTarget");
                cameraTarget.transform.SetParent(root.transform, false);
                cameraTarget.transform.localPosition = new Vector3(0f, FootOffset + targetHeight * CameraTargetInHeights, 0f);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                AssetDatabase.SaveAssets();
            }
            finally { Object.DestroyImmediate(root); }
        }

        static Material Material(string name, string textureName)
        {
            string path = "Assets/Art/Vehicles/Appa/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Vehicles/Appa/Source/" + textureName);
            if (texture == null) throw new System.InvalidOperationException("Appa texture is missing: " + textureName);
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Smoothness", 0f);
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
