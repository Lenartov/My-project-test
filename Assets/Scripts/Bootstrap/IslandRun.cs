using System;
using System.Collections.Generic;
using SurfaceFragments;
using UnityEngine;

namespace RealtimeCardPrototype
{
    internal static class IslandBalance
    {
        internal const int Health = 20;
        internal const int InitialMana = 3;
        internal const int ManaLimit = 4;
        internal const float ManaSeconds = 2.5f;
        internal const int InitialHand = 4;
        internal const int HandLimit = 5;
        internal const float DrawSeconds = 2f;
        internal const int Block = 3;
        internal const float PierceSeconds = 0.85f;
        internal const float ExposureSeconds = 4f;
        internal const float Vulnerable = 2f;
        internal const float BlastRadius = 2.55f;
        internal const int SplashDamage = 5;
        internal const float PullRadius = 3.2f;
        internal const float PullSeconds = 1.6f;
        internal static readonly int PullDamage = 0;
        internal const float BellHold = 1f;
        internal const float Recovery = 1.8f;
    }

    internal sealed class IslandEncounter
    {
        internal Vector3 Center;
        internal float Radius;
        internal IslandSpecies[] Enemies;
        internal readonly List<CardDefinition> Rewards = new List<CardDefinition>();
        internal string Summary;
    }

    internal sealed class IslandRun
    {
        internal readonly PlayerHealthState Health = new PlayerHealthState(IslandBalance.Health);
        internal readonly List<CardDefinition> Deck = new List<CardDefinition>();
        internal readonly Dictionary<string, IslandEncounter> Plan = new Dictionary<string, IslandEncounter>();
        internal readonly HashSet<string> Cleared = new HashSet<string>();
        internal string Boss { get; private set; }
        internal bool Won => Cleared.Contains(Boss);
        internal bool Lost => Health.CurrentHealth <= 0f;

        private static CardDefinition Card(CardKind kind, int cost, string gesture, Color color, CardHitProfile profile = default)
        {
            return new CardDefinition(kind, kind.ToString().ToUpperInvariant(), $"Cost {cost}\n{gesture}", cost, color, profile);
        }

        internal IslandRun(FragmentOrganicGenerator generator, string start, Vector3 forward)
        {
            CardHitProfile basic = CardHitProfile.BasicAttack();
            CardHitProfile heavy = PrototypeDeckBuilder.CreateHeavyProfile();
            heavy.postureDamage = 8f;
            CardDefinition[] pool =
            {
                Card(CardKind.Strike, 1, "Swipe fast", new Color(0.78f, 0.3f, 0.2f), basic),
                Card(CardKind.Heavy, 2, "Smash to break", new Color(0.65f, 0.36f, 0.86f), heavy),
                Card(CardKind.Block, 1, $"Brush ATK (-{IslandBalance.Block})", new Color(0.32f, 0.66f, 0.94f)),
                Card(CardKind.Pierce, 2, "Swipe through", new Color(0.88f, 0.79f, 0.41f), basic),
                Card(CardKind.Blast, 3, "Swipe to burst", new Color(1f, 0.51f, 0.23f), PrototypeDeckBuilder.CreateSplashProfile()),
                Card(CardKind.Expose, 1, "Release on arc", new Color(0.4f, 0.95f, 0.8f)),
                Card(CardKind.Grav, 3, "Drop to pull", new Color(0.51f, 0.45f, 0.85f))
            };
            PlayerCardCatalog catalog = PlayerCardCatalog.Load();
            foreach (CardDefinition card in pool) catalog.GetPrefab(card.Kind);
            for (int i = 0; i < 4; i++) Deck.Add(pool[0]);
            for (int i = 0; i < 2; i++) Deck.Add(pool[1]);
            for (int i = 0; i < 2; i++) Deck.Add(pool[2]);

            FragmentIslandMap map = generator.GeneratedMap;
            Dictionary<string, int> distances = new Dictionary<string, int> { [start] = 0 };
            Queue<string> frontier = new Queue<string>();
            frontier.Enqueue(start);
            while (frontier.Count > 0)
            {
                string current = frontier.Dequeue();
                foreach (string next in map.GetConnectedIslandIds(current))
                    if (distances.TryAdd(next, distances[current] + 1)) frontier.Enqueue(next);
            }
            Cleared.Add(start);
            forward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            float min = float.PositiveInfinity;
            float max = float.NegativeInfinity;
            foreach (FragmentGroundLayout.Region region in generator.GeneratedLayout.regions)
            {
                if (!distances.ContainsKey(region.id)) continue;
                IslandEncounter encounter = FindArena(generator.transform, region);
                float projection = Vector3.Dot(encounter.Center, forward);
                min = Mathf.Min(min, projection);
                max = Mathf.Max(max, projection);
                if (region.id != start) Plan.Add(region.id, encounter);
            }
            int best = -1;
            foreach (var entry in Plan)
            {
                if (entry.Value.Radius < 2.05f) continue;
                int score = distances[entry.Key];
                if (Vector3.Dot(entry.Value.Center, forward) >= Mathf.Lerp(min, max, 0.75f)) score += distances.Count;
                if (score <= best) continue;
                best = score;
                Boss = entry.Key;
            }
            if (Boss == null) throw new InvalidOperationException("No reachable arena fits the final encounter.");

            System.Random random = new System.Random();
            foreach (var entry in Plan)
            {
                string id = entry.Key;
                IslandEncounter encounter = entry.Value;
                int depth = distances[id];
                bool pairFits = encounter.Radius >= 1.65f;
                if (id == Boss)
                    encounter.Enemies = new[] { IslandSpecies.Bell, IslandSpecies.Threader, IslandSpecies.Threader };
                else if (depth == 1)
                    encounter.Enemies = new[] { IslandSpecies.Wanderer };
                else if (depth == 2 || !pairFits)
                    encounter.Enemies = new[] { IslandSpecies.Bell };
                else if (depth == 3 || random.Next(2) == 0)
                    encounter.Enemies = new[] { IslandSpecies.Threader, IslandSpecies.Threader };
                else
                    encounter.Enemies = new[] { IslandSpecies.Bell, IslandSpecies.Wanderer };
                encounter.Summary = string.Join(" + ", encounter.Enemies);
                if (id == Boss) continue;

                // Prefer a distinct visible reward on branches sharing a predecessor.
                HashSet<CardKind> shown = new HashSet<CardKind>();
                foreach (string neighbor in map.GetConnectedIslandIds(id))
                    foreach (string sibling in map.GetConnectedIslandIds(neighbor))
                        if (Plan.TryGetValue(sibling, out IslandEncounter other) && other.Rewards.Count > 0)
                            shown.Add(other.Rewards[0].Kind);
                int first = random.Next(pool.Length);
                for (int i = 0; i < pool.Length && shown.Contains(pool[first].Kind); i++)
                    first = (first + 1) % pool.Length;
                int second = (first + random.Next(1, pool.Length)) % pool.Length;
                if (depth == 1 && first != 3) second = 3;
                encounter.Rewards.Add(pool[first]);
                encounter.Rewards.Add(pool[second]);
            }
        }

        private static IslandEncounter FindArena(Transform ground, FragmentGroundLayout.Region region)
        {
            // An inscribed disc keeps every formation and pull inside the same exact outer and lake edges.
            Vector2 center = region.site;
            float best = 0f;
            Vector2 low = region.site;
            Vector2 high = region.site;
            foreach (FragmentGroundLayout.Edge edge in region.boundary)
            {
                low = Vector2.Min(low, edge.start);
                high = Vector2.Max(high, edge.start);
            }
            void Consider(Vector2 point)
            {
                bool inside = false;
                foreach (var piece in region.pieces)
                    if (FragmentGroundPolygon.Contains(piece, point, 0.00001f)) { inside = true; break; }
                if (!inside) return;
                float radius = 4f;
                foreach (FragmentGroundLayout.Edge edge in region.boundary)
                {
                    Vector2 span = edge.end - edge.start;
                    float t = Mathf.Clamp01(Vector2.Dot(point - edge.start, span) / span.sqrMagnitude);
                    radius = Mathf.Min(radius, Vector2.Distance(point, edge.start + t * span));
                    if (radius <= best) return;
                }
                best = radius;
                center = point;
            }

            Consider(center);
            for (float x = low.x; x <= high.x && best < 3.7f; x += 0.65f)
                for (float z = low.y; z <= high.y && best < 3.7f; z += 0.65f)
                    Consider(new Vector2(x, z));
            if (best < 1f) throw new InvalidOperationException($"No safe combat space on {region.id}.");
            return new IslandEncounter
            {
                Center = ground.TransformPoint(center.x, region.elevation, center.y),
                Radius = best - 0.2f
            };
        }
    }
}
