using System;
using Game.Presentation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.EditorTools
{
    // Authored landmarks in the source OBJ coordinate system (not simulation units).
    public static class BuildAangRig
    {
        const string Folder = "Assets/Art/Characters/Aang/Rig";
        const int Samples = 32;

        public static void Build(GameObject root, GameObject visual)
        {
            System.IO.Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            var rig = new GameObject("Rig").transform;
            rig.SetParent(visual.transform, false);
            var bones = new Transform[17];
            bones[0] = Bone("Hips", rig, visual.transform, new Vector3(0f, .57f, 0f));
            bones[1] = Bone("Spine", bones[0], visual.transform, new Vector3(0f, .75f, 0f));
            bones[2] = Bone("Chest", bones[1], visual.transform, new Vector3(0f, .99f, 0f));
            bones[3] = Bone("Neck", bones[2], visual.transform, new Vector3(0f, 1.065f, 0f));
            bones[4] = Bone("Head", bones[3], visual.transform, new Vector3(0f, 1.13f, .02f));
            for (int side = 0; side < 2; side++)
            {
                float sign = side == 0 ? -1f : 1f;
                string prefix = side == 0 ? "Left" : "Right";
                int a = 5 + side * 3;
                bones[a] = Bone(prefix + "UpperArm", bones[2], visual.transform, new Vector3(sign * .145f, .985f, 0f));
                bones[a + 1] = Bone(prefix + "Forearm", bones[a], visual.transform, new Vector3(sign * .315f, .82f, -.015f));
                bones[a + 2] = Bone(prefix + "Hand", bones[a + 1], visual.transform, new Vector3(sign * .445f, .725f, -.025f));
                int l = 11 + side * 3;
                bones[l] = Bone(prefix + "Thigh", bones[0], visual.transform, new Vector3(sign * .075f, .56f, 0f));
                bones[l + 1] = Bone(prefix + "Shin", bones[l], visual.transform, new Vector3(sign * .085f, .285f, 0f));
                bones[l + 2] = Bone(prefix + "Foot", bones[l + 1], visual.transform, new Vector3(sign * .085f, .065f, 0f));
            }

            foreach (var filter in visual.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = Object.Instantiate(filter.sharedMesh);
                mesh.name = filter.name + "_Skinned";
                var vertices = mesh.vertices;
                var weights = new BoneWeight[vertices.Length];
                for (int i = 0; i < vertices.Length; i++)
                {
                    var point = visual.transform.InverseTransformPoint(filter.transform.TransformPoint(vertices[i]));
                    weights[i] = Weight(point, filter.name);
                }
                var bind = new Matrix4x4[bones.Length];
                for (int i = 0; i < bones.Length; i++) bind[i] = bones[i].worldToLocalMatrix * filter.transform.localToWorldMatrix;
                mesh.boneWeights = weights;
                mesh.bindposes = bind;
                string path = Folder + "/" + filter.name.Replace(':', '_') + ".asset";
                var saved = Save(mesh, path);
                var renderer = filter.GetComponent<MeshRenderer>();
                var materials = renderer.sharedMaterials;
                Object.DestroyImmediate(renderer);
                var skinned = filter.gameObject.AddComponent<SkinnedMeshRenderer>();
                skinned.sharedMesh = saved;
                skinned.sharedMaterials = materials;
                skinned.bones = bones;
                skinned.rootBone = bones[0];
                // Covers crouching, arm swings and seated legs without offscreen skinning.
                skinned.localBounds = new Bounds(new Vector3(0f, .65f, 0f), Vector3.one * 2.5f);
                skinned.quality = SkinQuality.Bone2;
                Object.DestroyImmediate(filter);
            }

            string controllerPath = Folder + "/Aang.controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (controller == null) controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            var machine = controller.layers[0].stateMachine;
            foreach (var state in machine.states) machine.RemoveState(state.state);
            var names = new[] { "Idle", "Walk", "Run", "Sprint", "Jump", "Fall", "Seated", "Dead" };
            for (int pose = 0; pose < names.Length; pose++)
            {
                var clip = Clip(root.transform, bones, names[pose], pose);
                var state = machine.AddState(names[pose]);
                state.motion = Save(clip, Folder + "/" + names[pose] + ".anim");
                state.writeDefaultValues = false;
                if (pose == 0) machine.defaultState = state;
            }
            EditorUtility.SetDirty(controller);
            var animator = root.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            root.AddComponent<AangAnimationView>().Bind(animator);
        }

        static Transform Bone(string name, Transform parent, Transform visual, Vector3 position)
        {
            var bone = new GameObject(name).transform;
            bone.SetParent(parent, false);
            bone.position = visual.TransformPoint(position);
            return bone;
        }

        static BoneWeight Blend(int a, int b, float t)
        {
            t = Mathf.SmoothStep(0f, 1f, t);
            return new BoneWeight { boneIndex0 = a, boneIndex1 = b, weight0 = 1f - t, weight1 = t };
        }

        static BoneWeight Weight(Vector3 p, string part)
        {
            if (part.EndsWith("Head", StringComparison.Ordinal)) return Blend(4, 4, 0f);
            if (part.EndsWith("Collar", StringComparison.Ordinal)) return Blend(2, 3, Mathf.InverseLerp(1.02f, 1.12f, p.y));
            if (part.EndsWith("Shawl", StringComparison.Ordinal)) return Blend(1, 2, Mathf.InverseLerp(.80f, .99f, p.y));
            float x = Mathf.Abs(p.x);
            int arm = p.x < 0f ? 5 : 8;
            if (part.EndsWith("Hands", StringComparison.Ordinal)) return Blend(arm + 1, arm + 2, Mathf.InverseLerp(.42f, .46f, x));
            if (p.y > .63f && p.y < 1.06f && x > .15f + Mathf.Max(0f, .90f - p.y) * .6f)
            {
                if (x < .21f) return Blend(2, arm, Mathf.InverseLerp(.15f, .21f, x));
                return Blend(arm, arm + 1, Mathf.InverseLerp(.27f, .35f, x));
            }
            if (p.y < .56f)
            {
                int leg = p.x < 0f ? 11 : 14;
                if (p.y < .12f) return Blend(leg + 2, leg + 1, Mathf.InverseLerp(.04f, .12f, p.y));
                if (p.y < .38f) return Blend(leg + 1, leg, Mathf.InverseLerp(.23f, .35f, p.y));
                return Blend(leg, 0, Mathf.InverseLerp(.46f, .56f, p.y));
            }
            if (p.y < .80f) return Blend(0, 1, Mathf.InverseLerp(.60f, .78f, p.y));
            return Blend(1, 2, Mathf.InverseLerp(.80f, .98f, p.y));
        }

        static T Save<T>(T asset, string path) where T : Object
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing == null) { AssetDatabase.CreateAsset(asset, path); return asset; }
            EditorUtility.CopySerialized(asset, existing);
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(asset);
            return existing;
        }

        static AnimationClip Clip(Transform root, Transform[] bones, string name, int pose)
        {
            float duration = pose == 0 ? 2.4f : pose == 1 ? 1f : pose == 2 ? .68f : pose == 3 ? .52f : 1f;
            var clip = new AnimationClip { name = name, frameRate = 30f };
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = pose <= 3;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            for (int bone = 0; bone < bones.Length; bone++)
            {
                string path = AnimationUtility.CalculateTransformPath(bones[bone], root);
                var curves = new[] { new AnimationCurve(), new AnimationCurve(), new AnimationCurve() };
                var height = new AnimationCurve();
                for (int sample = 0; sample <= Samples; sample++)
                {
                    float t = (float)sample / Samples;
                    Vector3 angles = Pose(pose, bone, t);
                    curves[0].AddKey(t * duration, angles.x);
                    curves[1].AddKey(t * duration, angles.y);
                    curves[2].AddKey(t * duration, angles.z);
                    if (bone == 0)
                    {
                        float bob = pose <= 3 ? (pose == 0 ? .003f : .012f) * (1f - Mathf.Cos(t * Mathf.PI * 4f)) : 0f;
                        float drop = pose == 6 ? -.50f : pose == 7 ? -.48f * Mathf.SmoothStep(0f, 1f, t) : 0f;
                        height.AddKey(t * duration, bones[0].localPosition.y + bob + drop);
                    }
                }
                for (int axis = 0; axis < 3; axis++) clip.SetCurve(path, typeof(Transform), "localEulerAnglesRaw." + "xyz"[axis], curves[axis]);
                if (bone == 0) clip.SetCurve(path, typeof(Transform), "localPosition.y", height);
            }
            return clip;
        }

        static Vector3 Pose(int pose, int bone, float t)
        {
            float wave = Mathf.Sin(t * Mathf.PI * 2f);
            var r = Vector3.zero;
            if (bone == 5) r.z = 40f;
            if (bone == 8) r.z = -40f;
            if (pose == 0)
            {
                if (bone == 2) r.x = wave * 1.2f;
                if (bone == 4) r.y = wave * 2f;
            }
            if (pose >= 1 && pose <= 3)
            {
                float stride = pose == 1 ? 22f : pose == 2 ? 36f : 48f;
                if (bone == 11) r.x = wave * stride;
                if (bone == 14) r.x = -wave * stride;
                if (bone == 12) r.x = Mathf.Max(0f, -wave) * stride * 1.5f;
                if (bone == 15) r.x = Mathf.Max(0f, wave) * stride * 1.5f;
                if (bone == 5) r.x = -wave * stride * .85f;
                if (bone == 8) r.x = wave * stride * .85f;
                if (bone == 6 || bone == 9) r.x = pose == 1 ? -12f : -45f;
                if (bone == 1) r.x = pose == 1 ? 2f : pose == 2 ? 7f : 12f;
                if (bone == 2) r.y = wave * 5f;
                if (bone == 4) r.x = pose == 1 ? -2f : -7f;
            }
            if (pose == 4 || pose == 5)
            {
                if (bone == 5 || bone == 8) { r.x = -30f; r.z *= .6f; }
                if (bone == 11 || bone == 14) r.x = pose == 4 ? -25f : -10f;
                if (bone == 12 || bone == 15) r.x = pose == 4 ? 55f : 20f;
            }
            if (pose == 6)
            {
                if (bone == 11 || bone == 14) r.x = -85f;
                if (bone == 12 || bone == 15) r.x = 85f;
                if (bone == 5 || bone == 8) r.x = -40f;
                if (bone == 6 || bone == 9) r.x = -25f;
            }
            if (pose == 7 && bone == 0) r.x = -85f * Mathf.SmoothStep(0f, 1f, t);
            return r;
        }
    }
}
