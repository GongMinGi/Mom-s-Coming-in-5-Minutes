using UnityEngine;

namespace MomsComing.MomAI
{
    /// <summary>엄마가 취할 수 있는 동작. 실제 애니메이터 상태 이름은 <see cref="MomAnimatorBridge"/>가 고른다.</summary>
    public enum MomPose { Idle, Walk, LookDown, Crouch, Reach, Point, Angry, Threaten }

    /// <summary>
    /// 동작을 애니메이터 상태로 바꿔 재생한다. 원하는 상태가 컨트롤러에 없으면 다음 후보로 대체한다.
    /// 나중에 Idle, LookDown 같은 상태를 Mom_Expressions.controller에 추가하면 코드 수정 없이 그 상태를 쓴다.
    /// </summary>
    public sealed class MomAnimatorBridge
    {
        // 앞에 있을수록 우선한다. 마지막 후보는 지금 컨트롤러에 있는 상태다.
        static readonly string[][] Candidates =
        {
            // Idle은 PointCustom 첫 프레임(팔 내린 선 자세)에 멈춘 상태다. 목 긋기(Threatening)는 위협·분노 전용이라 대체로 쓰지 않는다.
            new[] { "Idle", "Walk" },                      // Idle
            new[] { "Walk" },                               // Walk
            new[] { "LookDownLR", "LookDown", "Idle" },    // LookDown
            new[] { "Squat", "Crouch", "PointCustom" },     // Crouch
            new[] { "ReachGrab", "Reach", "PointCustom" },  // Reach
            new[] { "PointCustom" },                        // Point
            new[] { "AngryPoint" },                         // Angry
            new[] { "Threatening" },                        // Threaten
        };

        readonly Animator animator;
        MomPose? current;

        public MomAnimatorBridge(Animator animator)
        {
            this.animator = animator;
            if (animator) animator.applyRootMotion = false;
        }

        public MomPose? Current => current;

        /// <summary>동작을 재생한다. 같은 동작을 다시 부르면 처음부터 재생하지 않는다.</summary>
        public void Play(MomPose pose, float fade = .2f)
        {
            if (!animator || current == pose) return;
            current = pose;
            int hash = Resolve(pose);
            if (hash == 0) return;
            animator.speed = 1f;
            animator.CrossFadeInFixedTime(hash, fade, 0);
        }

        /// <summary>대체 없이 그 동작 전용 상태가 컨트롤러에 있는지.</summary>
        public bool HasDedicated(MomPose pose) =>
            animator && animator.HasState(0, Animator.StringToHash(Candidates[(int)pose][0]));

        int Resolve(MomPose pose)
        {
            foreach (var name in Candidates[(int)pose])
            {
                int hash = Animator.StringToHash(name);
                if (animator.HasState(0, hash)) return hash;
            }
            return 0;
        }
    }
}
