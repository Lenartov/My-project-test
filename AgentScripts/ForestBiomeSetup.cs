using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using SurfaceFragments;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class ForestBiomeSetup
{
    private const string Package = "Art/ForestBiome/Export";
    private const string Library = "Assets/IslandLibrary/Forest";
    private const string Islands = "Assets/Islands/ForestBiome";
    private const string DemoScene = "Assets/RealtimeCardPrototype/Scenes/RealtimeCardPrototype.unity";

    private static readonly Dictionary<string, string> LegacyMeshes = new Dictionary<string, string>
    {
        { "Tree_Oak_Legacy_A", "Tree_003_Mesh" }, { "Tree_Pine_Legacy_A", "Tree_004_Mesh" },
        { "Bush_Berry_Legacy_A", "Bush_003_Mesh" }, { "Bush_Flower_Legacy_A", "Bush_005_Mesh" },
        { "Chest_Legacy_A", "Chest_002_Mesh" }, { "Platform_Legacy_A", "Ground_Demo_Mesh" }
    };

    public static string ImportModels()
    {
        EnsureFolder(Library + "/Models");
        EnsureFolder(Library + "/Materials");
        EnsureFolder(Library + "/Prefabs");
        foreach (string path in Directory.GetFiles(Package + "/Models", "*.fbx"))
        {
            string destination = Library + "/Models/" + Path.GetFileName(path);
            File.Copy(path, destination, true);
            AssetDatabase.ImportAsset(destination, ImportAssetOptions.ForceSynchronousImport);
            ModelImporter importer = (ModelImporter)AssetImporter.GetAtPath(destination);
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.bakeAxisConversion = true;
            importer.globalScale = 1f;
            importer.SaveAndReimport();
        }

        JObject reference = JObject.Parse(File.ReadAllText(Package + "/BlenderMeshReference.json"));
        Dictionary<string, Material> materials = new Dictionary<string, Material>(StringComparer.Ordinal);
        foreach (JProperty color in ((JObject)reference["materials"]).Properties())
        {
            string oldPath = "Assets/Islands/Island_Source/SourceMaterials/" + color.Name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(oldPath);
            if (material == null)
            {
                string path = Library + "/Materials/" + color.Name + ".mat";
                material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null)
                {
                    material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    AssetDatabase.CreateAsset(material, path);
                }
                material.SetColor("_BaseColor", new Color((float)color.Value[0], (float)color.Value[1], (float)color.Value[2], (float)color.Value[3]));
                material.SetFloat("_Smoothness", 0.12f);
                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssetIfDirty(material);
            }
            materials.Add(color.Name, material);
        }

        JArray calibration = new JArray();
        foreach (JObject entry in reference["assets"])
        {
            string id = (string)entry["asset_id"];
            string path = Library + "/Prefabs/" + id + ".prefab";
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Scene preview = default;
            GameObject root;
            if (existing != null) root = PrefabUtility.LoadPrefabContents(path);
            else
            {
                preview = EditorSceneManager.NewPreviewScene();
                root = new GameObject(id);
                SceneManager.MoveGameObjectToScene(root, preview);
            }
            try
            {
                Transform model = root.transform.Find("Model");
                GameObject visual = model != null ? model.gameObject : null;
                if (LegacyMeshes.TryGetValue(id, out string meshName))
                {
                    if (visual == null)
                    {
                        visual = new GameObject("Model");
                        visual.transform.SetParent(root.transform, false);
                        visual.AddComponent<MeshFilter>();
                        visual.AddComponent<MeshRenderer>();
                    }
                    visual.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                    visual.transform.localScale = Vector3.one;
                    visual.GetComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Islands/Island_Source/SourceMeshes/" + meshName + ".asset");
                    MeshRenderer renderer = visual.GetComponent<MeshRenderer>();
                    renderer.sharedMaterials = entry["material_names"].Select(name => materials[(string)name]).ToArray();
                }
                else
                {
                    GameObject imported = AssetDatabase.LoadAssetAtPath<GameObject>(Library + "/Models/" + id + ".fbx");
                    if (visual != null && PrefabUtility.GetCorrespondingObjectFromSource(visual) != imported)
                        throw new InvalidOperationException("Canonical model link was changed manually: " + path);
                    if (visual == null) visual = (GameObject)PrefabUtility.InstantiatePrefab(imported, root.transform);
                    visual.name = "Model";
                    visual.transform.SetLocalPositionAndRotation(imported.transform.localPosition, imported.transform.localRotation);
                    visual.transform.localScale = imported.transform.localScale;
                    foreach (MeshRenderer renderer in visual.GetComponentsInChildren<MeshRenderer>(true))
                        renderer.sharedMaterials = renderer.sharedMaterials.Select(mat => materials[mat.name]).ToArray();
                }
                Vector3[] expected = entry["vertices"].Select(Vector).ToArray();
                List<Vector3> actual = new List<Vector3>();
                foreach (MeshFilter filter in visual.GetComponentsInChildren<MeshFilter>(true))
                {
                    Matrix4x4 matrix = root.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                    actual.AddRange(filter.sharedMesh.vertices.Select(matrix.MultiplyPoint3x4));
                }
                Quaternion correction = FindAxisCorrection(expected, actual);
                visual.transform.localPosition = correction * visual.transform.localPosition;
                visual.transform.localRotation = correction * visual.transform.localRotation;
                PrefabUtility.SaveAsPrefabAsset(root, path);
                calibration.Add(new JObject { ["asset_id"] = id, ["prefab"] = path,
                    ["rotation"] = JArray.FromObject(new[] { correction.x, correction.y, correction.z, correction.w }),
                    ["sourceMeshSizes"] = JArray.FromObject(visual.GetComponentsInChildren<MeshFilter>().Select(f => f.sharedMesh.bounds.size.ToString()).ToArray()) });
            }
            finally
            {
                if (existing != null) PrefabUtility.UnloadPrefabContents(root);
                else EditorSceneManager.ClosePreviewScene(preview);
            }
        }
        File.WriteAllText(Package + "/UnityAssetCalibration.json", calibration.ToString());
        return "Imported and calibrated " + calibration.Count + " canonical assets.";
    }

    public static string ImportIsland(string id)
    {
        JObject data = JObject.Parse(File.ReadAllText(Package + "/" + id + ".island.json"));
        if ((string)data["island_id"] != id || (string)data["coordinate_space"] != "unity_y_up_z_forward_meters" || (int)data["version"] != 1)
            throw new ArgumentException("Unsupported island package: " + id);
        string folder = Islands + "/" + id;
        EnsureFolder(folder);
        string path = folder + "/Source.prefab";
        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        Scene preview = default;
        GameObject root;
        if (existing != null) root = PrefabUtility.LoadPrefabContents(path);
        else
        {
            preview = EditorSceneManager.NewPreviewScene();
            root = new GameObject(id + "_Source");
            SceneManager.MoveGameObjectToScene(root, preview);
        }
        try
        {
            FragmentIslandAuthoring authoring = root.GetComponent<FragmentIslandAuthoring>();
            if (authoring == null) authoring = root.AddComponent<FragmentIslandAuthoring>();
            Dictionary<string, GameObject> old = new Dictionary<string, GameObject>();
            foreach (FragmentBakeNode marker in root.GetComponentsInChildren<FragmentBakeNode>(true))
                if (marker.SourceKey.StartsWith("instance:", StringComparison.Ordinal)) old.Add(marker.SourceKey.Substring(9), marker.gameObject);
            Dictionary<string, GameObject> nodes = new Dictionary<string, GameObject>();
            foreach (JObject node in data["nodes"])
            {
                string nodeId = (string)node["instance_id"];
                GameObject instance;
                if (!old.TryGetValue(nodeId, out instance))
                {
                    instance = new GameObject(nodeId);
                    instance.transform.SetParent(root.transform, false);
                    instance.AddComponent<FragmentBakeNode>().SetSourceKey("instance:" + nodeId);
                }
                instance.name = (string)node["name"];
                Transform model = instance.transform.Find("Asset");
                string assetId = (string)node["asset_id"];
                GameObject prefab = assetId == null ? null : AssetDatabase.LoadAssetAtPath<GameObject>(Library + "/Prefabs/" + assetId + ".prefab");
                if (assetId != null && prefab == null) throw new ArgumentException("Unknown asset ID: " + assetId);
                if (model != null && PrefabUtility.GetCorrespondingObjectFromSource(model.gameObject) != prefab)
                {
                    UnityEngine.Object.DestroyImmediate(model.gameObject);
                    model = null;
                }
                if (model == null && prefab != null)
                {
                    GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(prefab, instance.transform);
                    visual.name = "Asset";
                }
                nodes.Add(nodeId, instance);
            }
            foreach (JObject node in data["nodes"])
            {
                GameObject instance = nodes[(string)node["instance_id"]];
                string parentId = (string)node["parent_id"];
                instance.transform.SetParent(parentId == null ? root.transform : nodes[parentId].transform, false);
                instance.transform.localPosition = Vector(node["position"]);
                instance.transform.localRotation = Rotation(node["rotation"]);
                instance.transform.localScale = Vector(node["scale"]);
            }
            foreach (KeyValuePair<string, GameObject> item in old)
                if (!nodes.ContainsKey(item.Key)) UnityEngine.Object.DestroyImmediate(item.Value);
            SerializedObject serialized = new SerializedObject(authoring);
            serialized.FindProperty("cellSize").floatValue = (float)data["bake"]["cell_size"];
            if (existing == null)
            {
                serialized.FindProperty("outputFolder").stringValue = folder;
                serialized.FindProperty("outputName").stringValue = "Generated";
                serialized.FindProperty("revealSettings").FindPropertyRelative("transitionWidth").floatValue = 0.6f;
                serialized.FindProperty("revealSettings").FindPropertyRelative("revealChaos").floatValue = 0.9f;
                serialized.FindProperty("revealSettings").FindPropertyRelative("scatterDistance").floatValue = 2f;
                serialized.FindProperty("revealSettings").FindPropertyRelative("scatterRotation").floatValue = 120f;
                serialized.FindProperty("revealSettings").FindPropertyRelative("waveStrength").floatValue = 0.2f;
                serialized.FindProperty("revealSettings").FindPropertyRelative("revealDuration").floatValue = 2.5f;
            }
            SerializedProperty footprint = serialized.FindProperty("footprint");
            footprint.arraySize = data["footprint"].Count();
            for (int i = 0; i < footprint.arraySize; i++) footprint.GetArrayElementAtIndex(i).vector2Value = new Vector2((float)data["footprint"][i][0], (float)data["footprint"][i][1]);
            List<FragmentIslandPort> ports = new List<FragmentIslandPort>();
            foreach (JObject port in data["ports"])
                ports.Add(new FragmentIslandPort { id = (string)port["port_id"], useCustomAttachment = true,
                    attachmentPosition = Vector(port["position"]), attachmentNormal = Vector(port["outward_normal"]), attachmentWidth = (float)port["width"],
                    boundary = new FragmentBoundaryPath { points = port["boundary"].Select(Vector).ToList() } });
            FragmentIslandPorts.ValidateDefinitions(ports, id);
            SerializedProperty property = serialized.FindProperty("ports");
            property.arraySize = ports.Count;
            for (int i = 0; i < ports.Count; i++) WritePort(property.GetArrayElementAtIndex(i), ports[i]);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally
        {
            if (existing != null) PrefabUtility.UnloadPrefabContents(root);
            else EditorSceneManager.ClosePreviewScene(preview);
        }
        return path;
    }

    public static string BakeIsland(string sourcePrefab)
    {
        FragmentIslandAuthoring authoring = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePrefab).GetComponent<FragmentIslandAuthoring>();
        Type baker = typeof(FragmentIslandAuthoring).Assembly.GetType("SurfaceFragments.Editor.FragmentIslandBaker");
        if (baker == null) baker = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("SurfaceFragments.Editor.FragmentIslandBaker")).First(t => t != null);
        baker.GetMethod("Bake", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { authoring, null, null, null });
        authoring = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePrefab).GetComponent<FragmentIslandAuthoring>();
        if (authoring.BakeRecord == null || authoring.BakeRecord.GeneratedPrefab == null) throw new InvalidOperationException("Bake did not produce a linked prefab.");
        return AssetDatabase.GetAssetPath(authoring.BakeRecord.GeneratedPrefab);
    }

    public static string UpdateLegacyGrass()
    {
        Material grass = AssetDatabase.LoadAssetAtPath<Material>("Assets/Islands/Island_Source/SourceMaterials/Island_Grass_Edge.mat");
        int changed = 0;
        foreach (string path in new[] { "Assets/Islands/Island_Source/Island_Source.prefab", "Assets/Islands/Island_Long/Island_Long_Source.prefab" })
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    Material[] slots = renderer.sharedMaterials;
                    bool edited = false;
                    for (int i = 0; i < slots.Length; i++)
                    {
                        if (slots[i] != null && slots[i].name == "Island_Clearing_Sand")
                        {
                            slots[i] = grass;
                            edited = true;
                            changed++;
                        }
                    }
                    if (edited) renderer.sharedMaterials = slots;
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        return "Updated legacy grass slots: " + changed;
    }

    public static string ImportAndBakeForest()
    {
        List<string> outputs = new List<string>();
        foreach (string id in new[] { "Island_Forest_Clearing_Small", "Island_Forest_Grove_Pentagon", "Island_Forest_Bend_L" })
        {
            string source = ImportIsland(id);
            outputs.Add(BakeIsland(source));
        }
        return string.Join("\n", outputs);
    }

    public static string SaveIntegrationReport()
    {
        Dictionary<string, FragmentMeshData> shared = new Dictionary<string, FragmentMeshData>();
        JArray islands = new JArray();
        List<string> sources = new List<string>
        {
            "Assets/Islands/Island_Source/Island_Source.prefab",
            "Assets/Islands/Island_Long/Island_Long_Source.prefab"
        };
        sources.AddRange(new[] { "Island_Forest_Clearing_Small", "Island_Forest_Grove_Pentagon", "Island_Forest_Bend_L" }
            .Select(id => Islands + "/" + id + "/Source.prefab"));
        foreach (string path in sources)
        {
            FragmentIslandAuthoring source = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<FragmentIslandAuthoring>();
            FragmentIslandBakeRecord record = source.BakeRecord;
            GameObject prefab = record.GeneratedPrefab;
            if (prefab.GetComponentsInChildren<FragmentRevealGroup>(true).Length != 1)
                throw new InvalidOperationException("Expected one reveal group: " + path);
            foreach (FragmentIslandBakeRecord.GeometryBinding binding in record.SharedGeometry)
            {
                if (shared.TryGetValue(binding.key, out FragmentMeshData previous) && previous != binding.data)
                    throw new InvalidOperationException("Shared cache reference differs: " + binding.key);
                shared[binding.key] = binding.data;
            }
            islands.Add(new JObject
            {
                ["source"] = path, ["generated"] = AssetDatabase.GetAssetPath(prefab),
                ["generated_guid"] = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(prefab)),
                ["cell_size"] = source.CellSize, ["ports"] = source.Ports.Count,
                ["renderers"] = prefab.GetComponentsInChildren<FragmentRevealRenderer>(true).Length,
                ["shared_meshes"] = record.SharedGeometry.Count
            });
        }
        FragmentIslandMapGenerator generator = UnityEngine.Object.FindFirstObjectByType<FragmentIslandMapGenerator>();
        FragmentIslandLayout layout = generator.CreateLayout();
        JArray slots = new JArray();
        foreach (KeyValuePair<string, FragmentMeshData> item in shared)
            slots.Add(new JObject { ["key"] = item.Key, ["mesh"] = AssetDatabase.GetAssetPath(item.Value.Mesh),
                ["data"] = AssetDatabase.GetAssetPath(item.Value), ["fragments"] = item.Value.Centers.Count,
                ["vertices"] = item.Value.Mesh.vertexCount });
        JObject report = new JObject
        {
            ["unity_version"] = Application.unityVersion, ["scene"] = DemoScene,
            ["islands"] = islands, ["shared_geometry_count"] = shared.Count, ["shared_geometry"] = slots,
            ["layout"] = new JObject { ["requested"] = layout.RequestedCount, ["placed"] = layout.Placements.Count,
                ["connections"] = layout.Links.Count, ["complete"] = layout.IsComplete,
                ["distinct_templates"] = layout.Placements.Select(p => p.templateIndex).Distinct().Count() }
        };
        File.WriteAllText("Art/ForestBiome/UnityIntegrationReport.json", report.ToString());
        return "Saved integration report: " + shared.Count + " shared geometry slots across 5 islands; " + layout.Placements.Count + " placements.";
    }

    public static string ConfigureScene()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != DemoScene) scene = EditorSceneManager.OpenScene(DemoScene);
        FragmentIslandMapGenerator generator = UnityEngine.Object.FindFirstObjectByType<FragmentIslandMapGenerator>();
        List<GameObject> prefabs = new List<GameObject>
        {
            AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Islands/Island_Source/Generated/Island.prefab"),
            AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Islands/Island_Long/Generated/Island_Long.prefab")
        };
        foreach (string id in new[] { "Island_Forest_Clearing_Small", "Island_Forest_Grove_Pentagon", "Island_Forest_Bend_L" })
        {
            FragmentIslandAuthoring source = AssetDatabase.LoadAssetAtPath<GameObject>(Islands + "/" + id + "/Source.prefab").GetComponent<FragmentIslandAuthoring>();
            prefabs.Add(source.BakeRecord.GeneratedPrefab);
        }
        SerializedObject serialized = new SerializedObject(generator);
        SerializedProperty templates = serialized.FindProperty("templates");
        templates.arraySize = prefabs.Count;
        for (int i = 0; i < prefabs.Count; i++) templates.GetArrayElementAtIndex(i).FindPropertyRelative("prefab").objectReferenceValue = prefabs[i].GetComponent<FragmentRevealGroup>();
        serialized.FindProperty("islandCount").intValue = 9;
        serialized.FindProperty("islandGap").floatValue = 0f;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        FragmentIslandLayout chosen = null;
        for (int seed = 12345; seed < 12545; seed++)
        {
            serialized.FindProperty("seed").intValue = seed;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            FragmentIslandLayout layout = generator.CreateLayout();
            if (layout.IsComplete && layout.Placements.Select(p => p.templateIndex).Distinct().Count() == prefabs.Count) { chosen = layout; break; }
        }
        if (chosen == null) throw new InvalidOperationException("Could not find a complete mixed layout.");
        Camera camera = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Camera>(true)).First(c => c.enabled);
        camera.orthographic = true;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.70f, 0.77f, 0.69f);
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 500f;
        Light light = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Light>(true)).First(l => l.type == LightType.Directional);
        light.transform.rotation = Quaternion.Euler(50f, -35f, 0f);
        light.color = new Color(1f, 0.96f, 0.88f);
        light.intensity = 1.4f;
        light.shadows = LightShadows.Soft;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.65f, 0.73f, 0.78f);
        RenderSettings.ambientEquatorColor = new Color(0.43f, 0.50f, 0.39f);
        RenderSettings.ambientGroundColor = new Color(0.20f, 0.25f, 0.18f);
        FragmentIslandMapShowcase showcase = generator.GetComponent<FragmentIslandMapShowcase>();
        if (showcase == null) showcase = generator.gameObject.AddComponent<FragmentIslandMapShowcase>();
        SerializedObject view = new SerializedObject(showcase);
        view.FindProperty("generator").objectReferenceValue = generator;
        view.FindProperty("viewCamera").objectReferenceValue = camera;
        view.ApplyModifiedPropertiesWithoutUndo();
        showcase.FrameLayout(chosen);
        Selection.activeGameObject = generator.gameObject;
        SceneView.lastActiveSceneView?.LookAt(camera.transform.position + camera.transform.forward * 50f, camera.transform.rotation, camera.orthographicSize * 1.3f);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return "Saved " + DemoScene + "; 9 islands, all 5 templates, seed " + serialized.FindProperty("seed").intValue;
    }

    private static Quaternion FindAxisCorrection(Vector3[] expected, List<Vector3> actual)
    {
        Vector3[] axes = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        float best = float.PositiveInfinity;
        Quaternion correction = Quaternion.identity;
        foreach (Vector3 forward in axes)
            foreach (Vector3 up in axes)
            {
                if (Vector3.Dot(forward, up) != 0) continue;
                Quaternion candidate = Quaternion.LookRotation(forward, up);
                float error = 0;
                for (int sample = 0; sample < Math.Min(32, expected.Length); sample++)
                {
                    Vector3 point = expected[sample * (expected.Length - 1) / (Math.Min(32, expected.Length) - 1)];
                    float nearest = float.PositiveInfinity;
                    foreach (Vector3 vertex in actual) nearest = Mathf.Min(nearest, (candidate * vertex - point).sqrMagnitude);
                    error = Mathf.Max(error, nearest);
                }
                if (error < best) { best = error; correction = candidate; }
            }
        if (best > 0.000001f) throw new InvalidOperationException("FBX axis/scale calibration failed. Squared error: " + best + ", actual max size: " + actual.Max(p => p.magnitude));
        return correction;
    }

    private static void WritePort(SerializedProperty property, FragmentIslandPort port)
    {
        property.FindPropertyRelative("id").stringValue = port.id;
        property.FindPropertyRelative("useCustomAttachment").boolValue = true;
        property.FindPropertyRelative("attachmentPosition").vector3Value = port.attachmentPosition;
        property.FindPropertyRelative("attachmentNormal").vector3Value = port.attachmentNormal;
        property.FindPropertyRelative("attachmentWidth").floatValue = port.attachmentWidth;
        SerializedProperty boundary = property.FindPropertyRelative("boundary");
        boundary.FindPropertyRelative("enabled").boolValue = true;
        boundary.FindPropertyRelative("closed").boolValue = false;
        SerializedProperty points = boundary.FindPropertyRelative("points");
        points.arraySize = port.boundary.points.Count;
        for (int i = 0; i < points.arraySize; i++) points.GetArrayElementAtIndex(i).vector3Value = port.boundary.points[i];
    }

    private static Vector3 Vector(JToken value) => new Vector3((float)value[0], (float)value[1], (float)value[2]);
    private static Quaternion Rotation(JToken value) => new Quaternion((float)value[0], (float)value[1], (float)value[2], (float)value[3]);
    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        if (string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, Path.GetFileName(path)))) throw new IOException("Could not create " + path);
    }
}
