using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealtimeCardPrototype
{
    public sealed class IslandCard : MonoBehaviour, IHandCard
    {
        public event Action<IHandCard> LeftHand;
        public event Action<IHandCard> Played;
        public Func<int, bool> TryPayMana { get; set; }
        public int ManaCost { get; private set; }
        public bool IsDragging { get; private set; }
        public Transform Transform => transform;
        internal bool CanPickFromHand => !active && !returning && !IsDragging;
        internal BoxCollider HandCollider => view.Collider;

        private IslandBattle battle;
        private CardView view;
        private CardHitProfile profile;
        private bool playable = true;
        private bool returning;
        private bool active;
        private bool shadows;
        private float hover;
        private float descent;
        private float remaining;
        private float pulse;
        private Plane plane;
        private Vector3 previousPointer;
        private Vector3 start;
        private Quaternion initialRotation;
        private LineRenderer area;
        private IslandMonster preview;
        private int sector;
        private readonly HashSet<IslandMonster> hit = new HashSet<IslandMonster>();
        private readonly List<(float t, IslandMonster target, Vector3 entry)> contacts = new();
        private readonly Dictionary<IslandMonster, int> entries = new();

        internal void Configure(IslandBattle owner, CardView cardView, CardHitProfile hitProfile, float height, bool castShadows)
        {
            battle = owner;
            view = cardView;
            profile = hitProfile;
            shadows = castShadows;
            plane = new Plane(Vector3.up, -height);
            view.Body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            view.Body.isKinematic = true;
            view.Collider.isTrigger = true;
            view.SetShadowCasting(false);
            if (view.Kind == CardKind.Grav || view.Kind == CardKind.Blast)
            {
                area = BattleLines.Create(battle.Root, battle.Material, view.Kind.ToString(), 0.045f, Color.cyan);
                BattleLines.Arc(area, view.Kind == CardKind.Grav ? IslandBalance.PullRadius : IslandBalance.BlastRadius, 0f, 360f);
                area.enabled = false;
            }
        }

        public void ConfigureManaCost(int cost) => ManaCost = cost;

        public void SetPlayable(bool value)
        {
            if (playable == value) return;
            playable = value;
            view.SetAvailable(value);
        }

        public void SetHandSlot(Vector3 position, Quaternion rotation)
        {
            if (returning)
            {
                float blend = 1f - Mathf.Exp(-28f * Time.unscaledDeltaTime);
                transform.SetPositionAndRotation(Vector3.Lerp(transform.position, position, blend),
                    Quaternion.Slerp(transform.rotation, rotation, blend));
                if (Vector3.Distance(transform.position, position) > 0.03f) return;
                returning = false;
            }
            transform.SetPositionAndRotation(position, rotation);
        }

        internal float UpdateHandHover(bool hovered)
        {
            hover = Mathf.MoveTowards(hover, hovered ? 1f : 0f, 9f * Time.unscaledDeltaTime);
            return Mathf.SmoothStep(0f, 1f, hover);
        }

        internal bool TryBeginCameraDrag()
        {
            if (!playable || !CanPickFromHand) return false;
            entries.Clear();
            IsDragging = true;
            start = transform.position;
            initialRotation = transform.rotation;
            descent = 0f;
            previousPointer = Input.mousePosition;
            return true;
        }

        private Vector3 Project(Vector3 pointer)
        {
            Ray ray = battle.Camera.ScreenPointToRay(pointer);
            if (!plane.Raycast(ray, out float distance)) return transform.position;
            return ray.GetPoint(distance);
        }

        private void Update()
        {
            if (Time.timeScale == 0f) return;
            if (active && view.Kind != CardKind.Block)
            {
                remaining -= Time.deltaTime;
                if (remaining <= 0f)
                {
                    if (view.Kind == CardKind.Grav) battle.EndPull(this);
                    Complete();
                    return;
                }
                if (view.Kind == CardKind.Grav && IslandBalance.PullDamage > 0 && (pulse -= Time.deltaTime) <= 0f)
                {
                    pulse = 0.5f;
                    Splash(null, transform.position, IslandBalance.PullRadius, IslandBalance.PullDamage);
                }
            }
            if (!IsDragging) return;
            if (!Application.isFocused || Input.GetKeyDown(KeyCode.Escape) || !Input.GetMouseButton(0) && !Input.GetMouseButtonUp(0))
            {
                EndCameraDrag(false);
                return;
            }
            Vector3 pointer = Input.mousePosition;
            Vector3 point = Project(pointer);
            Vector3 from = Project(previousPointer);
            previousPointer = pointer;
            Quaternion rotation = Quaternion.Euler(0f, battle.Camera.transform.eulerAngles.y, 0f);
            if (descent < 1f)
            {
                descent = Mathf.Min(1f, descent + Time.unscaledDeltaTime * 8f);
                transform.SetPositionAndRotation(Vector3.Lerp(start, point, descent),
                    Quaternion.Slerp(initialRotation, rotation, descent));
                if (descent == 1f) view.SetShadowCasting(shadows);
                return;
            }
            transform.SetPositionAndRotation(point, rotation);
            if (view.Kind == CardKind.Grav)
            {
                area.transform.position = Ground(point);
                area.enabled = ValidDrop(point);
                return;
            }
            Sweep(from, point);
        }

        private Vector3 Ground(Vector3 point) => new Vector3(point.x, battle.Arena.Center.y, point.z);
        private bool ValidDrop(Vector3 point) => Vector3.Distance(Ground(point), battle.Arena.Center) <= battle.Arena.Radius;

        private void Sweep(Vector3 from, Vector3 to)
        {
            // Both points use this frame's camera. Only pointer travel on the plane contributes speed.
            Vector3 motion = to - from;
            float speed = motion.magnitude / Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
            contacts.Clear();
            foreach (IslandMonster enemy in battle.Enemies)
            {
                if (enemy.IsDead || hit.Contains(enemy)) continue;
                Vector3 offset = Ground(from) - enemy.transform.position;
                float radius = enemy.Radius + 0.24f;
                bool inside = (Ground(to) - enemy.transform.position).sqrMagnitude <= radius * radius;
                if (view.Kind == CardKind.Expose && !inside) continue;
                float c = offset.sqrMagnitude - radius * radius;
                float t = 0f;
                if (c > 0f)
                {
                    entries.Remove(enemy);
                    float a = motion.sqrMagnitude;
                    float b = Vector3.Dot(offset, motion);
                    float discriminant = b * b - a * c;
                    if (a < 0.0000001f || discriminant < 0f) continue;
                    t = (-b - Mathf.Sqrt(discriminant)) / a;
                    if (t < 0f || t > 1f) continue;
                }
                else if (view.Kind != CardKind.Expose && view.Kind != CardKind.Block && !entries.ContainsKey(enemy))
                {
                    // Landing inside a shape is not an entry. Leave it before making a physical strike.
                    continue;
                }
                Vector3 entry = from + motion * t;
                if ((Ground(entry) - enemy.transform.position).sqrMagnitude < 0.00001f)
                {
                    if (motion.sqrMagnitude < 0.00001f && enemy != preview) continue;
                    entry -= motion;
                }
                if (c > 0f && view.Kind != CardKind.Block && view.Kind != CardKind.Expose)
                    entries[enemy] = enemy.Sectors.Index(entry);
                contacts.Add((t, enemy, entry));
            }
            contacts.Sort((a, b) => a.t.CompareTo(b.t));
            if (view.Kind == CardKind.Expose)
            {
                IslandMonster next = contacts.Count > 0 ? contacts[0].target : null;
                if (preview == next) return;
                ClearPreview();
                preview = next;
                if (preview != null)
                {
                    sector = preview.Sectors.Index(contacts[0].entry);
                    preview.Sectors.Preview = sector;
                }
                return;
            }
            foreach (var contact in contacts)
            {
                IslandMonster enemy = contact.target;
                if (view.Kind == CardKind.Block)
                {
                    if (!enemy.CanBlock || speed < 0.1f) continue;
                    if (!Activate()) return;
                    enemy.Block(this);
                    CardCombatEffects.BlockImpact(contact.entry, motion, 0.01f, battle.Root);
                    gameObject.SetActive(false);
                    return;
                }
                if (speed < profile.minSpeedForHit)
                {
                    float radius = enemy.Radius + 0.24f;
                    if ((Ground(to) - enemy.transform.position).sqrMagnitude > radius * radius) entries.Remove(enemy);
                    continue;
                }
                if (!active && !Activate()) return;
                hit.Add(enemy);
                enemy.Hit(profile, speed, entries[enemy]);
                if (view.Kind == CardKind.Pierce)
                {
                    CardCombatEffects.PiercePass(contact.entry, motion, battle.Root);
                    continue;
                }
                if (view.Kind == CardKind.Blast)
                {
                    CardCombatEffects.Blast(enemy.transform.position + Vector3.up * 0.16f, IslandBalance.BlastRadius, battle.Root);
                    area.transform.position = enemy.transform.position;
                    area.enabled = true;
                    Splash(enemy, enemy.transform.position, IslandBalance.BlastRadius, IslandBalance.SplashDamage);
                    Destroy(area.gameObject, 0.28f);
                    area = null;
                }
                else CardCombatEffects.Strike(contact.entry, motion, view.Kind == CardKind.Heavy, battle.Root);
                Complete();
                return;
            }
        }

        private void Splash(IslandMonster primary, Vector3 point, float radius, int damage)
        {
            foreach (IslandMonster enemy in battle.Enemies)
                if (enemy != primary && !enemy.IsDead && Vector3.Distance(Ground(point), enemy.transform.position) <= radius)
                    enemy.Hurt(damage, 0f);
        }

        private bool Activate()
        {
            if (!TryPayMana(ManaCost))
            {
                EndCameraDrag(false);
                return false;
            }
            active = true;
            IsDragging = view.Kind == CardKind.Pierce;
            remaining = IsDragging ? IslandBalance.PierceSeconds : IslandBalance.PullSeconds;
            if (IsDragging) CardCombatEffects.ArmPierce(view, remaining);
            LeftHand?.Invoke(this);
            return true;
        }

        internal void EndCameraDrag(bool confirm)
        {
            if (!IsDragging) return;
            if (active)
            {
                Complete();
                return;
            }
            if (confirm && descent >= 1f)
            {
                if (view.Kind == CardKind.Expose && preview != null && !preview.IsDead && Activate())
                {
                    preview.Sectors.Expose(sector);
                    Complete();
                    return;
                }
                if (view.Kind == CardKind.Grav && area.enabled && ValidDrop(transform.position) && Activate())
                {
                    battle.BeginPull(this);
                    return;
                }
            }
            ClearPreview();
            if (area != null) area.enabled = false;
            IsDragging = false;
            returning = true;
            view.SetShadowCasting(false);
        }

        private void ClearPreview()
        {
            if (preview != null) preview.Sectors.Preview = -1;
            preview = null;
        }

        internal void Complete()
        {
            ClearPreview();
            if (area != null) Destroy(area.gameObject);
            IsDragging = false;
            Played?.Invoke(this);
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
    }
}
