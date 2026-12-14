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
        [Tooltip("Seconds from input to the hit frame, per combo hit (pull-back, then a fast strike). Kept short so it stays responsive.")]
        public float[] StartupPerHit = { 0.09f, 0.09f, 0.12f };
        [Tooltip("Display only: first hit's startup.")]
        public float Startup = 0.09f;
        [Tooltip("Seconds after the hit frame: short follow-through, then recover. Finisher is longer.")]
        public float[] Recover = { 0.20f, 0.22f, 0.34f };
        [Tooltip("Local contact freeze in seconds: attacker and target only, never Time.timeScale. Finisher is the longest (keep under 0.15).")]
        public float[] HitStop = { 0.05f, 0.065f, 0.12f };
        public float[] Damage = { 10f, 16f, 24f };
        [Tooltip("Meters the target is shoved on a hit.")]
        public float[] Knockback = { 1.0f, 1.5f, 3.4f };
        [Tooltip("Seconds of target flinch. 0.3 or more also interrupts an enemy that is not committed to a swing.")]
        public float[] Flinch = { 0.16f, 0.22f, 0.42f };
        [Tooltip("Camera shake strength (meters) and duration (seconds) on contact.")]
        public float[] Shake = { 0.03f, 0.05f, 0.16f };
        public float[] ShakeTime = { 0.10f, 0.12f, 0.22f };
        [Tooltip("Meters the whole body steps into the swing, per hit.")]
        public float[] Lunge = { 1.1f, 1.2f, 1.8f };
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

        static float At(float[] a, int hit, float fallback)
        {
            if (a == null || a.Length == 0) return fallback;
            return a[Mathf.Clamp(hit, 0, a.Length - 1)];
        }

        public float StartupAt(int hit) => At(StartupPerHit, hit, Startup);
        public float KnockbackAt(int hit) => At(Knockback, hit, 1f);
        public float FlinchAt(int hit) => At(Flinch, hit, 0.15f);
        public float ShakeAt(int hit) => At(Shake, hit, 0.05f);
        public float ShakeTimeAt(int hit) => At(ShakeTime, hit, 0.1f);
        public float LungeAt(int hit) => At(Lunge, hit, LungeDistance);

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
