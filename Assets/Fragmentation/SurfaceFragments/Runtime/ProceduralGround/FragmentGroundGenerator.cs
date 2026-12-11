using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SurfaceFragments
{
    [DisallowMultipleComponent]
    public class FragmentGroundGenerator : MonoBehaviour
    {
        [SerializeField] private int seed = 12345;
        [SerializeField] private Vector2 fieldSize = new Vector2(32f, 24f);
        [SerializeField, Min(1)] private int regionCount = 12;
        [SerializeField, Range(0f, 1f), Tooltip("Zero gives orderly Voronoi cells; one strongly jitters their seed positions.")]
        private float shapeIrregularity = 0.7f;
        [SerializeField, Min(0f), Tooltip("Rounds only the four outer map corners in generator-local units. Zero keeps a rectangular map. Lakes and internal tile borders are unchanged.")]
        private float mapCornerRadius = 2f;
        [SerializeField, Tooltip("Finite positive fragment size. Smaller values increase runtime generation cost and geometry density.")]
        private float fragmentSize = 0.8f;
        [SerializeField, Min(0.001f)] private float baseThickness = 1.6f;
        [SerializeField, Min(0)] private int heightLevels = 1;
        [SerializeField, Min(0.001f)] private float heightStep = 0.6f;
        [SerializeField, Range(0f, 1f), Tooltip("Chance for an entire region to move above or below the shared ground level.")]
        private float heightChangeChance = 0.15f;
        [SerializeField, Tooltip("Regions at or below this local height are omitted from geometry, graph and picking. Set water height separately.")]
        private float voidHeightThreshold = -0.6f;
        [SerializeField] private FragmentGroundIslandCatalog islandCatalog;
        [SerializeField, Min(0f)] private float bevelWidth = 0.12f;
        [SerializeField, Tooltip("Assign both materials to control terrain appearance through persistent material assets. Use Surface Fragments/URP Reveal.")]
        private Material grassMaterial;
        [SerializeField] private Material soilMaterial;
        [SerializeField] private Color grassColor = new Color(0.3f, 0.48f, 0.18f);
        [SerializeField] private Color soilColor = new Color(0.32f, 0.21f, 0.12f);
        [SerializeField, Min(0.001f)] private float textureScale = 0.6f;
        [SerializeField] private Shader revealShader;
        [SerializeField] private FragmentRevealSettings revealSettings = new FragmentRevealSettings();
        [SerializeField] private bool generateOnStart = true;
        [SerializeField] private bool showAllOnStart = true;
        [SerializeField] private Camera viewCamera;

        private GameObject generatedRoot;
        private List<UnityEngine.Object> generatedResources = new List<UnityEngine.Object>();
        private FragmentGroundLayout generatedLayout;

        public FragmentIslandMap GeneratedMap { get; private set; }
        internal FragmentGroundLayout GeneratedLayout => generatedLayout;
        public int GeneratedFragmentCount { get; private set; }
        public int GeneratedVertexCount { get; private set; }
        public int GeneratedAuthoredIslandCount => generatedLayout == null ? 0 : generatedLayout.PlacedIslandCount;
        public Vector2 GeneratedFieldSize
        {
            get
            {
                if (generatedLayout == null) throw new InvalidOperationException("Generate the field before reading its dimensions.");
                return generatedLayout.size;
            }
        }
        public float GeneratedBottom
        {
            get { RequireMap(); return generatedLayout.bottom; }
        }

        protected void Start()
        {
            if (generateOnStart && GeneratedMap == null) GenerateField();
        }

        protected void OnDestroy() => ReleaseGeneratedField();

        public virtual void ValidateSettings()
        {
            if ((grassMaterial == null) != (soilMaterial == null))
                throw new ArgumentException("Assign both Grass Material and Soil Material, or leave both empty for legacy vertex colors.");
            if (grassMaterial != null && (grassMaterial.shader.name != "Surface Fragments/URP Reveal" || soilMaterial.shader.name != "Surface Fragments/URP Reveal"))
                throw new ArgumentException("Ground materials must use the Surface Fragments/URP Reveal shader to support animation.");
            if (!float.IsFinite(mapCornerRadius) || mapCornerRadius < 0f)
                throw new ArgumentOutOfRangeException(nameof(mapCornerRadius), "Use a finite nonnegative map corner radius.");
            if (!float.IsFinite(voidHeightThreshold))
                throw new ArgumentOutOfRangeException(nameof(voidHeightThreshold), "Use a finite void height threshold.");
            if (!float.IsFinite(fieldSize.x) || !float.IsFinite(fieldSize.y) || fieldSize.x <= 0f || fieldSize.y <= 0f ||
                !float.IsFinite(fragmentSize) || fragmentSize <= 0f || !float.IsFinite(baseThickness) || baseThickness <= 0f ||
                !float.IsFinite(heightStep) || heightStep <= 0f || !float.IsFinite(heightChangeChance) || heightChangeChance < 0f || heightChangeChance > 1f ||
                !float.IsFinite(shapeIrregularity) || shapeIrregularity < 0f || shapeIrregularity > 1f ||
                !float.IsFinite(bevelWidth) || bevelWidth < 0f || !float.IsFinite(textureScale) || textureScale <= 0f ||
                regionCount < 1 || heightLevels < 0)
                throw new ArgumentException("Use finite positive dimensions, fragment size, thickness, height step and texture scale; shape irregularity and height chance must be in [0, 1], region count positive, levels and bevel nonnegative.");
            double width = Math.Ceiling((double)fieldSize.x / fragmentSize);
            double depth = Math.Ceiling((double)fieldSize.y / fragmentSize);
            if (width >= int.MaxValue || depth >= int.MaxValue ||
                !float.IsFinite(baseThickness + 2f * heightLevels * heightStep) ||
                (baseThickness + 2d * heightLevels * heightStep) / fragmentSize >= int.MaxValue)
                throw new ArgumentException("The requested fragment coordinates/layers exceed integer indexing limits. Increase Fragment Size or reduce field dimensions/heights.");
            if (revealShader == null || revealShader.name != "Surface Fragments/URP Reveal")
                throw new ArgumentException("Assign the Surface Fragments/URP Reveal shader.");
        }

        public virtual double EstimateVertices()
        {
            ValidateSettings();
            double cells = Math.Ceiling((double)fieldSize.x / fragmentSize) * Math.Ceiling((double)fieldSize.y / fragmentSize);
            double boundaryCells = 6d * regionCount * Math.Sqrt(cells / regionCount) + regionCount * 6d;
            double layers = Math.Ceiling((baseThickness + 2d * heightLevels * heightStep) / fragmentSize);
            return (cells + boundaryCells) * layers * 40d;
        }

        internal int LayoutSeed => seed;
        internal int LayoutRegionCount => regionCount;
        internal float LayoutFragmentSize => fragmentSize;
        internal float LayoutThickness => baseThickness;
        internal FragmentGroundIslandCatalog LayoutCatalog => islandCatalog;

        internal virtual FragmentGroundLayout CreateLayout()
        {
            return new FragmentGroundLayout(seed, fieldSize, fragmentSize, regionCount,
                shapeIrregularity, heightLevels, heightStep, heightChangeChance, baseThickness, voidHeightThreshold, islandCatalog, mapCornerRadius);
        }

        [ContextMenu("Generate Field (Play Mode)")]
        public void GenerateField()
        {
            RequirePlayMode();
            ValidateSettings();
            FragmentGroundLayout layout = CreateLayout();
            GameObject staging = new GameObject("Generated Procedural Ground");
            staging.SetActive(false);
            staging.transform.SetParent(transform, false);
            List<UnityEngine.Object> resources = new List<UnityEngine.Object>();
            int fragments = 0;
            int vertices = 0;
            try
            {
                bool useMaterialPalette = grassMaterial != null;
                Material[] materials;
                if (useMaterialPalette) materials = new[] { grassMaterial, soilMaterial };
                else
                {
                    Texture2D texture = CreateGroundTexture();
                    resources.Add(texture);
                    Material material = new Material(revealShader) { name = "Procedural Ground Reveal" };
                    resources.Add(material);
                    material.SetTexture("_BaseMap", texture);
                    material.SetColor("_BaseColor", Color.white);
                    materials = new[] { material };
                }
                List<FragmentIslandMap.Node> nodes = new List<FragmentIslandMap.Node>();
                for (int index = 0; index < layout.regions.Count; index++)
                {
                    FragmentGroundLayout.Region definition = layout.regions[index];
                    Vector3 meshOrigin = new Vector3(definition.site.x, definition.elevation, definition.site.y);
                    FragmentRevealGroup group;
                    GameObject region;
                    if (definition.template != null)
                    {
                        FragmentRevealGroup authored = Instantiate(definition.template.entry.prefab, staging.transform, false);
                        authored.name = definition.id;
                        authored.transform.localPosition = definition.RootPosition;
                        authored.transform.localRotation = Quaternion.Euler(0f, definition.yaw, 0f);
                        authored.Configure(Array.Empty<FragmentBoundaryPath>(), revealSettings);
                        authored.GetComponent<FragmentIslandPorts>().Configure(definition.ports,
                            definition.template.entry.prefab.GetComponent<FragmentIslandPorts>().Footprint);
                        nodes.Add(new FragmentIslandMap.Node { id = definition.id, island = authored });
                        if (definition.meshPieces == null) continue;
                        group = authored;
                        // Cancel prefab scale before cancelling rotation, so a nonuniform source root does not shear the apron.
                        GameObject space = new GameObject("Generated Apron Space");
                        space.transform.SetParent(authored.transform, false);
                        Vector3 scale = authored.transform.localScale;
                        space.transform.localScale = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
                        region = new GameObject("Generated Terrain Apron");
                        region.transform.SetParent(space.transform, false);
                        region.transform.localPosition = Vector3.up * (definition.elevation - definition.rootHeight);
                        region.transform.localRotation = Quaternion.Inverse(Quaternion.Euler(0f, definition.yaw, 0f));
                    }
                    else
                    {
                        region = new GameObject(layout.NodeId(index));
                        region.transform.SetParent(staging.transform, false);
                        region.transform.localPosition = layout.Center(index);
                        group = region.AddComponent<FragmentRevealGroup>();
                        group.Configure(Array.Empty<FragmentBoundaryPath>(), revealSettings);
                        region.AddComponent<FragmentIslandPorts>().Configure(definition.ports);
                        nodes.Add(new FragmentIslandMap.Node { id = layout.NodeId(index), island = group });
                    }
                    FragmentGroundMeshBuilder builder = new FragmentGroundMeshBuilder(meshOrigin,
                        grassColor, soilColor, textureScale, useMaterialPalette);
                    FragmentMeshData data = builder.Build(layout, index, fragmentSize, bevelWidth);
                    resources.Add(data.Mesh);
                    resources.Add(data);
                    fragments += data.Centers.Count;
                    vertices += data.Mesh.vertexCount;
                    region.AddComponent<FragmentRevealRenderer>().Initialize(data, materials);
                    MeshRenderer renderer = region.GetComponent<MeshRenderer>();
                    renderer.shadowCastingMode = ShadowCastingMode.On;
                    renderer.receiveShadows = true;
                }

                FragmentIslandMap map = staging.AddComponent<FragmentIslandMap>();
                map.Configure(nodes, layout.connections);
                staging.SetActive(true);
                map.InitializeMap();
                if (showAllOnStart)
                    foreach (FragmentIslandMap.Node node in nodes) map.OpenIsland(node.id, true);
                ReleaseGeneratedField();
                generatedRoot = staging;
                generatedResources = resources;
                generatedLayout = layout;
                GeneratedMap = map;
                GeneratedFragmentCount = fragments;
                GeneratedVertexCount = vertices;
                staging = null;
            }
            finally
            {
                if (staging != null)
                {
                    staging.SetActive(false);
                    DestroyOwned(staging);
                    foreach (UnityEngine.Object resource in resources) DestroyOwned(resource);
                }
            }

            if (viewCamera != null && GeneratedMap.Nodes.Count > 0) FrameField();
            if (layout.PlacedIslandCount < layout.RequestedIslandCount)
                Debug.LogWarning("Placed " + layout.PlacedIslandCount + " of " + layout.RequestedIslandCount +
                    " catalog islands. Check field dimensions, available instances and footprints.", this);
            if (layout.UnmergedRemnants > 0)
                Debug.LogWarning(layout.UnmergedRemnants + " land remnants have no open shore or suitable larger procedural neighbor; their geometry was retained.", this);
        }

        public void OpenRegion(string id, bool immediate = false)
        {
            RequireMap();
            // An isolated hidden region has no donor edge; use its leftmost polygon edge for the first opening.
            if (GeneratedMap.GetVisibility(id) == FragmentMapVisibility.Hidden)
            {
                for (int index = 0; index < GeneratedMap.Nodes.Count; index++)
                    if (GeneratedMap.Nodes[index].id == id)
                    {
                        FragmentGroundLayout.Region region = generatedLayout.regions[index];
                        FragmentGroundLayout.Edge first = null;
                        float leftmost = float.PositiveInfinity;
                        foreach (FragmentGroundLayout.Edge edge in region.boundary)
                        {
                            float middle = (edge.start.x + edge.end.x) * 0.5f;
                            if (middle < leftmost) { first = edge; leftmost = middle; }
                        }
                        Matrix4x4 inverse = region.RootMatrix.inverse;
                        GeneratedMap.Nodes[index].island.SetBoundaryPaths(new[] { new FragmentBoundaryPath
                        {
                            points = new List<Vector3> { inverse.MultiplyPoint3x4(new Vector3(first.start.x, region.elevation, first.start.y)),
                                inverse.MultiplyPoint3x4(new Vector3(first.end.x, region.elevation, first.end.y)) }
                        } });
                        break;
                    }
            }
            GeneratedMap.OpenIsland(id, immediate);
        }

        public IReadOnlyList<FragmentBoundaryPath> GetRegionBoundaryPaths(int index)
        {
            RequireMap();
            return generatedLayout.regions[index].boundaryPaths;
        }

        public void OpenAll()
        {
            RequireMap();
            foreach (FragmentIslandMap.Node node in GeneratedMap.Nodes) OpenRegion(node.id);
        }

        public void CloseAll()
        {
            RequireMap();
            foreach (FragmentIslandMap.Node node in GeneratedMap.Nodes) GeneratedMap.CloseIsland(node.id);
        }

        public void ClearField()
        {
            RequirePlayMode();
            ReleaseGeneratedField();
        }

        private void ReleaseGeneratedField()
        {
            if (generatedRoot != null)
            {
                generatedRoot.SetActive(false);
                DestroyOwned(generatedRoot);
            }
            foreach (UnityEngine.Object resource in generatedResources) DestroyOwned(resource);
            generatedResources.Clear();
            generatedRoot = null;
            generatedLayout = null;
            GeneratedMap = null;
            GeneratedFragmentCount = 0;
            GeneratedVertexCount = 0;
        }

        private static void DestroyOwned(UnityEngine.Object resource)
        {
            if (Application.isPlaying) Destroy(resource);
            else DestroyImmediate(resource);
        }

        private Texture2D CreateGroundTexture()
        {
            const int size = 32;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false, true)
                { name = "Procedural Ground Grain", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            Color[] pixels = new Color[size * size];
            System.Random random = new System.Random(seed);
            for (int index = 0; index < pixels.Length; index++)
            {
                float value = 0.9f + (float)random.NextDouble() * 0.1f;
                pixels[index] = new Color(value, value, value, 1f);
            }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private void FrameField()
        {
            Bounds bounds = new Bounds();
            bool first = true;
            float motionPadding = 1f;
            foreach (FragmentIslandMap.Node node in GeneratedMap.Nodes)
                foreach (FragmentRevealRenderer renderer in node.island.Renderers)
                {
                    Mesh mesh = renderer.Data.Mesh;
                    Vector3 scale = renderer.transform.lossyScale;
                    float maximumScale = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
                    motionPadding = Mathf.Max(motionPadding, maximumScale * (revealSettings.scatterDistance * 1.4f +
                        revealSettings.waveStrength + 2f * renderer.Data.MaximumRadius));
                    for (int corner = 0; corner < 8; corner++)
                    {
                        Vector3 local = mesh.bounds.center + Vector3.Scale(mesh.bounds.extents,
                            new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                        Vector3 world = renderer.transform.TransformPoint(local);
                        if (first) { bounds = new Bounds(world, Vector3.zero); first = false; }
                        else bounds.Encapsulate(world);
                    }
                }
            Quaternion rotation = Quaternion.Euler(52f, -25f, 0f);
            Quaternion inverseRotation = Quaternion.Inverse(rotation);
            float verticalTangent = Mathf.Tan(viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float horizontalTangent = verticalTangent * viewCamera.aspect;
            float distance = 0f;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 offset = Vector3.Scale(bounds.extents,
                    new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                Vector3 viewOffset = inverseRotation * offset;
                distance = Mathf.Max(distance, Mathf.Abs(viewOffset.x) * 1.15f / horizontalTangent - viewOffset.z,
                    Mathf.Abs(viewOffset.y) * 1.15f / verticalTangent - viewOffset.z,
                    viewCamera.nearClipPlane + motionPadding - viewOffset.z);
            }
            // Fit every corner using its own depth, keeping the camera as close as the perspective frustum allows.
            viewCamera.orthographic = false;
            viewCamera.transform.SetPositionAndRotation(bounds.center - rotation * Vector3.forward * distance, rotation);
        }

        private void RequireMap()
        {
            RequirePlayMode();
            if (GeneratedMap == null) throw new InvalidOperationException("Generate the field before controlling its regions.");
        }

        private void RequirePlayMode()
        {
            if (!Application.IsPlaying(gameObject) || !isActiveAndEnabled)
                throw new InvalidOperationException("Ground generation and playback require an enabled component in Play Mode.");
        }
    }
}
