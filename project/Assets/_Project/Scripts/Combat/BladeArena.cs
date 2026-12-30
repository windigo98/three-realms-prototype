#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using UnityEngine.InputSystem;

namespace ThreeRealms
{
    /// <summary>
    /// Verification-only arena, compiled only in the Editor and development builds, and enabled by the URL parameter "bladearena=1".
    /// F2: park every enemy far away and put walker-0 straight ahead at 2.4 m.
    /// F3 / F4: move walker-0 to the player's left / right at 2.6 m and 75 degrees (far side of a swing arc).
    /// F1: reset the wave. Enemies are frozen (EnemyBrain.Paused) and walker-0 cannot die while testing.
    /// </summary>
    public class BladeArena : MonoBehaviour
    {
        YardFight _fight;
        GuardianMotor _motor;
        EnemyBrain _subject;
        EnemyBrain _side;
        bool _enabled;
        bool _armed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            string url = Application.absoluteURL ?? "";
            if (!url.Contains("bladearena=1")) return;
            var go = new GameObject("BladeArena");
            go.AddComponent<BladeArena>();
        }

        void Start()
        {
            _enabled = true;
            _fight = FindAnyObjectByType<YardFight>();
            _motor = FindAnyObjectByType<GuardianMotor>();
            Debug.Log($"[Arena] ready fight={_fight != null} motor={_motor != null}");
        }

        void Update()
        {
            if (!_enabled || _fight == null || _motor == null) return;
            var kb = Keyboard.current;
            if (kb == null) return;
            if (_armed) EnemyBrain.Paused = true;
            if (kb.f1Key.wasPressedThisFrame) { _armed = false; _fight.BeginWave(); _subject = null; Debug.Log("[Arena] reset"); }
            if (kb.f2Key.wasPressedThisFrame) Setup();
            if (kb.f3Key.wasPressedThisFrame) Place(-75f, 2.6f);
            if (kb.f4Key.wasPressedThisFrame) Place(75f, 2.6f);
            if (kb.digit9Key.wasPressedThisFrame) Place(0f, 2.4f);
            if (kb.digit1Key.wasPressedThisFrame) Side(-75f);
            if (kb.digit2Key.wasPressedThisFrame) Side(75f);
            if (kb.digit3Key.wasPressedThisFrame) Side(45f);
            if (kb.digit4Key.wasPressedThisFrame) Side(-45f);
            if (kb.digit5Key.wasPressedThisFrame) Side(110f);
            if (kb.digit6Key.wasPressedThisFrame) Only(-55f, 2.6f);
            if (kb.digit7Key.wasPressedThisFrame) Only(55f, 2.6f);
            if (kb.digit8Key.wasPressedThisFrame) Only(-80f, 2.6f);
            if (kb.digit0Key.wasPressedThisFrame) Only(80f, 2.6f);
            if (kb.minusKey.wasPressedThisFrame) Only(0f, 2.4f);
            if (_subject != null && _subject.Self != null)
            {
                // Keep the test subject alive so repeated swings can be compared.
                if (_subject.Self.Health < 30f) _subject.Self.ResetHealth();
            }
        }

        void Setup()
        {
            _armed = true;
            EnemyBrain.Paused = true;
            _subject = null;
            Vector3 far = new Vector3(0f, 0f, 60f);
            int i = 0;
            foreach (var e in _fight.Enemies)
            {
                if (e == null) continue;
                if (_subject == null && e.Label == "walker-0") { _subject = e; continue; }
                if (_side == null && e.Label == "walker-1") { _side = e; continue; }
                Move(e, far + new Vector3(i * 3f, 0f, 0f));
                i++;
            }
            Place(0f, 2.4f);
            Debug.Log($"[Arena] setup subject={(_subject != null ? _subject.Label : "none")}");
        }

        void Side(float angleDeg)
        {
            if (_subject == null) Setup();
            if (_side == null) return;
            Place(0f, 2.6f);
            var body = _motor.transform;
            Vector3 fwd = body.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 dir = Quaternion.Euler(0f, angleDeg, 0f) * fwd;
            Vector3 p = body.position + dir * 3.1f;
            p.y = 0f;
            Move(_side, p);
            _side.Self.ResetHealth();
            Debug.Log($"[Arena] side {_side.Label} angle={angleDeg:0} dist=3.1");
        }

        void Only(float angleDeg, float dist)
        {
            if (_subject == null) Setup();
            if (_side == null) return;
            Move(_subject, new Vector3(0f, 0f, 60f));
            var body = _motor.transform;
            Vector3 fwd = body.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 dir = Quaternion.Euler(0f, angleDeg, 0f) * fwd;
            Vector3 p = body.position + dir * dist;
            p.y = 0f;
            Move(_side, p);
            _side.Self.ResetHealth();
            Debug.Log("[Arena] only " + _side.Label + " angle=" + angleDeg.ToString("0") + " dist=" + dist.ToString("0.0"));
        }

        void Place(float angleDeg, float dist)
        {
            if (_subject == null) Setup();
            if (_subject == null) return;
            EnemyBrain.Paused = true;
            var body = _motor.transform;
            Vector3 fwd = body.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 dir = Quaternion.Euler(0f, angleDeg, 0f) * fwd;
            Vector3 p = body.position + dir * dist;
            p.y = 0f;
            Move(_subject, p);
            _subject.Self.ResetHealth();
            var face = body.position - p; face.y = 0f;
            if (face.sqrMagnitude > 0.01f) _subject.transform.rotation = Quaternion.LookRotation(face.normalized, Vector3.up);
            Debug.Log($"[Arena] placed {_subject.Label} angle={angleDeg:0} dist={dist:0.0} playerYaw={Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg:0}");
        }

        static void Move(EnemyBrain e, Vector3 p)
        {
            var cc = e.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            e.transform.position = p;
            if (cc != null) cc.enabled = true;
        }
    }
}
#endif
