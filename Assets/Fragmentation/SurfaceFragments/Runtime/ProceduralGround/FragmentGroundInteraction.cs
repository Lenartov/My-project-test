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
            public Mesh depthMesh;
            public Mesh lineMesh;
        }

        [SerializeField] private FragmentGroundGenerator generator;
        [SerializeField] private IsometricCameraController cameraControls;
        [SerializeField] private Shader outlineShader;
        [SerializeField, ColorUsage(true, true)] private Color outlineColor = new Color(0.15f, 0.85f, 1f, 1f);
        [SerializeField, Min(0f)] private float outlineIntensity = 2f;
        [SerializeField, Min(0.1f)] private float lineWidth = 4f;

        private readonly List<Surface> surfaces = new List<Surface>();
        private FragmentIslandMap cachedMap;
        private Camera viewCamera;
        private GameObject highlightRoot;
        private MeshFilter depthFilter;
        private MeshFilter lineFilter;
        private Material depthMaterial;
        private Material lineMaterial;
        private Vector2 pressPosition;
        private int pressedRegion = -1;
        private int hoveredRegion = -1;

        private void OnEnable()
        {
            if (!Application.IsPlaying(gameObject)) return;
            if (generator == null || cameraControls == null || outlineShader == null)
                throw new InvalidOperationException("Assign the ground generator, camera controls and hover outline shader.");
            viewCamera = cameraControls.GetComponent<Camera>();
            depthMaterial = new Material(outlineShader) { name = "Ground Hover Depth", renderQueue = 3000 };
            depthMaterial.SetFloat("_ZWrite", 1f);
            depthMaterial.SetFloat("_ColorMask", 0f);
            depthMaterial.SetFloat("_Cull", (float)CullMode.Back);
            depthMaterial.SetFloat("_LineWidth", 0f);
            lineMaterial = new Material(outlineShader) { name = "Ground Hover Lines", renderQueue = 3001 };
            // Draw after opaque terrain; a colorless solid hides the hovered prism's own rear edges.
            highlightRoot = new GameObject("Ground Hover Outline");
            highlightRoot.transform.SetParent(generator.transform, false);
            highlightRoot.SetActive(false);
            depthFilter = CreateRenderer("Occlusion", depthMaterial);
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

        private void LateUpdate()
        {
            if (!ReferenceEquals(cachedMap, generator.GeneratedMap)) RebuildSurfaces();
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
                    if (cachedMap.CanCloseIsland(id)) cachedMap.CloseIsland(id);
                    else if (cachedMap.CanOpenIsland(id)) generator.OpenRegion(id);
                }
            }

            bool show = region >= 0;
            if (show)
            {
                if (hoveredRegion != region)
                {
                    depthFilter.sharedMesh = surfaces[region].depthMesh;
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
                    top = region.elevation, bottom = region.template == null ? bottom : region.prefabBottom };
                surface.pieces.AddRange(region.pieces);
                surface.boundary.AddRange(region.boundary);
                BuildMeshes(surface);
                surfaces.Add(surface);
            }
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

        private static void BuildMeshes(Surface surface)
        {
            List<Vector3> solid = new List<Vector3>();
            List<int> triangles = new List<int>();
            foreach (List<FragmentGroundPolygon.Vertex> piece in surface.pieces)
            {
                int first = solid.Count;
                int count = piece.Count;
                foreach (FragmentGroundPolygon.Vertex vertex in piece) solid.Add(new Vector3(vertex.point.x, surface.top, vertex.point.y));
                foreach (FragmentGroundPolygon.Vertex vertex in piece) solid.Add(new Vector3(vertex.point.x, surface.bottom, vertex.point.y));
                for (int index = 1; index + 1 < count; index++)
                {
                    AddTriangle(triangles, first, first + index, first + index + 1);
                    AddTriangle(triangles, first + count, first + count + index + 1, first + count + index);
                }
            }
            List<Vector3> lines = new List<Vector3>();
            List<Vector3> otherEnds = new List<Vector3>();
            List<Vector2> sides = new List<Vector2>();
            List<int> lineIndices = new List<int>();
            List<Vector2> corners = new List<Vector2>();
            foreach (FragmentGroundLayout.Edge edge in surface.boundary)
            {
                int first = solid.Count;
                Vector3 a = new Vector3(edge.start.x, surface.top, edge.start.y);
                Vector3 b = new Vector3(edge.end.x, surface.top, edge.end.y);
                Vector3 lowA = new Vector3(edge.start.x, surface.bottom, edge.start.y);
                Vector3 lowB = new Vector3(edge.end.x, surface.bottom, edge.end.y);
                solid.Add(a);
                solid.Add(b);
                solid.Add(lowA);
                solid.Add(lowB);
                AddTriangle(triangles, first + 2, first + 3, first + 1);
                AddTriangle(triangles, first + 2, first + 1, first);
                AddEdge(a, b, lines, otherEnds, sides, lineIndices);
                AddEdge(lowA, lowB, lines, otherEnds, sides, lineIndices);
                bool duplicate = false;
                foreach (Vector2 corner in corners)
                    if ((corner - edge.start).sqrMagnitude < 0.00000001f) { duplicate = true; break; }
                if (!duplicate)
                {
                    corners.Add(edge.start);
                    bool straight = false;
                    foreach (FragmentGroundLayout.Edge previous in surface.boundary)
                        if ((previous.end - edge.start).sqrMagnitude < 0.00000001f &&
                            Vector2.Dot((previous.end - previous.start).normalized, (edge.end - edge.start).normalized) > 0.999999f)
                        { straight = true; break; }
                    if (!straight) AddEdge(a, lowA, lines, otherEnds, sides, lineIndices);
                }
            }
            surface.depthMesh = new Mesh { name = surface.id + " Hover Depth",
                indexFormat = solid.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            surface.depthMesh.SetVertices(solid);
            surface.depthMesh.SetTriangles(triangles, 0);
            surface.lineMesh = new Mesh { name = surface.id + " Hover Edges",
                indexFormat = lines.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            surface.lineMesh.SetVertices(lines);
            surface.lineMesh.SetUVs(0, otherEnds);
            surface.lineMesh.SetUVs(1, sides);
            surface.lineMesh.SetTriangles(lineIndices, 0);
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
                DestroyOwned(surface.depthMesh);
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
            if (depthMaterial != null) DestroyOwned(depthMaterial);
            if (lineMaterial != null) DestroyOwned(lineMaterial);
        }

        private static void DestroyOwned(UnityEngine.Object resource)
        {
            if (Application.isPlaying) Destroy(resource);
            else DestroyImmediate(resource);
        }
    }
}
