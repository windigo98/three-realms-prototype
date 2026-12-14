
using System;
using UnityEngine;

namespace ThreeRealms
{
    /// <summary>Health, Pulse, and Charge. Player death is a simple spawn reset (placeholder for Chief).</summary>
    public class FrameVitals : MonoBehaviour
    {
        public float MaxHealth = 100f;
        public float MaxPulse = 100f;
        public float MaxCharge = 100f;
        public float Health = 100f;
        public float Pulse = 100f;
        public float Charge = 0f;

        public float PulseRegenPerSecond = 6f;
        public float PulseRegenDelay = 1f;
        public float ChargeDrainPerSecond = 4f;
        public float OutOfCombatDelay = 3f;
        /// <summary>No one-shots: a single hit cannot take more than this fraction of max Health.</summary>
        public float MaxHitFraction = 0.2f;

        float _lastPulseSpend;
        float _lastCombat;
        float _iFrameUntil;

        public bool IsDead { get; private set; }
        public event Action Died;
        public event Action Revived;
        /// <summary>Fired when the player actually takes damage (clears the input buffer).</summary>
        public event Action Damaged;

        public void AddPulse(float amount) => Pulse = Mathf.Clamp(Pulse + amount, 0f, MaxPulse);

        public float Health01 => MaxHealth <= 0 ? 0 : Mathf.Clamp01(Health / MaxHealth);
        public float Pulse01 => MaxPulse <= 0 ? 0 : Mathf.Clamp01(Pulse / MaxPulse);
        public float Charge01 => MaxCharge <= 0 ? 0 : Mathf.Clamp01(Charge / MaxCharge);

        public bool TrySpendPulse(float cost)
        {
            if (cost <= 0f) return true;
            if (IsDead || Pulse < cost) return false;
            Pulse -= cost;
            _lastPulseSpend = Time.time;
            return true;
        }

        public void AddCharge(float amount)
        {
            Charge = Mathf.Clamp(Charge + amount, 0f, MaxCharge);
            _lastCombat = Time.time;
        }

        public void NotifyCombat() => _lastCombat = Time.time;

        public void ApplyDamage(float damage, string source)
        {
            if (IsDead || Time.time < _iFrameUntil) return;
            float cap = MaxHealth * MaxHitFraction;
            float dmg = Mathf.Min(Mathf.Max(0f, damage), cap);
            Health = Mathf.Max(0f, Health - dmg);
            NotifyCombat();
            Damaged?.Invoke();
            Debug.Log($"[Step1] player hit dmg={dmg} health={Health} src={source}");
            if (Health <= 0f)
            {
                IsDead = true;
                Debug.Log("[Step1] player death");
                Died?.Invoke();
            }
        }

        /// <summary>Placeholder respawn for Chief: full health at the given pose, brief i-frames, no Scuff/kit rules yet.</summary>
        public void RespawnFull()
        {
            Health = MaxHealth;
            Pulse = MaxPulse;
            IsDead = false;
            _iFrameUntil = Time.time + 1.2f;
            Revived?.Invoke();
            Debug.Log("[Step1] player respawn");
        }

        /// <summary>Retry: full Health and Pulse, no Charge, short i-frames.</summary>
        public void ResetForRetry()
        {
            Charge = 0f;
            RespawnFull();
        }

        /// <summary>Test hook for the fight's fail path.</summary>
        public void DebugKill()
        {
            if (IsDead) return;
            Health = 0f;
            IsDead = true;
            Debug.Log("[Step1] player death (debug)");
            Died?.Invoke();
        }

        void Update()
        {
            if (IsDead) return;
            if (Time.time - _lastPulseSpend >= PulseRegenDelay)
                Pulse = Mathf.Min(MaxPulse, Pulse + PulseRegenPerSecond * Time.deltaTime);

            if (Time.time - _lastCombat >= OutOfCombatDelay && Charge > 0f)
                Charge = Mathf.Max(0f, Charge - ChargeDrainPerSecond * Time.deltaTime);
        }
    }
}
