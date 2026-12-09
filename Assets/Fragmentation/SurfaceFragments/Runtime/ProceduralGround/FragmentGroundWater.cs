using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SurfaceFragments
{
    [DisallowMultipleComponent]
    public sealed class FragmentGroundWater : MonoBehaviour
    {
        [SerializeField] private FragmentGroundGenerator generator;
        [SerializeField] private Camera viewCamera;
        [SerializeField] private Shader waterShader;
        [SerializeField] private Shader shorelineShader;
        [Header("Surface")]
        [SerializeField, Tooltip("Water level relative to this water object's transform. Align its base with the terrain root to share elevation units.")]
        private float waterLevel = -0.35f;
        [SerializeField, Min(0f)] private float oceanPadding = 120f;
        [SerializeField, Tooltip("Positive grid spacing for the animated surface, independent of terrain fragment size.")]
        private float meshSpacing = 1.5f;
        [SerializeField, Min(0f)] private float waveHeight = 0.09f;
        [SerializeField, Min(0f)] private float waveSpeed = 1.1f;
        [Header("Color and Refraction")]
        [SerializeField] private Color shallowColor = new Color(0.1f, 0.55f, 0.52f, 0.6f);
        [SerializeField] private Color deepColor = new Color(0.03f, 0.34f, 0.42f, 0.9f);
        [SerializeField, Min(0f)] private float depthRange = 4f;
        [SerializeField, Min(0f)] private float refractionStrength = 0.003f;
        [Header("Foam and Highlights")]
        [SerializeField, ColorUsage(true, true)] private Color foamColor = new Color(1f, 0.98f, 0.87f, 1f);
        [SerializeField, Min(0f), Tooltip("World-space shoreline width; zero disables shore/contact foam.")]
        private float foamWidth = 0.85f;
        [SerializeField, Min(0f)] private float surfaceScale = 0.4f;
        [SerializeField, Range(0f, 1f)] private float patternChaos = 0.85f;
        [SerializeField, Range(0f, 1f)] private float waveFoamStrength = 0.6f;
        [SerializeField, Min(0f), Tooltip("Light patterns on a visible submerged floor. White surface crests use Wave Foam Strength.")]
        private float causticStrength = 0.2f;
        [SerializeField, Min(0f), Tooltip("Sun glint depends on viewing and light angles. This does not control shore foam.")]
        private float specularStrength = 0.8f;

        private FragmentIslandMap cachedMap;
        private GameObject surface;
        private Mesh mesh;
        private MeshRenderer surfaceRenderer;
        private Material material;
        private MaterialPropertyBlock properties;
        private UniversalAdditionalCameraData cameraData;
        private CameraOverrideOption originalDepthOption;
        private CameraOverrideOption originalColorOption;
        private float builtPadding;
        private float builtSpacing;
        private Vector2 builtFieldSize;
        private bool parametersDirty = true;
        private FragmentGroundShoreline shoreline;
        private Matrix4x4 shorelineMatrix;

        private void OnEnable()
        {
            if (!Application.IsPlaying(gameObject)) return;
            if (generator == null || viewCamera == null || waterShader == null || shorelineShader == null)
                throw new InvalidOperationException("Assign the ground generator, view camera, water shader and shoreline shader.");
            ValidateSettings();
            cameraData = viewCamera.GetComponent<UniversalAdditionalCameraData>();
            if (cameraData == null) throw new InvalidOperationException("Stylized water requires a URP camera with UniversalAdditionalCameraData.");
            originalDepthOption = cameraData.requiresDepthOption;
            originalColorOption = cameraData.requiresColorOption;
            cameraData.requiresDepthOption = CameraOverrideOption.On;
            cameraData.requiresColorOption = CameraOverrideOption.On;
            material = new Material(waterShader) { name = "Stylized Island Water" };
            shoreline = new FragmentGroundShoreline(shorelineShader);
            properties = new MaterialPropertyBlock();
            parametersDirty = true;
        }

        private void OnValidate() => parametersDirty = true;

        private void LateUpdate()
        {
            if (!ReferenceEquals(cachedMap, generator.GeneratedMap))
            {
                if (generator.GeneratedMap == null)
                {
                    ReleaseSurface();
                    shoreline.Clear();
                }
                else
                {
                    if (surface == null || builtFieldSize != generator.GeneratedFieldSize) RebuildWater();
                    else
                    {
                        cachedMap = generator.GeneratedMap;
                        shoreline.Rebuild(generator);
                        shorelineMatrix = generator.transform.localToWorldMatrix;
                    }
                }
            }
            if (surface != null && (builtPadding != oceanPadding || builtSpacing != meshSpacing)) RebuildWater();
            if (surface != null)
            {
                if (parametersDirty)
                {
                    ValidateSettings();
                    parametersDirty = false;
                }
                // Keep the live Inspector as the source of truth, including changes while the game is running.
                surface.transform.localPosition = new Vector3(0f, waterLevel, 0f);
                properties.SetColor("_ShallowColor", shallowColor);
                properties.SetColor("_DeepColor", deepColor);
                properties.SetColor("_FoamColor", foamColor);
                properties.SetFloat("_DepthRange", depthRange);
                properties.SetFloat("_RefractionStrength", refractionStrength);
                properties.SetFloat("_WaveHeight", waveHeight);
                properties.SetFloat("_WaveSpeed", waveSpeed);
                properties.SetFloat("_FoamWidth", foamWidth);
                properties.SetFloat("_SurfaceScale", surfaceScale);
                properties.SetFloat("_PatternChaos", patternChaos);
                properties.SetFloat("_WaveFoamStrength", waveFoamStrength);
                properties.SetFloat("_CausticStrength", causticStrength);
                properties.SetFloat("_SpecularStrength", specularStrength);
                surfaceRenderer.SetPropertyBlock(properties);
                Vector3 localMotion = surface.transform.InverseTransformVector(Vector3.up * waveHeight);
                Bounds bounds = mesh.bounds;
                bounds.Expand(new Vector3(Mathf.Abs(localMotion.x), Mathf.Abs(localMotion.y), Mathf.Abs(localMotion.z)) * 2f);
                surfaceRenderer.localBounds = bounds;
                if (shorelineMatrix != generator.transform.localToWorldMatrix)
                {
                    shoreline.Rebuild(generator);
                    shorelineMatrix = generator.transform.localToWorldMatrix;
                }
                shoreline.Draw(properties, surface.transform.position.y, waveHeight, foamWidth, gameObject.layer);
            }
        }

        [ContextMenu("Rebuild Water (Play Mode)")]
        public void RebuildWater()
        {
            if (!Application.IsPlaying(gameObject) || !isActiveAndEnabled)
                throw new InvalidOperationException("Rebuild water with the component enabled in Play Mode.");
            ValidateSettings();
            ReleaseSurface();
            cachedMap = generator.GeneratedMap;
            if (cachedMap == null) { shoreline.Clear(); return; }
            builtFieldSize = generator.GeneratedFieldSize;
            Vector2 size = builtFieldSize + Vector2.one * (2f * oceanPadding);
            double widthValue = Math.Ceiling((double)size.x / meshSpacing);
            double depthValue = Math.Ceiling((double)size.y / meshSpacing);
            if ((widthValue + 1d) * (depthValue + 1d) >= int.MaxValue || widthValue * depthValue * 6d >= int.MaxValue)
                throw new ArgumentException("Water mesh exceeds integer indexing limits. Increase Mesh Spacing or reduce Ocean Padding.");
            int width = (int)widthValue;
            int depth = (int)depthValue;
            Vector3[] vertices = new Vector3[(width + 1) * (depth + 1)];
            Vector2[] coordinates = new Vector2[vertices.Length];
            int[] triangles = new int[width * depth * 6];
            for (int z = 0; z <= depth; z++)
                for (int x = 0; x <= width; x++)
                {
                    int index = z * (width + 1) + x;
                    Vector2 uv = new Vector2((float)x / width, (float)z / depth);
                    vertices[index] = new Vector3((uv.x - 0.5f) * size.x, 0f, (uv.y - 0.5f) * size.y);
                    coordinates[index] = uv;
                    if (x == width || z == depth) continue;
                    int first = (z * width + x) * 6;
                    triangles[first] = index;
                    triangles[first + 1] = index + width + 1;
                    triangles[first + 2] = index + 1;
                    triangles[first + 3] = index + 1;
                    triangles[first + 4] = index + width + 1;
                    triangles[first + 5] = index + width + 2;
                }
            mesh = new Mesh { name = "Island Water Surface",
                indexFormat = vertices.Length > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = vertices;
            mesh.uv = coordinates;
            mesh.triangles = triangles;
            surface = new GameObject("Stylized Water");
            surface.layer = gameObject.layer;
            surface.transform.SetParent(transform, false);
            surface.AddComponent<MeshFilter>().sharedMesh = mesh;
            surfaceRenderer = surface.AddComponent<MeshRenderer>();
            surfaceRenderer.sharedMaterial = material;
            surfaceRenderer.shadowCastingMode = ShadowCastingMode.Off;
            surfaceRenderer.receiveShadows = true;
            builtPadding = oceanPadding;
            builtSpacing = meshSpacing;
            parametersDirty = true;
            shoreline.Rebuild(generator);
            shorelineMatrix = generator.transform.localToWorldMatrix;
        }

        private void ValidateSettings()
        {
            if (!float.IsFinite(waterLevel)) throw new ArgumentOutOfRangeException(nameof(waterLevel), "Use a finite water height.");
            if (!float.IsFinite(meshSpacing) || meshSpacing <= 0f)
                throw new ArgumentOutOfRangeException(nameof(meshSpacing), "Use finite positive mesh spacing.");
            RequireNonnegative(oceanPadding, nameof(oceanPadding));
            RequireNonnegative(waveHeight, nameof(waveHeight));
            RequireNonnegative(waveSpeed, nameof(waveSpeed));
            RequireNonnegative(depthRange, nameof(depthRange));
            RequireNonnegative(foamWidth, nameof(foamWidth));
            RequireNonnegative(surfaceScale, nameof(surfaceScale));
            RequireNonnegative(refractionStrength, nameof(refractionStrength));
            RequireNonnegative(patternChaos, nameof(patternChaos));
            RequireNonnegative(waveFoamStrength, nameof(waveFoamStrength));
            RequireNonnegative(causticStrength, nameof(causticStrength));
            RequireNonnegative(specularStrength, nameof(specularStrength));
        }

        private static void RequireNonnegative(float value, string parameter)
        {
            if (!float.IsFinite(value) || value < 0f)
                throw new ArgumentOutOfRangeException(parameter, value, "Use a finite nonnegative value.");
        }

        private void ReleaseSurface()
        {
            if (surface != null) { surface.SetActive(false); DestroyOwned(surface); }
            if (mesh != null) DestroyOwned(mesh);
            surface = null;
            mesh = null;
            cachedMap = null;
        }

        private void OnDisable()
        {
            ReleaseSurface();
            if (material != null) DestroyOwned(material);
            shoreline?.Dispose();
            shoreline = null;
            if (cameraData != null)
            {
                cameraData.requiresDepthOption = originalDepthOption;
                cameraData.requiresColorOption = originalColorOption;
            }
        }

        private static void DestroyOwned(UnityEngine.Object resource)
        {
            if (Application.isPlaying) Destroy(resource);
            else DestroyImmediate(resource);
        }
    }
}
