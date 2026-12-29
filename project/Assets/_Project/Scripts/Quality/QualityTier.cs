
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_RENDER_PIPELINES_UNIVERSAL || true
using UnityEngine.Rendering.Universal;
#endif

namespace ThreeRealms
{
    public enum QualityTier { Low = 0, Medium = 1, High = 2 }

    /// <summary>
    /// Low/Medium/High URP quality tiers plus adaptive render-scale / tier stepping.
    /// Targets 30 fps on phones and 60 fps on PC. Steps down when smoothed FPS stays
    /// below 28 fps for ~3 s, and steps back up cautiously after ~10 s well above target.
    /// </summary>
    public class QualityTierController : MonoBehaviour
    {
        public const string PrefAutoQuality = "TR_AutoQuality";

        static readonly float[] ScaleSteps = { 1.0f, 0.85f, 0.70f, 0.60f };

        public QualityTier Current = QualityTier.Medium;
        public static QualityTierController Instance { get; private set; }

        public bool IsMobileTarget { get; private set; }
        public int TargetFps => IsMobileTarget ? 30 : 60;
        public bool AutoQuality { get; private set; } = true;
        public float SmoothedFps { get; private set; } = 60f;
        public float CurrentRenderScale => ScaleSteps[_scaleIndex];

        /// <summary>When >= 0, adaptive quality evaluates this simulated FPS instead of live FPS (debug test hook).</summary>
        public float DebugSimulatedFps = -1f;

        int _scaleIndex = 1; // 0.85x default for Medium
        float _lowTimer;
        float _highTimer;
        float _upCooldown;
        float _bootGrace = 2.0f;

        void Awake()
        {
            Instance = this;
            IsMobileTarget = Application.isMobilePlatform || SystemInfo.deviceType == DeviceType.Handheld;
            AutoQuality = PlayerPrefs.GetInt(PrefAutoQuality, 1) == 1;

            if (Application.platform == RuntimePlatform.WebGLPlayer)
                Current = QualityTier.Medium;
            else
                Current = QualityTier.High;

            _scaleIndex = ScaleIndexForTier(Current);
            SmoothedFps = TargetFps;
            Apply(Current, CurrentRenderScale, TargetFps);
        }

        public void SetAutoQuality(bool enabled)
        {
            AutoQuality = enabled;
            _lowTimer = 0f;
            _highTimer = 0f;
            PlayerPrefs.SetInt(PrefAutoQuality, AutoQuality ? 1 : 0);
            PlayerPrefs.Save();
            Debug.Log($"[Step1] autoQuality={AutoQuality}");
        }

        public void SetTier(QualityTier tier)
        {
            Current = tier;
            _scaleIndex = ScaleIndexForTier(tier);
            _lowTimer = 0f;
            _highTimer = 0f;
            Apply(Current, CurrentRenderScale, TargetFps);
        }

        public void Cycle()
        {
            SetTier((QualityTier)(((int)Current + 1) % 3));
        }

        public void ToggleDebugLowFps()
        {
            if (DebugSimulatedFps < 0f)
            {
                DebugSimulatedFps = 20f;
                _bootGrace = 0f;
                _lowTimer = 0f;
                _highTimer = 0f;
                Debug.Log("[Step1] adaptiveDebug simFps=20");
            }
            else
            {
                DebugSimulatedFps = -1f;
                _lowTimer = 0f;
                _highTimer = 0f;
                Debug.Log("[Step1] adaptiveDebug simFps=off");
            }
        }

        void Update()
        {
            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.004f, 0.5f);
            float instFps = 1f / dt;
            SmoothedFps = Mathf.Lerp(SmoothedFps, instFps, 1f - Mathf.Exp(-3f * dt));

            if (!AutoQuality) return;
            if (_bootGrace > 0f && DebugSimulatedFps < 0f)
            {
                _bootGrace -= dt;
                return;
            }
            if (_upCooldown > 0f) _upCooldown -= dt;

            float evalFps = DebugSimulatedFps >= 0f ? DebugSimulatedFps : SmoothedFps;
            const float lowThreshold = 28f;
            float highThreshold = TargetFps >= 50 ? 55f : 29.2f;

            if (evalFps < lowThreshold)
            {
                _highTimer = 0f;
                _lowTimer += dt;
                if (_lowTimer >= 3.0f)
                {
                    _lowTimer = 0f;
                    StepDown(evalFps);
                }
            }
            else if (evalFps >= highThreshold && _upCooldown <= 0f)
            {
                _lowTimer = 0f;
                _highTimer += dt;
                if (_highTimer >= 10.0f)
                {
                    _highTimer = 0f;
                    StepUp(evalFps);
                }
            }
            else
            {
                // Hysteresis deadband: decay timers slowly so brief spikes don't oscillate.
                _lowTimer = Mathf.Max(0f, _lowTimer - dt * 0.5f);
                _highTimer = Mathf.Max(0f, _highTimer - dt * 0.5f);
            }
        }

        void StepDown(float evalFps)
        {
            bool changed = false;
            if (_scaleIndex < ScaleSteps.Length - 1)
            {
                _scaleIndex++;
                changed = true;
            }
            if (_scaleIndex >= 2 && Current > QualityTier.Low)
            {
                Current = (QualityTier)((int)Current - 1);
                changed = true;
            }
            if (changed)
            {
                _upCooldown = 6.0f;
                Apply(Current, CurrentRenderScale, TargetFps);
                Debug.Log($"[Step1] adaptiveQuality step=down tier={Current} scale={CurrentRenderScale:0.00} fps={evalFps:0.0}");
            }
        }

        void StepUp(float evalFps)
        {
            int maxScaleIdx = Application.platform == RuntimePlatform.WebGLPlayer && IsMobileTarget ? 1 : 0;
            bool changed = false;
            if (_scaleIndex > maxScaleIdx)
            {
                _scaleIndex--;
                changed = true;
            }
            if (_scaleIndex <= 1 && Current < QualityTier.Medium)
            {
                Current = QualityTier.Medium;
                changed = true;
            }
            else if (_scaleIndex == 0 && !IsMobileTarget && Current < QualityTier.High)
            {
                Current = QualityTier.High;
                changed = true;
            }
            if (changed)
            {
                Apply(Current, CurrentRenderScale, TargetFps);
                Debug.Log($"[Step1] adaptiveQuality step=up tier={Current} scale={CurrentRenderScale:0.00} fps={evalFps:0.0}");
            }
        }

        static int ScaleIndexForTier(QualityTier tier) =>
            tier == QualityTier.High ? 0 : (tier == QualityTier.Medium ? 1 : 2);

        public static void Apply(QualityTier tier)
        {
            int target = tier == QualityTier.High ? 60 : 30;
            float scale = ScaleSteps[ScaleIndexForTier(tier)];
            Apply(tier, scale, target);
        }

        public static void Apply(QualityTier tier, float renderScale, int targetFps)
        {
            Application.targetFrameRate = targetFps;
            QualitySettings.vSyncCount = 0;
            QualitySettings.shadows = tier == QualityTier.Low ? UnityEngine.ShadowQuality.Disable
                : (tier == QualityTier.Medium ? UnityEngine.ShadowQuality.HardOnly : UnityEngine.ShadowQuality.All);
            QualitySettings.shadowDistance = tier == QualityTier.Low ? 18f : (tier == QualityTier.Medium ? 35f : 60f);
            QualitySettings.shadowResolution = tier == QualityTier.High ? UnityEngine.ShadowResolution.High : UnityEngine.ShadowResolution.Medium;
            QualitySettings.antiAliasing = tier == QualityTier.High ? 2 : 0;
            QualitySettings.lodBias = tier == QualityTier.Low ? 0.7f : (tier == QualityTier.Medium ? 0.9f : 1.1f);
            QualitySettings.globalTextureMipmapLimit = tier == QualityTier.Low ? 1 : 0;
            QualitySettings.particleRaycastBudget = tier == QualityTier.Low ? 16 : 64;
            QualitySettings.skinWeights = SkinWeights.TwoBones;

            var rp = GraphicsSettings.currentRenderPipeline;
            if (rp is UniversalRenderPipelineAsset urp)
            {
                try
                {
                    urp.renderScale = Mathf.Clamp(renderScale, 0.5f, 1.0f);
                    urp.msaaSampleCount = 1; // MSAA is flaky on iOS Safari WebGL
                    urp.shadowDistance = QualitySettings.shadowDistance;
                    // HDR off on WebGL: several URP debug/copy shaders are missing there.
                    urp.supportsHDR = false;
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("QualityTier: could not tweak URP asset: " + e.Message);
                }
            }
        }
    }
}
