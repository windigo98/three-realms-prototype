
using UnityEngine;

namespace ThreeRealms
{
    /// <summary>Third-person camera that follows the Frame and frames the sticky target.</summary>
    public class FollowCamera : MonoBehaviour
    {
        public const string PrefSensitivity = "TR_CamSens";
        public const string PrefInvertY = "TR_CamInvertY";
        public const float MinSensitivity = 0.25f;
        public const float MaxSensitivity = 2.50f;

        public Transform Subject;
        public StickyTargeting Targeting;
        public FrameInput Input;
        public float Distance = 8f;
        public float Height = 2.4f;
        public float MinPitch = -25f;
        public float MaxPitch = 55f;
        public float Yaw;
        public float Pitch = 12f;
        public float FollowLag = 20f;
        public float TargetBias = 0.28f;

        public float SensitivityMultiplier = 1.0f;
        public bool InvertVertical;

        Vector3 _pos;
        Vector3 _nudge;
        /// <summary>Accessibility: turn camera shake off (also a debug-menu toggle).</summary>
        public bool ReduceMotion;
        float _shakeMag;
        float _shakeLeft;
        float _shakeDur = 0.1f;

        public Transform Pivot { get; private set; }

        void Awake()
        {
            var pivotGo = new GameObject("CameraPivot");
            Pivot = pivotGo.transform;
            Pivot.SetParent(null, true);

            SensitivityMultiplier = Mathf.Clamp(PlayerPrefs.GetFloat(PrefSensitivity, 1.0f), MinSensitivity, MaxSensitivity);
            InvertVertical = PlayerPrefs.GetInt(PrefInvertY, 0) == 1;
        }

        public void SetSensitivity(float mult)
        {
            SensitivityMultiplier = Mathf.Clamp(mult, MinSensitivity, MaxSensitivity);
            PlayerPrefs.SetFloat(PrefSensitivity, SensitivityMultiplier);
            PlayerPrefs.Save();
        }

        public void SetInvertVertical(bool invert)
        {
            InvertVertical = invert;
            PlayerPrefs.SetInt(PrefInvertY, InvertVertical ? 1 : 0);
            PlayerPrefs.Save();
        }

        void LateUpdate()
        {
            if (Subject == null) return;
            if (Input != null)
            {
                float sens = Mathf.Clamp(SensitivityMultiplier, MinSensitivity, MaxSensitivity);
                float ySign = InvertVertical ? 1f : -1f;
                Yaw += Input.Look.x * 0.12f * sens;
                Pitch = Mathf.Clamp(Pitch + ySign * Input.Look.y * 0.12f * sens, MinPitch, MaxPitch);
            }

            Vector3 focus = Subject.position + Vector3.up * 1.4f;
            if (Targeting != null && Targeting.Target != null)
            {
                var t = Targeting.Target.position + Vector3.up * 1.2f;
                focus = Vector3.Lerp(focus, (focus + t) * 0.5f, TargetBias);
            }

            Quaternion rot = Quaternion.Euler(Pitch, Yaw, 0f);
            Vector3 desired = focus + rot * new Vector3(0f, Height * 0.15f, -Distance) + _nudge;
            if (Physics.SphereCast(focus, 0.25f, (desired - focus).normalized, out var hit, Distance, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.distance > 0.6f)
                    desired = focus + (desired - focus).normalized * (hit.distance - 0.3f);
            }

            _nudge = Vector3.Lerp(_nudge, Vector3.zero, 1f - Mathf.Exp(-14f * Time.deltaTime));
            _pos = Vector3.Lerp(_pos, desired, 1f - Mathf.Exp(-FollowLag * Time.deltaTime));
            transform.position = _pos;
            transform.LookAt(focus, Vector3.up);
            if (_shakeLeft > 0f)
            {
                float k = Mathf.Clamp01(_shakeLeft / _shakeDur);
                transform.position += Random.insideUnitSphere * (_shakeMag * k);
                _shakeLeft -= Time.unscaledDeltaTime;
            }
            if (Pivot != null)
            {
                Pivot.position = Subject.position;
                Pivot.rotation = Quaternion.Euler(0f, Yaw, 0f);
            }
        }

        /// <summary>Short camera shake on contact. Stronger hits pass a larger magnitude.</summary>
        public void Shake(float magnitude, float duration)
        {
            if (ReduceMotion) return;
            if (magnitude >= _shakeMag * Mathf.Clamp01(_shakeLeft / _shakeDur) || _shakeLeft <= 0f)
            {
                _shakeMag = magnitude;
                _shakeDur = Mathf.Max(0.02f, duration);
                _shakeLeft = _shakeDur;
            }
        }

        /// <summary>Warp the follow point to the subject so a respawn does not lerp from the void.</summary>
        public void Nudge(Vector3 worldDelta)
        {
            _nudge += worldDelta;
        }

        public void SnapToSubject()
        {
            if (Subject == null) return;
            _nudge = Vector3.zero;
            Vector3 focus = Subject.position + Vector3.up * 1.4f;
            Quaternion rot = Quaternion.Euler(Pitch, Yaw, 0f);
            _pos = focus + rot * new Vector3(0f, Height * 0.15f, -Distance);
            transform.position = _pos;
            transform.LookAt(focus, Vector3.up);
            if (Pivot != null)
            {
                Pivot.position = Subject.position;
                Pivot.rotation = Quaternion.Euler(0f, Yaw, 0f);
            }
        }
    }
}
