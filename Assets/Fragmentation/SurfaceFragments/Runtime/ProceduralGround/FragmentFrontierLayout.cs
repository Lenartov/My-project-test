using System;
using System.Collections.Generic;
using UnityEngine;

namespace SurfaceFragments
{
    internal sealed class FragmentFrontierLayout
    {
        private struct GrowthEdge
        {
            public int index;
            public float score;
        }

        private readonly List<FragmentGroundLayout.Region> regions = new List<FragmentGroundLayout.Region>();
        private readonly System.Random random;
        private readonly float span;
        private readonly float variation;
        private readonly float epsilon;
        private readonly float elevation;
        private readonly List<FragmentGroundIslandCatalog.Template> templates;
        private readonly int[] instances;
        private List<Vector2> frontier;

        private FragmentFrontierLayout(int seed, float span, float variation, FragmentGroundIslandCatalog catalog)
        {
            random = new System.Random(seed);
            this.span = span;
            this.variation = variation;
            epsilon = span * 0.00001f;
            elevation = catalog == null ? 0f : catalog.SurfaceElevation;
            templates = catalog == null ? new List<FragmentGroundIslandCatalog.Template>() : catalog.ReadTemplates();
            instances = new int[templates.Count];
        }

        public static FragmentGroundLayout Build(int seed, int count, float span, float variation,
            float customChance, float fragmentSize, float thickness, FragmentGroundIslandCatalog catalog)
        {
            FragmentFrontierLayout growth = new FragmentFrontierLayout(seed, span, variation, catalog);
            int requested = catalog == null ? 0 : growth.random.Next(catalog.MinimumCount, catalog.MaximumCount + 1);
            int placed = 0;
            List<Vector2> start = new List<Vector2>();
            float rotation = growth.Next(0f, Mathf.PI * 2f);
            for (int index = 0; index < 6; index++)
            {
                float angle = rotation + index * Mathf.PI / 3f + growth.Next(-0.12f, 0.12f) * variation;
                start.Add(new Vector2(Mathf.Cos(angle) * span * 0.65f, Mathf.Sin(angle) * span * 0.6f));
            }
            FragmentGroundLayout.Region seedRegion = growth.Procedural(start, 0);
            growth.regions.Add(seedRegion);
            FragmentGroundTopology.BuildBoundaries(growth.regions, growth.epsilon);
            if (!growth.TryTraceFrontier(out growth.frontier)) throw new InvalidOperationException("Initial growth polygon must have one closed perimeter.");

            for (int step = 1; step < count; step++)
            {
                List<GrowthEdge> edges = growth.RankEdges();
                bool custom = placed < requested && (step == 1 || growth.random.NextDouble() < customChance || count - step <= requested - placed);
                bool added = false;
                if (custom)
                {
                    int template = growth.SelectTemplate();
                    if (template >= 0)
                        foreach (GrowthEdge edge in edges)
                            if (growth.TryAuthored(edge.index, template))
                            {
                                growth.instances[template]++;
                                placed++;
                                added = true;
                                break;
                            }
                }
                if (!added)
                    foreach (GrowthEdge edge in edges)
                        if (growth.TryProcedural(edge.index, step)) { added = true; break; }
                if (!added) throw new InvalidOperationException("Frontier growth could not place tile " + step + ". Try another seed or Tile Span.");
            }
            return new FragmentGroundLayout(growth.regions, fragmentSize, thickness, requested);
        }

        private List<GrowthEdge> RankEdges()
        {
            List<GrowthEdge> result = new List<GrowthEdge>();
            for (int index = 0; index < frontier.Count; index++)
            {
                Vector2 middle = (frontier[index] + frontier[(index + 1) % frontier.Count]) * 0.5f;
                result.Add(new GrowthEdge { index = index, score = middle.sqrMagnitude + Next(0f, span * span * 0.6f) });
            }
            result.Sort((a, b) => a.score != b.score ? a.score.CompareTo(b.score) : a.index.CompareTo(b.index));
            return result;
        }

        private bool TryProcedural(int edge, int step)
        {
            Vector2 a = frontier[edge];
            Vector2 b = frontier[(edge + 1) % frontier.Count];
            Vector2 previous = frontier[(edge + frontier.Count - 1) % frontier.Count];
            Vector2 next = frontier[(edge + 2) % frontier.Count];
            if (Cross(a - previous, b - a) > epsilon && TryCap(new List<Vector2> { previous, a, b }, step)) return true;
            if (Cross(b - a, next - b) > epsilon && TryCap(new List<Vector2> { a, b, next }, step)) return true;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                Vector2 start = a;
                Vector2 end = b;
                float length = Vector2.Distance(a, b);
                if (length > span * 1.2f)
                {
                    float fraction = Next(0.65f, 0.95f) * span / length;
                    float offset = Next(0.1f, 0.9f) * (1f - fraction);
                    start = Vector2.Lerp(a, b, offset);
                    end = Vector2.Lerp(a, b, offset + fraction);
                }
                if (TryCap(new List<Vector2> { start, end }, step)) return true;
            }
            return false;
        }

        private bool TryCap(List<Vector2> attachment, int step)
        {
            Vector2 a = attachment[0];
            Vector2 b = attachment[attachment.Count - 1];
            Vector2 tangent = b - a;
            float length = tangent.magnitude;
            if (length < span * 0.3f || length > span * 1.7f) return false;
            tangent /= length;
            Vector2 outward = new Vector2(-tangent.y, tangent.x);
            Vector2 middle = (a + b) * 0.5f;
            float depth = span * (0.85f + Next(-0.3f, 0.3f) * variation);
            float flare = length * (0.14f + Next(-0.08f, 0.08f) * variation);
            float crown = length * (0.3f + Next(-0.08f, 0.08f) * variation);
            List<Vector2> outline = new List<Vector2>(attachment)
            {
                b + tangent * flare + outward * depth * 0.5f,
                middle + tangent * crown + outward * depth,
                middle - tangent * crown + outward * depth,
                a - tangent * flare + outward * depth * 0.5f
            };
            if (!IsSimple(outline)) return false;
            FragmentGroundLayout.Region region = Procedural(outline, step);
            if (FragmentGroundPolygon.Area(region.polygon) < span * span * 0.15f) return false;
            return TryAccept(region);
        }

        private FragmentGroundLayout.Region Procedural(List<Vector2> outline, int step)
        {
            Vector2 center = Vector2.zero;
            foreach (Vector2 point in outline) center += point / outline.Count;
            FragmentGroundLayout.Region region = new FragmentGroundLayout.Region
            { id = "Growth_" + step.ToString("D3"), site = center, elevation = elevation,
                polygon = FragmentGroundPolygon.Clockwise(outline) };
            region.pieces.AddRange(FragmentGroundPolygon.Decompose(outline));
            return region;
        }

        private int SelectTemplate()
        {
            double total = 0d;
            for (int index = 0; index < templates.Count; index++)
                if (instances[index] < templates[index].entry.maximumInstances) total += templates[index].entry.weight;
            if (total == 0d) return -1;
            double choice = random.NextDouble() * total;
            for (int index = 0; index < templates.Count; index++)
            {
                if (instances[index] >= templates[index].entry.maximumInstances || templates[index].entry.weight == 0f) continue;
                choice -= templates[index].entry.weight;
                if (choice <= 0d) return index;
            }
            throw new InvalidOperationException("Weighted frontier template selection did not resolve.");
        }

        private bool TryAuthored(int edge, int templateIndex)
        {
            FragmentGroundIslandCatalog.Template template = templates[templateIndex];
            Vector3 scale = template.entry.prefab.transform.localScale;
            List<Vector2> scaled = new List<Vector2>();
            foreach (Vector2 point in template.outline) scaled.Add(Vector2.Scale(point, new Vector2(scale.x, scale.z)));
            List<FragmentGroundPolygon.Vertex> local = FragmentGroundPolygon.Clockwise(scaled);
            Vector2 a = frontier[edge];
            Vector2 b = frontier[(edge + 1) % frontier.Count];
            Vector2 tangent = (b - a).normalized;
            Vector2 outward = new Vector2(-tangent.y, tangent.x);
            Vector2 middle = (a + b) * 0.5f;
            int firstEdge = random.Next(local.Count);
            for (int offset = 0; offset < local.Count; offset++)
            {
                int index = (firstEdge + offset) % local.Count;
                Vector2 u = local[index].point;
                Vector2 v = local[(index + 1) % local.Count].point;
                Vector2 direction = v - u;
                if (Mathf.Min(direction.magnitude, Vector2.Distance(a, b)) < span * 0.2f) continue;
                float yaw = (Mathf.Atan2(direction.y, direction.x) - Mathf.Atan2(-tangent.y, -tangent.x)) * Mathf.Rad2Deg;
                Vector2 position = middle + tangent * direction.magnitude * 0.5f - FragmentIslandFootprint.Rotate(u, yaw);
                List<Vector2> outline = new List<Vector2>();
                bool supported = true;
                foreach (FragmentGroundPolygon.Vertex vertex in local)
                {
                    Vector2 point = position + FragmentIslandFootprint.Rotate(vertex.point, yaw);
                    float distance = Vector2.Dot(point - a, outward);
                    if (distance < -epsilon) { supported = false; break; }
                    if (Mathf.Abs(distance) <= epsilon) point -= outward * distance;
                    outline.Add(point);
                }
                if (!supported) continue;
                FragmentGroundLayout.Region region = new FragmentGroundLayout.Region
                {
                    id = "Authored_" + template.entry.id + "_" + instances[templateIndex],
                    site = position, elevation = elevation, template = template, yaw = yaw, scale = scale,
                    rootHeight = elevation - template.entry.surfaceHeight * scale.y
                };
                region.prefabBottom = region.rootHeight + template.bottom * scale.y;
                region.polygon = FragmentGroundPolygon.Clockwise(outline);
                region.pieces.AddRange(FragmentGroundPolygon.Decompose(outline));
                if (TryAccept(region)) return true;
            }
            return false;
        }

        private bool TryAccept(FragmentGroundLayout.Region candidate)
        {
            foreach (FragmentGroundLayout.Region existing in regions)
                foreach (List<FragmentGroundPolygon.Vertex> a in existing.pieces)
                    foreach (List<FragmentGroundPolygon.Vertex> b in candidate.pieces)
                        if (FragmentGroundPolygon.Area(FragmentGroundPolygon.Intersection(a, b)) > epsilon * span) return false;
            regions.Add(candidate);
            FragmentGroundTopology.BuildBoundaries(regions, epsilon);
            bool valid = TryTraceFrontier(out List<Vector2> perimeter);
            if (valid)
                for (int index = 0; index < perimeter.Count; index++)
                {
                    Vector2 a = (perimeter[index] - perimeter[(index + perimeter.Count - 1) % perimeter.Count]).normalized;
                    Vector2 b = (perimeter[(index + 1) % perimeter.Count] - perimeter[index]).normalized;
                    float angle = 180f + Mathf.Atan2(Cross(a, b), Vector2.Dot(a, b)) * Mathf.Rad2Deg;
                    if (angle < 45f) { valid = false; break; }
                }
            if (!valid) { regions.RemoveAt(regions.Count - 1); return false; }
            frontier = perimeter;
            return true;
        }

        private bool TryTraceFrontier(out List<Vector2> perimeter)
        {
            List<Vector2> vertices = new List<Vector2>();
            List<Vector2Int> edges = new List<Vector2Int>();
            foreach (FragmentGroundLayout.Region region in regions)
                foreach (FragmentGroundLayout.Edge edge in region.boundary)
                    if (edge.neighbor < 0)
                    {
                        int a = Weld(vertices, edge.start);
                        int b = Weld(vertices, edge.end);
                        if (a != b) edges.Add(new Vector2Int(a, b));
                    }
            perimeter = new List<Vector2>();
            if (edges.Count < 3) return false;
            int[] outgoing = new int[vertices.Count];
            int[] incoming = new int[vertices.Count];
            for (int index = 0; index < outgoing.Length; index++) outgoing[index] = -1;
            for (int index = 0; index < edges.Count; index++)
            {
                if (outgoing[edges[index].x] >= 0 || ++incoming[edges[index].y] > 1) return false;
                outgoing[edges[index].x] = index;
            }
            int current = 0;
            int visited = 0;
            do
            {
                Vector2Int edge = edges[current];
                perimeter.Add(vertices[edge.x]);
                if (outgoing[edge.y] < 0) return false;
                current = outgoing[edge.y];
                visited++;
            }
            while (current != 0 && visited <= edges.Count);
            if (visited != edges.Count) return false;
            bool changed = true;
            while (changed && perimeter.Count > 3)
            {
                changed = false;
                for (int index = 0; index < perimeter.Count; index++)
                {
                    Vector2 a = perimeter[(index + perimeter.Count - 1) % perimeter.Count];
                    Vector2 b = perimeter[index];
                    Vector2 c = perimeter[(index + 1) % perimeter.Count];
                    if (Vector2.Dot(b - a, c - b) <= 0f || Mathf.Abs(Cross(b - a, c - b)) > epsilon * (c - a).magnitude) continue;
                    perimeter.RemoveAt(index);
                    changed = true;
                    break;
                }
            }
            return true;
        }

        private int Weld(List<Vector2> points, Vector2 point)
        {
            for (int index = 0; index < points.Count; index++)
                if ((points[index] - point).sqrMagnitude <= epsilon * epsilon * 16f) return index;
            points.Add(point);
            return points.Count - 1;
        }

        private bool IsSimple(List<Vector2> points)
        {
            for (int first = 0; first < points.Count; first++)
            {
                Vector2 a = points[first];
                Vector2 b = points[(first + 1) % points.Count];
                if ((a - b).sqrMagnitude <= epsilon * epsilon) return false;
                for (int second = first + 2; second < points.Count; second++)
                {
                    if (first == 0 && second == points.Count - 1) continue;
                    Vector2 c = points[second];
                    Vector2 d = points[(second + 1) % points.Count];
                    float denominator = Cross(b - a, d - c);
                    if (Mathf.Abs(denominator) <= epsilon) continue;
                    float t = Cross(c - a, d - c) / denominator;
                    float u = Cross(c - a, b - a) / denominator;
                    if (t >= 0f && t <= 1f && u >= 0f && u <= 1f) return false;
                }
            }
            return true;
        }

        private float Next(float minimum, float maximum) => Mathf.Lerp(minimum, maximum, (float)random.NextDouble());
        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    }
}
