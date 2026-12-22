using Home;
using MomsComing.CatAI;
using MomsComing.PlanterPrototype;
using UnityEngine;

namespace MomsComing
{
    // A directed opening until the bank shot connects. The existing pot and ball then run in PhysX.
    public sealed class HouseKickoff : MonoBehaviour
    {
        public Rigidbody ball;
        public GameObject legsPrefab;
        public AnimationClip kickMotion;
        public Material kit;
        public AudioClip tap;
        public CatRoaming cat;
        public bool InProgress { get; private set; }
        public bool Rebounded { get; private set; }
        public bool Hit { get; private set; }
        const float Radius = .11f;
        const float Kick = 1f, Bank = 1.95f, Strike = 2.47f;
        HousePlanters pots;
        Camera view;
        GameObject legs;
        Vector3 foot, wall, contact, originalEye, landing, across;
        Quaternion originalLook;
        float elapsed, brokenAt;
        BreakablePlanter hero;

        public void Begin(HousePlanters planters)
        {
            pots = planters;
            hero = pots.Hero;
            view = pots.repair.house.viewCamera;
            var player = pots.repair.movement.transform;
            var eye = pots.repair.movement.CinemachineCameraTarget.transform;
            originalEye = eye.position;
            originalLook = eye.rotation;
            Vector3 dir = Vector3.ProjectOnPlane(hero.releaseVelocity, Vector3.up).normalized;
            var bounds = hero.intactCollider.bounds;
            // Work back from the rear of the ceramic along its authored direction of fall.
            contact = bounds.center - dir * (bounds.extents.z + Radius + .004f) + Vector3.up * .075f;
            Vector3 high = contact;
            high.y = 2.38f;
            // A moved wall should not strand the player with input locked.
            float distance = Physics.Raycast(high, -dir, out var hit, 4, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                ? hit.distance : 1.4f;
            wall = high - dir * (distance - Radius);
            Vector3 forward = Vector3.ProjectOnPlane(wall - player.position, Vector3.up).normalized;
            across = Vector3.Cross(Vector3.up, forward);
            // A slight forward lean puts the shoes in view under the fixed eye.
            Vector3 stance = new Vector3(player.position.x, 0, player.position.z) - forward * .19f;
            foot = stance + forward * .42f + across * .093f;
            legs = Instantiate(legsPrefab, stance, Quaternion.LookRotation(forward));
            if (legs.TryGetComponent<Animator>(out var animator)) animator.enabled = false;
            var mesh = legs.GetComponentInChildren<SkinnedMeshRenderer>();
            mesh.sharedMaterial = kit;
            mesh.updateWhenOffscreen = true;
            kickMotion.SampleAnimation(legs, 0);
            foot.y = Radius;
            if (cat)
            {
                Vector3 bed = pots.table.position + new Vector3(.325f, 0, .015f);
                landing = bed + new Vector3(1.12f, -bed.y, -.64f);
                cat.RestForKickoff(bed, landing);
            }
            hero.Fractured += OnFracture;
            ball.position = foot;
            InProgress = true;
            view.transform.position = originalEye;
            Track(foot);
        }

        void OnFracture(BreakablePlanter broken)
        {
            broken.Fractured -= OnFracture;
            Physics.IgnoreCollision(ball.GetComponent<SphereCollider>(), broken.intactCollider, false);
            brokenAt = elapsed;
            if (cat) cat.JumpFromTable(landing);
        }

        public void Advance()
        {
            if (!InProgress || Time.timeScale == 0) return;
            float before = elapsed;
            elapsed += Time.deltaTime;
            if (legs)
            {
                kickMotion.SampleAnimation(legs, elapsed);
                if (elapsed >= kickMotion.length) Destroy(legs);
            }
            if ((before < .1f && elapsed >= .1f) || (before < .5f && elapsed >= .5f))
                SoundManager.Instance.PlaySFX(tap, .25f);
            if (before < Kick && elapsed >= Kick) SoundManager.Instance.PlaySFX(tap, .82f);
            if (!Hit)
            {
                Vector3 position;
                if (elapsed < Kick)
                {
                    // Tap across from right to left and back into the striking foot.
                    float u = elapsed < .5f ? Mathf.InverseLerp(.1f, .5f, elapsed) : Mathf.InverseLerp(Kick, .5f, elapsed);
                    position = foot - across * (.186f * u) + Vector3.up * (.54f * u * (1 - u));
                }
                else if (elapsed < Bank)
                {
                    float u = (elapsed - Kick) / (Bank - Kick);
                    u *= .26f + .74f * u;
                    position = Vector3.Lerp(foot, wall, u);
                    // Side spin straightens the approach just above the lintel.
                    position.x = Mathf.Lerp(foot.x, wall.x, 1 - (1 - u) * (1 - u));
                    position.y += 2.28f * u * (1 - u);
                }
                else
                {
                    if (!Rebounded) SoundManager.Instance.PlaySFX(tap, .68f);
                    Rebounded = true;
                    float u = Mathf.Clamp01((elapsed - Bank) / (Strike - Bank));
                    position = Vector3.Lerp(wall, contact, u);
                    position.y += 1.28f * u * (1 - u);
                }
                ball.position = position;
                float spin = elapsed < Bank ? elapsed * 720 : (2 * Bank - elapsed) * 720;
                ball.rotation = Quaternion.AngleAxis(spin, across);
                if (elapsed >= Strike) Release();
                Track(position);
                return;
            }
            Track(contact);
            if (hero.IsBroken && elapsed - brokenAt >= 2.12f) Finish();
        }

        void Track(Vector3 focus)
        {
            if (elapsed < Kick)
            {
                // Keep the head steady between taps. Lock onto the ball by takeoff.
                float hold = Mathf.SmoothStep(1, 0, Mathf.InverseLerp(Kick - .32f, Kick, elapsed));
                focus -= across * Vector3.Dot(focus - foot + across * .093f, across) * hold;
                focus += Vector3.Cross(across, Vector3.up) * (.155f * hold);
            }
            // After contact keep the falling ceramic and the cat in sight from the same eye point.
            float follow = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(Strike, Strike + .62f, elapsed));
            focus = Vector3.Lerp(focus, pots.table.position + new Vector3(.3f, -.36f, -.84f), follow);
            float back = hero.IsBroken ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.1f, 2.12f, elapsed - brokenAt)) : 0;
            Vector3 sight = (focus - originalEye).normalized;
            // Keep the shoulder line stable while looking almost straight down.
            float level = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.95f, -.25f, sight.y));
            Vector3 up = Vector3.Lerp(Vector3.Cross(sight, across), Vector3.up, level);
            view.transform.rotation = Quaternion.Slerp(Quaternion.LookRotation(sight, up), originalLook, back);
        }

        void Release()
        {
            Hit = true;
            pots.KnockOffTable();
            // The scripted strike already transferred its impulse. A second solver
            // impact here would break the pot before it left the tabletop.
            var sphere = ball.GetComponent<SphereCollider>();
            sphere.enabled = true;
            Physics.IgnoreCollision(sphere, hero.intactCollider);
            ball.isKinematic = false;
            ball.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            ball.linearVelocity = new Vector3(-2.45f, 1.12f, .65f);
            ball.angularVelocity = new Vector3(5, 8, 13);
        }

        public void Finish()
        {
            if (!InProgress) return;
            if (!Hit)
            {
                ball.position = contact;
                Release();
            }
            if (legs) Destroy(legs);
            InProgress = false;
            view.transform.SetPositionAndRotation(originalEye, originalLook);
        }

        void OnDisable()
        {
            if (legs) Destroy(legs);
            if (hero) hero.Fractured -= OnFracture;
        }
    }
}
