using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MomsComing
{
    /// <summary>마지막 컷부터 메인 화면의 첫 프레임까지 같은 검은 막을 유지한다.</summary>
    public sealed class EndingTransition : MonoBehaviour
    {
        float opacity;

        public static void Begin(string scene)
        {
            var transition = new GameObject("Ending transition").AddComponent<EndingTransition>();
            DontDestroyOnLoad(transition.gameObject);
            transition.StartCoroutine(transition.ReturnTo(scene));
        }

        IEnumerator ReturnTo(string scene)
        {
            yield return Fade(0f, 1f, .45f);
            SoundManager.Instance.StopGameplaySFX();
            yield return SceneManager.LoadSceneAsync(scene);
            yield return null;
            yield return Fade(1f, 0f, .5f);
            Destroy(gameObject);
        }

        IEnumerator Fade(float from, float to, float seconds)
        {
            for (float elapsed = 0f; elapsed < seconds; elapsed += Time.unscaledDeltaTime)
            {
                opacity = Mathf.SmoothStep(from, to, elapsed / seconds);
                yield return null;
            }
            opacity = to;
            yield return null;
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            int depth = GUI.depth;
            GUI.depth = -32000;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture,
                ScaleMode.StretchToFill, true, 0, new Color(0f, 0f, 0f, opacity), 0f, 0f);
            GUI.depth = depth;
        }
    }
}
