using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SurfaceFragments
{
    internal sealed class FragmentGroundShoreline
    {
        private struct Sample
        {
            public FragmentRevealGroup source;
            public FragmentRevealGroup neighbor;
            public Vector3 position;
        }

        private readonly Material material;
        private readonly List<Sample> samples = new List<Sample>();
        private Color[] coverage;
        private Mesh mesh;
        private Bounds bounds;

        public FragmentGroundShoreline(Shader shader)
        {
            material = new Material(shader) { name = "Island Shore Foam" };
        }

        public void Rebuild(FragmentGroundGenerator generator)
        {
            Clear();
            FragmentGroundLayout layout = generator.GeneratedLayout;
            FragmentIslandMap map = generator.GeneratedMap;
            List<Vector3> vertices = new List<Vector3>();
            List<Vector2> coordinates = new List<Vector2>();
            List<Vector2> heights = new List<Vector2>();
            List<Vector2> offsets = new List<Vector2>();
            List<int> triangles = new List<int>();
            for (int regionIndex = 0; regionIndex < layout.regions.Count; regionIndex++)
            {
                FragmentGroundLayout.Region region = layout.regions[regionIndex];
                int count = region.polygon.Count;
                Vector3[] points = new Vector3[count];
                Vector2[] joins = new Vector2[count];
                float top = generator.transform.TransformPoint(new Vector3(region.site.x, region.elevation, region.site.y)).y;
                for (int index = 0; index < count; index++)
                {
                    Vector2 point = region.outline[index];
                    points[index] = generator.transform.TransformPoint(new Vector3(point.x, region.elevation, point.y));
                }
                for (int index = 0; index < count; index++)
                {
                    Vector3 previous = points[(index + count - 1) % count];
                    Vector3 current = points[index];
                    Vector3 next = points[(index + 1) % count];
                    Vector2 incoming = FragmentGroundPolygon.Outward(new Vector2(previous.x, previous.z), new Vector2(current.x, current.z));
                    Vector2 outgoing = FragmentGroundPolygon.Outward(new Vector2(current.x, current.z), new Vector2(next.x, next.z));
                    Vector2 miter = (incoming + outgoing).normalized;
                    joins[index] = miter * Mathf.Min(4f, 1f / Mathf.Max(0.001f, Vector2.Dot(miter, outgoing)));
                }
                for (int edge = 0; edge < count; edge++)
                {
                    int next = (edge + 1) % count;
                    int neighborIndex = region.polygon[next].neighbor;
                    FragmentRevealGroup neighbor = neighborIndex < 0 ? null : map.Nodes[neighborIndex].island;
                    float neighborTop = neighborIndex < 0 ? -100000f : generator.transform.TransformPoint(
                        new Vector3(region.site.x, layout.regions[neighborIndex].elevation, region.site.y)).y;
                    int segments = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(points[edge], points[next]) / 2f));
                    int start = vertices.Count;
                    for (int segment = 0; segment <= segments; segment++)
                    {
                        float fraction = (float)segment / segments;
                        Vector3 position = Vector3.Lerp(points[edge], points[next], fraction);
                        Vector2 offset = Vector2.Lerp(joins[edge], joins[next], fraction);
                        vertices.Add(new Vector3(position.x, 0f, position.z));
                        vertices.Add(new Vector3(position.x, 0f, position.z));
                        coordinates.Add(new Vector2(fraction, 0f));
                        coordinates.Add(new Vector2(fraction, 1f));
                        heights.Add(new Vector2(top, neighborTop));
                        heights.Add(new Vector2(top, neighborTop));
                        offsets.Add(offset);
                        offsets.Add(offset);
                        samples.Add(new Sample { source = map.Nodes[regionIndex].island, neighbor = neighbor, position = position });
                        if (segment == segments) continue;
                        int first = start + segment * 2;
                        triangles.Add(first);
                        triangles.Add(first + 2);
                        triangles.Add(first + 1);
                        triangles.Add(first + 1);
                        triangles.Add(first + 2);
                        triangles.Add(first + 3);
                    }
                }
            }
            coverage = new Color[vertices.Count];
            mesh = new Mesh { name = "Island Shore Foam Ribbons",
                indexFormat = vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.MarkDynamic();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, coordinates);
            mesh.SetUVs(1, heights);
            mesh.SetUVs(2, offsets);
            mesh.SetTriangles(triangles, 0);
            bounds = mesh.bounds;
        }

        public void Draw(MaterialPropertyBlock properties, float waterHeight, float waveHeight,
            float foamWidth, int layer)
        {
            if (mesh == null || foamWidth <= 0f) return;
            for (int index = 0; index < samples.Count; index++)
            {
                Sample sample = samples[index];
                Color value = new Color(sample.source.GetRevealAtWorldPoint(sample.position),
                    sample.neighbor != null ? sample.neighbor.GetRevealAtWorldPoint(sample.position) : 0f, 0f, 1f);
                coverage[index * 2] = value;
                coverage[index * 2 + 1] = value;
            }
            mesh.colors = coverage;
            Bounds drawBounds = bounds;
            drawBounds.center = new Vector3(bounds.center.x, waterHeight, bounds.center.z);
            drawBounds.Expand(new Vector3(Mathf.Max(1f, foamWidth) * 8f, 2f * waveHeight + 0.1f, Mathf.Max(1f, foamWidth) * 8f));
            mesh.bounds = drawBounds;
            properties.SetFloat("_WaterLevelWS", waterHeight);
            Graphics.DrawMesh(mesh, Matrix4x4.identity, material, layer, null, 0, properties,
                ShadowCastingMode.Off, false, null, LightProbeUsage.Off);
        }

        public void Clear()
        {
            if (mesh != null) DestroyOwned(mesh);
            mesh = null;
            samples.Clear();
        }

        public void Dispose()
        {
            Clear();
            DestroyOwned(material);
        }

        private static void DestroyOwned(UnityEngine.Object resource)
        {
            if (Application.isPlaying) Object.Destroy(resource);
            else Object.DestroyImmediate(resource);
        }
    }
}
