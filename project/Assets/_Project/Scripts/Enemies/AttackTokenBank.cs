using UnityEngine;

namespace ThreeRealms
{
    /// <summary>Only one in-flight enemy attack (telegraph or swing) at a time.</summary>
    public static class AttackTokenBank
    {
        public static int MaxInFlight = 1;
        static int _used;

        public static bool TryAcquire()
        {
            if (_used >= MaxInFlight) return false;
            _used++;
            return true;
        }

        public static void Release()
        {
            _used = Mathf.Max(0, _used - 1);
        }

        public static void ResetAll() => _used = 0;
    }
}
