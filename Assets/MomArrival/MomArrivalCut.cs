using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Video;

namespace MomsComing
{
    // Self-contained cutaway. The calling game flow owns input and the return to gameplay.
    [DisallowMultipleComponent]
    public sealed class MomArrivalCut : MonoBehaviour
    {
        [SerializeField] VideoClip clip;
        [SerializeField] bool playOnStart = true;
        [SerializeField, Range(0f, 1f)] float volume = 0.85f;
        [SerializeField] UnityEvent started = new UnityEvent();
        [SerializeField] UnityEvent finished = new UnityEvent();
        VideoPlayer player;
        double deadline;

        public bool IsPlaying { get; private set; }
        public UnityEvent Started => started;
        public UnityEvent Finished => finished;

        void Start()
        {
            if (playOnStart) Play();
        }

        public void Play()
        {
            if (!isActiveAndEnabled || IsPlaying) return;
            if (!clip)
            {
                Debug.LogWarning("MomArrivalCut is missing its video clip.", this);
                finished.Invoke();
                return;
            }

            if (!player)
            {
                player = gameObject.AddComponent<VideoPlayer>();
                player.playOnAwake = false;
                player.renderMode = VideoRenderMode.APIOnly;
                player.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
                player.audioOutputMode = VideoAudioOutputMode.Direct;
                player.waitForFirstFrame = true;
                player.isLooping = false;
                player.errorReceived += OnError;
                player.loopPointReached += OnEnd;
                player.prepareCompleted += OnPrepared;
            }

            player.clip = clip;
            IsPlaying = true;
            deadline = Time.realtimeSinceStartupAsDouble + 12;
            started.Invoke();
            if (IsPlaying) player.Prepare();
        }

        void OnPrepared(VideoPlayer source)
        {
            if (!IsPlaying) return;
            if (source.audioTrackCount > 0 && source.canSetDirectAudioVolume)
                source.SetDirectAudioVolume(0, volume * GameSettings.MasterVolume * GameSettings.SFXVolume);
            deadline = Time.realtimeSinceStartupAsDouble + clip.length + 5;
            source.Play();
        }

        void Update()
        {
            if (IsPlaying && Time.realtimeSinceStartupAsDouble > deadline)
                OnError(player, "Playback timed out.");
        }

        void OnGUI()
        {
            if (!IsPlaying || Event.current.type != EventType.Repaint) return;
            int oldDepth = GUI.depth;
            Color oldColor = GUI.color;
            GUI.depth = -32000;
            Rect screen = new Rect(0, 0, Screen.width, Screen.height);
            GUI.color = Color.black;
            GUI.DrawTexture(screen, Texture2D.whiteTexture);
            GUI.color = Color.white;
            if (player && player.texture)
                GUI.DrawTexture(screen, player.texture, ScaleMode.ScaleToFit, false);
            GUI.color = oldColor;
            GUI.depth = oldDepth;
        }

        void OnError(VideoPlayer source, string reason)
        {
            Debug.LogWarning("MomArrivalCut: " + reason, this);
            Stop();
        }

        void OnEnd(VideoPlayer source) => Stop();

        public void Stop()
        {
            if (!IsPlaying) return;
            IsPlaying = false;
            if (player) player.Stop();
            finished.Invoke();
        }

        void OnDisable() => Stop();

        void OnDestroy()
        {
            if (!player) return;
            player.errorReceived -= OnError;
            player.loopPointReached -= OnEnd;
            player.prepareCompleted -= OnPrepared;
            Destroy(player);
        }
    }
}
