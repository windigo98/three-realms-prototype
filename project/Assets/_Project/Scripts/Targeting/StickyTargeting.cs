
using UnityEngine;

namespace ThreeRealms
{
    /// <summary>Soft lock. Prefers living enemies over the training dummy, then nearest.</summary>
    public class StickyTargeting : MonoBehaviour
    {
        public float AcquireRange = 18f;
        public float LoseRange = 26f;
        public Transform Target { get; private set; }

        public void Tick(bool cycle)
        {
            if (cycle) Cycle();
            else
            {
                if (Target != null && !StillValid(Target, LoseRange)) Target = null;
                var best = FindBest(AcquireRange);
                if (best != null) Target = best.Aim;
                else if (Target != null && !OnScreen(Target.position)) Target = null;
            }
        }

        public void FaceTarget(Transform body, float turnSpeed)
        {
            if (Target == null || body == null) return;
            var to = Target.position - body.position;
            to.y = 0f;
            if (to.sqrMagnitude < 0.01f) return;
            var look = Quaternion.LookRotation(to, Vector3.up);
            body.rotation = Quaternion.RotateTowards(body.rotation, look, 720f * turnSpeed / 16f * Time.deltaTime);
        }

        public float DistanceToTarget()
        {
            if (Target == null) return float.PositiveInfinity;
            return Horizontal(Target);
        }

        // Genshin-style soft target score: closeness 0.7, facing 0.3, current target x1.2,
        // priority by kind (enemies over the dummy), and off-screen targets are skipped.
        public float ClosenessWeight = 0.7f;
        public float FacingWeight = 0.3f;
        public float CurrentBonus = 1.2f;

        public float Score(CombatTarget t, float range, bool isCurrent)
        {
            float d = Horizontal(t.Aim);
            if (d > (isCurrent ? LoseRange : range)) return 0f;
            if (!OnScreen(t.Aim.position + Vector3.up)) return 0f;
            var to = t.Aim.position - transform.position; to.y = 0f;
            var fwd = transform.forward; fwd.y = 0f;
            float ang = to.sqrMagnitude < 0.0001f || fwd.sqrMagnitude < 0.0001f ? 0f : Vector3.Angle(fwd, to);
            float closeness = Mathf.Clamp01(1f - d / Mathf.Max(1f, range));
            float facing = Mathf.Clamp01(1f - ang / 180f);
            float s = ClosenessWeight * closeness + FacingWeight * facing;
            s *= t.Priority >= 8 ? 1f : 0.35f;
            if (isCurrent) s *= CurrentBonus;
            return s;
        }

        static bool OnScreen(Vector3 world)
        {
            var cam = UnityEngine.Camera.main;
            if (cam == null) return true;
            var v = cam.WorldToViewportPoint(world);
            return v.z > 0f && v.x > -0.05f && v.x < 1.05f && v.y > -0.05f && v.y < 1.05f;
        }

        CombatTarget FindBest(float range)
        {
            CombatTarget best = null;
            float bestScore = 0f;
            foreach (var t in CombatTarget.All)
            {
                if (t == null || !t.IsTargetable) continue;
                if (t.GetComponentInParent<GuardianMotor>() != null) continue;
                bool cur = Target != null && (t.Aim == Target || t.transform == Target);
                float score = Score(t, range, cur);
                if (score > bestScore) { bestScore = score; best = t; }
            }
            return best;
        }

        void Cycle()
        {
            var candidates = new System.Collections.Generic.List<CombatTarget>();
            foreach (var t in CombatTarget.All)
            {
                if (t == null || !t.IsTargetable) continue;
                if (t.GetComponentInParent<GuardianMotor>() != null) continue;
                if (Horizontal(t.Aim) <= LoseRange) candidates.Add(t);
            }
            candidates.Sort((a, b) =>
            {
                int c = b.Priority.CompareTo(a.Priority);
                return c != 0 ? c : Horizontal(a.Aim).CompareTo(Horizontal(b.Aim));
            });
            if (candidates.Count == 0) { Target = null; return; }
            int start = 0;
            if (Target != null)
            {
                for (int i = 0; i < candidates.Count; i++)
                    if (candidates[i].Aim == Target || candidates[i].transform == Target) { start = (i + 1) % candidates.Count; break; }
            }
            Target = candidates[start].Aim;
        }

        bool StillValid(Transform t, float range)
        {
            if (t == null) return false;
            var c = t.GetComponent<CombatTarget>() ?? t.GetComponentInParent<CombatTarget>();
            if (c != null && !c.IsTargetable) return false;
            return Horizontal(t) <= range;
        }

        float Horizontal(Transform t)
        {
            var a = transform.position; a.y = 0f;
            var b = t.position; b.y = 0f;
            return Vector3.Distance(a, b);
        }
    }
}
