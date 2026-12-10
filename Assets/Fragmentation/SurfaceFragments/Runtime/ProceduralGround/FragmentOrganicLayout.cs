using System;
using System.Collections.Generic;
using UnityEngine;

namespace SurfaceFragments
{
    internal static class FragmentOrganicLayout
    {
        public static FragmentGroundLayout Build(FragmentOrganicPlan plan, float fragmentSize, float thickness, float elevation)
        {
            List<FragmentGroundLayout.Region> regions = new List<FragmentGroundLayout.Region>();
            foreach (FragmentOrganicPlan.Region source in plan.regions)
            {
                Vector3 scale = source.prefab == null ? Vector3.one : source.prefab.transform.localScale;
                float rootHeight = source.template == null ? elevation : elevation - source.template.entry.surfaceHeight * scale.y;
                regions.Add(new FragmentGroundLayout.Region
                {
                    id = source.id, site = source.prefab == null ? source.center : source.position,
                    elevation = elevation, template = source.template, yaw = source.yaw, scale = scale, consolidateFragments = true,
                    rootHeight = rootHeight, prefabBottom = source.template == null ? elevation - thickness : rootHeight + source.template.bottom * scale.y
                });
            }
            foreach (FragmentOrganicPlan.Border border in plan.borders)
            {
                Vector2 a = plan.vertices[border.start], b = plan.vertices[border.end];
                // Planning faces are counterclockwise; the existing terrain pipeline uses clockwise borders.
                regions[border.first].boundary.Add(new FragmentGroundLayout.Edge { start = b, end = a, neighbor = border.second });
                if (border.second >= 0)
                    regions[border.second].boundary.Add(new FragmentGroundLayout.Edge { start = a, end = b, neighbor = border.first });
            }
            float epsilon = Mathf.Max(plan.bounds.width, plan.bounds.height) * 0.000001f;
            for (int index = 0; index < regions.Count; index++)
            {
                FragmentGroundLayout.Region region = regions[index];
                List<List<Vector2>> loops = TraceLoops(region.boundary);
                int outer = 0;
                for (int loop = 1; loop < loops.Count; loop++)
                    if (Math.Abs(SignedArea(loops[loop])) > Math.Abs(SignedArea(loops[outer]))) outer = loop;
                region.polygon = FragmentGroundPolygon.Clockwise(loops[outer]);
                region.pieces.AddRange(ConvexPieces(loops[outer], epsilon));
                for (int loop = 0; loop < loops.Count; loop++)
                {
                    if (loop == outer) continue;
                    if (SignedArea(loops[loop]) <= 0d)
                        throw new InvalidOperationException("Organic region has a disconnected outer contour: " + region.id);
                    Subtract(region.pieces, ConvexPieces(loops[loop], epsilon), epsilon);
                }
                FragmentOrganicPlan.Region source = plan.regions[index];
                if (source.prefab == null) continue;
                region.meshPieces = new List<List<FragmentGroundPolygon.Vertex>>(region.pieces);
                // Only the owning region is cut. Other regions never inherit tiny prefab-shaped scraps.
                Subtract(region.meshPieces, ConvexPieces(source.footprint, epsilon), epsilon);
                if (region.meshPieces.Count == 0) throw new InvalidOperationException("The reserved platform has no terrain apron: " + region.id);
            }
            // The plan already has canonical shared borders. Avoid reconstructing topology from triangulation edges.
            return new FragmentGroundLayout(regions, fragmentSize, thickness, plan.requestedIslands, true);
        }

        private static void Subtract(List<List<FragmentGroundPolygon.Vertex>> pieces,
            List<List<FragmentGroundPolygon.Vertex>> cutters, float epsilon)
        {
            foreach (List<FragmentGroundPolygon.Vertex> cutter in cutters)
            {
                List<List<FragmentGroundPolygon.Vertex>> remainder = new List<List<FragmentGroundPolygon.Vertex>>();
                foreach (List<FragmentGroundPolygon.Vertex> piece in pieces)
                    remainder.AddRange(FragmentGroundPolygon.Subtract(piece, cutter, epsilon));
                pieces.Clear(); pieces.AddRange(remainder);
            }
        }

        private static List<List<Vector2>> TraceLoops(List<FragmentGroundLayout.Edge> boundary)
        {
            Dictionary<Vector2, FragmentGroundLayout.Edge> outgoing = new Dictionary<Vector2, FragmentGroundLayout.Edge>();
            foreach (FragmentGroundLayout.Edge edge in boundary) outgoing.Add(edge.start, edge);
            HashSet<FragmentGroundLayout.Edge> visited = new HashSet<FragmentGroundLayout.Edge>();
            List<List<Vector2>> loops = new List<List<Vector2>>();
            foreach (FragmentGroundLayout.Edge first in boundary)
            {
                if (visited.Contains(first)) continue;
                List<Vector2> loop = new List<Vector2>();
                FragmentGroundLayout.Edge current = first;
                do
                {
                    if (!visited.Add(current)) throw new InvalidOperationException("Organic contour branches before closing.");
                    loop.Add(current.start);
                    if (!outgoing.TryGetValue(current.end, out current)) throw new InvalidOperationException("Organic contour is open.");
                } while (current != first);
                loops.Add(loop);
            }
            if (loops.Count == 0) throw new InvalidOperationException("Organic region has no boundary.");
            return loops;
        }

        private static double SignedArea(IReadOnlyList<Vector2> points)
        {
            double area = 0d;
            for (int index = 0; index < points.Count; index++)
            {
                Vector2 a = points[index], b = points[(index + 1) % points.Count];
                area += (double)a.x * b.y - (double)b.x * a.y;
            }
            return area * 0.5d;
        }

        private static List<List<FragmentGroundPolygon.Vertex>> ConvexPieces(IReadOnlyList<Vector2> outline, float epsilon)
        {
            // Dense shared curves must not lose almost-collinear vertices using the looser imported-footprint tolerance.
            List<List<FragmentGroundPolygon.Vertex>> pieces = FragmentGroundPolygon.Decompose(outline, 0.000000001f);
            // Merge adjacent ears into larger convex pieces to avoid fragmenting every tiny contour triangle separately.
            bool changed = true;
            while (changed)
            {
                changed = false;
                Dictionary<(Vector2, Vector2), (int owner, int side)> edges = new Dictionary<(Vector2, Vector2), (int, int)>();
                for (int piece = 0; piece < pieces.Count; piece++)
                    for (int side = 0; side < pieces[piece].Count; side++)
                        edges.Add((pieces[piece][side].point, pieces[piece][(side + 1) % pieces[piece].Count].point), (piece, side));
                for (int first = 0; first < pieces.Count && !changed; first++)
                    for (int one = 0; one < pieces[first].Count && !changed; one++)
                    {
                        if (!edges.TryGetValue((pieces[first][(one + 1) % pieces[first].Count].point, pieces[first][one].point), out var contact) || contact.owner <= first) continue;
                        int second = contact.owner, two = contact.side;
                        List<FragmentGroundPolygon.Vertex> a = pieces[first], b = pieces[second];
                        if (a.Count + b.Count > 34) continue;
                        List<FragmentGroundPolygon.Vertex> joined = new List<FragmentGroundPolygon.Vertex>();
                        for (int point = 0; point < a.Count; point++) joined.Add(a[(one + 1 + point) % a.Count]);
                        for (int point = 1; point + 1 < b.Count; point++) joined.Add(b[(two + 1 + point) % b.Count]);
                        bool convex = true;
                        for (int point = 0; point < joined.Count; point++)
                        {
                            Vector2 start = joined[point].point, middle = joined[(point + 1) % joined.Count].point,
                                end = joined[(point + 2) % joined.Count].point;
                            Vector2 before = middle - start, after = end - middle;
                            if ((double)before.x * after.y - (double)before.y * after.x > epsilon * epsilon)
                            { convex = false; break; }
                        }
                        if (!convex) continue;
                        pieces[first] = joined; pieces.RemoveAt(second); changed = true;
                    }
            }
            return pieces;
        }
    }
}
