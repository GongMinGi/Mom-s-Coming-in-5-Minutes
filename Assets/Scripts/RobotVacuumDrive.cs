using UnityEngine;

namespace Home
{
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody))]
    public sealed class RobotVacuumDrive : MonoBehaviour
    {
        [Tooltip("Floor coordinates (X, Z) in travel order. The first point is the parking spot.")]
        [SerializeField] Vector2[] route;
        [SerializeField, Min(0.01f)] float speed = 0.48f;
        [SerializeField, Min(0.1f)] float acceleration = 1.15f;
        [SerializeField, Min(1f)] float turnSpeed = 125f;
        [SerializeField, Min(0.1f)] float waitBeforeReverse = 1.25f;
        [SerializeField, Min(0f)] float brushRPM = 138f;

        const float WheelRadius = 0.023f;
        const float HalfTrack = 0.123f;
        const float Clearance = 0.218f; // Includes the full sweep of the bristles.
        readonly RaycastHit[] hits = new RaycastHit[16];
        Rigidbody body;
        int target = 1, direction = 1;
        float velocity, waiting, brushAngle, pulse;
        Vector3 lastPosition;
        float lastYaw;
        Axle leftWheel, rightWheel, leftBrush, rightBrush;

        // Keep the FBX bind pose. Its parent uses Blender's Z-up axes and may carry unit conversion.
        readonly struct Axle
        {
            readonly Transform part;
            readonly Vector3 axis, home, lift;
            readonly Quaternion rest;

            public Axle(Transform part, Vector3 worldAxis)
            {
                this.part = part;
                rest = part.localRotation;
                home = part.localPosition;
                axis = part.parent.InverseTransformDirection(worldAxis);
                lift = part.parent.InverseTransformVector(Vector3.up);
            }

            public void Sweep(float angle, float height)
            {
                part.SetLocalPositionAndRotation(home + lift * height, Quaternion.AngleAxis(angle, axis) * rest);
            }

            public void Roll(float metres)
            {
                part.localRotation = Quaternion.AngleAxis(metres / WheelRadius * Mathf.Rad2Deg, axis) * part.localRotation;
            }
        }

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            var model = transform.Find("Vacuum");
            if (model == null || route == null || route.Length < 2)
            {
                Debug.LogError("Robot vacuum needs the Vacuum model and at least two route points.", this);
                enabled = false;
                return;
            }

            // FBX import mirrors X, so use the actual position rather than the Blender suffix.
            void Pair(string prefix, Vector3 axis, out Axle left, out Axle right)
            {
                var a = model.Find(prefix + " L");
                var b = model.Find(prefix + " R");
                if (transform.InverseTransformPoint(a.position).x > 0f) (a, b) = (b, a);
                left = new Axle(a, axis);
                right = new Axle(b, axis);
            }
            Pair("Drive", transform.right, out leftWheel, out rightWheel);
            Pair("Sweeper", Vector3.up, out leftBrush, out rightBrush);
        }

        public bool RanThisRound { get; private set; }

        public void ResetUsage()
        {
            enabled = false;
            RanThisRound = false;
        }

        public void ToggleByPlayer()
        {
            enabled = !enabled;
            if (enabled) RanThisRound = true;
        }

        void OnEnable()
        {
            lastPosition = transform.position;
            lastYaw = transform.eulerAngles.y;
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            var point = route[target];
            var offset = new Vector3(point.x, body.position.y, point.y) - body.position;
            float distance = offset.magnitude;
            if (distance < 0.002f)
            {
                if (target == 0 || target == route.Length - 1) direction = -direction;
                target += direction;
                velocity = waiting = 0f;
                return;
            }

            var heading = Quaternion.LookRotation(offset);
            if (Quaternion.Angle(body.rotation, heading) > 0.1f)
            {
                body.MoveRotation(Quaternion.RotateTowards(body.rotation, heading, turnSpeed * dt));
                return;
            }

            Vector3 forward = offset / distance;
            float free = distance;
            float braking = speed * speed / (2f * acceleration) + speed * dt;
            int count = Physics.BoxCastNonAlloc(body.position + Vector3.up * 0.06f,
                new Vector3(Clearance, 0.056f, 0.005f), forward, hits, heading,
                Clearance + Mathf.Min(distance, braking), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (hits[i].rigidbody == body) continue;
                free = Mathf.Min(free, hits[i].distance - Clearance);
            }

            if (free <= 0.001f)
            {
                velocity = 0f;
                waiting += dt;
                if (waiting >= waitBeforeReverse)
                {
                    // Retrace the current lane instead of cutting across furniture to the next point.
                    direction = -direction;
                    target += direction;
                    waiting = 0f;
                }
                return;
            }

            waiting = 0f;
            float limit = Mathf.Min(speed, Mathf.Sqrt(2f * acceleration * free));
            velocity = Mathf.MoveTowards(velocity, limit, acceleration * dt);
            body.MovePosition(body.position + forward * Mathf.Min(free, velocity * dt));
        }

        void LateUpdate()
        {
            // Follow interpolated travel, including differential wheel motion on pivot turns.
            var position = transform.position;
            float yaw = transform.eulerAngles.y;
            float turn = Mathf.DeltaAngle(lastYaw, yaw) * Mathf.Deg2Rad * HalfTrack;
            float travel = Vector3.Dot(position - lastPosition, transform.forward);
            lastPosition = position;
            lastYaw = yaw;
            leftWheel.Roll(travel + turn);
            rightWheel.Roll(travel - turn);

            float motion = Mathf.Abs(travel) + Mathf.Abs(turn);
            float dt = Mathf.Min(Time.deltaTime, motion / (speed * 0.45f));
            if (dt <= 0f || brushRPM <= 0f) return;
            brushAngle = Mathf.Repeat(brushAngle + dt * brushRPM * 6f, 360f);
            pulse = Mathf.Repeat(pulse + dt * 6.5f * Mathf.PI * 2f, Mathf.PI * 2f);
            float twitch = 13f * Mathf.Sin(pulse);
            float lift = 0.0014f * Mathf.Sin(pulse);
            leftBrush.Sweep(brushAngle + twitch, 0.0014f + lift);
            rightBrush.Sweep(-brushAngle + twitch, 0.0014f - lift);
        }

        void OnDrawGizmosSelected()
        {
            if (route == null) return;
            Gizmos.color = new Color(0.35f, 0.9f, 0.75f);
            Vector3 Floor(Vector2 p) => new Vector3(p.x, transform.position.y + 0.015f, p.y);
            for (int i = 1; i < route.Length; i++) Gizmos.DrawLine(Floor(route[i - 1]), Floor(route[i]));
        }
    }
}
