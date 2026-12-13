using System.Collections.Generic;
using UnityEngine;

namespace RealtimeCardPrototype
{
    internal sealed class IslandBattle
    {
        internal readonly Transform Root = new GameObject("Island Battle").transform;
        internal Material Material => CardCombatEffects.Material;
        internal readonly List<IslandMonster> Enemies = new List<IslandMonster>();
        internal readonly Camera Camera;
        internal readonly PlayerHandController Player;
        internal readonly float HandDistance;
        internal readonly IslandEncounter Arena;
        private readonly List<IslandCard> pulls = new List<IslandCard>();
        internal bool Finished { get; private set; }

        internal IslandBattle(IslandEncounter arena, Camera camera, PlayerHandController player, float handDistance)
        {
            Arena = arena;
            Camera = camera;
            Player = player;
            HandDistance = handDistance;
            DamageWindowTracker.Clear();
        }

        internal void Spawn(IslandEnemySettings wanderer, IslandEnemySettings bell, IslandEnemySettings threader)
        {
            Vector3 right = Vector3.ProjectOnPlane(Camera.transform.right, Vector3.up).normalized;
            Vector3 forward = Vector3.Cross(right, Vector3.up);
            bool boss = Arena.Enemies.Length == 3;
            float spacing = Mathf.Min(1.52f, Arena.Radius - 0.8f);
            IslandMonster first = null;
            for (int i = 0; i < Arena.Enemies.Length; i++)
            {
                IslandSpecies kind = Arena.Enemies[i];
                IslandEnemySettings settings = kind == IslandSpecies.Bell ? bell :
                    kind == IslandSpecies.Threader ? threader : wanderer;
                Vector3 offset = Vector3.zero;
                if (boss)
                    offset = i == 0 ? forward * spacing : (right * (i == 1 ? -0.85f : 0.85f) - forward * 0.5f) * spacing;
                else if (Arena.Enemies.Length == 2)
                    offset = right * (i == 0 ? -spacing : spacing);
                IslandMonster enemy = new GameObject(kind.ToString()).AddComponent<IslandMonster>();
                enemy.transform.SetParent(Root, false);
                float delay = 2f + i * 2f;
                if (kind == IslandSpecies.Threader)
                    delay = (boss ? 0.8f : 2f) + (first == null ? 0f : (threader.rest + threader.windup + threader.clipSeconds) / 2f);
                enemy.Configure(this, kind, settings, Arena.Center + offset, delay, boss && i == 0);
                Enemies.Add(enemy);
                if (kind != IslandSpecies.Threader) continue;
                if (first == null) first = enemy;
                else first.Link(enemy);
            }
        }

        internal void Tick(float delta)
        {
            foreach (IslandMonster enemy in Enemies)
            {
                enemy.Tick(delta);
                if (Player.Defeated) break;
            }
        }

        internal void Stop()
        {
            Finished = true;
            CombatTargetRegistry.ClearPlayer(Player);
            Player.enabled = false;
            foreach (IslandCard card in Root.GetComponentsInChildren<IslandCard>(true)) card.enabled = false;
            foreach (LineRenderer line in Root.GetComponentsInChildren<LineRenderer>()) line.enabled = false;
        }

        internal void Dispose()
        {
            Player.ClearHand();
            Root.gameObject.SetActive(false);
            Object.Destroy(Root.gameObject);
            DamageWindowTracker.Clear();
        }

        internal void BeginPull(IslandCard card) => pulls.Add(card);
        internal void EndPull(IslandCard card) => pulls.Remove(card);

        internal bool Move(IslandMonster enemy, Vector3 destination, float delta, bool stunned)
        {
            Vector3 current = enemy.transform.position;
            float speed = stunned ? 0f : 1.15f;
            foreach (IslandCard pull in pulls)
            {
                if ((current - pull.transform.position).sqrMagnitude > IslandBalance.PullRadius * IslandBalance.PullRadius) continue;
                destination = pull.transform.position;
                speed = 4f;
            }
            destination.y = current.y;
            Vector3 next = Vector3.MoveTowards(current, destination, speed * delta);
            foreach (IslandMonster other in Enemies)
            {
                if (other == enemy || other.IsDead) continue;
                Vector3 difference = next - other.transform.position;
                float clearance = enemy.Radius + other.Radius + 0.1f;
                if (difference.sqrMagnitude < clearance * clearance)
                    next = other.transform.position + difference.normalized * clearance;
            }
            next = Arena.Center + Vector3.ClampMagnitude(next - Arena.Center, Arena.Radius - enemy.Radius);
            enemy.transform.position = next;
            return (next - current).sqrMagnitude > 0.000001f;
        }
    }
}
