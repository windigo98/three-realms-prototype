using UnityEngine;

namespace ThreeRealms
{
    /// <summary>
    /// Per-weapon combat and visual numbers. ComboAttack and the hit check read these
    /// so later classes and weapons can each have their own reach and swing.
    /// </summary>
    [System.Serializable]
    public class WeaponStats
    {
        public string DisplayName = "Placeholder Arm";
        [Tooltip("Hit range in meters. Should match VisualLength.")]
        public float Reach = 3.25f;
        [Tooltip("Horizontal swing arc, degrees, centered on facing.")]
        public float ArcDegrees = 100f;
        [Tooltip("Seconds from input to the hit frame.")]
        public float Startup = 0.08f;
        public float[] Recover = { 0.18f, 0.20f, 0.24f };
        public float[] HitStop = { 0.055f, 0.06f, 0.07f };
        public float[] Damage = { 10f, 16f, 24f };
        public float LungeDistance = 1.4f;
        [Tooltip("Visible blade length in meters. Keep this equal to Reach.")]
        public float VisualLength = 3.25f;
        public float VisualThickness = 0.12f;

        public static WeaponStats Placeholder()
        {
            return new WeaponStats();
        }

        public float RecoverAt(int hit)
        {
            if (Recover == null || Recover.Length == 0) return 0.2f;
            return Recover[Mathf.Clamp(hit, 0, Recover.Length - 1)];
        }

        public float HitStopAt(int hit)
        {
            if (HitStop == null || HitStop.Length == 0) return 0.06f;
            return HitStop[Mathf.Clamp(hit, 0, HitStop.Length - 1)];
        }

        public float DamageAt(int hit)
        {
            if (Damage == null || Damage.Length == 0) return 10f;
            return Damage[Mathf.Clamp(hit, 0, Damage.Length - 1)];
        }

        public bool InReach(Transform attacker, Vector3 targetPos, float targetRadius = 0.4f)
        {
            if (attacker == null) return false;
            var a = attacker.position; a.y = 0f;
            var b = targetPos; b.y = 0f;
            var to = b - a;
            float d = to.magnitude;
            if (d <= 0.01f) return true;
            if (d > Reach + targetRadius) return false;
            float ang = Vector3.Angle(Flatten(attacker.forward), to);
            return ang <= ArcDegrees * 0.5f;
        }

        static Vector3 Flatten(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 0.001f ? v.normalized : Vector3.forward; }
    }

    [CreateAssetMenu(menuName = "Three Realms/Weapon Profile", fileName = "WeaponProfile")]
    public class WeaponProfile : ScriptableObject
    {
        public WeaponStats Stats = new WeaponStats();

        public static WeaponProfile LoadPlaceholder()
        {
            return Resources.Load<WeaponProfile>("Weapons/Placeholder");
        }
    }
}
