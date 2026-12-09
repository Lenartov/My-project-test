using System;
using System.Collections.Generic;
using UnityEngine;

namespace SurfaceFragments
{
    internal sealed class FragmentGroundLayout
    {
        internal sealed class Region
        {
            public int sourceIndex;
            public Vector2 site;
            public float elevation;
            public List<FragmentGroundPolygon.Vertex> polygon;
            public readonly List<Vector2> outline = new List<Vector2>();
            public readonly List<Vector2> localOutline = new List<Vector2>();
            public readonly List<FragmentIslandPort> ports = new List<FragmentIslandPort>();
        }

        public readonly List<Region> regions = new List<Region>();
        public readonly List<FragmentMapConnection> connections = new List<FragmentMapConnection>();
        public readonly Vector2 cellSize;
        public readonly Vector2 size;
        public readonly float bottom;

        public FragmentGroundLayout(int seed, Vector2 fieldSize, float fragmentSize, int regionCount,
            float shapeIrregularity, int heightLevels, float heightStep, float heightChangeChance, float thickness,
            float voidHeightThreshold)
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
                regions.Add(new Region { sourceIndex = index, site = new Vector2(x - size.x * 0.5f, z - size.y * 0.5f) });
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
                foreach (FragmentGroundPolygon.Vertex vertex in region.polygon)
                {
                    region.outline.Add(vertex.point);
                    region.localOutline.Add(vertex.point - region.site);
                }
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

            // Keep the sampled partition intact, then turn omitted neighbors into exposed shores.
            int[] retainedIndices = new int[regions.Count];
            List<Region> retained = new List<Region>();
            float minimum = 0f;
            for (int index = 0; index < regions.Count; index++)
            {
                Region region = regions[index];
                retainedIndices[index] = -1;
                if (region.elevation <= voidHeightThreshold) continue;
                retainedIndices[index] = retained.Count;
                retained.Add(region);
                minimum = Mathf.Min(minimum, region.elevation);
            }
            regions.Clear();
            regions.AddRange(retained);
            foreach (Region region in regions)
                for (int vertexIndex = 0; vertexIndex < region.polygon.Count; vertexIndex++)
                {
                    FragmentGroundPolygon.Vertex vertex = region.polygon[vertexIndex];
                    if (vertex.neighbor >= 0) vertex.neighbor = retainedIndices[vertex.neighbor];
                    region.polygon[vertexIndex] = vertex;
                }
            bottom = minimum - thickness;

            for (int index = 0; index < regions.Count; index++)
            {
                List<FragmentGroundPolygon.Vertex> polygon = regions[index].polygon;
                for (int edge = 0; edge < polygon.Count; edge++)
                {
                    FragmentGroundPolygon.Vertex next = polygon[(edge + 1) % polygon.Count];
                    int neighbor = next.neighbor;
                    if (neighbor <= index) continue;
                    Connect(index, neighbor, polygon[edge].point, next.point);
                }
            }
        }

        public string NodeId(int index) => "Ground_" + regions[index].sourceIndex.ToString("D3");

        public Vector2 Point(int x, int z) => new Vector2(x * cellSize.x - size.x * 0.5f,
            z * cellSize.y - size.y * 0.5f);

        public Vector3 Center(int index)
        {
            Region region = regions[index];
            return new Vector3(region.site.x, region.elevation, region.site.y);
        }

        private void Connect(int first, int second, Vector2 start, Vector2 end)
        {
            string portId = "Contact_" + regions[first].sourceIndex + "_" + regions[second].sourceIndex;
            AddPort(first, portId, start, end);
            AddPort(second, portId, start, end);
            connections.Add(new FragmentMapConnection { from = NodeId(first), fromPort = portId,
                to = NodeId(second), toPort = portId });
        }

        private void AddPort(int index, string id, Vector2 start, Vector2 end)
        {
            Vector2 site = regions[index].site;
            regions[index].ports.Add(new FragmentIslandPort { id = id, boundary = new FragmentBoundaryPath
            {
                points = new List<Vector3> { new Vector3(start.x - site.x, 0f, start.y - site.y),
                    new Vector3(end.x - site.x, 0f, end.y - site.y) }
            } });
        }
    }
}
