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
            public readonly List<Vector2> outline = new List<Vector2>();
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
                Surface surface = new Surface { id = cachedMap.Nodes[index].id,
                    top = cachedMap.Nodes[index].island.transform.localPosition.y, bottom = bottom };
                surface.outline.AddRange(generator.GetRegionOutline(index));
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
                    if (top >= 0f && top < nearest && Contains(surface.outline, ray.GetPoint(top)))
                    { nearest = top; selected = index; }
                    if (bottom >= 0f && bottom < nearest && Contains(surface.outline, ray.GetPoint(bottom)))
                    { nearest = bottom; selected = index; }
                }
                for (int edge = 0; edge < surface.outline.Count; edge++)
                {
                    Vector2 a = surface.outline[edge];
                    Vector2 b = surface.outline[(edge + 1) % surface.outline.Count];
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

        private static bool Contains(List<Vector2> outline, Vector3 point)
        {
            Vector2 location = new Vector2(point.x, point.z);
            for (int edge = 0; edge < outline.Count; edge++)
                if (Vector2.Dot(FragmentGroundPolygon.Outward(outline[edge], outline[(edge + 1) % outline.Count]),
                    location - outline[edge]) > 0.00001f) return false;
            return true;
        }

        private static void BuildMeshes(Surface surface)
        {
            int count = surface.outline.Count;
            List<Vector3> solid = new List<Vector3>(count * 2);
            foreach (Vector2 point in surface.outline) solid.Add(new Vector3(point.x, surface.top, point.y));
            foreach (Vector2 point in surface.outline) solid.Add(new Vector3(point.x, surface.bottom, point.y));
            List<int> triangles = new List<int>();
            for (int index = 1; index + 1 < count; index++)
            {
                AddTriangle(triangles, 0, index, index + 1);
                AddTriangle(triangles, count, count + index + 1, count + index);
            }
            List<Vector3> lines = new List<Vector3>();
            List<Vector3> otherEnds = new List<Vector3>();
            List<Vector2> sides = new List<Vector2>();
            List<int> lineIndices = new List<int>();
            for (int index = 0; index < count; index++)
            {
                int next = (index + 1) % count;
                AddTriangle(triangles, count + index, count + next, next);
                AddTriangle(triangles, count + index, next, index);
                AddEdge(solid[index], solid[next], lines, otherEnds, sides, lineIndices);
                AddEdge(solid[count + index], solid[count + next], lines, otherEnds, sides, lineIndices);
                AddEdge(solid[index], solid[count + index], lines, otherEnds, sides, lineIndices);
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
