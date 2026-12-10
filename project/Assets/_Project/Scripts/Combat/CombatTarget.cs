using System;
using System.Collections.Generic;
using UnityEngine;

namespace ThreeRealms
{
    /// <summary>Anything sticky targeting and combos can hit. Higher Priority is preferred (enemies over the dummy).</summary>
    public class CombatTarget : MonoBehaviour
    {
        public static readonly List<CombatTarget> All = new List<CombatTarget>();

        public int Priority = 1;
        public float MaxHealth = 80f;
        public float Health = 80f;
        public string Label = "Target";
        public float BodyRadius = 0.45f;

        public event Action<CombatTarget, float, int> Hit;
        public event Action<CombatTarget> Died;
        public event Action<CombatTarget> Revived;

        public bool IsDead { get; private set; }
        public bool IsTargetable => isActiveAndEnabled && !IsDead;
        public Transform Aim => transform;

        void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
        }

        void OnDisable() => All.Remove(this);

        public void ApplyHit(float damage, Vector3 from, int comboIndex)
        {
            if (IsDead) return;
            Health = Mathf.Max(0f, Health - damage);
            Hit?.Invoke(this, damage, comboIndex);
            if (Health <= 0f)
            {
                IsDead = true;
                Died?.Invoke(this);
            }
        }

        public void Revive(float? health = null)
        {
            IsDead = false;
            Health = health ?? MaxHealth;
            if (!All.Contains(this)) All.Add(this);
            Revived?.Invoke(this);
        }

        public void ResetHealth()
        {
            IsDead = false;
            Health = MaxHealth;
        }
    }
}
