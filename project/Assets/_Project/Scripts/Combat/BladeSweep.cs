using UnityEngine;

namespace ThreeRealms
{
    /// <summary>Geometry for blade-path hits: hurt capsules and segment distances.</summary>
    public static class BladeSweep
    {
        /// <summary>Vertical hurt capsule for a target, from its CombatTarget radius and hurt height.</summary>
        public static void HurtCapsule(CombatTarget t, out Vector3 p0, out Vector3 p1, out float radius)
        {
            radius = Mathf.Max(0.2f, t.BodyRadius);
            float h = Mathf.Max(t.HurtHeight, radius * 2f);
            Vector3 pos = t.transform.position;
            p0 = pos + Vector3.up * radius;
            p1 = pos + Vector3.up * (h - radius);
        }

        /// <summary>Shortest distance between segments p1-q1 and p2-q2 (Real-Time Collision Detection, Ericson).</summary>
        public static float SegmentSegmentDistance(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
        {
            Vector3 d1 = q1 - p1;
            Vector3 d2 = q2 - p2;
            Vector3 r = p1 - p2;
            float a = Vector3.Dot(d1, d1);
            float e = Vector3.Dot(d2, d2);
            float f = Vector3.Dot(d2, r);
            float s, t;
            const float eps = 1e-6f;
            if (a <= eps && e <= eps) return r.magnitude;
            if (a <= eps)
            {
                s = 0f;
                t = Mathf.Clamp01(f / e);
            }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= eps)
                {
                    t = 0f;
                    s = Mathf.Clamp01(-c / a);
                }
                else
                {
                    float b = Vector3.Dot(d1, d2);
                    float denom = a * e - b * b;
                    s = denom > eps ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                    else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
                }
            }
            Vector3 c1 = p1 + d1 * s;
            Vector3 c2 = p2 + d2 * t;
            return (c1 - c2).magnitude;
        }
    }
}
