using System;
using System.Collections.Generic;
using UnityEngine;

namespace SurfaceFragments
{
    internal sealed class FragmentGroundLayout
    {
        internal sealed class Region
        {
            public string id;
            public Vector2 site;
            public float elevation;
            public List<FragmentGroundPolygon.Vertex> polygon;
            public readonly List<List<FragmentGroundPolygon.Vertex>> pieces = new List<List<FragmentGroundPolygon.Vertex>>();
            // Null renders the full region. Authored organic regions render only this apron around the prefab.
            public List<List<FragmentGroundPolygon.Vertex>> meshPieces;
            public bool consolidateFragments;
            public readonly List<Edge> boundary = new List<Edge>();
            public readonly List<FragmentIslandPort> ports = new List<FragmentIslandPort>();
            public readonly List<FragmentBoundaryPath> boundaryPaths = new List<FragmentBoundaryPath>();
            public FragmentGroundIslandCatalog.Template template;
            public float yaw;
            public Vector3 scale = Vector3.one;
            public float rootHeight;
            public float prefabBottom;

            public Vector3 RootPosition => new Vector3(site.x, template == null ? elevation : rootHeight, site.y);
            public Matrix4x4 RootMatrix => Matrix4x4.TRS(RootPosition, Quaternion.Euler(0f, yaw, 0f), scale);
        }

        internal sealed class Edge
        {
            public Vector2 start;
            public Vector2 end;
            public int neighbor = -1;
        }

        public readonly List<Region> regions = new List<Region>();
        public readonly List<FragmentMapConnection> connections = new List<FragmentMapConnection>();
        public readonly Vector2 cellSize;
        public readonly Vector2 size;
        public readonly float bottom;
        public int RequestedIslandCount { get; private set; }
        public int PlacedIslandCount { get; private set; }
        public int RemnantTransfers { get; private set; }
        public int RemovedRemnants { get; private set; }
        public int UnmergedRemnants { get; private set; }
        public float Epsilon => Mathf.Max(size.x, size.y) * 0.000001f;

        public FragmentGroundLayout(int seed, Vector2 fieldSize, float fragmentSize, int regionCount,
            float shapeIrregularity, int heightLevels, float heightStep, float heightChangeChance, float thickness,
            float voidHeightThreshold, FragmentGroundIslandCatalog catalog = null, float mapCornerRadius = 2f)
        {
            size = fieldSize;
            cellSize = new Vector2(size.x / Mathf.CeilToInt(size.x / fragmentSize),
                size.y / Mathf.CeilToInt(size.y / fragmentSize));
            System.Random random = new System.Random(seed);
            int columns = Mathf.Clamp(Mathf.RoundToInt(Mathf.Sqrt(regionCount * size.x / size.y)), 1, regionCount);
            int rows = Mathf.CeilToInt((float)regionCount / columns);
            for (int index = 0; index < regionCount; index++)
            {
                int row = index / columns;
                int column = index % columns;
                int rowCount = Mathf.Min(columns, regionCount - row * columns);
                float spacing = size.x / (rowCount + 0.5f);
                float x = (column + 0.5f + (row % 2) * 0.5f) * spacing;
                float z = (row + 0.5f) * size.y / rows;
                x += ((float)random.NextDouble() * 2f - 1f) * spacing * 0.45f * shapeIrregularity;
                z += ((float)random.NextDouble() * 2f - 1f) * size.y / rows * 0.45f * shapeIrregularity;
                regions.Add(new Region { id = "Ground_" + index.ToString("D3"), site = new Vector2(x - size.x * 0.5f, z - size.y * 0.5f) });
            }

            for (int index = 0; index < regions.Count; index++)
            {
                Region region = regions[index];
                region.polygon = FragmentGroundPolygon.Rectangle(-size * 0.5f, size * 0.5f, -1);
                for (int other = 0; other < regions.Count; other++)
                {
                    if (other == index) continue;
                    Vector2 normal = regions[other].site - region.site;
                    Vector2 midpoint = (regions[other].site + region.site) * 0.5f;
                    region.polygon = FragmentGroundPolygon.Clip(region.polygon, normal, Vector2.Dot(normal, midpoint), other);
                }
                if (region.polygon.Count < 3)
                    throw new InvalidOperationException("Voronoi region collapsed. Increase field dimensions relative to floating-point precision.");
                region.pieces.Add(region.polygon);
            }

            // Height sampling is independent of shape jitter and fragment density.
            random = new System.Random(unchecked(seed * 397 ^ 0x1b873593));
            for (int index = 0; index < regions.Count; index++)
            {
                float sample = (float)random.NextDouble();
                int level = heightLevels == 0 ? 0 : 1 + (int)(random.NextDouble() * heightLevels);
                int sign = random.Next(2) == 0 ? -1 : 1;
                if (sample < heightChangeChance) regions[index].elevation = sign * level * heightStep;
            }

            List<FragmentGroundPolygon.Vertex> mapBoundary = CreateMapBoundary(mapCornerRadius);
            if (mapCornerRadius > 0f)
            {
                // Only the map envelope is clipped. Keep the original internal separators and sampled heights.
                foreach (Region region in regions)
                {
                    region.polygon = FragmentGroundPolygon.Intersection(region.polygon, mapBoundary);
                    region.pieces.Clear();
                    if (region.polygon.Count >= 3) region.pieces.Add(region.polygon);
                }
                regions.RemoveAll(region => region.pieces.Count == 0);
            }
            List<Region> insertions = catalog == null ? new List<Region>() : PlaceIslands(seed, voidHeightThreshold, catalog, mapBoundary);
            regions.RemoveAll(region => region.elevation <= voidHeightThreshold);
            foreach (Region insertion in insertions)
                foreach (Region region in regions)
                    foreach (List<FragmentGroundPolygon.Vertex> cutter in insertion.pieces)
                    {
                        List<List<FragmentGroundPolygon.Vertex>> remaining = new List<List<FragmentGroundPolygon.Vertex>>();
                        foreach (List<FragmentGroundPolygon.Vertex> piece in region.pieces)
                            remaining.AddRange(FragmentGroundPolygon.Subtract(piece, cutter, Epsilon));
                        region.pieces.Clear();
                        region.pieces.AddRange(remaining);
                    }
            regions.RemoveAll(region => region.pieces.Count == 0);
            regions.AddRange(insertions);
            FragmentGroundTopology.BuildBoundaries(regions, Epsilon);
            if (catalog != null)
            {
                FragmentGroundTopology.ResolveRemnants(regions, catalog.MinimumRemnantArea, catalog.MinimumRemnantWidth, Epsilon,
                    out int transferred, out int removed, out int unmerged);
                RemnantTransfers = transferred;
                RemovedRemnants = removed;
                UnmergedRemnants = unmerged;
                regions.RemoveAll(region => region.template == null && region.pieces.Count == 0);
                if (transferred > 0 || removed > 0) FragmentGroundTopology.BuildBoundaries(regions, Epsilon);
            }

            float minimum = 0f;
            foreach (Region region in regions)
            {
                if (region.template == null)
                    foreach (Edge edge in region.boundary)
                        if (edge.neighbor >= 0 && regions[edge.neighbor].template != null)
                        { region.elevation = catalog.SurfaceElevation; break; }
                minimum = Mathf.Min(minimum, region.elevation);
            }
            bottom = minimum - thickness;
            foreach (Region insertion in insertions) bottom = Mathf.Min(bottom, insertion.prefabBottom);

            BuildPorts();
        }

        internal FragmentGroundLayout(List<Region> source, float fragmentSize, float thickness, int requestedIslands, bool sharedBoundaries = false)
        {
            regions.AddRange(source);
            Vector2 extent = Vector2.one * fragmentSize;
            float minimum = 0f;
            foreach (Region region in regions)
            {
                minimum = Mathf.Min(minimum, region.elevation);
                foreach (List<FragmentGroundPolygon.Vertex> piece in region.pieces)
                    foreach (FragmentGroundPolygon.Vertex vertex in piece)
                        extent = Vector2.Max(extent, new Vector2(Mathf.Abs(vertex.point.x), Mathf.Abs(vertex.point.y)));
                if (region.template != null) PlacedIslandCount++;
            }
            size = new Vector2(Mathf.Ceil(extent.x / fragmentSize) * fragmentSize * 2f,
                Mathf.Ceil(extent.y / fragmentSize) * fragmentSize * 2f);
            cellSize = Vector2.one * fragmentSize;
            bottom = minimum - thickness;
            foreach (Region region in regions)
                if (region.template != null) bottom = Mathf.Min(bottom, region.prefabBottom);
            RequestedIslandCount = requestedIslands;
            if (!sharedBoundaries) FragmentGroundTopology.BuildBoundaries(regions, Epsilon);
            BuildPorts(sharedBoundaries);
        }

        private void BuildPorts(bool chainContacts = false)
        {
            for (int index = 0; index < regions.Count; index++)
            {
                Region region = regions[index];
                foreach (Edge edge in region.boundary)
                {
                    region.boundaryPaths.Add(new FragmentBoundaryPath { points = new List<Vector3>
                    { new Vector3(edge.start.x, region.elevation, edge.start.y), new Vector3(edge.end.x, region.elevation, edge.end.y) } });
                    if (!chainContacts && edge.neighbor > index) Connect(index, edge.neighbor, edge.start, edge.end);
                }
                if (chainContacts) BuildContactChains(index);
            }
        }

        private void BuildContactChains(int owner)
        {
            List<Edge> remaining = new List<Edge>();
            foreach (Edge edge in regions[owner].boundary)
                if (edge.neighbor > owner) remaining.Add(edge);
            while (remaining.Count > 0)
            {
                Edge first = remaining[0];
                remaining.RemoveAt(0);
                List<Vector2> points = new List<Vector2> { first.start, first.end };
                bool extended = true;
                while (extended)
                {
                    extended = false;
                    for (int index = 0; index < remaining.Count; index++)
                    {
                        Edge next = remaining[index];
                        if (next.neighbor != first.neighbor) continue;
                        if (next.start == points[points.Count - 1]) points.Add(next.end);
                        else if (next.end == points[0]) points.Insert(0, next.start);
                        else continue;
                        remaining.RemoveAt(index); extended = true; break;
                    }
                }
                string portId = "Contact_" + connections.Count;
                // Reveal needs a smooth front, not every sub-fragment contour sample. Keep the exact render/picking border.
                List<Vector2> revealPath = SimplifyContact(points, cellSize.x * 0.5f);
                AddPathPort(owner, portId, revealPath);
                AddPathPort(first.neighbor, portId, revealPath);
                connections.Add(new FragmentMapConnection { from = NodeId(owner), fromPort = portId,
                    to = NodeId(first.neighbor), toPort = portId });
            }
        }

        private static List<Vector2> SimplifyContact(List<Vector2> points, float tolerance)
        {
            bool[] keep = new bool[points.Count];
            keep[0] = true; keep[points.Count - 1] = true;
            Stack<Vector2Int> pending = new Stack<Vector2Int>();
            pending.Push(new Vector2Int(0, points.Count - 1));
            while (pending.Count > 0)
            {
                Vector2Int interval = pending.Pop();
                Vector2 start = points[interval.x], direction = points[interval.y] - start;
                float lengthSquared = direction.sqrMagnitude;
                int farthest = -1;
                float maximum = tolerance * tolerance;
                for (int index = interval.x + 1; index < interval.y; index++)
                {
                    float t = lengthSquared > 0f ? Mathf.Clamp01(Vector2.Dot(points[index] - start, direction) / lengthSquared) : 0f;
                    float distance = (points[index] - start - direction * t).sqrMagnitude;
                    if (distance <= maximum) continue;
                    maximum = distance; farthest = index;
                }
                if (farthest < 0) continue;
                keep[farthest] = true;
                pending.Push(new Vector2Int(interval.x, farthest));
                pending.Push(new Vector2Int(farthest, interval.y));
            }
            List<Vector2> result = new List<Vector2>();
            for (int index = 0; index < points.Count; index++) if (keep[index]) result.Add(points[index]);
            return result;
        }

        private void AddPathPort(int owner, string id, List<Vector2> points)
        {
            Region region = regions[owner];
            Matrix4x4 inverse = region.RootMatrix.inverse;
            FragmentBoundaryPath path = new FragmentBoundaryPath();
            foreach (Vector2 point in points)
                path.points.Add(inverse.MultiplyPoint3x4(new Vector3(point.x, region.elevation, point.y)));
            region.ports.Add(new FragmentIslandPort { id = id, boundary = path });
        }

        public string NodeId(int index) => regions[index].id;

        public Vector2 Point(int x, int z) => new Vector2(x * cellSize.x - size.x * 0.5f,
            z * cellSize.y - size.y * 0.5f);

        public Vector3 Center(int index)
        {
            return regions[index].RootPosition;
        }

        private void Connect(int first, int second, Vector2 start, Vector2 end)
        {
            string portId = "Contact_" + connections.Count;
            AddPort(first, portId, start, end);
            AddPort(second, portId, start, end);
            connections.Add(new FragmentMapConnection { from = NodeId(first), fromPort = portId,
                to = NodeId(second), toPort = portId });
        }

        private void AddPort(int index, string id, Vector2 start, Vector2 end)
        {
            Region region = regions[index];
            Matrix4x4 inverse = region.RootMatrix.inverse;
            regions[index].ports.Add(new FragmentIslandPort { id = id, boundary = new FragmentBoundaryPath
            {
                points = new List<Vector3> { inverse.MultiplyPoint3x4(new Vector3(start.x, region.elevation, start.y)),
                    inverse.MultiplyPoint3x4(new Vector3(end.x, region.elevation, end.y)) }
            } });
        }

        private List<FragmentGroundPolygon.Vertex> CreateMapBoundary(float radius)
        {
            List<FragmentGroundPolygon.Vertex> boundary = FragmentGroundPolygon.Rectangle(-size * 0.5f, size * 0.5f, -1);
            radius = Mathf.Min(radius, size.x * 0.5f, size.y * 0.5f);
            if (radius == 0f) return boundary;
            const int segments = 8;
            Vector2 inset = size * 0.5f - Vector2.one * radius;
            Vector2[] centers = { new Vector2(-inset.x, -inset.y), new Vector2(-inset.x, inset.y),
                new Vector2(inset.x, inset.y), new Vector2(inset.x, -inset.y) };
            for (int corner = 0; corner < centers.Length; corner++)
            {
                float angle = (-90f - corner * 90f) * Mathf.Deg2Rad;
                Vector2 previous = centers[corner] + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                for (int step = 1; step <= segments; step++)
                {
                    angle = (-90f - corner * 90f - step * 90f / segments) * Mathf.Deg2Rad;
                    Vector2 point = centers[corner] + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                    Vector2 normal = FragmentGroundPolygon.Outward(previous, point);
                    boundary = FragmentGroundPolygon.Clip(boundary, normal, Vector2.Dot(normal, point), -1);
                    previous = point;
                }
            }
            return boundary;
        }

        private List<Region> PlaceIslands(int seed, float voidHeightThreshold, FragmentGroundIslandCatalog catalog,
            List<FragmentGroundPolygon.Vertex> mapBoundary)
        {
            List<FragmentGroundIslandCatalog.Template> templates = catalog.ReadTemplates();
            System.Random random = new System.Random(unchecked(seed * 397 ^ 0x4f1bbcdc));
            RequestedIslandCount = random.Next(catalog.MinimumCount, catalog.MaximumCount + 1);
            List<Region> result = new List<Region>();
            int[] instances = new int[templates.Count];
            for (int slot = 0; slot < RequestedIslandCount; slot++)
            {
                double total = 0d;
                for (int index = 0; index < templates.Count; index++)
                    if (instances[index] < templates[index].entry.maximumInstances) total += templates[index].entry.weight;
                if (total == 0d) break;
                double choice = random.NextDouble() * total;
                int selected = -1;
                for (int index = 0; index < templates.Count; index++)
                {
                    if (instances[index] >= templates[index].entry.maximumInstances || templates[index].entry.weight == 0f) continue;
                    choice -= templates[index].entry.weight;
                    if (choice <= 0d) { selected = index; break; }
                }
                FragmentGroundIslandCatalog.Template template = templates[selected];
                Vector3 scale = template.entry.prefab.transform.localScale;
                for (int attempt = 0; attempt < 128; attempt++)
                {
                    float yaw = template.entry.rotations[random.Next(template.entry.rotations.Count)];
                    Vector2[] outline = new Vector2[template.outline.Length];
                    for (int vertex = 0; vertex < outline.Length; vertex++)
                        outline[vertex] = FragmentIslandFootprint.Rotate(Vector2.Scale(template.outline[vertex], new Vector2(scale.x, scale.z)), yaw);
                    Rect bounds = FragmentIslandFootprint.Bounds(outline);
                    Vector2 minimum = -size * 0.5f - bounds.min;
                    Vector2 maximum = size * 0.5f - bounds.max;
                    if (minimum.x > maximum.x || minimum.y > maximum.y) continue;
                    Vector2 position = new Vector2(Mathf.Lerp(minimum.x, maximum.x, (float)random.NextDouble()),
                        Mathf.Lerp(minimum.y, maximum.y, (float)random.NextDouble()));
                    Region host = null;
                    foreach (Region candidate in regions)
                        if (FragmentGroundPolygon.Contains(candidate.polygon, position, Epsilon)) { host = candidate; break; }
                    if (host == null || host.elevation <= voidHeightThreshold) continue;
                    for (int vertex = 0; vertex < outline.Length; vertex++) outline[vertex] += position;
                    bool insideMap = true;
                    foreach (Vector2 vertex in outline)
                        if (!FragmentGroundPolygon.Contains(mapBoundary, vertex, Epsilon)) { insideMap = false; break; }
                    if (!insideMap) continue;
                    List<List<FragmentGroundPolygon.Vertex>> pieces = FragmentGroundPolygon.Decompose(outline);
                    bool overlaps = false;
                    foreach (Region previous in result)
                        foreach (List<FragmentGroundPolygon.Vertex> first in pieces)
                            foreach (List<FragmentGroundPolygon.Vertex> second in previous.pieces)
                            {
                                List<FragmentGroundPolygon.Vertex> intersection = FragmentGroundPolygon.Intersection(first, second);
                                if (intersection.Count >= 3 && FragmentGroundPolygon.Area(intersection) > Epsilon * Epsilon) overlaps = true;
                            }
                    if (overlaps) continue;
                    Region insertion = new Region { id = "Authored_" + template.entry.id + "_" + instances[selected],
                        site = position, elevation = catalog.SurfaceElevation, template = template, yaw = yaw, scale = scale,
                        rootHeight = catalog.SurfaceElevation - template.entry.surfaceHeight * scale.y };
                    insertion.prefabBottom = insertion.rootHeight + template.bottom * scale.y;
                    insertion.pieces.AddRange(pieces);
                    result.Add(insertion);
                    instances[selected]++;
                    break;
                }
            }
            PlacedIslandCount = result.Count;
            return result;
        }
    }
}
