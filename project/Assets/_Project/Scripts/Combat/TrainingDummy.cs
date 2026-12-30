using UnityEngine;

namespace ThreeRealms
{
    /// <summary>Self-healing training dummy. Lower targeting priority than walkers.</summary>
    public class TrainingDummy : MonoBehaviour
    {
        public float MaxHealth = 80f;
        public float Health = 80f;
        public float RefillDelay = 2.2f;
        public float RefillPerSecond = 80f;
        public Renderer BodyRenderer;
        public Color FlashColor = new Color(1f, 0.85f, 0.35f, 1f);
        public CombatTarget Target { get; private set; }

        float _lastHit;
        Color _baseColor = new Color(0.55f, 0.55f, 0.58f, 1f);
        Material _mat;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");

        void Awake()
        {
            Target = GetComponent<CombatTarget>() ?? gameObject.AddComponent<CombatTarget>();
            Target.Priority = 1;
            Target.MaxHealth = MaxHealth;
            Target.Health = Health;
            Target.Label = "dummy";
            Target.BodyRadius = 0.6f;
            Target.HurtHeight = 2.6f;
            Target.Hit += OnHit;
        }

        void OnDestroy()
        {
            if (Target != null) Target.Hit -= OnHit;
        }

        void OnEnable()
        {
            if (BodyRenderer == null) BodyRenderer = GetComponentInChildren<Renderer>();
            if (BodyRenderer != null)
            {
                _mat = BodyRenderer.material;
                if (_mat.HasProperty(BaseColorId)) _baseColor = _mat.GetColor(BaseColorId);
                else if (_mat.HasProperty(ColorId)) _baseColor = _mat.GetColor(ColorId);
            }
        }

        public void ApplyHit(float damage, Vector3 from, int comboIndex)
        {
            if (Target != null) Target.ApplyHit(damage, from, comboIndex);
        }

        void OnHit(CombatTarget t, float damage, int comboIndex)
        {
            Health = t.Health;
            _lastHit = Time.time;
            Flash();
            DamagePopup.Spawn(transform.position + Vector3.up * 2.2f, damage, comboIndex);
            // Dummy never stays dead; refill after a pause.
            if (t.IsDead) t.Revive(0.01f);
        }

        void Update()
        {
            if (Target == null) return;
            if (Time.time - _lastHit > 0.12f) SetColor(_baseColor);
            if (Target.Health < Target.MaxHealth && Time.time - _lastHit >= RefillDelay)
            {
                Target.Health = Mathf.Min(Target.MaxHealth, Target.Health + RefillPerSecond * Time.deltaTime);
                Health = Target.Health;
            }
        }

        void Flash() => SetColor(FlashColor);

        void SetColor(Color c)
        {
            if (_mat == null) return;
            if (_mat.HasProperty(BaseColorId)) _mat.SetColor(BaseColorId, c);
            if (_mat.HasProperty(ColorId)) _mat.SetColor(ColorId, c);
        }
    }
}
