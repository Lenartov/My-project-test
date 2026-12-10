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

        public static void ResolveRemnants(List<FragmentGroundLayout.Region> regions, float minimumArea,
            float minimumWidth, float epsilon, out int transferred, out int removed, out int unmerged)
        {
            transferred = removed = unmerged = 0;
            List<Component> candidates = new List<Component>();
            foreach (FragmentGroundLayout.Region region in regions)
            {
                if (region.template != null) continue;
                foreach (Component component in CollectComponents(region, region.pieces, epsilon))
                    if (component.area < minimumArea) candidates.Add(component);
                if (minimumWidth <= epsilon) continue;
                List<List<FragmentGroundPolygon.Vertex>> narrow = new List<List<FragmentGroundPolygon.Vertex>>();
                foreach (List<FragmentGroundPolygon.Vertex> piece in region.pieces)
                    if (MinimumWidth(piece) < minimumWidth) narrow.Add(piece);
                foreach (Component component in CollectComponents(region, narrow, epsilon))
                {
                    float neck = OwnContact(component, epsilon);
                    // A narrow decomposition triangle with a broad attachment is not a thin branch.
                    if (neck > minimumWidth || BoundaryContact(component, regions, true, epsilon) <= epsilon) continue;
                    bool duplicate = false;
                    foreach (Component existing in candidates)
                        if (existing.owner == region && existing.pieces.Count == component.pieces.Count &&
                            existing.pieces.Contains(component.pieces[0])) { duplicate = true; break; }
                    if (!duplicate) candidates.Add(component);
                }
            }
            candidates.Sort((first, second) =>
            {
                int area = first.area.CompareTo(second.area);
                return area != 0 ? area : string.CompareOrdinal(first.owner.id, second.owner.id);
            });
            foreach (Component component in candidates)
            {
                bool owned = true;
                foreach (List<FragmentGroundPolygon.Vertex> piece in component.pieces)
                    if (!component.owner.pieces.Contains(piece)) { owned = false; break; }
                if (!owned) continue;
                // Earlier transfers may attach this candidate to a broader body. Check its current attachment.
                float attachment = OwnContact(component, epsilon);
                bool smallComponent = component.area < minimumArea && attachment <= epsilon;
                bool narrowBranch = minimumWidth > epsilon && attachment <= minimumWidth &&
                    BoundaryContact(component, regions, true, epsilon) > epsilon;
                if (narrowBranch)
                    foreach (List<FragmentGroundPolygon.Vertex> piece in component.pieces)
                        if (MinimumWidth(piece) >= minimumWidth) { narrowBranch = false; break; }
                if (!smallComponent && !narrowBranch) continue;
                if (BoundaryContact(component, regions, false, epsilon) > epsilon)
                {
                    foreach (List<FragmentGroundPolygon.Vertex> piece in component.pieces) component.owner.pieces.Remove(piece);
                    removed++;
                    BuildBoundaries(regions, epsilon);
                    continue;
                }
                FragmentGroundLayout.Region destination = null;
                float best = attachment + epsilon;
                foreach (FragmentGroundLayout.Region other in regions)
                {
                    if (other == component.owner || other.template != null) continue;
                    float area = 0f;
                    foreach (List<FragmentGroundPolygon.Vertex> piece in other.pieces) area += FragmentGroundPolygon.Area(piece);
                    if (area <= component.area) continue;
                    float contact = 0f;
                    foreach (List<FragmentGroundPolygon.Vertex> first in component.pieces)
                        foreach (List<FragmentGroundPolygon.Vertex> second in other.pieces)
                            contact += SharedLength(first, second, epsilon);
                    if (contact > best) { best = contact; destination = other; }
                }
                if (destination == null) { unmerged++; continue; }
                foreach (List<FragmentGroundPolygon.Vertex> piece in component.pieces)
                {
                    component.owner.pieces.Remove(piece);
                    destination.pieces.Add(piece);
                }
                transferred++;
                BuildBoundaries(regions, epsilon);
            }
        }

        private static float OwnContact(Component component, float epsilon)
        {
            float contact = 0f;
            foreach (List<FragmentGroundPolygon.Vertex> first in component.pieces)
                foreach (List<FragmentGroundPolygon.Vertex> second in component.owner.pieces)
                    if (!component.pieces.Contains(second)) contact += SharedLength(first, second, epsilon);
            return contact;
        }

        private static List<Component> CollectComponents(FragmentGroundLayout.Region owner,
            List<List<FragmentGroundPolygon.Vertex>> pieces, float epsilon)
        {
            List<Component> result = new List<Component>();
            HashSet<List<FragmentGroundPolygon.Vertex>> visited = new HashSet<List<FragmentGroundPolygon.Vertex>>();
            foreach (List<FragmentGroundPolygon.Vertex> seed in pieces)
            {
                if (!visited.Add(seed)) continue;
                Component component = new Component { owner = owner };
                component.pieces.Add(seed);
                for (int index = 0; index < component.pieces.Count; index++)
                {
                    List<FragmentGroundPolygon.Vertex> current = component.pieces[index];
                    component.area += FragmentGroundPolygon.Area(current);
                    foreach (List<FragmentGroundPolygon.Vertex> other in pieces)
                        if (!visited.Contains(other) && SharedLength(current, other, epsilon) > epsilon)
                        { visited.Add(other); component.pieces.Add(other); }
                }
                result.Add(component);
            }
            return result;
        }

        private static float MinimumWidth(List<FragmentGroundPolygon.Vertex> piece)
        {
            float width = float.PositiveInfinity;
            for (int edge = 0; edge < piece.Count; edge++)
            {
                Vector2 normal = FragmentGroundPolygon.Outward(piece[edge].point, piece[(edge + 1) % piece.Count].point);
                float minimum = float.PositiveInfinity;
                float maximum = float.NegativeInfinity;
                foreach (FragmentGroundPolygon.Vertex vertex in piece)
                {
                    float distance = Vector2.Dot(vertex.point, normal);
                    minimum = Mathf.Min(minimum, distance);
                    maximum = Mathf.Max(maximum, distance);
                }
                width = Mathf.Min(width, maximum - minimum);
            }
            return width;
        }

        private static float BoundaryContact(Component component, List<FragmentGroundLayout.Region> regions,
            bool authored, float epsilon)
        {
            float length = 0f;
            foreach (FragmentGroundLayout.Edge edge in component.owner.boundary)
            {
                if (authored)
                {
                    if (edge.neighbor < 0 || regions[edge.neighbor].template == null) continue;
                }
                else if (edge.neighbor >= 0) continue;
                foreach (List<FragmentGroundPolygon.Vertex> piece in component.pieces)
                    for (int index = 0; index < piece.Count; index++)
                        if (FragmentGroundPolygon.SharedSegment(edge.start, edge.end, piece[index].point,
                            piece[(index + 1) % piece.Count].point, epsilon, out float start, out float end)) length += end - start;
            }
            return length;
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
