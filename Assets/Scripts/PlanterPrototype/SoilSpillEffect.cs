using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MomsComing.PlanterPrototype
{
    /// <summary>
    /// A finite, continuous stream of loose soil. Mesh particles describe the fall;
    /// delayed, persistent meshes describe the deposited soil. This deliberately
    /// does not attempt grain-to-grain granular simulation.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SoilSpillEffect : MonoBehaviour
    {
        [Header("Shared mesh and material assets")]
        public Mesh grainMesh;
        public Mesh moundMesh;
        public Material grainMaterial;
        public Material moundMaterial;

        [Header("Pour")]
        [Min(0.1f)] public float pourDuration = 1.45f;
        [Tooltip("Only horizontal receiving surfaces on these layers receive soil.")]
        public LayerMask groundMask = 1 << 9;
        [Min(100f)] public float initialGrainsPerSecond = 1900f;
        [Range(0.02f, 0.2f)] public float outletRadius = 0.065f;
        [Range(0.15f, 0.8f)] public float moundRadius = 0.54f;
        [Range(0.02f, 0.2f)] public float moundHeight = 0.085f;

        public bool IsPouring { get; private set; }
        public int ActiveParticleCount => _particles != null ? _particles.particleCount : 0;
        public float DepositedAmount { get; private set; }
        public int EmittedParticleCount { get; private set; }
        public int MoundCount => _mounds.Count;
        public bool CanCollect => isActiveAndEnabled && MoundCount > 0 && !IsPouring && _pending.Count == 0;

        private const float TaperExponent = 1.65f;
        private const int MaximumMounds = 12;
        private readonly List<Deposit> _pending = new List<Deposit>();
        private readonly List<Mound> _mounds = new List<Mound>();
        private ParticleSystem _particles;
        private Transform _source;
        private Transform _remainingSoil;
        private Vector3 _remainingScale;
        private bool _remainingWasActive;
        private Vector3 _previousSourcePosition;
        private Vector3 _inheritedVelocity;
        private System.Random _random;
        private float _elapsed;
        private float _clock;
        private float _emissionFraction;

        // Include grains already in flight so expiry between emission and landing is deterministic.
        public IEnumerable<Vector3> SpillPositions()
        {
            foreach (var mound in _mounds) yield return mound.point;
            foreach (var grain in _pending) yield return grain.point;
            if (IsPouring && _mounds.Count == 0 && _pending.Count == 0 && _source)
                yield return _source.position;
        }

        private struct Deposit
        {
            public float arrival;
            public float amount;
            public Vector3 point;
            public Vector3 normal;
        }

        private sealed class Mound
        {
            public Transform transform;
            public Vector3 point;
            public Vector3 normal;
            public float amount;
            public float widthVariation;
        }

        /// <summary>
        /// movingSource is the world-space outlet (usually the plant root ball).
        /// remainingSoil is only the loose fill visual, never the plant or its body.
        /// The effect itself must remain independent of the falling pot hierarchy.
        /// </summary>
        public void Begin(Transform movingSource, Transform remainingSoil, Vector3 inheritedVelocity)
        {
            Clear();
            if (movingSource == null || grainMesh == null || moundMesh == null ||
                grainMaterial == null || moundMaterial == null)
            {
                Debug.LogError("Soil spill needs an outlet and shared grain/mound meshes and materials.", this);
                return;
            }

            _source = movingSource;
            _remainingSoil = remainingSoil;
            if (_remainingSoil != null)
            {
                _remainingScale = _remainingSoil.localScale;
                _remainingWasActive = _remainingSoil.gameObject.activeSelf;
            }
            _previousSourcePosition = _source.position;
            _inheritedVelocity = Vector3.ClampMagnitude(inheritedVelocity, 4f);
            _random = new System.Random(5829);
            CreateParticleSystem();
            IsPouring = true;
        }

        private void CreateParticleSystem()
        {
            var stream = new GameObject("Flowing soil - mesh grains");
            stream.transform.SetParent(transform, false);
            _particles = stream.AddComponent<ParticleSystem>();
            _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _particles.useAutoRandomSeed = false;
            _particles.randomSeed = 5829;

            var main = _particles.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = Mathf.Max(0.1f, pourDuration);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Shape;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.maxParticles = 4000;
            main.startLifetime = 2.1f;
            main.startSize = 0.011f;
            main.startSpeed = 0f;
            main.startRotation3D = true;
            main.gravityModifier = 1f;
            main.startColor = Color.white;

            // Emit() controls the finite material budget and the taper, independently
            // of the emitter's orientation as its source rolls across the floor.
            var emission = _particles.emission;
            emission.enabled = false;
            var shape = _particles.shape;
            shape.enabled = false;

            var collision = _particles.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.quality = ParticleSystemCollisionQuality.High;
            collision.collidesWith = groundMask;
            collision.enableDynamicColliders = false;
            collision.maxCollisionShapes = 64;
            collision.radiusScale = 0.6f;
            collision.dampen = 0.92f;
            collision.bounce = 0.025f;
            collision.lifetimeLoss = 0.15f;
            collision.minKillSpeed = 0.008f;
            collision.sendCollisionMessages = false;

            var renderer = stream.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = grainMesh;
            renderer.sharedMaterial = grainMaterial;
            renderer.enableGPUInstancing = true;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            _particles.Play();
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f)
                return;

            _clock += deltaTime;
            if (IsPouring)
            {
                if (_source != null)
                    Pour(deltaTime);
                else
                    IsPouring = false;
            }

            // Later emissions may land sooner than earlier ones, so this is not a
            // FIFO queue. Growth waits for the flight rather than appearing at break.
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                if (_pending[i].arrival > _clock)
                    continue;
                DepositSoil(_pending[i]);
                _pending.RemoveAt(i);
            }
        }

        private void Pour(float deltaTime)
        {
            float duration = Mathf.Max(0.1f, pourDuration);
            float previous = Mathf.Clamp01(_elapsed / duration);
            _elapsed = Mathf.Min(_elapsed + deltaTime, duration);
            float progress = Mathf.Clamp01(_elapsed / duration);
            float amount = CumulativeAmount(progress) - CumulativeAmount(previous);

            Vector3 outlet = _source.position + Vector3.down * 0.035f;
            // A rotating root ball can put its visual outlet underneath the floor.
            // Keep the full emission disk above the actual receiving surface.
            if (Physics.Raycast(outlet + Vector3.up, Vector3.down, out RaycastHit surface,
                    12f, groundMask, QueryTriggerInteraction.Ignore) && surface.normal.y > 0.75f)
                outlet.y = Mathf.Max(outlet.y, surface.point.y + 0.035f);
            Vector3 sourceVelocity = Vector3.ClampMagnitude(
                (_source.position - _previousSourcePosition) / deltaTime, 4f);
            _previousSourcePosition = _source.position;
            sourceVelocity = Vector3.Lerp(_inheritedVelocity, sourceVelocity,
                Mathf.Clamp01(_elapsed / 0.15f));
            Vector3 velocity = new Vector3(sourceVelocity.x * 0.45f,
                Mathf.Min(-0.35f, sourceVelocity.y * 0.3f - 0.35f),
                sourceVelocity.z * 0.45f);

            // Integral of the falling rate curve gives the total finite grain count.
            float grainBudget = initialGrainsPerSecond * duration / TaperExponent;
            _emissionFraction += amount * grainBudget;
            int count = Mathf.FloorToInt(_emissionFraction);
            _emissionFraction -= count;
            for (int i = 0; i < count; i++)
                EmitGrain(outlet, velocity, progress);
            EmittedParticleCount += count;

            if (amount > 0f && TryFindLanding(outlet, velocity,
                    out Vector3 landing, out Vector3 normal, out float flightTime))
            {
                _pending.Add(new Deposit
                {
                    arrival = _clock + flightTime,
                    amount = amount,
                    point = landing,
                    normal = normal
                });
            }

            if (_remainingSoil != null)
            {
                float emptied = CumulativeAmount(progress);
                _remainingSoil.localScale = Vector3.Scale(_remainingScale,
                    Vector3.Lerp(Vector3.one, new Vector3(0.22f, 0.02f, 0.22f), emptied));
                if (progress >= 1f)
                    _remainingSoil.gameObject.SetActive(false);
            }

            if (progress >= 1f)
            {
                IsPouring = false;
                _particles.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        private static float CumulativeAmount(float progress)
        {
            return 1f - Mathf.Pow(1f - Mathf.Clamp01(progress), TaperExponent);
        }

        private void EmitGrain(Vector3 outlet, Vector3 velocity, float progress)
        {
            float angle = NextFloat() * Mathf.PI * 2f;
            float radius = Mathf.Sqrt(NextFloat()) * outletRadius * Mathf.Lerp(1f, 0.65f, progress);
            Vector3 offset = new Vector3(Mathf.Cos(angle) * radius,
                (NextFloat() - 0.5f) * 0.035f, Mathf.Sin(angle) * radius);
            float size = Mathf.Lerp(0.007f, 0.016f, NextFloat());
            if (NextFloat() < 0.045f)
                size *= 1.65f; // A few coarse clods amongst the fine stream.
            float tint = Mathf.Lerp(0.68f, 1.16f, NextFloat());
            var emit = new ParticleSystem.EmitParams
            {
                position = outlet + offset,
                velocity = velocity + new Vector3((NextFloat() - 0.5f) * 0.26f,
                    -NextFloat() * 0.15f, (NextFloat() - 0.5f) * 0.26f),
                startLifetime = Mathf.Lerp(1.6f, 2.4f, NextFloat()),
                startSize = size,
                startColor = new Color(tint, tint * 0.96f, tint * 0.89f, 1f),
                rotation3D = new Vector3(NextFloat(), NextFloat(), NextFloat()) * 360f,
                angularVelocity3D = new Vector3(110f, 65f, 150f)
            };
            _particles.Emit(emit, 1);
        }

        private bool TryFindLanding(Vector3 outlet, Vector3 velocity, out Vector3 landing,
            out Vector3 normal, out float flightTime)
        {
            landing = default;
            normal = Vector3.up;
            flightTime = 0f;
            if (!Physics.Raycast(outlet + Vector3.up, Vector3.down,
                    out RaycastHit below, 12f, groundMask, QueryTriggerInteraction.Ignore))
                return false;

            float gravity = Mathf.Max(0.1f, -Physics.gravity.y);
            float height = Mathf.Max(0f, outlet.y - below.point.y);
            flightTime = Mathf.Max(0.025f,
                (velocity.y + Mathf.Sqrt(velocity.y * velocity.y + 2f * gravity * height)) / gravity);
            Vector3 predicted = outlet + new Vector3(velocity.x, 0f, velocity.z) * flightTime;
            predicted.y = Mathf.Max(outlet.y, below.point.y) + 1f;
            if (!Physics.Raycast(predicted, Vector3.down, out RaycastHit hit, 14f,
                    groundMask, QueryTriggerInteraction.Ignore) || Vector3.Dot(hit.normal, Vector3.up) < 0.75f)
                return false;

            landing = hit.point + hit.normal * 0.002f;
            normal = hit.normal;
            return true;
        }

        private void DepositSoil(Deposit deposit)
        {
            Mound closest = null;
            float closestDistance = float.MaxValue;
            foreach (Mound existing in _mounds)
            {
                float distance = (existing.point - deposit.point).sqrMagnitude;
                if (distance >= closestDistance)
                    continue;
                closest = existing;
                closestDistance = distance;
            }

            // Several irregular lobes retain the path of the falling outlet.
            if ((closest == null || closestDistance > 0.19f * 0.19f) && _mounds.Count < MaximumMounds)
                closest = CreateMound(deposit.point, deposit.normal);
            if (closest == null)
                return;

            closest.amount += deposit.amount;
            float radius = moundRadius * Mathf.Sqrt(closest.amount);
            float height = moundHeight * Mathf.Pow(closest.amount, 1f / 3f);
            closest.transform.localScale = new Vector3(radius * closest.widthVariation,
                height, radius / closest.widthVariation);
            DepositedAmount = Mathf.Clamp01(DepositedAmount + deposit.amount);
        }

        private Mound CreateMound(Vector3 point, Vector3 normal)
        {
            var moundObject = new GameObject($"Persistent soil mound {_mounds.Count + 1:00}");
            moundObject.transform.SetParent(transform, false);
            moundObject.transform.SetPositionAndRotation(point,
                Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, NextFloat() * 360f, 0f));
            moundObject.transform.localScale = Vector3.one * 0.001f;
            moundObject.AddComponent<MeshFilter>().sharedMesh = moundMesh;
            var target = moundObject.AddComponent<BoxCollider>();
            target.isTrigger = true;
            target.center = moundMesh.bounds.center;
            target.size = moundMesh.bounds.size;
            var renderer = moundObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = moundMaterial;
            renderer.receiveShadows = true;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            var mound = new Mound
            {
                transform = moundObject.transform,
                point = point,
                normal = normal,
                widthVariation = Mathf.Lerp(0.86f, 1.16f, NextFloat())
            };
            _mounds.Add(mound);
            return mound;
        }

        private float NextFloat() => (float)_random.NextDouble();

        // A spill's overlapping lobes form one pile. Keep the empty pot's soil empty after sweeping.
        internal void Collect()
        {
            foreach (Mound mound in _mounds)
                if (mound.transform != null) RemoveGenerated(mound.transform.gameObject);
            _mounds.Clear();
            DepositedAmount = 0f;
            if (_particles != null) _particles.Clear();
        }

        /// <summary>Remove generated effects and restore the visual material budget.</summary>
        public void Clear()
        {
            IsPouring = false;
            if (_particles != null)
            {
                _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                RemoveGenerated(_particles.gameObject);
                _particles = null;
            }
            foreach (Mound mound in _mounds)
            {
                if (mound.transform != null)
                    RemoveGenerated(mound.transform.gameObject);
            }
            _mounds.Clear();
            _pending.Clear();
            if (_remainingSoil != null)
            {
                _remainingSoil.localScale = _remainingScale;
                _remainingSoil.gameObject.SetActive(_remainingWasActive);
            }
            _source = null;
            _remainingSoil = null;
            _elapsed = 0f;
            _clock = 0f;
            _emissionFraction = 0f;
            DepositedAmount = 0f;
            EmittedParticleCount = 0;
        }

        private static void RemoveGenerated(GameObject generated)
        {
            generated.SetActive(false);
            if (Application.isPlaying)
                Destroy(generated);
            else
                DestroyImmediate(generated);
        }
    }
}
