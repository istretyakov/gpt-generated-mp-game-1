using UnityEngine;

namespace Game.Presentation
{
    // Presentation only: consumes predicted/interpolated state, never moves the player.
    public sealed class AangAnimationView : MonoBehaviour
    {
        [SerializeField] Animator animator;
        [SerializeField] float blendSeconds = 0.14f;
        [SerializeField] float walkCycleSpeed = 1.8f;
        [SerializeField] float runCycleSpeed = 4.5f;
        [SerializeField] float sprintCycleSpeed = 7f;
        readonly int[] _states =
        {
            Animator.StringToHash("Base Layer.Idle"), Animator.StringToHash("Base Layer.Walk"),
            Animator.StringToHash("Base Layer.Run"), Animator.StringToHash("Base Layer.Sprint"),
            Animator.StringToHash("Base Layer.Jump"), Animator.StringToHash("Base Layer.Fall"),
            Animator.StringToHash("Base Layer.Seated"), Animator.StringToHash("Base Layer.Dead")
        };
        int _pose = -1;

        public void Bind(Animator target) { animator = target; }

        void OnEnable() { _pose = -1; }

        public void Present(byte moveState, float horizontalSpeed, float verticalSpeed)
        {
            if (animator == null) return;
            int pose;
            switch (moveState)
            {
                case 1: pose = 1; break;
                case 2: pose = 2; break;
                case 3: pose = 3; break;
                case 4: pose = verticalSpeed > 0f ? 4 : 5; break;
                case 5: pose = 6; break;
                case 6: pose = 7; break;
                default: pose = 0; break;
            }
            float cycleSpeed = pose == 1 ? walkCycleSpeed : pose == 2 ? runCycleSpeed : sprintCycleSpeed;
            animator.speed = pose >= 1 && pose <= 3 ? Mathf.Clamp(horizontalSpeed / cycleSpeed, 0.35f, 1.7f) : 1f;
            if (_pose == pose) return;
            if (_pose < 0) animator.Play(_states[pose], 0, 0f);
            else animator.CrossFadeInFixedTime(_states[pose], blendSeconds, 0);
            _pose = pose;
        }
    }
}
