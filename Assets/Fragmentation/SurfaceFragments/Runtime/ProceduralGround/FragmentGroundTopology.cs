using System.Collections.Generic;
using UnityEngine;

namespace SurfaceFragments
{
    internal static class FragmentGroundTopology
    {
        private sealed class RawEdge
        {
            public int owner;
            public Vector2 start;
            public Vector2 end;
        }

        private struct Overlap
        {
            public int owner;
            public float start;
            public float end;
        }

        private sealed class Component
        {
            public FragmentGroundLayout.Region owner;
            public readonly List<List<FragmentGroundPolygon.Vertex>> pieces = new List<List<FragmentGroundPolygon.Vertex>>();
            public float area;
        }

        public static void BuildBoundaries(List<FragmentGroundLayout.Region> regions, float epsilon)
        {
            List<RawEdge> edges = new List<RawEdge>();
            for (int owner = 0; owner < regions.Count; owner++)
            {
                regions[owner].boundary.Clear();
                foreach (List<FragmentGroundPolygon.Vertex> piece in regions[owner].pieces)
                    for (int index = 0; index < piece.Count; index++)
                    {
                        Vector2 a = piece[index].point;
                        Vector2 b = piece[(index + 1) % piece.Count].point;
                        if (Vector2.Distance(a, b) > epsilon) edges.Add(new RawEdge { owner = owner, start = a, end = b });
                    }
            }
            // Split collinear edges at T-junctions before cancelling internal decomposition edges.
            for (int index = 0; index < edges.Count; index++)
            {
                RawEdge edge = edges[index];
                float length = Vector2.Distance(edge.start, edge.end);
                Vector2 direction = (edge.end - edge.start) / length;
                List<float> cuts = new List<float> { 0f, length };
                List<Overlap> overlaps = new List<Overlap>();
                for (int other = 0; other < edges.Count; other++)
                {
                    if (other == index) continue;
                    RawEdge candidate = edges[other];
                    if (!FragmentGroundPolygon.SharedSegment(edge.start, edge.end, candidate.start, candidate.end,
                        epsilon, out float start, out float end)) continue;
                    overlaps.Add(new Overlap { owner = candidate.owner, start = start, end = end });
                    cuts.Add(start);
                    cuts.Add(end);
                }
                cuts.Sort();
                for (int interval = 0; interval + 1 < cuts.Count; interval++)
                {
                    float start = cuts[interval];
                    float end = cuts[interval + 1];
                    if (end - start <= epsilon) continue;
                    float middle = (start + end) * 0.5f;
                    bool internalEdge = false;
                    int neighbor = -1;
                    foreach (Overlap overlap in overlaps)
                    {
                        if (middle < overlap.start || middle > overlap.end) continue;
                        if (overlap.owner == edge.owner) { internalEdge = true; break; }
                        neighbor = overlap.owner;
                    }
                    if (!internalEdge) regions[edge.owner].boundary.Add(new FragmentGroundLayout.Edge
                    { start = edge.start + direction * start, end = edge.start + direction * end, neighbor = neighbor });
                }
            }
            foreach (FragmentGroundLayout.Region region in regions)
            {
                bool merged = true;
                while (merged)
                {
                    merged = false;
                    for (int first = 0; first < region.boundary.Count && !merged; first++)
                        for (int second = 0; second < region.boundary.Count; second++)
                        {
                            if (first == second) continue;
                            FragmentGroundLayout.Edge a = region.boundary[first];
                            FragmentGroundLayout.Edge b = region.boundary[second];
                            if (a.neighbor != b.neighbor || Vector2.Distance(a.end, b.start) > epsilon) continue;
                            Vector2 direction = (a.end - a.start).normalized;
                            if (Vector2.Dot(direction, b.end - b.start) <= 0f ||
                                Mathf.Abs(Vector2.Dot(new Vector2(-direction.y, direction.x), b.end - a.start)) > epsilon) continue;
                            a.end = b.end;
                            region.boundary.RemoveAt(second);
                            merged = true;
                            break;
                        }
                }
            }
        }

        public static void MergeRemnants(List<FragmentGroundLayout.Region> regions, float minimumArea, float epsilon,
            out int transferred, out int unmerged)
        {
            transferred = unmerged = 0;
            if (minimumArea == 0f) return;
            List<Component> candidates = new List<Component>();
            foreach (FragmentGroundLayout.Region region in regions)
            {
                HashSet<List<FragmentGroundPolygon.Vertex>> visited = new HashSet<List<FragmentGroundPolygon.Vertex>>();
                foreach (List<FragmentGroundPolygon.Vertex> seed in region.pieces)
                {
                    if (!visited.Add(seed)) continue;
                    Component component = new Component { owner = region };
                    component.pieces.Add(seed);
                    for (int index = 0; index < component.pieces.Count; index++)
                    {
                        List<FragmentGroundPolygon.Vertex> current = component.pieces[index];
                        component.area += FragmentGroundPolygon.Area(current);
                        foreach (List<FragmentGroundPolygon.Vertex> other in region.pieces)
                            if (!visited.Contains(other) && SharedLength(current, other, epsilon) > epsilon)
                            { visited.Add(other); component.pieces.Add(other); }
                    }
                    if (component.area < minimumArea) candidates.Add(component);
                }
            }
            candidates.Sort((first, second) =>
            {
                int area = first.area.CompareTo(second.area);
                return area != 0 ? area : string.CompareOrdinal(first.owner.id, second.owner.id);
            });
            foreach (Component component in candidates)
            {
                if (!component.owner.pieces.Contains(component.pieces[0])) continue;
                FragmentGroundLayout.Region destination = null;
                float best = epsilon;
                foreach (FragmentGroundLayout.Region other in regions)
                {
                    if (other == component.owner) continue;
                    float length = 0f;
                    foreach (List<FragmentGroundPolygon.Vertex> first in component.pieces)
                        foreach (List<FragmentGroundPolygon.Vertex> second in other.pieces)
                            length += SharedLength(first, second, epsilon);
                    if (length > best) { best = length; destination = other; }
                }
                if (destination == null) { unmerged++; continue; }
                foreach (List<FragmentGroundPolygon.Vertex> piece in component.pieces)
                {
                    component.owner.pieces.Remove(piece);
                    destination.pieces.Add(piece);
                }
                transferred++;
            }
        }

        private static float SharedLength(List<FragmentGroundPolygon.Vertex> first,
            List<FragmentGroundPolygon.Vertex> second, float epsilon)
        {
            float length = 0f;
            for (int a = 0; a < first.Count; a++)
                for (int b = 0; b < second.Count; b++)
                    if (FragmentGroundPolygon.SharedSegment(first[a].point, first[(a + 1) % first.Count].point,
                        second[b].point, second[(b + 1) % second.Count].point, epsilon, out float start, out float end))
                        length += end - start;
            return length;
        }
    }
}
