using System;
using UnityEngine;

namespace RealtimeCardPrototype
{
    internal enum IslandSpecies { Wanderer, Bell, Threader }

    [Serializable]
    internal sealed class IslandEnemySettings
    {
        public GameObject model;
        public AnimationClip idle, move, attack, hit;
        [Min(1)] public int health, damage;
        [Min(0.1f)] public float rest, windup, clipSeconds;
    }

    public sealed class IslandMonster : MonoBehaviour
    {
        private IslandEnemySettings settings;
        private GameObject visual;
        private Transform socket;
        private Transform gland;
        private Camera cameraView;
        private EnemyHealthState health;
        private EnemyBalanceState balance;
        private LineRenderer warning;
        private LineRenderer thread;
        private TextMesh status;
        private Vector3 home;
        private Vector3 visualScale;
        private float clock;
        private float ImpactTime => settings.windup + settings.clipSeconds * (Bell ? 1.07f : 0.93f) / 1.5f +
            (Bell ? IslandBalance.BellHold : 0f);
        private (float hp, int tenths, bool blocked, bool recovering) displayed;
        private float recovery;
        private float hitTime;
        private float deathTime;
        private int damage;
        private bool blocked;
        private bool struck;
        private IslandCard block;
        private IslandSpecies species;
        private IslandMonster partner;
        private bool Bell => species == IslandSpecies.Bell;
        private bool Charging => clock >= 0f && !struck && !IsDead;
        private int Incoming => blocked ? Mathf.Max(0, damage - IslandBalance.Block) : damage;
        internal bool CanBlock => Charging && !blocked;
        internal bool IsDead => health.IsDepleted;
        internal IslandSectors Sectors { get; private set; }
        internal float Radius { get; private set; }
        internal IslandBattle Battle { get; private set; }

        internal void Configure(IslandBattle battle, IslandSpecies kind, IslandEnemySettings data,
            Vector3 position, float delay, bool elite)
        {
            Battle = battle;
            species = kind;
            settings = data;
            cameraView = battle.Camera;
            Vector3 facing = Vector3.ProjectOnPlane(-cameraView.transform.forward, Vector3.up).normalized;
            home = position;
            transform.SetPositionAndRotation(home, Quaternion.LookRotation(facing));
            Radius = Bell ? 0.72f : 0.54f;
            health = new EnemyHealthState(elite ? data.health * 1.5f : data.health);
            damage = data.damage + (elite ? 1 : 0);
            balance = new EnemyBalanceState(Bell ? 18f : 11f, 0f, 3f, 3f, 1f);
            clock = -delay;

            visual = Instantiate(data.model, transform, false);
            visualScale = visual.transform.localScale;
            Animator animator = visual.GetComponent<Animator>();
            if (animator != null) animator.enabled = false;
            foreach (Transform child in visual.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == "Socket_Attack") socket = child;
                if (child.name == "Socket_Thread") gland = child;
            }
            if (socket == null || kind == IslandSpecies.Threader && gland == null)
                throw new InvalidOperationException($"Missing combat socket on {kind}.");

            Sectors = Bell
                ? new IslandSectors(transform, battle.Material, Radius + 0.08f, -90f, (180f, 0.5f), (180f, 1.5f))
                : new IslandSectors(transform, battle.Material, Radius + 0.08f, 0f, (360f, 1f));
            warning = BattleLines.Create(transform, battle.Material, "Attack", 0.025f, Color.red);
            warning.enabled = false;
            status = new GameObject("Health and intent").AddComponent<TextMesh>();
            status.transform.SetParent(transform, false);
            status.transform.localPosition = Vector3.up * (kind == IslandSpecies.Wanderer ? 0.93f : 1.36f);
            status.fontSize = 64;
            status.characterSize = 0.048f;
            status.anchor = TextAnchor.MiddleCenter;
            status.alignment = TextAlignment.Center;
        }

        internal void Link(IslandMonster other)
        {
            partner = other;
            other.partner = this;
            thread = BattleLines.Create(transform, Battle.Material, "Silk", 0.027f, Color.white);
        }

        internal void Block(IslandCard card)
        {
            blocked = true;
            block = card;
        }

        private void ClearAttack()
        {
            warning.enabled = false;
            Sectors.Open = false;
            struck = blocked = false;
            if (block != null) block.Complete();
            block = null;
        }

        internal void Hit(CardHitProfile profile, float speed, int sector)
        {
            float force = profile.GetSpeedMultiplier(speed);
            Sectors.Flash(sector);
            Hurt(CombatDamage.ToHitPoints(profile.damage * force * Sectors.Multiplier(sector)),
                profile.postureDamage * force);
        }

        internal void Hurt(int amount, float posture)
        {
            health.ApplyDamage(amount);
            DamageWindowTracker.Record(amount);
            DamagePopup.Spawn(amount, status.transform.position, new Color(1f, 0.54f, 0.19f), Battle.Root);
            hitTime = 0.25f;
            if (IsDead)
            {
                ClearAttack();
                if (partner != null)
                {
                    if (thread != null) thread.enabled = false;
                    else partner.thread.enabled = false;
                    partner.partner = null;
                    partner = null;
                }
                status.gameObject.SetActive(false);
                foreach (LineRenderer line in GetComponentsInChildren<LineRenderer>()) line.enabled = false;
                return;
            }
            if (recovery <= 0f && balance.AddDamage(posture, true))
            {
                ClearAttack();
                balance.Reset();
                recovery = IslandBalance.Recovery;
                // A staggered partner skips its turn without drifting into the other's firing window.
                if (partner != null && clock > -recovery)
                    clock -= settings.rest + settings.windup + settings.clipSeconds;
                else clock = Mathf.Min(clock, -recovery);
            }
        }

        internal void Fade(float delta)
        {
            deathTime += delta;
            visual.transform.localScale = visualScale * Mathf.Clamp01(1f - deathTime / 0.35f);
            if (deathTime >= 0.35f) gameObject.SetActive(false);
        }

        internal void Tick(float delta)
        {
            if (IsDead)
            {
                if (gameObject.activeSelf) Fade(delta);
                return;
            }

            recovery = Mathf.Max(0f, recovery - delta);
            hitTime = Mathf.Max(0f, hitTime - delta);
            clock += delta;
            if (Bell && clock < 0f && recovery == 0f)
            {
                Vector3 direction = Vector3.ProjectOnPlane(cameraView.transform.position - transform.position, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), 30f * delta);
            }

            Vector3 destination = home;
            if (partner != null)
                destination = Vector3.Lerp(home, partner.home, 0.19f * (1f - Mathf.Cos(Time.time * 1.35f)));
            bool moving = Battle.Move(this, destination, delta, recovery > 0f);
            AnimationClip clip = moving ? settings.move : settings.idle;
            float sample = Time.time % clip.length;
            if (clock >= 0f)
            {
                // Warp the authored attack timeline, holding the open pose before resuming the same clip.
                float elapsed = clock - settings.windup;
                float holdStart = settings.clipSeconds * (0.8f / 1.5f);
                float held = Bell ? Mathf.Clamp(elapsed - holdStart, 0f, IslandBalance.BellHold) : 0f;
                float progress = (elapsed - held) / settings.clipSeconds;
                if (elapsed >= 0f)
                {
                    clip = settings.attack;
                    sample = Mathf.Clamp01(progress) * clip.length;
                }
                Sectors.Open = Bell && elapsed >= holdStart && clock < ImpactTime;
                if (!struck && clock >= ImpactTime)
                {
                    struck = true;
                    Battle.Player.ReceiveEnemyAttack(Incoming);
                    if (block != null) block.Complete();
                    block = null;
                }
                if (progress >= 1f)
                {
                    ClearAttack();
                    clock -= settings.windup + settings.clipSeconds + (Bell ? IslandBalance.BellHold : 0f) + settings.rest;
                }
            }
            else if (hitTime > 0f)
            {
                clip = settings.hit;
                sample = clip.length * (1f - hitTime / 0.25f);
            }

            clip.SampleAnimation(visual, sample);
            visual.transform.localScale = visualScale * (1f + 0.06f * Mathf.Sin(hitTime * Mathf.PI / 0.25f));
            status.transform.rotation = cameraView.transform.rotation;
            int tenths = Charging ? Mathf.CeilToInt((ImpactTime - clock) * 10f) : -1;
            var current = (health.CurrentHealth, tenths, blocked, recovery > 0f);
            if (current != displayed)
            {
                displayed = current;
                string intent = recovery > 0f ? "BREAK" : string.Empty;
                if (Charging) intent = $"{(blocked ? "BLOCK" : "ATK")} {Incoming}  {tenths * 0.1f:0.0}s";
                status.text = $"{health.CurrentHealth:0} HP\n{intent}";
                status.color = recovery > 0f || blocked ? Color.cyan : Charging ? new Color(1f, 0.4f, 0.22f) : Color.white;
            }
            warning.enabled = Charging || struck;
            if (warning.enabled)
            {
                warning.widthMultiplier = struck ? 0.065f : 0.018f + clock * 0.006f;
                warning.startColor = warning.endColor = blocked ? Color.cyan : new Color(1f, 0.25f, 0.08f);
                warning.SetPosition(0, socket.position);
                warning.SetPosition(1, cameraView.ViewportToWorldPoint(new Vector3(0.5f, 0.08f, Battle.HandDistance)));
            }
        }

        private void LateUpdate()
        {
            if (IsDead) return;
            Sectors.Refresh();
            if (thread != null && partner != null)
            {
                thread.SetPosition(0, gland.position);
                thread.SetPosition(1, partner.gland.position);
            }
        }
    }
}
