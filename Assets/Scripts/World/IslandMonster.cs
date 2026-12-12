using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealtimeCardPrototype
{
    [DisallowMultipleComponent]
    public sealed class IslandMonster : MonoBehaviour, IEnemyActionOwner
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
        private EnemyActionController actions;
        private EnemyAttackExecutor attacks;
        private EnemyBalanceState balance;
        private const float RecoverySeconds = 3f;

        public event Action<IslandMonster> Died;
        public bool IsDead => dying;
        public int CurrentHealth => health;

        public void Configure(int healthValue, Color healthy, Color nearDeath,
            Camera viewCamera, float handDistance, float sleepSeconds)
        {
            maxHealth = Mathf.Max(1, healthValue);
            health = maxHealth;
            healthyColor = healthy;
            hurtColor = nearDeath;
            bodyRenderer = GetComponentInChildren<Renderer>();
            bodyCollider = GetComponent<Collider>();
            properties = new MaterialPropertyBlock();
            baseScale = transform.localScale;

            EnemyBalanceConfiguration settings = new EnemyBalanceConfiguration();
            balance = new EnemyBalanceState(new EnemyVitalsConfiguration().maxBalance, settings.damageFloor,
                settings.breakTriggerDamage, settings.gainAtStrongHit, settings.gainExponent);
            attacks = new EnemyAttackExecutor(transform, () => dying,
                () => viewCamera.ViewportToWorldPoint(new Vector3(0.5f, 0.08f, handDistance * 0.9f)));
            actions = new EnemyActionController(transform, viewCamera);
            EnemyActionConfiguration configuration = new EnemyActionConfiguration
            {
                initialSleepSeconds = sleepSeconds,
                attackChargeSeconds = 3f,
                cycle = new List<EnemyActionStepConfiguration>
                {
                    new EnemyActionStepConfiguration(EnemyActionKind.Attack, EnemyAttackTargetMode.Player, 1f, 1f),
                    new EnemyActionStepConfiguration(EnemyActionKind.Wait, EnemyAttackTargetMode.Player, 0.75f, 0f)
                }
            };
            actions.Configure(this, configuration);
            ApplyColor();
        }

        public DamageResult ReceiveHit(CardHitProfile profile, Vector3 attackerPosition, Vector3 attackerVelocity, Vector3 contactPoint)
        {
            if (dying) return default;

            float multiplier = profile.GetSpeedMultiplier(attackerVelocity.magnitude);
            int damage = CombatDamage.ToHitPoints(profile.damage * multiplier);
            if (damage <= 0) return default;

            health = Mathf.Max(0, health - damage);
            DamageWindowTracker.Record(damage);
            flashRemaining = hitFlashSeconds;
            ApplyColor();
            DamagePopup.Spawn(damage, contactPoint, new Color(1f, 0.32f, 0.18f));

            if (health == 0)
            {
                dying = true;
                attacks.HideTelegraph();
                actions.Hide();
                if (bodyCollider != null) bodyCollider.enabled = false;
                Died?.Invoke(this);
            }
            else if (!actions.IsInRecovery && balance.AddDamage(damage, true))
            {
                balance.Reset();
                actions.InterruptForRecovery(this, RecoverySeconds);
            }

            actions.SetBalance(balance.CurrentBalance / balance.MaxBalance);
            return new DamageResult(damage, profile.postureDamage * multiplier);
        }

        EnemyAttackPlan IEnemyActionOwner.CreateEnemyAttackPlan(EnemyAttackTargetMode mode, int hitCount, float hitInterval, int damage)
        {
            if (hitCount != 1) throw new NotSupportedException("Island monsters use single shots.");
            return attacks.CreatePlan(mode, true);
        }

        void IEnemyActionOwner.ShowEnemyAttackTelegraph(EnemyAttackPlan plan, int damage)
        {
            attacks.ShowTelegraph(plan, damage);
        }

        void IEnemyActionOwner.HideEnemyAttackTelegraph()
        {
            attacks.HideTelegraph();
        }

        void IEnemyActionOwner.ExecuteEnemyAttack(EnemyAttackPlan plan, int damage)
        {
            attacks.Execute(plan, damage);
        }

        void IEnemyActionOwner.ReceiveHeal(float amount)
        {
            health = Mathf.Min(maxHealth, health + CombatDamage.ToHitPoints(amount));
            ApplyColor();
        }

        private void LateUpdate()
        {
            if (!dying) actions.Tick(this, Time.deltaTime);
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
