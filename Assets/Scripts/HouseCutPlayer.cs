using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace MomsComing
{
    // The three original Blender timelines share one clock for skeletal animation, props and lens.
    public sealed class HouseCutPlayer : MonoBehaviour
    {
        [Serializable]
        public class Cut
        {
            public TextAsset timeline;
            public AudioClip sound;
            public GameObject set;
            public Material scenery, glow;
            public GameObject[] cast;
            public AnimationClip[] clips;
            public Material[] costumes;
        }

        [Serializable] public struct PoseKey { public Vector3 p, s; public Quaternion q; }
        [Serializable]
        public class Track
        {
            public string name;
            public int start, end;
            public bool glow;
            public PoseKey[] keys;
            [NonSerialized] public Transform pivot;
        }
        [Serializable] public struct Lens { public Vector3 p, forward, up; public float fov, fade, flash; }
        [Serializable] public class Timeline { public int fps; public Lens[] camera; public Track[] tracks; }

        public Cut arrival, failure, happy;
        public AudioClip happyMusic;
        const int StampFrame = 62;
        const float HappyMusicGain = .55f;
        public Material steam;
        public bool Playing => stage;
        public float Frame { get; private set; }
        public Camera ShotCamera { get; private set; }
        Transform stage;
        GameObject[] actors;
        Timeline timeline;
        Cut current;
        Camera gameplay;
        AudioSource score;
        Light rim, fill;
        float fade, flash;
        readonly Transform[] vapor = new Transform[5];
        MaterialPropertyBlock properties;
        static readonly (float depth, float width, float height, int start, float seed, Color32 color)[] Mist =
        {
            (-.46f,2.35f,1.06f,11,2.2f,new Color32(255,209,165,255)),
            (-.11f,4.38f,.88f,21,4.1f,new Color32(255,195,174,255)),
            (.19f,5.39f,1.04f,29,8.8f,new Color32(182,152,245,255)),
            (.78f,5.68f,.683f,36,9.8f,new Color32(221,218,255,255)),
            (1.12f,5.94f,.4f,43,10.7f,new Color32(185,189,250,255))
        };

        Transform Child(string label)
        {
            var t = new GameObject(label).transform;
            t.SetParent(stage, false);
            return t;
        }

        Light Lamp(Vector3 position, Color tint)
        {
            var light = Child("Stage lighting").gameObject.AddComponent<Light>();
            light.transform.localPosition = position;
            light.type = LightType.Point;
            light.color = tint;
            light.range = 5;
            return light;
        }

        public IEnumerator Play(Cut cut, Camera view, bool holdLastFrame = false)
        {
            properties ??= new MaterialPropertyBlock();
            current = cut;
            timeline = JsonUtility.FromJson<Timeline>(cut.timeline.text);
            gameplay = view;
            stage = new GameObject(cut.timeline.name).transform;
            stage.position = new Vector3(0, -60, 0);
            ShotCamera = Child("Dolly").gameObject.AddComponent<Camera>();
            ShotCamera.nearClipPlane = .012f;
            ShotCamera.farClipPlane = 18;
            ShotCamera.clearFlags = CameraClearFlags.SolidColor;
            ShotCamera.backgroundColor = cut == arrival ? new Color(1, .91f, .76f) : Color.black;
            var set = Instantiate(cut.set, stage, false);
            var parts = set.GetComponentsInChildren<MeshRenderer>().ToDictionary(r => r.name);
            foreach (var track in timeline.tracks)
            {
                var part = parts[track.name];
                part.sharedMaterial = track.glow ? cut.glow : cut.scenery;
                track.pivot = Child(track.name);
                part.transform.SetParent(track.pivot, true);
            }
            actors = new GameObject[cut.cast.Length];
            for (int j = 0; j < actors.Length; j++)
            {
                var actor = actors[j] = Instantiate(cut.cast[j], stage, false);
                var animator = actor.GetComponent<Animator>();
                if (animator) animator.enabled = false;
                var mesh = actor.GetComponentInChildren<SkinnedMeshRenderer>();
                mesh.sharedMaterial = cut.costumes[j];
                mesh.updateWhenOffscreen = true;
            }
            if (cut == arrival)
            {
                for (int j = 0; j < vapor.Length; j++)
                {
                    var plane = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    Destroy(plane.GetComponent<Collider>());
                    var renderer = plane.GetComponent<Renderer>();
                    renderer.sharedMaterial = steam;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    vapor[j] = plane.transform;
                    plane.transform.SetParent(stage, false);
                }
                rim = Lamp(new Vector3(0, 1.85f, -1.58f), new Color(1, .67f, .35f));
                fill = Lamp(new Vector3(.75f, 2.28f, 4.2f), new Color(1, .8f, .7f));
            }
            else
            {
                rim = Lamp(new Vector3(1.7f, 2.35f, .4f), new Color(1, .86f, .72f));
                fill = Lamp(new Vector3(-.9f, 1.7f, 1.4f), new Color(.7f, .83f, 1));
            }
            gameplay.enabled = false;
            var sound = SoundManager.Instance;
            sound.PauseBGM();
            score = stage.gameObject.AddComponent<AudioSource>();
            score.clip = cut.sound;
            score.volume = sound.EffectsLevel;
            AudioSource music = null;
            if (cut == happy && happyMusic)
            {
                music = stage.gameObject.AddComponent<AudioSource>();
                music.clip = happyMusic;
                // The original 0.52 s lead-in puts the first note on the cheek reveal.
                // The DSP clock also freezes when the pause menu pauses AudioListener.
                music.PlayScheduled(AudioSettings.dspTime + (double)StampFrame / timeline.fps);
            }
            score.Play();
            float duration = timeline.camera.Length / (float)timeline.fps;
            for (float t = 0; t < duration; t += Time.deltaTime)
            {
                Sample(t * timeline.fps);
                score.volume = sound.EffectsLevel;
                if (music)
                {
                    float tail = Mathf.Clamp01((duration - t) / .15f);
                    music.volume = sound.IsMuted ? 0 : sound.MasterVolume * sound.BGMVolume * HappyMusicGain * tail;
                }
                yield return null;
            }
            // Keep the shot camera alive during the fade. Scene teardown calls Stop.
            if (holdLastFrame) Sample(timeline.camera.Length - 1);
            else Stop();
        }

        public void Sample(float frame)
        {
            Frame = frame = Mathf.Clamp(frame, 0, timeline.camera.Length - 1);
            int i = (int)frame;
            // Never interpolate through the jump cut from first-person to the cheek stamp.
            float t = current == happy && i == StampFrame ? 0 : frame - i;
            var a = timeline.camera[i];
            var b = timeline.camera[Math.Min(i + 1, timeline.camera.Length - 1)];
            ShotCamera.transform.SetLocalPositionAndRotation(Vector3.Lerp(a.p, b.p, t),
                Quaternion.Slerp(Quaternion.LookRotation(a.forward, a.up), Quaternion.LookRotation(b.forward, b.up), t));
            ShotCamera.fieldOfView = Mathf.Lerp(a.fov, b.fov, t);
            fade = Mathf.Lerp(a.fade, b.fade, t);
            flash = Mathf.Lerp(a.flash, b.flash, t);
            foreach (var track in timeline.tracks)
            {
                bool visible = i >= track.start && i <= track.end;
                if (track.pivot.gameObject.activeSelf != visible) track.pivot.gameObject.SetActive(visible);
                if (!visible || track.keys.Length == 0) continue;
                int k = i - track.start;
                var from = track.keys[k];
                var to = track.keys[Math.Min(k + 1, track.keys.Length - 1)];
                track.pivot.SetLocalPositionAndRotation(Vector3.Lerp(from.p, to.p, t), Quaternion.Slerp(from.q, to.q, t));
                track.pivot.localScale = Vector3.Lerp(from.s, to.s, t);
            }
            for (int j = 0; j < actors.Length; j++)
            {
                var actor = actors[j];
                bool visible = current != failure || j == 1 || (j == 0 ? i < 100 : i >= 101);
                if (actor.activeSelf != visible) actor.SetActive(visible);
                if (!visible) continue;
                current.clips[j].SampleAnimation(actor, (i + t) / timeline.fps);
                // The original failure FBXs are relative to WallPlacement after the blackout.
                if (current == failure && i >= 101)
                    actor.transform.SetLocalPositionAndRotation(new Vector3(-1.97f, -.0136f, .53f), Quaternion.Euler(0, 90, 0));
            }
            if (current == arrival) LightElevator(frame);
            else
            {
                rim.intensity = current == happy ? 4f : 3f;
                fill.intensity = current == happy && i >= 142 ? 3.3f + .35f * Mathf.Sin(frame * .19f) : 1.2f;
            }
        }

        static float Ease(float f, float start, float end) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, f));
        void LightElevator(float f)
        {
            rim.intensity = 10 * Ease(f, 4, 23) * (1 - Ease(f, 40, 63));
            fill.intensity = .15f + 1.6f * Ease(f, 57, 86);
            for (int j = 0; j < Mist.Length; j++)
            {
                var m = Mist[j];
                float rise = Ease(f, m.start, m.start + 30);
                float height = m.height * (.24f + .76f * rise) * (1 + .113f * Mathf.Sin(f * .153f + m.seed));
                vapor[j].localPosition = new Vector3(-Mathf.Sin(m.seed + f * .088f) * .15f, height * .5f - .006f, m.depth + .48f * rise);
                vapor[j].localScale = new Vector3(m.width * (.32f + .68f * rise), height, 1);
                Color tint = m.color;
                tint.a = (.31f + .68f * rise) * Ease(f, m.start, m.start + 12) * (1 - Ease(f, 68, 88));
                properties.SetColor("_Tint", tint);
                properties.SetFloat("_Phase", m.seed + f * .044f);
                vapor[j].GetComponent<Renderer>().SetPropertyBlock(properties);
            }
        }

        void OnGUI()
        {
            if (!Playing || (fade <= 0 && flash <= 0) || Event.current.type != EventType.Repaint || Time.timeScale == 0) return;
            var old = GUI.color;
            GUI.color = fade > 0 ? new Color(0, 0, 0, fade) : new Color(1, .9f, .77f, flash);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = old;
        }

        public void Stop()
        {
            if (!stage) return;
            stage.gameObject.SetActive(false);
            Destroy(stage.gameObject);
            stage = null;
            timeline = null;
            actors = null;
            if (gameplay) gameplay.enabled = true;
            if (current == arrival && SoundManager.Instance) SoundManager.Instance.ResumeBGM();
        }

        void OnDisable() => Stop();
    }
}
