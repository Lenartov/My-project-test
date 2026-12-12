using System;
using UnityEngine;

namespace RealtimeCardPrototype
{
    [DisallowMultipleComponent]
    public sealed class IslandMonster : MonoBehaviour
    {
        [SerializeField, Min(1)] private int maxHealth = 8;
        [SerializeField, Min(0.01f)] private float hitFlashSeconds = 0.12f;
        [SerializeField, Min(0.01f)] private float deathSeconds = 0.35f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private Renderer bodyRenderer;
        private Collider bodyCollider;
        private MaterialPropertyBlock properties;
        private Color healthyColor;
        private Color hurtColor;
        private int health;
        private float flashRemaining;
        private float deathElapsed;
        private Vector3 baseScale;
        private bool dying;

        public event Action<IslandMonster> Died;
        public bool IsDead => dying;
        public int CurrentHealth => health;

        public void Configure(int healthValue, Color healthy, Color nearDeath)
        {
            maxHealth = Mathf.Max(1, healthValue);
            health = maxHealth;
            healthyColor = healthy;
            hurtColor = nearDeath;
            bodyRenderer = GetComponentInChildren<Renderer>();
            bodyCollider = GetComponent<Collider>();
            properties = new MaterialPropertyBlock();
            baseScale = transform.localScale;
            ApplyColor();
        }

        public DamageResult ReceiveHit(CardHitProfile profile, Vector3 attackerPosition, Vector3 attackerVelocity, Vector3 contactPoint)
        {
            if (dying) return default;

            float multiplier = profile.GetSpeedMultiplier(attackerVelocity.magnitude);
            int damage = CombatDamage.ToHitPoints(profile.damage * multiplier);
            if (damage <= 0) return default;

            health = Mathf.Max(0, health - damage);
            flashRemaining = hitFlashSeconds;
            ApplyColor();
            DamagePopup.Spawn(damage, contactPoint, new Color(1f, 0.32f, 0.18f));

            if (health == 0)
            {
                dying = true;
                if (bodyCollider != null) bodyCollider.enabled = false;
                Died?.Invoke(this);
            }

            return new DamageResult(damage, 0f);
        }

        private void Update()
        {
            float delta = Time.unscaledDeltaTime;
            if (flashRemaining > 0f)
            {
                flashRemaining = Mathf.Max(0f, flashRemaining - delta);
                ApplyColor();
                float pulse = 1f + 0.12f * Mathf.Sin((hitFlashSeconds - flashRemaining) / Mathf.Max(0.01f, hitFlashSeconds) * Mathf.PI);
                transform.localScale = baseScale * pulse;
            }
            else if (!dying)
            {
                transform.localScale = Vector3.Lerp(transform.localScale, baseScale, 1f - Mathf.Exp(-18f * delta));
            }

            if (!dying) return;
            deathElapsed += delta;
            float progress = Mathf.Clamp01(deathElapsed / deathSeconds);
            transform.localScale = baseScale * Mathf.Lerp(1f, 0.02f, progress);
            if (progress >= 1f) Destroy(gameObject);
        }

        private void ApplyColor()
        {
            if (bodyRenderer == null) return;
            float damageFraction = 1f - health / (float)Mathf.Max(1, maxHealth);
            Color color = Color.Lerp(healthyColor, hurtColor, damageFraction);
            if (flashRemaining > 0f) color = Color.Lerp(color, Color.white, Mathf.Clamp01(flashRemaining / hitFlashSeconds));
            bodyRenderer.GetPropertyBlock(properties);
            Material material = bodyRenderer.sharedMaterial;
            properties.SetColor(material != null && material.HasProperty(BaseColorId) ? BaseColorId : ColorId, color);
            bodyRenderer.SetPropertyBlock(properties);
        }
    }
}
