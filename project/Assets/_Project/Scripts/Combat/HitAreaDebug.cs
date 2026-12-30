using System.Collections.Generic;
using UnityEngine;

namespace ThreeRealms
{
    /// <summary>
    /// Debug view for hit areas ("Show hit areas" in Settings, F6, PlayerPrefs TR_ShowHitAreas, default OFF).
    /// Draws the player's live blade capsule and the swept blade path during each swing's active window
    /// (green, flashing orange/red on a hit) plus a faint outline of every enemy's hurt capsule.
    /// Rendering: pooled LineRenderers with one unlit transparent material kept in Resources
    /// (HitAreaUnlit) so it survives WebGL stripping. Nothing is drawn or updated while OFF.
    /// Enemy attack telegraphs are not touched.
    /// </summary>
    [DefaultExecutionOrder(300)]
    public class HitAreaDebug : MonoBehaviour
    {
        public const string PrefShowHitAreas = "TR_ShowHitAreas";
        public static HitAreaDebug Instance { get; private set; }
        public static bool Show { get; private set; }

        const int CircleSegs = 16;
        const int MaxTrail = 28;
        const float FlashTime = 0.28f;

        ComboAttack _combo;
        Material _mat;
        readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        readonly List<LineRenderer> _pool = new List<LineRenderer>();
        int _used;
        readonly List<Vector3> _trailBase = new List<Vector3>();
        readonly List<Vector3> _trailTip = new List<Vector3>();
        int _trailSwing = -1;
        float _flashUntil = -10f;
        bool _wasActive;

        static readonly Color Green = new Color(0.25f, 1f, 0.35f, 0.85f);
        static readonly Color HitFlash = new Color(1f, 0.32f, 0.12f, 0.95f);
        static readonly Color Trail = new Color(0.35f, 1f, 0.55f, 0.45f);
        static readonly Color Hurt = new Color(1f, 0.95f, 0.55f, 0.55f);

        public static void SetShow(bool on)
        {
            Show = on;
            PlayerPrefs.SetInt(PrefShowHitAreas, on ? 1 : 0);
            PlayerPrefs.Save();
            Debug.Log($"[Step1] showHitAreas={Show}");
            if (Instance != null && !on) Instance.HideAll();
        }

        public static void Toggle() => SetShow(!Show);

        void Awake()
        {
            Instance = this;
            _combo = GetComponent<ComboAttack>();
            Show = PlayerPrefs.GetInt(PrefShowHitAreas, 0) == 1;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Called by ComboAttack when a swing connects (blade or forgiveness).</summary>
        public void NotifyHit()
        {
            _flashUntil = Time.unscaledTime + FlashTime;
        }

        Material Mat()
        {
            if (_mat != null) return _mat;
            var src = Resources.Load<Material>("HitAreaUnlit");
            if (src == null) src = Resources.Load<Material>("TelegraphUnlit");
            if (src != null) _mat = new Material(src);
            else
            {
                var sh = Shader.Find("Universal Render Pipeline/Unlit");
                if (sh != null) _mat = new Material(sh);
            }
            return _mat;
        }

        LineRenderer Next(Color c, float width, bool loop)
        {
            LineRenderer lr;
            if (_used < _pool.Count) lr = _pool[_used];
            else
            {
                var go = new GameObject("HitAreaLine");
                go.transform.SetParent(transform, false);
                lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                lr.alignment = LineAlignment.View;
                lr.numCapVertices = 0;
                lr.numCornerVertices = 0;
                var m = Mat();
                if (m != null) lr.sharedMaterial = m;
                _pool.Add(lr);
            }
            _used++;
            lr.enabled = true;
            lr.loop = loop;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.startColor = c;
            lr.endColor = c;
            // URP Unlit ignores LineRenderer vertex colors, so tint through a property block.
            lr.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, c);
            _mpb.SetColor(ColorId, c);
            lr.SetPropertyBlock(_mpb);
            return lr;
        }

        void HideAll()
        {
            for (int i = 0; i < _pool.Count; i++)
                if (_pool[i] != null) _pool[i].enabled = false;
            _used = 0;
        }

        void LateUpdate()
        {
            if (!Show || _combo == null) return;
            _used = 0;

            // Faint enemy hurt capsules.
            foreach (var t in CombatTarget.All)
            {
                if (t == null || !t.IsTargetable) continue;
                if (t.GetComponentInParent<GuardianMotor>() != null) continue;
                DrawHurtCapsule(t);
            }

            bool active = _combo.BladeWindowActive;
            if (active && (!_wasActive || _trailSwing != _combo.SwingSerial))
            {
                _trailBase.Clear();
                _trailTip.Clear();
                _trailSwing = _combo.SwingSerial;
            }
            if (active)
            {
                _combo.GetBlade(out var b, out var tip);
                if (_trailTip.Count == 0 || (_trailTip[_trailTip.Count - 1] - tip).sqrMagnitude > 0.0004f)
                {
                    _trailBase.Add(b);
                    _trailTip.Add(tip);
                    if (_trailTip.Count > MaxTrail) { _trailBase.RemoveAt(0); _trailTip.RemoveAt(0); }
                }
            }
            _wasActive = active;

            // Keep the swing drawing up briefly after the window so the flash on a late hit is visible.
            bool showSwing = _combo.IsAttacking && (_trailTip.Count > 0) &&
                             (active || Time.unscaledTime < _flashUntil || _combo.SwingElapsed <= _combo.BladeWindowEnd + 0.45f);
            if (!_combo.IsAttacking && Time.unscaledTime >= _flashUntil) showSwing = false;
            if (showSwing && _trailTip.Count > 0)
            {
                bool flash = Time.unscaledTime < _flashUntil;
                Color c = flash ? HitFlash : Green;
                _combo.GetBlade(out var b, out var tip);
                if (!active && _trailTip.Count > 0) { b = _trailBase[_trailBase.Count - 1]; tip = _trailTip[_trailTip.Count - 1]; }
                DrawBladeCapsule(b, tip, _combo.BladeRadius, c, flash ? 0.06f : 0.04f);
                DrawTrail(flash ? new Color(1f, 0.45f, 0.15f, 0.6f) : Trail);
            }
            else if (!_combo.IsAttacking)
            {
                _trailBase.Clear();
                _trailTip.Clear();
            }

            for (int i = _used; i < _pool.Count; i++)
                if (_pool[i] != null) _pool[i].enabled = false;
        }

        void DrawTrail(Color c)
        {
            int n = _trailTip.Count;
            if (n < 2) return;
            var tipLine = Next(c, 0.035f, false);
            tipLine.positionCount = n;
            var baseLine = Next(c, 0.02f, false);
            baseLine.positionCount = n;
            for (int i = 0; i < n; i++)
            {
                tipLine.SetPosition(i, _trailTip[i]);
                baseLine.SetPosition(i, _trailBase[i]);
            }
            // Ribs from the first blade pose to the latest, so the swept area reads as a surface.
            int ribs = Mathf.Min(6, n);
            for (int k = 0; k < ribs; k++)
            {
                int i = Mathf.RoundToInt(k * (n - 1) / (float)Mathf.Max(1, ribs - 1));
                var rib = Next(c, 0.015f, false);
                rib.positionCount = 2;
                rib.SetPosition(0, _trailBase[i]);
                rib.SetPosition(1, _trailTip[i]);
            }
        }

        static void Basis(Vector3 axis, out Vector3 u, out Vector3 v)
        {
            Vector3 a = axis.sqrMagnitude > 1e-6f ? axis.normalized : Vector3.forward;
            Vector3 helper = Mathf.Abs(a.y) < 0.9f ? Vector3.up : Vector3.right;
            u = Vector3.Cross(a, helper).normalized;
            v = Vector3.Cross(a, u).normalized;
        }

        void Circle(Vector3 center, Vector3 u, Vector3 v, float r, Color c, float w)
        {
            var lr = Next(c, w, true);
            lr.positionCount = CircleSegs;
            for (int i = 0; i < CircleSegs; i++)
            {
                float a = i * Mathf.PI * 2f / CircleSegs;
                lr.SetPosition(i, center + (u * Mathf.Cos(a) + v * Mathf.Sin(a)) * r);
            }
        }

        void Line(Vector3 a, Vector3 b, Color c, float w)
        {
            var lr = Next(c, w, false);
            lr.positionCount = 2;
            lr.SetPosition(0, a);
            lr.SetPosition(1, b);
        }

        /// <summary>Wire capsule around the blade segment (base -> tip), matching the hit capsule.</summary>
        void DrawBladeCapsule(Vector3 b, Vector3 tip, float r, Color c, float w)
        {
            Vector3 axis = tip - b;
            Basis(axis, out var u, out var v);
            Circle(b, u, v, r, c, w);
            Circle(tip, u, v, r, c, w);
            Circle(Vector3.Lerp(b, tip, 0.5f), u, v, r, new Color(c.r, c.g, c.b, c.a * 0.6f), w * 0.7f);
            Line(b + u * r, tip + u * r, c, w);
            Line(b - u * r, tip - u * r, c, w);
            Line(b + v * r, tip + v * r, c, w);
            Line(b - v * r, tip - v * r, c, w);
            Line(b, tip, new Color(1f, 1f, 1f, c.a), w * 0.8f);
            // Rounded tip cap hint.
            Circle(tip + axis.normalized * r * 0.6f, u, v, r * 0.75f, c, w * 0.7f);
        }

        void DrawHurtCapsule(CombatTarget t)
        {
            BladeSweep.HurtCapsule(t, out var p0, out var p1, out var r);
            Vector3 up = Vector3.up;
            Vector3 rt = Vector3.right, fw = Vector3.forward;
            Circle(p0, rt, fw, r, Hurt, 0.03f);
            Circle(p1, rt, fw, r, Hurt, 0.03f);
            Line(p0 + rt * r, p1 + rt * r, Hurt, 0.03f);
            Line(p0 - rt * r, p1 - rt * r, Hurt, 0.03f);
            Line(p0 + fw * r, p1 + fw * r, Hurt, 0.03f);
            Line(p0 - fw * r, p1 - fw * r, Hurt, 0.03f);
            _ = up;
        }
    }
}
