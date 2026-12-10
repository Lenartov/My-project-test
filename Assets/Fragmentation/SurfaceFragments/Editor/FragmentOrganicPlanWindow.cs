using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SurfaceFragments.Editor
{
    public sealed class FragmentOrganicPlanWindow : EditorWindow
    {
        [SerializeField] private FragmentOrganicPlan.Settings settings = new FragmentOrganicPlan.Settings();
        [SerializeField] private FragmentGroundIslandCatalog catalog;
        [SerializeField] private bool showRegions = true;
        [SerializeField] private bool showLabels = true;
        [SerializeField] private FragmentOrganicGenerator targetGenerator;
        private FragmentOrganicPlan plan;
        private Texture2D preview;
        private Vector2 scroll;
        private string error;
        private int selected = -1;
        private bool dirty;
        private GUIStyle labelStyle;
        private GUIStyle wrappedStyle;
        private const int ImageSize = 1024;
        private static readonly Color32 Water = new Color32(37, 82, 100, 255);
        private static readonly Color32 BorderColor = new Color32(38, 55, 56, 255);

        [MenuItem("Tools/Surface Fragments/Organic Map Plan")]
        public static void Open()
        {
            FragmentOrganicPlanWindow window = GetWindow<FragmentOrganicPlanWindow>("Organic Map Plan");
            window.minSize = new Vector2(820f, 620f);
            window.Show();
        }

        public static void Open(FragmentGroundGenerator source)
        {
            Open();
            FragmentOrganicPlanWindow window = GetWindow<FragmentOrganicPlanWindow>();
            SerializedObject serialized = new SerializedObject(source);
            window.targetGenerator = source as FragmentOrganicGenerator;
            if (window.targetGenerator != null)
                window.settings = JsonUtility.FromJson<FragmentOrganicPlan.Settings>(JsonUtility.ToJson(window.targetGenerator.PlanSettings));
            else
            {
                window.settings.seed = serialized.FindProperty("seed").intValue;
                window.settings.regionCount = serialized.FindProperty("regionCount").intValue;
            }
            window.catalog = serialized.FindProperty("islandCatalog").objectReferenceValue as FragmentGroundIslandCatalog;
            window.Generate();
        }

        public void ApplyToGenerator(FragmentOrganicGenerator target)
        {
            FragmentOrganicPlan.Validate(settings);
            Undo.RecordObject(target, "Apply organic map plan settings");
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(settings), target.PlanSettings);
            SerializedObject serialized = new SerializedObject(target);
            serialized.FindProperty("islandCatalog").objectReferenceValue = catalog;
            serialized.ApplyModifiedProperties();
            EditorUtility.SetDirty(target);
            if (!Application.isPlaying) UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(target.gameObject.scene);
            targetGenerator = target;
        }

        private void OnDisable()
        {
            if (preview != null) DestroyImmediate(preview);
        }

        private void OnGUI()
        {
            if (labelStyle == null)
            {
                labelStyle = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter };
                labelStyle.normal.textColor = Color.white;
                wrappedStyle = new GUIStyle(EditorStyles.label) { wordWrap = true };
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(280f)))
                {
                    scroll = EditorGUILayout.BeginScrollView(scroll);
                    EditorGUILayout.LabelField("Organic map planning", EditorStyles.boldLabel);
                    EditorGUILayout.HelpBox("Generate Plan previews the layout without Play Mode. Apply Settings copies it to the linked 3D generator; then run or regenerate the field.", MessageType.Info);
                    EditorGUI.BeginChangeCheck();
                    settings.seed = EditorGUILayout.IntField("Seed", settings.seed);
                    settings.regionCount = EditorGUILayout.IntField("Region Count", settings.regionCount);
                    catalog = (FragmentGroundIslandCatalog)EditorGUILayout.ObjectField("Island Catalog", catalog, typeof(FragmentGroundIslandCatalog), false);
                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField("Custom platforms", EditorStyles.boldLabel);
                    settings.useCatalogIslandCount = EditorGUILayout.Toggle("Use Catalog Count", settings.useCatalogIslandCount);
                    if (!settings.useCatalogIslandCount)
                    {
                        settings.minimumIslands = EditorGUILayout.IntField("Minimum Islands", settings.minimumIslands);
                        settings.maximumIslands = EditorGUILayout.IntField("Maximum Islands", settings.maximumIslands);
                    }
                    if (catalog != null)
                    {
                        SerializedObject catalogData = new SerializedObject(catalog);
                        EditorGUILayout.LabelField("Catalog Pool", catalogData.FindProperty("entries").arraySize.ToString());
                        if (settings.useCatalogIslandCount)
                            EditorGUILayout.LabelField("Catalog Count Range", catalogData.FindProperty("minimumCount").intValue + " - " + catalogData.FindProperty("maximumCount").intValue);
                    }
                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField("Land and water", EditorStyles.boldLabel);
                    settings.radius = EditorGUILayout.FloatField("Map Scale", settings.radius);
                    settings.silhouetteVariation = EditorGUILayout.Slider("Silhouette Variation", settings.silhouetteVariation, 0f, 1f);
                    settings.lakeCount = EditorGUILayout.IntField("Lake Count", settings.lakeCount);
                    settings.lakeRadius = EditorGUILayout.FloatField("Lake Radius", settings.lakeRadius);
                    settings.minimumLandWidth = EditorGUILayout.FloatField("Minimum Land Width", settings.minimumLandWidth);
                    settings.apronWidth = EditorGUILayout.FloatField("Platform Apron", settings.apronWidth);
                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField("Region shapes", EditorStyles.boldLabel);
                    settings.sizeVariation = EditorGUILayout.Slider("Size Variation", settings.sizeVariation, 0f, 1f);
                    settings.elongation = EditorGUILayout.Slider("Elongation", settings.elongation, 0f, 1f);
                    settings.bend = EditorGUILayout.Slider("Bend", settings.bend, 0f, 1f);
                    settings.sampleSize = EditorGUILayout.FloatField("Sample Size", settings.sampleSize);
                    settings.smoothing = EditorGUILayout.IntSlider("Border Smoothing", settings.smoothing, 0, 64);
                    if (EditorGUI.EndChangeCheck()) dirty = true;
                    EditorGUILayout.Space();
                    if (GUILayout.Button("Generate Plan", GUILayout.Height(28f))) Generate();
                    if (GUILayout.Button("Next Seed"))
                    { settings.seed = unchecked(settings.seed + 1); Generate(); }
                    if (targetGenerator != null && GUILayout.Button("Apply Settings To 3D Generator"))
                    {
                        try { ApplyToGenerator(targetGenerator); }
                        catch (ArgumentException exception) { error = exception.Message; }
                    }
                    if (dirty && plan != null) EditorGUILayout.HelpBox("Settings changed. Generate Plan to update the preview.", MessageType.None);
                    if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Error);
                    if (plan != null)
                    {
                        EditorGUILayout.Space();
                        EditorGUILayout.LabelField("Regions", plan.regions.Count.ToString());
                        EditorGUILayout.LabelField("Platforms", plan.placedIslands + " / " + plan.requestedIslands);
                        EditorGUILayout.LabelField("Lakes", plan.placedLakes + " / " + plan.requestedLakes);
                        EditorGUILayout.LabelField("Extent", plan.bounds.width.ToString("0.0") + " x " + plan.bounds.height.ToString("0.0"));
                        if (plan.placedIslands < plan.requestedIslands || plan.placedLakes < plan.requestedLakes)
                            EditorGUILayout.HelpBox("Some requested features did not fit with the current clearances. Increase Map Scale or reduce their count/size.", MessageType.Warning);
                        EditorGUI.BeginChangeCheck();
                        showRegions = EditorGUILayout.Toggle("Region Colors", showRegions);
                        showLabels = EditorGUILayout.Toggle("Labels", showLabels);
                        if (EditorGUI.EndChangeCheck()) BakePreview();
                        if (selected >= 0)
                        {
                            FragmentOrganicPlan.Region region = plan.regions[selected];
                            EditorGUILayout.Space();
                            EditorGUILayout.LabelField(region.id, wrappedStyle);
                            EditorGUILayout.LabelField("Area", region.area.ToString("0.0"));
                            EditorGUILayout.LabelField(region.prefab == null ? "Procedural land" : "Platform + procedural apron", wrappedStyle);
                            if (region.prefab != null && GUILayout.Button("Select Source Prefab")) Selection.activeObject = region.prefab;
                        }
                        if (GUILayout.Button("Save Preview PNG"))
                        {
                            string path = EditorUtility.SaveFilePanel("Save map plan", "", "OrganicPlan_" + settings.seed, "png");
                            if (!string.IsNullOrEmpty(path)) File.WriteAllBytes(path, preview.EncodeToPNG());
                        }
                    }
                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField("Gold = exact authored platform footprint. Its colored surrounding land belongs to the same planned reveal region. Thin lines are shared region borders, not gaps.", wrappedStyle);
                    EditorGUILayout.EndScrollView();
                }
                Rect canvas = GUILayoutUtility.GetRect(100f, 100f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
                DrawCanvas(canvas);
            }
        }

        private void Generate()
        {
            error = null;
            dirty = true;
            try
            {
                FragmentOrganicPlan generated = FragmentOrganicPlan.Build(settings, catalog);
                plan = generated; selected = -1; dirty = false;
                BakePreview();
            }
            catch (ArgumentException exception)
            { error = exception.Message; }
            Repaint();
        }

        private Vector2 ToImage(Vector2 point)
        {
            float scale = (ImageSize - 64f) / Mathf.Max(plan.bounds.width, plan.bounds.height);
            return (point - plan.bounds.center) * scale + Vector2.one * (ImageSize * 0.5f);
        }

        private Vector2 FromImage(Vector2 point)
        {
            float scale = (ImageSize - 64f) / Mathf.Max(plan.bounds.width, plan.bounds.height);
            return (point - Vector2.one * (ImageSize * 0.5f)) / scale + plan.bounds.center;
        }

        private static Color32 RegionColor(int index)
        {
            return Color.HSVToRGB((0.12f + index * 0.618034f) % 1f, 0.29f + index % 3 * 0.08f, 0.82f + index % 2 * 0.12f);
        }

        private void BakePreview()
        {
            if (preview == null)
                preview = new Texture2D(ImageSize, ImageSize, TextureFormat.RGBA32, false)
                { name = "Organic Map Plan Preview", hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear };
            Color32[] pixels = new Color32[ImageSize * ImageSize];
            for (int index = 0; index < pixels.Length; index++) pixels[index] = Water;
            foreach (FragmentOrganicPlan.Cell cell in plan.cells)
            {
                if (cell.corners == null) continue;
                Vector2 center = Vector2.zero;
                foreach (int corner in cell.corners) center += ToImage(plan.vertices[corner]) / 6f;
                Color32 color = showRegions ? RegionColor(cell.owner) : new Color32(142, 182, 114, 255);
                for (int side = 0; side < 6; side++)
                    FillTriangle(pixels, center, ToImage(plan.vertices[cell.corners[side]]), ToImage(plan.vertices[cell.corners[(side + 1) % 6]]), color);
            }
            foreach (FragmentOrganicPlan.Border border in plan.borders)
                if (showRegions || border.second < 0)
                    DrawLine(pixels, ToImage(plan.vertices[border.start]), ToImage(plan.vertices[border.end]),
                        border.second < 0 ? new Color32(198, 225, 206, 255) : BorderColor, 1);
            foreach (FragmentOrganicPlan.Region region in plan.regions)
            {
                if (region.prefab == null) continue;
                Vector2[] points = FragmentIslandFootprint.Prepare(region.footprint, out int[] triangles);
                for (int index = 0; index < triangles.Length; index += 3)
                    FillTriangle(pixels, ToImage(points[triangles[index]]), ToImage(points[triangles[index + 1]]),
                        ToImage(points[triangles[index + 2]]), new Color32(218, 180, 76, 255));
                for (int index = 0; index < points.Length; index++)
                    DrawLine(pixels, ToImage(points[index]), ToImage(points[(index + 1) % points.Length]), new Color32(255, 237, 171, 255), 2);
            }
            preview.SetPixels32(pixels); preview.Apply(false, false);
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private static void FillTriangle(Color32[] pixels, Vector2 a, Vector2 b, Vector2 c, Color32 color)
        {
            if (Cross(b - a, c - a) < 0f) { Vector2 swap = b; b = c; c = swap; }
            int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x, c.x)));
            int maxX = Mathf.Min(ImageSize - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x, c.x)));
            int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y, c.y)));
            int maxY = Mathf.Min(ImageSize - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y, c.y)));
            for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                {
                    Vector2 point = new Vector2(x + 0.5f, y + 0.5f);
                    if (Cross(b - a, point - a) >= -0.001f && Cross(c - b, point - b) >= -0.001f && Cross(a - c, point - c) >= -0.001f)
                        pixels[y * ImageSize + x] = color;
                }
        }

        private static void DrawLine(Color32[] pixels, Vector2 a, Vector2 b, Color32 color, int width)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) * 1.5f));
            for (int step = 0; step <= steps; step++)
            {
                Vector2 point = Vector2.Lerp(a, b, step / (float)steps);
                int x = Mathf.RoundToInt(point.x), y = Mathf.RoundToInt(point.y);
                for (int dy = -width + 1; dy < width; dy++)
                    for (int dx = -width + 1; dx < width; dx++)
                        if (x + dx >= 0 && x + dx < ImageSize && y + dy >= 0 && y + dy < ImageSize)
                            pixels[(y + dy) * ImageSize + x + dx] = color;
            }
        }

        private void DrawCanvas(Rect canvas)
        {
            EditorGUI.DrawRect(canvas, new Color(0.09f, 0.14f, 0.17f));
            if (plan == null || preview == null)
            { GUI.Label(canvas, "Generate Plan to inspect the land, lakes and region shapes.", wrappedStyle); return; }
            float size = Mathf.Min(canvas.width, canvas.height);
            Rect image = new Rect(canvas.center - Vector2.one * (size * 0.5f), Vector2.one * size);
            GUI.DrawTexture(image, preview, ScaleMode.StretchToFill);
            if (showLabels)
                for (int index = 0; index < plan.regions.Count; index++)
                {
                    FragmentOrganicPlan.Region region = plan.regions[index];
                    Vector2 point = ToImage(region.prefab == null ? region.center : region.position) / ImageSize;
                    point = image.position + Vector2.Scale(new Vector2(point.x, 1f - point.y), image.size);
                    GUI.Label(new Rect(point.x - 30f, point.y - 9f, 60f, 18f), (region.prefab == null ? "" : "POI ") + index, labelStyle);
                }
            if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && image.Contains(Event.current.mousePosition))
            {
                Vector2 uv = (Event.current.mousePosition - image.position) / size;
                Vector2 world = FromImage(new Vector2(uv.x, 1f - uv.y) * ImageSize);
                selected = -1;
                foreach (FragmentOrganicPlan.Cell cell in plan.cells)
                {
                    if (cell.corners == null) continue;
                    bool inside = true;
                    for (int side = 0; side < 6; side++)
                    {
                        Vector2 a = plan.vertices[cell.corners[side]], b = plan.vertices[cell.corners[(side + 1) % 6]];
                        if (Cross(b - a, world - a) < 0f) { inside = false; break; }
                    }
                    if (inside) { selected = cell.owner; break; }
                }
                Event.current.Use(); Repaint();
            }
        }
    }
}
