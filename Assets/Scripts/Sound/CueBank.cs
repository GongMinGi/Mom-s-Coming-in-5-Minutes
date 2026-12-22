using UnityEngine;

namespace MomsComing
{
    public enum Cue
    {
        DoorOpen = 0,
        DoorClose = 1,
        WoodOpen = 2,
        WoodClose = 3,
        Veranda = 4,
        WindowOpen = 5,
        WindowClose = 6,
        CatMeow = 7,
        CatAnnoyed = 8,
        CatHiss = 9,
        CatScream = 10,
        CatLand = 11,
        CatRun = 12,
        CatWalk = 13,
        Barefoot = 14,
        Pickup = 15,
        Drop = 16,
        Sweep = 17,
        Break = 18,
        Scatter = 19,
        Phone = 20,
        Clock = 21,
        Cursor = 22,
        Confirm = 23,
        Cancel = 24,
        Success = 25,
        Warning = 26,
        ShortBeep = 27,
        LongBeep = 28,
        DoorUnlock = 29,
        MomSuspicious = 30,
        FinalScolding = 31,
    }

    // Only sounds used by existing interactions are referenced in the build.
    public sealed class CueBank : ScriptableObject
    {
        [System.Serializable]
        public struct Entry
        {
            public Cue cue;
            public AudioClip clip;
            [Range(0, 1)] public float volume;
            [Min(0)] public float start;
            [Min(0)] public float duration;
            [Min(1)] public float gain;

            // Cut the lead-in, limit long recordings and lift quiet samples once.
            // The imported audio, including sample rate and channels, stays intact.
            public AudioClip Prepare()
            {
                if (start <= 0 && duration <= 0 && gain <= 1) return clip;
                int offset = Mathf.RoundToInt(start * clip.frequency);
                int frames = clip.samples - offset;
                if (duration > 0) frames = Mathf.Min(frames, Mathf.RoundToInt(duration * clip.frequency));
                var data = new float[frames * clip.channels];
                if (!clip.GetData(data, offset)) return clip;
                int fade = Mathf.Max(1, clip.frequency / 100);
                for (int i = 0; i < frames; i++)
                {
                    float envelope = Mathf.Clamp01(Mathf.Min(i, frames - 1 - i) / (float)fade);
                    for (int c = 0; c < clip.channels; c++)
                    {
                        int index = i * clip.channels + c;
                        data[index] = envelope * Mathf.Clamp(data[index] * gain, -1f, 1f);
                    }
                }
                var result = AudioClip.Create(clip.name, frames, clip.channels, clip.frequency, false);
                result.SetData(data, 0);
                return result;
            }
        }

        public Entry[] effects;
    }
}
