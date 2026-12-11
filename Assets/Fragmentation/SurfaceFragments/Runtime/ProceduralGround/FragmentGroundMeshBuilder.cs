using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SurfaceFragments
{
    internal sealed class FragmentGroundMeshBuilder
    {
        private sealed class Face
        {
            public List<Vector3> points;
            public Color color;
            public int material;
        }

        private struct GridPolygon
        {
            public Vector2Int cell;
            public List<FragmentGroundPolygon.Vertex> polygon;
        }

        private sealed class FragmentCell
        {
            public float area;
            public readonly List<GridPolygon> parts = new List<GridPolygon>();
        }

        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector3> normals = new List<Vector3>();
        private readonly List<Color> colors = new List<Color>();
        private readonly List<Vector2> uv = new List<Vector2>();
        private readonly List<Vector3> vertexCenters = new List<Vector3>();
        private readonly List<Vector2> metadata = new List<Vector2>();
        private readonly List<int> indices = new List<int>();
        private readonly List<int> soilIndices = new List<int>();
        private readonly List<Vector3> centers = new List<Vector3>();
        private readonly Vector3 origin;
        private readonly Color grass;
        private readonly Color soil;
        private readonly float textureScale;
        private readonly bool useMaterialPalette;
        private Vector3 center;
        private float random;
        private float maximumRadius;

        public FragmentGroundMeshBuilder(Vector3 origin, Color grass, Color soil, float textureScale, bool useMaterialPalette = false)
        {
            this.origin = origin;
            // Inspector colors are sRGB; mesh COLOR attributes reach a Linear shader without automatic conversion.
            this.grass = QualitySettings.activeColorSpace == ColorSpace.Linear ? grass.linear : grass;
            this.soil = QualitySettings.activeColorSpace == ColorSpace.Linear ? soil.linear : soil;
            this.textureScale = textureScale;
            this.useMaterialPalette = useMaterialPalette;
        }

        public FragmentMeshData Build(FragmentGroundLayout layout, int regionIndex, float fragmentSize, float bevel)
        {
            FragmentGroundLayout.Region region = layout.regions[regionIndex];
            Dictionary<Vector2Int, List<FragmentGroundLayout.Edge>> bevelEdges = BucketBevelEdges(layout, region, bevel);
            float bottom = layout.bottom - region.elevation;
            int layers = Mathf.CeilToInt(-bottom / fragmentSize);
            float epsilon = Mathf.Min(layout.cellSize.x, layout.cellSize.y) * 0.00001f;
            foreach (GridPolygon fragment in GetPolygons(layout, region, epsilon))
            {
                List<FragmentGroundPolygon.Vertex> polygon = fragment.polygon;
                Vector2 middle = Vector2.zero;
                foreach (FragmentGroundPolygon.Vertex vertex in polygon) middle += vertex.point;
                middle /= polygon.Count;
                for (int layer = 0; layer < layers; layer++)
                {
                    float low = bottom + layer * fragmentSize;
                    float high = Mathf.Min(0f, bottom + (layer + 1) * fragmentSize);
                    if (high <= low) continue;
                    center = new Vector3(middle.x - origin.x, (low + high) * 0.5f, middle.y - origin.z);
                    random = Mathf.Repeat(Mathf.Sin(Vector3.Dot(center + origin,
                        new Vector3(12.9898f, 78.233f, 37.719f))) * 43758.5453f, 1f);
                    centers.Add(center);
                    bool surface = layer == layers - 1;
                    List<Face> faces = CreatePrism(polygon, low, high, surface);
                    if (surface && bevel > 0f && bevelEdges.TryGetValue(fragment.cell, out List<FragmentGroundLayout.Edge> nearby))
                    {
                        float width = Mathf.Min(bevel, (high - low) * 0.45f);
                        foreach (FragmentGroundLayout.Edge edge in nearby)
                        {
                            if (edge.neighbor >= 0 && layout.regions[edge.neighbor].elevation >= region.elevation) continue;
                            Vector2 outward = FragmentGroundPolygon.Outward(edge.start, edge.end);
                            Vector2 tangent = (edge.end - edge.start).normalized;
                            float minimumAlong = float.PositiveInfinity;
                            float maximumAlong = float.NegativeInfinity;
                            float maximumOutside = float.NegativeInfinity;
                            foreach (FragmentGroundPolygon.Vertex vertex in polygon)
                            {
                                float along = Vector2.Dot(vertex.point - edge.start, tangent);
                                minimumAlong = Mathf.Min(minimumAlong, along);
                                maximumAlong = Mathf.Max(maximumAlong, along);
                                maximumOutside = Mathf.Max(maximumOutside, Vector2.Dot(vertex.point - edge.start, outward));
                            }
                            // A concave region can extend across an unrelated boundary's infinite line.
                            // Still include fragments inside the bevel strip even when they do not touch the edge.
                            if (maximumOutside > layout.Epsilon || maximumAlong < -width ||
                                minimumAlong > Vector2.Distance(edge.start, edge.end) + width) continue;
                            Vector3 normal = new Vector3(outward.x, 1f, outward.y);
                            float offset = Vector2.Dot(outward, edge.start - region.site) + high - width;
                            faces = ClipBevel(faces, normal, offset, epsilon);
                        }
                    }
                    foreach (Face face in faces) AddFace(face);
                }
            }

            Mesh mesh = new Mesh { name = layout.NodeId(regionIndex) + " Mesh",
                indexFormat = vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uv);
            mesh.SetUVs(1, vertexCenters);
            mesh.SetUVs(2, metadata);
            mesh.subMeshCount = useMaterialPalette ? 2 : 1;
            mesh.SetTriangles(indices, 0);
            if (useMaterialPalette) mesh.SetTriangles(soilIndices, 1);
            mesh.RecalculateBounds();
            FragmentMeshData data = ScriptableObject.CreateInstance<FragmentMeshData>();
            data.name = mesh.name + " Data";
            data.Initialize(mesh, centers.ToArray(), maximumRadius, 1);
            return data;
        }

        private static IEnumerable<GridPolygon> ClipParts(FragmentGroundLayout layout, FragmentGroundLayout.Region region, float epsilon)
        {
            foreach (List<FragmentGroundPolygon.Vertex> part in region.meshPieces ?? region.pieces)
            {
                Vector2 min = part[0].point, max = min;
                foreach (FragmentGroundPolygon.Vertex vertex in part)
                { min = Vector2.Min(min, vertex.point); max = Vector2.Max(max, vertex.point); }
                Vector2 first = min + layout.size * 0.5f, last = max + layout.size * 0.5f;
                int minX = Mathf.Max(0, Mathf.FloorToInt(first.x / layout.cellSize.x));
                int minZ = Mathf.Max(0, Mathf.FloorToInt(first.y / layout.cellSize.y));
                int maxX = Mathf.Min(Mathf.CeilToInt(layout.size.x / layout.cellSize.x), Mathf.CeilToInt(last.x / layout.cellSize.x));
                int maxZ = Mathf.Min(Mathf.CeilToInt(layout.size.y / layout.cellSize.y), Mathf.CeilToInt(last.y / layout.cellSize.y));
                for (int x = minX; x < maxX; x++)
                    for (int z = minZ; z < maxZ; z++)
                    {
                        List<FragmentGroundPolygon.Vertex> polygon = FragmentGroundPolygon.Rectangle(layout.Point(x, z), layout.Point(x + 1, z + 1), -2);
                        for (int edge = 0; edge < part.Count && polygon.Count >= 3; edge++)
                        {
                            FragmentGroundPolygon.Vertex a = part[edge], b = part[(edge + 1) % part.Count];
                            Vector2 normal = FragmentGroundPolygon.Outward(a.point, b.point);
                            polygon = FragmentGroundPolygon.Clip(polygon, normal, Vector2.Dot(normal, a.point), b.neighbor);
                        }
                        if (polygon.Count >= 3 && FragmentGroundPolygon.Area(polygon) > epsilon * epsilon)
                            yield return new GridPolygon { cell = new Vector2Int(x, z), polygon = polygon };
                    }
            }
        }

        private static IEnumerable<GridPolygon> GetPolygons(FragmentGroundLayout layout, FragmentGroundLayout.Region region, float epsilon)
        {
            if (!region.consolidateFragments)
            {
                foreach (GridPolygon polygon in ClipParts(layout, region, epsilon)) yield return polygon;
                yield break;
            }
            Dictionary<Vector2Int, FragmentCell> cells = new Dictionary<Vector2Int, FragmentCell>();
            foreach (GridPolygon polygon in ClipParts(layout, region, epsilon))
            {
                if (!cells.TryGetValue(polygon.cell, out FragmentCell cell))
                { cell = new FragmentCell(); cells.Add(polygon.cell, cell); }
                cell.parts.Add(polygon); cell.area += FragmentGroundPolygon.Area(polygon.polygon);
            }
            float fullArea = layout.cellSize.x * layout.cellSize.y;
            foreach (KeyValuePair<Vector2Int, FragmentCell> item in cells)
            {
                // Decomposition cuts must not split a fully occupied animation cube into separate slivers.
                if (Mathf.Abs(item.Value.area - fullArea) <= fullArea * 0.00002f)
                    yield return new GridPolygon { cell = item.Key, polygon = FragmentGroundPolygon.Rectangle(
                        layout.Point(item.Key.x, item.Key.y), layout.Point(item.Key.x + 1, item.Key.y + 1), -2) };
                else
                    foreach (GridPolygon part in item.Value.parts) yield return part;
            }
        }

        private static Dictionary<Vector2Int, List<FragmentGroundLayout.Edge>> BucketBevelEdges(
            FragmentGroundLayout layout, FragmentGroundLayout.Region region, float bevel)
        {
            Dictionary<Vector2Int, List<FragmentGroundLayout.Edge>> buckets = new Dictionary<Vector2Int, List<FragmentGroundLayout.Edge>>();
            if (bevel <= 0f) return buckets;
            foreach (FragmentGroundLayout.Edge edge in region.boundary)
            {
                if (edge.neighbor >= 0 && layout.regions[edge.neighbor].elevation >= region.elevation) continue;
                Vector2 min = Vector2.Min(edge.start, edge.end) - Vector2.one * bevel + layout.size * 0.5f;
                Vector2 max = Vector2.Max(edge.start, edge.end) + Vector2.one * bevel + layout.size * 0.5f;
                for (int x = Mathf.FloorToInt(min.x / layout.cellSize.x); x <= Mathf.FloorToInt(max.x / layout.cellSize.x); x++)
                    for (int z = Mathf.FloorToInt(min.y / layout.cellSize.y); z <= Mathf.FloorToInt(max.y / layout.cellSize.y); z++)
                    {
                        Vector2Int key = new Vector2Int(x, z);
                        if (!buckets.TryGetValue(key, out List<FragmentGroundLayout.Edge> edges))
                        { edges = new List<FragmentGroundLayout.Edge>(); buckets.Add(key, edges); }
                        edges.Add(edge);
                    }
            }
            return buckets;
        }

        private List<Face> CreatePrism(List<FragmentGroundPolygon.Vertex> polygon, float low, float high, bool surface)
        {
            List<Face> faces = new List<Face>();
            List<Vector3> top = new List<Vector3>();
            List<Vector3> bottom = new List<Vector3>();
            foreach (FragmentGroundPolygon.Vertex vertex in polygon)
            {
                top.Add(new Vector3(vertex.point.x - origin.x, high, vertex.point.y - origin.z));
                bottom.Add(new Vector3(vertex.point.x - origin.x, low, vertex.point.y - origin.z));
            }
            for (int edge = 0; edge < polygon.Count; edge++)
            {
                int next = (edge + 1) % polygon.Count;
                faces.Add(new Face { points = new List<Vector3> { bottom[edge], bottom[next], top[next], top[edge] }, color = soil, material = 1 });
            }
            faces.Add(new Face { points = top, color = surface ? grass : soil, material = surface ? 0 : 1 });
            bottom.Reverse();
            faces.Add(new Face { points = bottom, color = soil, material = 1 });
            return faces;
        }

        private List<Face> ClipBevel(List<Face> faces, Vector3 normal, float offset, float epsilon)
        {
            bool intersects = false;
            foreach (Face face in faces)
            {
                foreach (Vector3 point in face.points)
                    if (Vector3.Dot(normal, point) > offset) { intersects = true; break; }
                if (intersects) break;
            }
            if (!intersects) return faces;

            List<Face> result = new List<Face>();
            List<Vector3> cap = new List<Vector3>();
            foreach (Face face in faces)
            {
                List<Vector3> clipped = new List<Vector3>();
                Vector3 previous = face.points[face.points.Count - 1];
                float previousDistance = Vector3.Dot(normal, previous) - offset;
                foreach (Vector3 current in face.points)
                {
                    float distance = Vector3.Dot(normal, current) - offset;
                    if ((previousDistance <= 0f) != (distance <= 0f))
                    {
                        Vector3 crossing = Vector3.LerpUnclamped(previous, current,
                            previousDistance / (previousDistance - distance));
                        clipped.Add(crossing);
                        bool duplicate = false;
                        foreach (Vector3 point in cap)
                            if ((point - crossing).sqrMagnitude <= epsilon * epsilon) { duplicate = true; break; }
                        if (!duplicate) cap.Add(crossing);
                    }
                    if (distance <= 0f) clipped.Add(current);
                    previous = current;
                    previousDistance = distance;
                }
                if (clipped.Count >= 3) result.Add(new Face { points = clipped, color = face.color, material = face.material });
            }
            if (cap.Count >= 3)
            {
                Vector3 middle = Vector3.zero;
                foreach (Vector3 point in cap) middle += point;
                middle /= cap.Count;
                Vector3 axis = Vector3.Cross(normal, Vector3.up).normalized;
                Vector3 tangent = Vector3.Cross(normal.normalized, axis);
                cap.Sort((a, b) => Mathf.Atan2(Vector3.Dot(a - middle, tangent), Vector3.Dot(a - middle, axis)).CompareTo(
                    Mathf.Atan2(Vector3.Dot(b - middle, tangent), Vector3.Dot(b - middle, axis))));
                result.Add(new Face { points = cap, color = grass });
            }
            return result;
        }

        private void AddFace(Face face)
        {
            Vector3 normal = Vector3.zero;
            for (int index = 1; index + 1 < face.points.Count; index++)
                normal += Vector3.Cross(face.points[index] - face.points[0], face.points[index + 1] - face.points[0]);
            if (normal.sqrMagnitude == 0f) return;
            normal.Normalize();
            int first = vertices.Count;
            foreach (Vector3 position in face.points) AddVertex(position, normal, useMaterialPalette ? Color.white : face.color);
            List<int> faceIndices = useMaterialPalette && face.material == 1 ? soilIndices : indices;
            for (int index = 1; index + 1 < face.points.Count; index++)
            {
                faceIndices.Add(first);
                faceIndices.Add(first + index);
                faceIndices.Add(first + index + 1);
            }
        }

        private void AddVertex(Vector3 position, Vector3 normal, Color color)
        {
            vertices.Add(position);
            normals.Add(normal);
            colors.Add(color);
            Vector3 world = position + origin;
            Vector2 coordinate = Mathf.Abs(normal.y) > 0.5f ? new Vector2(world.x, world.z) :
                Mathf.Abs(normal.x) > Mathf.Abs(normal.z) ? new Vector2(world.z, world.y) : new Vector2(world.x, world.y);
            uv.Add(coordinate * textureScale);
            vertexCenters.Add(center);
            metadata.Add(new Vector2(random, 0f));
            maximumRadius = Mathf.Max(maximumRadius, Vector3.Distance(position, center));
        }
    }
}
