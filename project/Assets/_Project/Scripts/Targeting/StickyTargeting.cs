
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
                if (Target == null) Target = best != null ? best.Aim : null;
                else
                {
                    var cur = Target.GetComponent<CombatTarget>() ?? Target.GetComponentInParent<CombatTarget>();
                    if (best != null && (cur == null || best.Priority > cur.Priority))
                        Target = best.Aim;
                }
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

        CombatTarget FindBest(float range)
        {
            CombatTarget best = null;
            float bestScore = float.NegativeInfinity;
            foreach (var t in CombatTarget.All)
            {
                if (t == null || !t.IsTargetable) continue;
                if (t.GetComponentInParent<GuardianMotor>() != null) continue;
                float d = Horizontal(t.Aim);
                if (d > range) continue;
                float score = t.Priority * 1000f - d;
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
