using UnityEngine;
using UnityEngine.Rendering;

namespace MomsComing.CatAI
{
    // Both checks use the player's feet in the horizontal plane. A trigger collider here
    // would also intercept the household interaction ray aimed at the cat.
    [RequireComponent(typeof(CatRoaming))]
    public sealed class CatRestArea : MonoBehaviour
    {
        [SerializeField] Material wireMaterial;
        [SerializeField] bool showRadius = true;
        [SerializeField, Min(0f)] float startleRadius = .3f;

        [SerializeField, Min(0f)] float quietStartleRadius = .3f;
        float ActiveRadius => owner && owner.AllowsCloseApproach ? quietStartleRadius : startleRadius;

        const int Sides = 80;
        static readonly Color Danger = new Color(1f, .32f, .09f);
        CatRoaming owner;
        CatCapture capture;
        Transform wire;
        LineRenderer[] rings;
        float drawnOuter, drawnInner;

        void Awake()
        {
            owner = GetComponent<CatRoaming>();
            capture = GetComponent<CatCapture>();
        }

        bool Within(Vector3 position, float radius)
        {
            Vector3 delta = position - transform.position;
            delta.y = 0;
            return delta.sqrMagnitude <= radius * radius;
        }

        public bool Contains(Vector3 position) => Within(position, owner.RestPrivacyRadius);
        public bool ShouldStartle(Vector3 position) => Within(position, ActiveRadius);

        void OnDrawGizmos()
        {
            if (!showRadius || Application.isPlaying || !TryGetComponent(out CatRoaming cat)) return;
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(transform.position, cat.RestPrivacyRadius);
            Gizmos.color = Danger;
            Gizmos.DrawWireSphere(transform.position, startleRadius);
        }

        void CreateWire()
        {
            wire = new GameObject("Cat proximity").transform;
            wire.SetParent(transform, false);
            // Small lift keeps both horizontal circles clear of the floor.
            wire.localPosition = Vector3.up * .025f;
            rings = new LineRenderer[5];
            for (int i = 0; i < rings.Length; ++i)
            {
                bool inner = i == 4;
                var line = new GameObject(inner ? "Startle" : "Rest radius " + i).AddComponent<LineRenderer>();
                line.transform.SetParent(wire, false);
                if (i > 0 && !inner) line.transform.localRotation = Quaternion.Euler(90, 60 * (i - 1), 0);
                line.useWorldSpace = false;
                line.loop = true;
                line.positionCount = Sides;
                line.widthMultiplier = i == 0 || inner ? .009f : .005f;
                line.sharedMaterial = wireMaterial;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                if (inner)
                {
                    var tint = new MaterialPropertyBlock();
                    tint.SetColor("_BaseColor", Danger);
                    line.SetPropertyBlock(tint);
                }
                rings[i] = line;
            }
        }

        void LateUpdate()
        {
            if (!showRadius || !wireMaterial || owner.ReactionsSuppressed || (capture && capture.IsCaught))
            {
                HideWire();
                return;
            }
            if (!wire) CreateWire();
            if (!wire.gameObject.activeSelf) wire.gameObject.SetActive(true);
            // Keep the sphere stationary around its axis when the cat turns.
            wire.rotation = Quaternion.identity;
            if (Mathf.Approximately(drawnOuter, owner.RestPrivacyRadius) &&
                Mathf.Approximately(drawnInner, ActiveRadius)) return;
            drawnOuter = owner.RestPrivacyRadius;
            drawnInner = ActiveRadius;
            for (int i = 0; i < Sides; ++i)
            {
                float angle = i * (2f * Mathf.PI / Sides);
                Vector3 unit = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                for (int j = 0; j < rings.Length; ++j)
                    rings[j].SetPosition(i, unit * (j == 4 ? drawnInner : drawnOuter));
            }
        }

        void OnDisable() => HideWire();

        void HideWire()
        {
            if (wire && wire.gameObject.activeSelf) wire.gameObject.SetActive(false);
        }
    }
}
