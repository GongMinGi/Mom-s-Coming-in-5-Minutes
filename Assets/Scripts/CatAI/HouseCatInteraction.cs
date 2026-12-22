using Home;
using MomsComing.PlanterPrototype;
using UnityEngine;

namespace MomsComing.CatAI
{
    public sealed class HouseCatInteraction : MonoBehaviour
    {
        [SerializeField] HouseInteractionController house;
        [SerializeField] CatCapture capture;
        [SerializeField] Collider body;
        [SerializeField] Collider packet;
        [SerializeField] Transform serving;
        [SerializeField] Collider site;
        [SerializeField] ItemReceiver bin;
        [SerializeField] GameObject bundle;
        [SerializeField] GameObject scattered;
        [SerializeField] BreakablePlanter planter;
        [SerializeField] Texture2D gauge;

        enum Fur { None, Hand, Scene }
        enum Action { None, Cat, Place, Recover, Discard }
        Fur fur;
        Action action;
        GUIStyle label;
        Font font;
        public bool HasEvidence => fur == Fur.Scene;
        public bool CanGather => fur == Fur.None;
        internal Transform Serving => serving;
        public Transform Held => fur == Fur.Hand ? bundle.transform :
            capture.IsHoldingTreat ? capture.Treat : null;
        internal bool Ready => action == Action.Cat && capture.Ready;

        void Start()
        {
            // House_Copy has no countdown. Start the cat test after the accident,
            // using the same pottery and soil as the repair prototype.
            if (planter && !planter.IsBroken) planter.Fracture(planter.transform.position, Vector3.down);
            SetFur(Fur.None);
        }

        internal string Focus(Collider hit)
        {
            action = Action.None;
            if (!isActiveAndEnabled || capture.IsCaught) return null;
            bool siteAvailable = house && house.planters ? house.planters.IncidentOccurred : !planter || planter.IsBroken;
            if (hit == site && siteAvailable)
            {
                if (fur == Fur.Hand)
                {
                    action = Action.Place;
                    return "[E] 고양이 털 놓기";
                }
                if (HasEvidence && !Held)
                {
                    action = Action.Recover;
                    return "[E] 고양이 털 회수하기";
                }
            }
            if (fur == Fur.Hand && hit.GetComponentInParent<ItemReceiver>() == bin)
            {
                action = Action.Discard;
                return "[E] 고양이 털 버리기";
            }
            if (hit != body && hit != packet) return null;
            if (!CanGather && !capture.IsHoldingTreat && !(serving && hit == packet && !Held)) return null;
            action = Action.Cat;
            // The shared ray already stops at solid objects.
            return capture.FocusCat(hit == packet);
        }

        internal bool Use()
        {
            if (capture.IsCaught) return false;
            switch (action)
            {
                case Action.Cat: capture.UseFocused(); break;
                case Action.Place: SetFur(Fur.Scene); SoundManager.Play(Cue.Drop); break;
                case Action.Recover: SetFur(Fur.Hand); SoundManager.Play(Cue.Pickup); break;
                // Discarding fur never calls TryReceive or consumes a household trash slot.
                case Action.Discard: SetFur(Fur.None); SoundManager.Play(Cue.Drop); break;
                default: return false;
            }
            action = Action.None;
            return true;
        }

        void SetFur(Fur value)
        {
            fur = value;
            bundle.SetActive(value == Fur.Hand);
            scattered.SetActive(value == Fur.Scene);
        }

        internal void Award()
        {
            if (CanGather) SetFur(Fur.Hand);
        }

        internal void TakeTreat()
        {
            if (serving)
            {
                serving.gameObject.SetActive(true);
                return;
            }
            packet.enabled = false;
            foreach (var r in packet.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }

        internal void SetCapturing(bool active)
        {
            if (house) house.IntroActive = active;
        }

        void OnGUI()
        {
            // IMGUI는 메뉴 캔버스 위에 그려지므로 일시정지 중에는 숨긴다.
            if (Time.timeScale == 0f || !capture.Gathering || !CanGather || Event.current.type != EventType.Repaint) return;
            if (label == null)
            {
                font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR" }, 28);
                label = new GUIStyle(GUI.skin.label) { font = font, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            }

            float k = Mathf.Min(Screen.height / 1080f, Screen.width / 1500f);
            float edge = Screen.width - 44 * k;
            Rect area = new Rect(edge - 194 * k, Screen.height - 296 * k, 194 * k, 194 * k);
            Color old = GUI.color;
            GUI.color = new Color(.16f, .13f, .20f, .92f);
            GUI.DrawTexture(area, gauge);
            GUI.color = Color.white;
            float amount = capture.Progress;
            if (amount > 0)
                GUI.DrawTextureWithTexCoords(new Rect(area.x, area.yMax - area.height * amount, area.width, area.height * amount),
                    gauge, new Rect(0, 0, 1, amount));
            label.fontSize = Mathf.Max(13, Mathf.RoundToInt(26 * k));
            string caption = $"좌클릭 연타   {capture.Remaining:0.0}초";
            Rect line = new Rect(area.center.x - 134 * k, area.yMax, 268 * k, 54 * k);
            GUI.color = new Color(.12f, .09f, .15f, .9f);
            GUI.DrawTexture(line, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, GUI.color, 0, 12 * k);
            GUI.color = Color.white;
            GUI.Label(line, caption, label);
            GUI.color = old;
        }

        void OnDestroy()
        {
            if (font) Destroy(font);
        }
    }
}
