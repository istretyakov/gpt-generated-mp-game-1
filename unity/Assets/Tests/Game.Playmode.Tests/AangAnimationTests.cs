using Game.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace Game.Playmode.Tests
{
    public sealed class AangAnimationTests
    {
        [Test]
        public void RigAnimatesAllStatesWithoutRootMotion()
        {
            var go = Object.Instantiate(Resources.Load<GameObject>("Characters/Aang"));
            var baked = new Mesh();
            try
            {
                go.transform.position = new Vector3(12f, 3f, -8f);
                var origin = go.transform.position;
                var view = go.GetComponent<AangAnimationView>();
                var animator = go.GetComponent<Animator>();
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                Assert.IsFalse(animator.applyRootMotion);
                Assert.AreEqual(8, animator.runtimeAnimatorController.animationClips.Length);
                var renderer = go.GetComponentsInChildren<SkinnedMeshRenderer>()[0];
                Assert.AreEqual(17, renderer.bones.Length);
                view.Present(0, 0f, 0f);
                animator.Update(.2f);
                renderer.BakeMesh(baked);
                var idle = baked.vertices;
                var names = new[] { "Walk", "Run", "Sprint", "Jump", "Fall", "Seated", "Dead", "Idle" };
                var states = new byte[] { 1, 2, 3, 4, 4, 5, 6, 0 };
                for (int i = 0; i < names.Length; i++)
                {
                    view.Present(states[i], 4.5f, i == 3 ? 4f : -4f);
                    animator.Update(.4f);
                    Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName(names[i]), names[i]);
                    Assert.AreEqual(origin, go.transform.position, "Animation changed the simulation root.");
                    if (names[i] != "Seated") continue;
                    renderer.BakeMesh(baked);
                    var seated = baked.vertices;
                    float displacement = 0f;
                    for (int v = 0; v < idle.Length; v++) displacement += (idle[v] - seated[v]).sqrMagnitude;
                    Assert.Greater(displacement, 1f, "Bones must deform the actual mesh.");
                }
            }
            finally { Object.DestroyImmediate(baked); Object.DestroyImmediate(go); }
        }

        [Test]
        public void PooledPlayersAnimateIndependentlyAndResetAfterSkinSwitch()
        {
            var go = new GameObject("AnimationPresentationTest");
            bool hadCamera = Camera.main != null;
            bool hadLight = Object.FindAnyObjectByType<Light>() != null;
            try
            {
                var presentation = go.AddComponent<PresentationRoot>();
                presentation.Initialize();
                var entities = new[]
                {
                    new PresentEntity { Slot = 0, Visible = true, MoveState = 2, VelZ = 4.5f },
                    new PresentEntity { Slot = 1, Visible = true, MoveState = 5 }
                };
                presentation.Apply(entities, entities.Length);
                var a = go.transform.Find("Player_0/Aang").GetComponent<Animator>();
                var b = go.transform.Find("Player_1/Aang").GetComponent<Animator>();
                a.cullingMode = b.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                a.Update(.3f); b.Update(.3f);
                Assert.IsTrue(a.GetCurrentAnimatorStateInfo(0).IsName("Run"));
                Assert.IsTrue(b.GetCurrentAnimatorStateInfo(0).IsName("Seated"));
                entities[0].Skin = 1;
                presentation.Apply(entities, entities.Length);
                Assert.IsFalse(a.gameObject.activeInHierarchy);
                entities[0].Skin = 0;
                entities[0].MoveState = 0;
                presentation.Apply(entities, entities.Length);
                a.Update(.1f);
                Assert.IsTrue(a.GetCurrentAnimatorStateInfo(0).IsName("Idle"));
                Assert.IsTrue(b.GetCurrentAnimatorStateInfo(0).IsName("Seated"));
            }
            finally
            {
                Object.DestroyImmediate(go);
                if (!hadCamera && Camera.main != null) Object.DestroyImmediate(Camera.main.gameObject);
                if (!hadLight)
                {
                    var light = Object.FindAnyObjectByType<Light>();
                    if (light != null) Object.DestroyImmediate(light.gameObject);
                }
            }
        }
    }
}
