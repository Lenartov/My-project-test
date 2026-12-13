using System;
using System.Collections.Generic;
using RealtimeCardPrototype;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace SurfaceFragments
{
    [DisallowMultipleComponent]
    public sealed class FragmentGroundInteraction : MonoBehaviour
    {
        private sealed class Surface
        {
            public string id;
            public readonly List<List<FragmentGroundPolygon.Vertex>> pieces = new List<List<FragmentGroundPolygon.Vertex>>();
            public readonly List<FragmentGroundLayout.Edge> boundary = new List<FragmentGroundLayout.Edge>();
            public float top;
            public float bottom;
            public Mesh lineMesh;
        }

        [SerializeField] private FragmentGroundGenerator generator;
        [SerializeField] private IsometricCameraController cameraControls;
        [SerializeField] private Shader outlineShader;
        [SerializeField, ColorUsage(true, true)] private Color outlineColor = new Color(0.15f, 0.85f, 1f, 1f);
        [SerializeField, Min(0f)] private float outlineIntensity = 2f;
        [SerializeField, Min(0.1f)] private float lineWidth = 4f;
        [SerializeField, Min(0f), Tooltip("Smoothing distance along the perimeter in generator-local units. Larger values remove small spikes and round the whole outline; 0 keeps exact corners.")]
        private float outlineRoundingRadius = 2f;

        private readonly List<Surface> surfaces = new List<Surface>();
        private FragmentIslandMap cachedMap;
        private Camera viewCamera;
        private GameObject highlightRoot;
        private MeshFilter lineFilter;
        private Material lineMaterial;
        private float cachedRoundingRadius;
        private Vector2 pressPosition;
        private int pressedRegion = -1;
        private int hoveredRegion = -1;

        private void OnEnable()
        {
            if (!Application.IsPlaying(gameObject)) return;
            if (generator == null || cameraControls == null || outlineShader == null)
                throw new InvalidOperationException("Assign the ground generator, camera controls and hover outline shader.");
            viewCamera = cameraControls.GetComponent<Camera>();
            lineMaterial = new Material(outlineShader) { name = "Ground Hover Lines", renderQueue = 3001 };
            highlightRoot = new GameObject("Ground Hover Outline");
            highlightRoot.transform.SetParent(generator.transform, false);
            highlightRoot.SetActive(false);
            lineFilter = CreateRenderer("Contour", lineMaterial);
        }

        private MeshFilter CreateRenderer(string objectName, Material material)
        {
            GameObject child = new GameObject(objectName);
            child.layer = generator.gameObject.layer;
            child.transform.SetParent(highlightRoot.transform, false);
            MeshFilter filter = child.AddComponent<MeshFilter>();
            MeshRenderer renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return filter;
        }

        internal IsometricCameraController CameraControls => cameraControls;
        public event Action<string> Opening;
        public string HoveredId { get; private set; }

        private void LateUpdate()
        {
            if (!ReferenceEquals(cachedMap, generator.GeneratedMap)) RebuildSurfaces();
            else if (cachedMap != null && cachedRoundingRadius != outlineRoundingRadius) RebuildOutlines();
            Mouse mouse = Mouse.current;
            if (cachedMap == null || mouse == null || !Application.isFocused || !cameraControls.isActiveAndEnabled)
            {
                CancelPointer();
                return;
            }
            Vector2 position = mouse.position.ReadValue();
            bool blocked = !viewCamera.pixelRect.Contains(position) ||
                EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            if (blocked) { CancelPointer(); return; }

            Ray worldRay = viewCamera.ScreenPointToRay(position);
            Ray localRay = new Ray(generator.transform.InverseTransformPoint(worldRay.origin),
                generator.transform.InverseTransformVector(worldRay.direction));
            int region = PickRegion(localRay);
            bool navigating = cameraControls.IsDragging || mouse.middleButton.isPressed;
            if (mouse.leftButton.wasPressedThisFrame && !navigating)
            {
                pressedRegion = region;
                pressPosition = position;
            }
            float threshold = cameraControls.DragThreshold;
            if (navigating || (position - pressPosition).sqrMagnitude > threshold * threshold && mouse.leftButton.isPressed)
                pressedRegion = -1;
            if (mouse.leftButton.wasReleasedThisFrame)
            {
                bool click = !navigating && region >= 0 && region == pressedRegion &&
                    (position - pressPosition).sqrMagnitude <= threshold * threshold;
                pressedRegion = -1;
                if (click)
                {
                    string id = surfaces[region].id;
                    if (cachedMap.GetVisibility(id) == FragmentMapVisibility.Preview && cachedMap.CanOpenIsland(id))
                    {
                        if (cachedMap.OpenIsland(id)) Opening?.Invoke(id);
                        if (!isActiveAndEnabled) return;
                    }
                }
            }

            HoveredId = !navigating && region >= 0 ? surfaces[region].id : null;
            bool show = region >= 0;
            if (show)
            {
                if (hoveredRegion != region)
                {
                    lineFilter.sharedMesh = surfaces[region].lineMesh;
                }
                lineMaterial.SetColor("_Color", outlineColor);
                lineMaterial.SetFloat("_Intensity", outlineIntensity);
                lineMaterial.SetFloat("_LineWidth", lineWidth);
            }
            hoveredRegion = show ? region : -1;
            highlightRoot.SetActive(show);
        }

        private void RebuildSurfaces()
        {
            CancelPointer();
            ReleaseSurfaces();
            cachedMap = generator.GeneratedMap;
            if (cachedMap == null) return;
            float bottom = generator.GeneratedBottom;
            for (int index = 0; index < cachedMap.Nodes.Count; index++)
            {
                FragmentGroundLayout.Region region = generator.GeneratedLayout.regions[index];
                Surface surface = new Surface { id = cachedMap.Nodes[index].id,
                    top = region.elevation, bottom = region.template == null ? bottom :
                        region.meshPieces != null ? Mathf.Min(bottom, region.prefabBottom) : region.prefabBottom };
                surface.pieces.AddRange(region.pieces);
                surface.boundary.AddRange(region.boundary);
                surfaces.Add(surface);
            }
            RebuildOutlines();
        }

        private void RebuildOutlines()
        {
            foreach (Surface surface in surfaces)
            {
                if (surface.lineMesh != null) DestroyOwned(surface.lineMesh);
                BuildOutline(surface, outlineRoundingRadius, generator.GeneratedLayout.Epsilon * 4f);
            }
            cachedRoundingRadius = outlineRoundingRadius;
            hoveredRegion = -1;
        }

        private int PickRegion(Ray ray)
        {
            int selected = -1;
            float nearest = float.PositiveInfinity;
            for (int index = 0; index < surfaces.Count; index++)
            {
                Surface surface = surfaces[index];
                if (Mathf.Abs(ray.direction.y) > 0.000001f)
                {
                    float top = (surface.top - ray.origin.y) / ray.direction.y;
                    float bottom = (surface.bottom - ray.origin.y) / ray.direction.y;
                    if (top >= 0f && top < nearest && Contains(surface, ray.GetPoint(top)))
                    { nearest = top; selected = index; }
                    if (bottom >= 0f && bottom < nearest && Contains(surface, ray.GetPoint(bottom)))
                    { nearest = bottom; selected = index; }
                }
                foreach (FragmentGroundLayout.Edge edge in surface.boundary)
                {
                    Vector2 a = edge.start;
                    Vector2 b = edge.end;
                    Vector2 normal = FragmentGroundPolygon.Outward(a, b);
                    float denominator = normal.x * ray.direction.x + normal.y * ray.direction.z;
                    if (Mathf.Abs(denominator) < 0.000001f) continue;
                    float distance = (normal.x * (a.x - ray.origin.x) + normal.y * (a.y - ray.origin.z)) / denominator;
                    if (distance < 0f || distance >= nearest) continue;
                    Vector3 point = ray.GetPoint(distance);
                    float projection = Vector2.Dot(new Vector2(point.x, point.z) - a, b - a) / (b - a).sqrMagnitude;
                    if (point.y >= surface.bottom && point.y <= surface.top && projection >= 0f && projection <= 1f)
                    { nearest = distance; selected = index; }
                }
            }
            return selected;
        }

        private static bool Contains(Surface surface, Vector3 point)
        {
            Vector2 location = new Vector2(point.x, point.z);
            foreach (List<FragmentGroundPolygon.Vertex> piece in surface.pieces)
                if (FragmentGroundPolygon.Contains(piece, location, 0.00001f)) return true;
            return false;
        }

        private static void BuildOutline(Surface surface, float radius, float epsilon)
        {
            List<Vector3> lines = new List<Vector3>();
            List<Vector3> otherEnds = new List<Vector3>();
            List<Vector2> sides = new List<Vector2>();
            List<int> lineIndices = new List<int>();
            foreach (List<Vector2> loop in TracePerimeters(surface, epsilon))
            {
                List<Vector2> rounded = SmoothPerimeter(loop, radius, epsilon);
                for (int index = 0; index < rounded.Count; index++)
                {
                    Vector2 a = rounded[index];
                    Vector2 b = rounded[(index + 1) % rounded.Count];
                    if ((a - b).sqrMagnitude <= epsilon * epsilon) continue;
                    AddEdge(new Vector3(a.x, surface.top, a.y), new Vector3(b.x, surface.top, b.y),
                        lines, otherEnds, sides, lineIndices);
                }
            }
            surface.lineMesh = new Mesh { name = surface.id + " Hover Top Outline",
                indexFormat = lines.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            surface.lineMesh.SetVertices(lines);
            surface.lineMesh.SetUVs(0, otherEnds);
            surface.lineMesh.SetUVs(1, sides);
            surface.lineMesh.SetTriangles(lineIndices, 0);
        }

        private static List<Vector2> SmoothPerimeter(List<Vector2> loop, float radius, float epsilon)
        {
            if (radius <= epsilon) return loop;
            // Resampling by distance makes the filter independent of short source edges.
            // A fixed display budget keeps stronger rounding from adding geometry.
            const int sampleCount = 192;
            double perimeter = 0d;
            double[] lengths = new double[loop.Count];
            for (int index = 0; index < loop.Count; index++)
            {
                lengths[index] = Vector2.Distance(loop[index], loop[(index + 1) % loop.Count]);
                perimeter += lengths[index];
            }
            double[] sampleX = new double[sampleCount];
            double[] sampleY = new double[sampleCount];
            double centerX = 0d;
            double centerY = 0d;
            int edge = 0;
            double traversed = 0d;
            for (int index = 0; index < sampleCount; index++)
            {
                double distance = perimeter * index / sampleCount;
                while (edge + 1 < loop.Count && distance > traversed + lengths[edge])
                {
                    traversed += lengths[edge];
                    edge++;
                }
                double t = (distance - traversed) / lengths[edge];
                Vector2 a = loop[edge];
                Vector2 b = loop[(edge + 1) % loop.Count];
                sampleX[index] = a.x + ((double)b.x - a.x) * t;
                sampleY[index] = a.y + ((double)b.y - a.y) * t;
                centerX += sampleX[index] / sampleCount;
                centerY += sampleY[index] / sampleCount;
            }
            for (int index = 0; index < sampleCount; index++)
            {
                sampleX[index] -= centerX;
                sampleY[index] -= centerY;
            }

            double concentration = perimeter / (2d * Math.PI * radius);
            concentration *= concentration;
            double[] weights = new double[sampleCount];
            for (int index = 0; index < sampleCount; index++)
            {
                double cosine = Math.Cos(2d * Math.PI * index / sampleCount);
                if (concentration >= 1d)
                {
                    weights[index] = Math.Exp(concentration * (cosine - 1d));
                }
                else
                {
                    // Remove the constant kernel term and factor out its scale. At very large
                    // radii this approaches the first harmonic instead of collapsing numerically.
                    double x = concentration * cosine;
                    weights[index] = Math.Abs(x) < 0.001d
                        ? cosine * (1d + x * (0.5d + x * (1d / 6d + x / 24d)))
                        : (Math.Exp(x) - 1d) / concentration;
                }
            }
            double[] smoothX = new double[sampleCount];
            double[] smoothY = new double[sampleCount];
            for (int index = 0; index < sampleCount; index++)
                for (int offset = 0; offset < sampleCount; offset++)
                {
                    int source = index + offset;
                    if (source >= sampleCount) source -= sampleCount;
                    smoothX[index] += weights[offset] * sampleX[source];
                    smoothY[index] += weights[offset] * sampleY[source];
                }

            double originalArea = 0d;
            for (int index = 0; index < loop.Count; index++)
            {
                Vector2 a = loop[index];
                Vector2 b = loop[(index + 1) % loop.Count];
                originalArea += ((double)a.x - centerX) * ((double)b.y - centerY) -
                    ((double)b.x - centerX) * ((double)a.y - centerY);
            }
            double smoothArea = 0d;
            for (int index = 0; index < sampleCount; index++)
            {
                int next = (index + 1) % sampleCount;
                smoothArea += smoothX[index] * smoothY[next] - smoothX[next] * smoothY[index];
            }
            double scale = Math.Sqrt(Math.Abs(originalArea / smoothArea));
            List<Vector2> result = new List<Vector2>(sampleCount);
            for (int index = 0; index < sampleCount; index++)
                result.Add(new Vector2((float)(centerX + smoothX[index] * scale), (float)(centerY + smoothY[index] * scale)));
            return result;
        }

        private static List<List<Vector2>> TracePerimeters(Surface surface, float epsilon)
        {
            List<Vector2> vertices = new List<Vector2>();
            List<Vector2Int> edges = new List<Vector2Int>();
            foreach (FragmentGroundLayout.Edge edge in surface.boundary)
            {
                int start = WeldOutlineVertex(vertices, edge.start, epsilon);
                int end = WeldOutlineVertex(vertices, edge.end, epsilon);
                if (start != end) edges.Add(new Vector2Int(start, end));
            }
            List<List<Vector2>> loops = new List<List<Vector2>>();
            bool[] visited = new bool[edges.Count];
            for (int start = 0; start < edges.Count; start++)
            {
                if (visited[start]) continue;
                List<Vector2> loop = new List<Vector2>();
                int current = start;
                do
                {
                    visited[current] = true;
                    Vector2Int edge = edges[current];
                    loop.Add(vertices[edge.x]);
                    Vector2 incoming = (vertices[edge.y] - vertices[edge.x]).normalized;
                    int next = -1;
                    float bestTurn = float.PositiveInfinity;
                    for (int index = 0; index < edges.Count; index++)
                    {
                        if (edges[index].x != edge.y || visited[index] && index != start) continue;
                        Vector2 outgoing = (vertices[edges[index].y] - vertices[edges[index].x]).normalized;
                        float turn = Mathf.Atan2(incoming.x * outgoing.y - incoming.y * outgoing.x, Vector2.Dot(incoming, outgoing));
                        if (turn < bestTurn) { bestTurn = turn; next = index; }
                    }
                    if (next < 0) throw new InvalidOperationException("Hover perimeter must be closed: " + surface.id);
                    current = next;
                }
                while (current != start);
                bool simplified = true;
                while (simplified && loop.Count > 3)
                {
                    simplified = false;
                    for (int index = 0; index < loop.Count; index++)
                    {
                        Vector2 a = loop[(index + loop.Count - 1) % loop.Count];
                        Vector2 b = loop[index];
                        Vector2 c = loop[(index + 1) % loop.Count];
                        Vector2 incoming = b - a;
                        Vector2 outgoing = c - b;
                        if (Vector2.Dot(incoming, outgoing) <= 0f) continue;
                        float distance = Mathf.Abs(incoming.x * outgoing.y - incoming.y * outgoing.x) / (c - a).magnitude;
                        if (distance > epsilon) continue;
                        loop.RemoveAt(index);
                        simplified = true;
                        break;
                    }
                }
                if (loop.Count >= 3) loops.Add(loop);
            }
            return loops;
        }

        private static int WeldOutlineVertex(List<Vector2> vertices, Vector2 point, float epsilon)
        {
            // Weld only display vertices; terrain boundaries and picking retain their original coordinates.
            for (int index = 0; index < vertices.Count; index++)
                if ((vertices[index] - point).sqrMagnitude <= epsilon * epsilon) return index;
            vertices.Add(point);
            return vertices.Count - 1;
        }

        private static void AddEdge(Vector3 start, Vector3 end, List<Vector3> vertices, List<Vector3> otherEnds,
            List<Vector2> sides, List<int> indices)
        {
            int first = vertices.Count;
            vertices.Add(start);
            vertices.Add(start);
            vertices.Add(end);
            vertices.Add(end);
            otherEnds.Add(end);
            otherEnds.Add(end);
            otherEnds.Add(start);
            otherEnds.Add(start);
            sides.Add(new Vector2(-1f, 1f));
            sides.Add(new Vector2(1f, 1f));
            sides.Add(new Vector2(-1f, -1f));
            sides.Add(new Vector2(1f, -1f));
            AddTriangle(indices, first, first + 1, first + 2);
            AddTriangle(indices, first + 2, first + 1, first + 3);
        }

        private static void AddTriangle(List<int> indices, int a, int b, int c)
        {
            indices.Add(a);
            indices.Add(b);
            indices.Add(c);
        }

        private void CancelPointer()
        {
            HoveredId = null;
            pressedRegion = -1;
            hoveredRegion = -1;
            if (highlightRoot != null) highlightRoot.SetActive(false);
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) CancelPointer();
        }

        private void ReleaseSurfaces()
        {
            foreach (Surface surface in surfaces)
            {
                DestroyOwned(surface.lineMesh);
            }
            surfaces.Clear();
            cachedMap = null;
        }

        private void OnDisable()
        {
            CancelPointer();
            ReleaseSurfaces();
            if (highlightRoot != null) DestroyOwned(highlightRoot);
            if (lineMaterial != null) DestroyOwned(lineMaterial);
        }

        private static void DestroyOwned(UnityEngine.Object resource)
        {
            if (Application.isPlaying) Destroy(resource);
            else DestroyImmediate(resource);
        }
    }
}
