using UnityEngine;

namespace MomsComing.MomAI
{
    /// <summary>표정 하나. 블렌드 셰이프 Happy·Suspicious·Angry 무게(0~100)</summary>
    public readonly struct MomMood
    {
        public readonly float Happy, Suspicious, Angry;

        public MomMood(float happy, float suspicious, float angry)
        {
            Happy = happy;
            Suspicious = suspicious;
            Angry = angry;
        }

        public static readonly MomMood Neutral = new MomMood(0, 0, 0);
        public static readonly MomMood Cheerful = new MomMood(80, 0, 0);
        public static readonly MomMood Inspecting = new MomMood(0, 70, 0);
        public static readonly MomMood Relieved = new MomMood(45, 0, 0);
        public static readonly MomMood Caught = new MomMood(0, 15, 100);

        /// <summary>의심도 단계에 따른 기본 표정. 의심이 쌓일수록 웃음기가 빠지고 의심, 분노 순으로 짙어진다.</summary>
        public static MomMood ForTone(Tone tone)
        {
            switch (tone)
            {
                case Tone.Angel: return new MomMood(55, 0, 0);
                case Tone.Chilly: return new MomMood(0, 45, 0);
                case Tone.Angry: return new MomMood(0, 60, 35);
                case Tone.Furious: return new MomMood(0, 35, 70);
                case Tone.AboutToExplode: return new MomMood(0, 20, 90);
                default: return new MomMood(0, 0, 100);
            }
        }
    }

    /// <summary>
    /// 엄마 얼굴의 블렌드 셰이프(Happy, Suspicious, Angry)를 상황에 맞게 부드럽게 바꾼다.
    /// 기본 표정(Set) 위에 잠깐 짓는 표정(Flash)을 얹을 수 있다. 셰이프가 없는 모델이면 아무것도 하지 않는다.
    /// </summary>
    public sealed class MomFace : MonoBehaviour
    {
        [SerializeField, Min(1)] private float blendSpeed = 220f;

        private SkinnedMeshRenderer face;
        private int happy = -1, suspicious = -1, angry = -1;
        private MomMood mood = MomMood.Neutral, flash;
        private float flashUntil;

        private void Awake()
        {
            foreach (var renderer in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = renderer.sharedMesh;
                if (!mesh) continue;
                int h = mesh.GetBlendShapeIndex("Happy"), s = mesh.GetBlendShapeIndex("Suspicious"), a = mesh.GetBlendShapeIndex("Angry");
                if (h < 0 && s < 0 && a < 0) continue;
                face = renderer;
                happy = h;
                suspicious = s;
                angry = a;
                break;
            }
        }

        /// <summary>계속 유지할 표정</summary>
        public void Set(MomMood next) => mood = next;

        /// <summary>몇 초 동안만 짓는 표정. 끝나면 기본 표정으로 돌아간다.</summary>
        public void Flash(MomMood next, float seconds)
        {
            flash = next;
            flashUntil = Time.time + seconds;
        }

        private void LateUpdate()
        {
            if (!face) return;
            var target = Time.time < flashUntil ? flash : mood;
            float step = blendSpeed * Time.deltaTime;
            Blend(happy, target.Happy, step);
            Blend(suspicious, target.Suspicious, step);
            Blend(angry, target.Angry, step);
        }

        private void Blend(int index, float weight, float step)
        {
            if (index < 0) return;
            face.SetBlendShapeWeight(index, Mathf.MoveTowards(face.GetBlendShapeWeight(index), weight, step));
        }
    }
}
