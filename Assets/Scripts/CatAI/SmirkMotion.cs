using UnityEngine;
using State = MomsComing.CatAI.CatRoaming.State;

namespace MomsComing.CatAI
{
    // The route owns the root. Clips only animate the skeleton and facial shapes.
    [DefaultExecutionOrder(180)]
    public sealed class SmirkMotion : MonoBehaviour
    {
        [SerializeField] Animator animator;
        [SerializeField] SkinnedMeshRenderer coat;
        [SerializeField] Transform head;
        [SerializeField] Transform pelvis;
        [SerializeField] Transform cue;
        [SerializeField] Camera view;
        State state;
        Vector3 previous;
        int clip;
        static readonly int WalkClip = Animator.StringToHash("Base Layer.Walk");
        int mouth, tongue;
        float eatingStart;
        bool jumping;
        const float JumpClipLength = 1.2f;
        internal const float TakeoffTime = 10f / 30f;
        internal static float ContactTime(bool up) => (up ? 23f : 21f) / 30f;

        void Awake()
        {
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            previous = transform.position;
            mouth = coat.sharedMesh.GetBlendShapeIndex("MouthOpen");
            tongue = coat.sharedMesh.GetBlendShapeIndex("TongueOut");
        }

        void Play(string name, float rate = 1f, float blend = .08f)
        {
            int id = Animator.StringToHash("Base Layer." + name);
            animator.speed = rate;
            if (clip == id) return;
            clip = id;
            animator.CrossFadeInFixedTime(id, blend, 0, 0);
        }

        internal void Change(State next, float fleeJumpRate)
        {
            bool wasResting = state == State.LyingDown;
            state = next;
            jumping = false;
            // Blend directly between running and the airborne portions of both clips.
            if (fleeJumpRate > 0f && (next == State.JumpingUp || next == State.JumpingDown))
            {
                jumping = true;
                clip = Animator.StringToHash(next == State.JumpingUp ? "Base Layer.JumpUp" : "Base Layer.JumpDown");
                animator.speed = fleeJumpRate;
                // Use a normalized offset so playback speed cannot shift the takeoff pose.
                animator.CrossFade(clip, .08f, 0, TakeoffTime / JumpClipLength);
                return;
            }
            switch (next)
            {
                case State.Fleeing when fleeJumpRate > 0f: Play("Run", 1f, .05f); break;
                case State.LyingDown: Play("Loaf", 1, .24f); break;
                case State.Angry: Play("Hiss", 1.4f); break;
                case State.Captured: Play("Struggle", 1, .14f); break;
                case State.EatingTreat:
                    eatingStart = Time.time;
                    Play("Stand");
                    break;
                default: Play("Stand", 1, wasResting ? .2f : .08f); break;
            }
        }

        internal void Jump(bool up, float seconds)
        {
            jumping = true;
            // Sync the paws to the same takeoff and contact frames as the trajectory.
            clip = Animator.StringToHash(up ? "Base Layer.JumpUp" : "Base Layer.JumpDown");
            animator.Play(clip, 0, Mathf.Clamp01(seconds / JumpClipLength));
            animator.speed = 0;
        }

        internal void Strike() => Play("SwingPunch", 1f, .07f);

        internal void Drop()
        {
            animator.speed = 1f;
            clip = Animator.StringToHash("Base Layer.JumpDown");
            animator.CrossFadeInFixedTime(clip, .09f, 0, .30f);
        }

        void LateUpdate()
        {
            float speed = Vector3.Distance(transform.position, previous) / Mathf.Max(Time.deltaTime, .0001f);
            previous = transform.position;
            if (cue.gameObject.activeSelf) cue.rotation = view.transform.rotation;
            if (jumping) return;
            switch (state)
            {
                case State.Captured:
                    return;
                case State.EatingTreat:
                    float lick = .5f + .5f * Mathf.Sin((Time.time - eatingStart) * 16);
                    if (mouth >= 0) coat.SetBlendShapeWeight(mouth, 35 + 42 * lick);
                    if (tongue >= 0) coat.SetBlendShapeWeight(tongue, 65 * lick);
                    head.rotation = Quaternion.AngleAxis(6f + 6f * lick, transform.right) * head.rotation;
                    return;
                case State.LyingDown:
                case State.Angry:
                    return;
            }
            if (speed < .035f) Play("Stand");
            else if (state == State.Fleeing && speed > 1.7f)
                Play("Run", Mathf.Clamp(speed / 6.8f, .45f, 1.2f));
            else
            {
                Play("Walk", Mathf.Clamp(speed / .30f, .35f, 2f));
                if (!pelvis || animator.GetCurrentAnimatorStateInfo(0).fullPathHash != WalkClip ||
                    animator.IsInTransition(0)) return;
                // Stabilise the visual centreline only. Keep the paw, spine pitch and tail keys.
                Vector3 axis = transform.InverseTransformDirection(head.position - pelvis.position);
                float yaw = Mathf.Atan2(axis.x, axis.z) * Mathf.Rad2Deg;
                pelvis.rotation = Quaternion.AngleAxis(-.85f * yaw, transform.up) * pelvis.rotation;
                Vector3 p = transform.InverseTransformPoint(pelvis.position);
                p.x *= .25f;
                pelvis.position = transform.TransformPoint(p);
            }
        }
    }
}
