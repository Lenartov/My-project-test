using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SurfaceFragments.Editor
{
    internal static class BlenderIslandImporter
    {
        private const string InstancePrefix = "instance:";

        internal sealed class ImportResult
        {
            public string islandId;
            public GameObject source;
            public GameObject generated;
            public int importedModels;
            public int reusedMeshes;
            public int rebuiltMeshes;
        }

        public static ImportResult UpdateAndBake(BlenderIslandLibrary library, string jsonPath)
        {
            if (Application.isPlaying) throw new InvalidOperationException("Import islands in Edit Mode.");
            if (library == null || !EditorUtility.IsPersistent(library)) throw new ArgumentException("Choose a saved Blender Island Library.");
            BlenderIslandPackage package = BlenderIslandPackage.Read(jsonPath);
            Dictionary<string, BlenderIslandLibrary.AssetBinding> assets = ValidateLibrary(library);
            BlenderIslandLibrary.IslandBinding link = library.islands.Find(value => value.islandId == package.id);
            string sourcePath = link != null ? AssetDatabase.GetAssetPath(link.sourcePrefab) : library.islandsFolder + "/" + package.id + "/Source.prefab";
            if (link != null && (link.sourcePrefab == null || link.sourcePrefab.GetComponent<FragmentIslandAuthoring>() == null))
                throw new InvalidOperationException("The linked source prefab is missing: " + package.id);
            if (link == null && File.Exists(sourcePath)) throw new IOException("Source path belongs to an unlinked prefab: " + sourcePath);
            PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null && stage.assetPath == sourcePath)
            {
                if (stage.scene.isDirty) throw new InvalidOperationException("Save source prefab edits before importing Blender changes.");
                StageUtility.GoToMainStage();
            }
            HashSet<string> required = new HashSet<string>(StringComparer.Ordinal);
            foreach (BlenderIslandPackage.Node node in package.nodes)
                if (node.asset != null) required.Add(node.asset);
            foreach (string id in required)
            {
                assets.TryGetValue(id, out BlenderIslandLibrary.AssetBinding binding);
                package.assets.TryGetValue(id, out BlenderIslandPackage.Asset incoming);
                if (incoming == null && binding == null) throw new ArgumentException("Unknown asset ID: " + id);
                bool payloadExists = incoming != null && File.Exists(incoming.payload);
                if (!payloadExists && (binding == null || incoming?.signature != null && incoming.signature != binding.exportSignature))
                    throw new FileNotFoundException("Missing new/changed model payload: " + id, incoming?.payload);
                if (binding == null)
                {
                    RequireFreePath(library.libraryFolder + "/Models/" + id + ".fbx");
                    RequireFreePath(library.libraryFolder + "/Prefabs/" + id + ".prefab");
                }
            }

            Scene preview = default;
            GameObject root;
            if (link != null) root = PrefabUtility.LoadPrefabContents(sourcePath);
            else
            {
                preview = EditorSceneManager.NewPreviewScene();
                root = new GameObject(package.id + "_Source");
                SceneManager.MoveGameObjectToScene(root, preview);
                root.AddComponent<FragmentIslandAuthoring>();
            }
            try
            {
                // Validate ownership before importing models or writing the source.
                Dictionary<string, GameObject> previous = ManagedNodes(root);
                ValidateRemovedNodes(package, previous);
                ImportResult result = new ImportResult { islandId = package.id };
                foreach (string id in required)
                {
                    assets.TryGetValue(id, out BlenderIslandLibrary.AssetBinding binding);
                    if (package.assets.TryGetValue(id, out BlenderIslandPackage.Asset incoming) && File.Exists(incoming.payload))
                    {
                        bool changed = UpdateAsset(library, incoming, ref binding);
                        if (changed) result.importedModels++;
                        assets[id] = binding;
                    }
                }
                UpdatePalette(library, package.colors);
                UpdateNodes(root, package, assets, previous);
                FragmentIslandAuthoring authoring = root.GetComponent<FragmentIslandAuthoring>();
                ApplyAuthoring(authoring, package, sourcePath, link == null);
                EnsureFolder(Path.GetDirectoryName(sourcePath).Replace('\\', '/'));
                result.source = PrefabUtility.SaveAsPrefabAsset(root, sourcePath, out bool saved);
                if (!saved) throw new IOException("Could not save source: " + sourcePath);
                if (link == null)
                {
                    link = new BlenderIslandLibrary.IslandBinding { islandId = package.id, sourcePrefab = result.source };
                    library.islands.Add(link);
                }
                link.jsonPath = StorePath(package.jsonPath);
                EditorUtility.SetDirty(library);
                AssetDatabase.SaveAssetIfDirty(library);
                FragmentIslandBaker.BakeResult baked = FragmentIslandBaker.Bake(result.source.GetComponent<FragmentIslandAuthoring>());
                if (baked == null) throw new OperationCanceledException("Bake canceled. Source was updated; click Update again to finish baking.");
                result.generated = baked.prefab;
                result.reusedMeshes = baked.reusedMeshes;
                result.rebuiltMeshes = baked.rebuiltMeshes;
                return result;
            }
            finally
            {
                if (preview.IsValid()) EditorSceneManager.ClosePreviewScene(preview);
                else PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static Dictionary<string, BlenderIslandLibrary.AssetBinding> ValidateLibrary(BlenderIslandLibrary library)
        {
            library.libraryFolder = FragmentIslandBaker.ValidateFolder(library.libraryFolder);
            library.islandsFolder = FragmentIslandBaker.ValidateFolder(library.islandsFolder);
            Dictionary<string, BlenderIslandLibrary.AssetBinding> assets = new Dictionary<string, BlenderIslandLibrary.AssetBinding>(StringComparer.Ordinal);
            HashSet<GameObject> prefabs = new HashSet<GameObject>();
            foreach (BlenderIslandLibrary.AssetBinding binding in library.assets)
                if (string.IsNullOrWhiteSpace(binding.assetId) || binding.prefab == null ||
                    !PrefabUtility.IsPartOfPrefabAsset(binding.prefab) || !assets.TryAdd(binding.assetId, binding) || !prefabs.Add(binding.prefab))
                    throw new ArgumentException("Library assets need unique IDs and unique saved canonical prefabs.");
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            foreach (BlenderIslandLibrary.MaterialBinding binding in library.materials)
                if (string.IsNullOrWhiteSpace(binding.name) || binding.material == null || !names.Add(binding.name))
                    throw new ArgumentException("Library materials need unique names and valid references.");
            names.Clear();
            prefabs.Clear();
            foreach (BlenderIslandLibrary.IslandBinding binding in library.islands)
                if (string.IsNullOrWhiteSpace(binding.islandId) || !names.Add(binding.islandId) ||
                    binding.sourcePrefab == null || !prefabs.Add(binding.sourcePrefab))
                    throw new ArgumentException("Library islands need unique IDs and unique saved source prefabs.");
            return assets;
        }

        private static void UpdatePalette(BlenderIslandLibrary library, Dictionary<string, Color> palette)
        {
            foreach (KeyValuePair<string, Color> entry in palette)
            {
                BlenderIslandLibrary.MaterialBinding binding = library.materials.Find(value => value.name == entry.Key);
                if (binding == null) continue; // Materials for new payloads are registered when their renderers are imported.
                Material material = binding.material;
                string property = material.HasProperty("_BaseColor") ? "_BaseColor" : "_Color";
                if (material.HasProperty(property) && material.GetColor(property) != entry.Value)
                {
                    material.SetColor(property, entry.Value);
                    EditorUtility.SetDirty(material);
                    AssetDatabase.SaveAssetIfDirty(material);
                }
            }
        }

        private static bool UpdateAsset(BlenderIslandLibrary library, BlenderIslandPackage.Asset incoming, ref BlenderIslandLibrary.AssetBinding binding)
        {
            string modelPath = binding?.model != null ? AssetDatabase.GetAssetPath(binding.model) : library.libraryFolder + "/Models/" + incoming.id + ".fbx";
            bool sameFile = File.Exists(modelPath) && SameFile(incoming.payload, modelPath);
            if (binding != null && binding.model != null && sameFile)
            {
                binding.exportSignature = incoming.signature;
                return false;
            }
            if (binding?.model == null && File.Exists(modelPath)) RequireFreePath(modelPath);
            EnsureFolder(Path.GetDirectoryName(modelPath).Replace('\\', '/'));
            if (!sameFile) File.Copy(incoming.payload, modelPath, true);
            AssetDatabase.ImportAsset(modelPath, ImportAssetOptions.ForceSynchronousImport);
            ModelImporter importer = (ModelImporter)AssetImporter.GetAtPath(modelPath);
            if (binding?.model == null)
            {
                importer.importAnimation = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.bakeAxisConversion = true;
                importer.globalScale = 1f;
                importer.SaveAndReimport();
            }
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (model.GetComponentsInChildren<MeshFilter>(true).Length == 0) throw new ArgumentException("No mesh in FBX: " + incoming.id);
            string prefabPath = binding != null ? AssetDatabase.GetAssetPath(binding.prefab) : library.libraryFolder + "/Prefabs/" + incoming.id + ".prefab";
            Scene preview = default;
            GameObject root;
            if (binding != null) root = PrefabUtility.LoadPrefabContents(prefabPath);
            else
            {
                preview = EditorSceneManager.NewPreviewScene();
                root = new GameObject(incoming.id);
                SceneManager.MoveGameObjectToScene(root, preview);
            }
            try
            {
                Transform visual = root.transform.Find("Model");
                if (visual != null && PrefabUtility.GetCorrespondingObjectFromSource(visual.gameObject) != model)
                {
                    if (binding?.model != null || visual.childCount > 0)
                        throw new InvalidOperationException("Canonical Model link was changed manually: " + prefabPath);
                    // A legacy snapshot becomes an FBX-backed model only when its geometry is actually edited.
                    UnityEngine.Object.DestroyImmediate(visual.gameObject);
                    visual = null;
                }
                if (visual == null)
                {
                    GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                    instance.name = "Model";
                    visual = instance.transform;
                }
                foreach (MeshRenderer renderer in visual.GetComponentsInChildren<MeshRenderer>(true))
                {
                    // Read FBX slots, not the previous material overrides on its canonical instance.
                    MeshRenderer original = PrefabUtility.GetCorrespondingObjectFromSource(renderer);
                    Material[] slots = original.sharedMaterials;
                    for (int i = 0; i < slots.Length; i++) slots[i] = ResolveMaterial(library, slots[i]);
                    renderer.sharedMaterials = slots;
                }
                EnsureFolder(Path.GetDirectoryName(prefabPath).Replace('\\', '/'));
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out bool saved);
                if (!saved) throw new IOException("Could not save canonical prefab: " + prefabPath);
                if (binding == null)
                {
                    binding = new BlenderIslandLibrary.AssetBinding { assetId = incoming.id };
                    library.assets.Add(binding);
                }
                binding.prefab = prefab;
                binding.model = model;
                binding.exportSignature = incoming.signature;
                EditorUtility.SetDirty(library);
                AssetDatabase.SaveAssetIfDirty(library);
            }
            finally
            {
                if (preview.IsValid()) EditorSceneManager.ClosePreviewScene(preview);
                else PrefabUtility.UnloadPrefabContents(root);
            }
            return true;
        }

        private static Material ResolveMaterial(BlenderIslandLibrary library, Material original)
        {
            if (original == null) return null;
            BlenderIslandLibrary.MaterialBinding binding = library.materials.Find(value => value.name == original.name);
            if (binding != null) return binding.material;
            EnsureFolder(library.libraryFolder + "/Materials");
            string path = library.libraryFolder + "/Materials/" + Hash128.Compute(original.name) + ".mat";
            RequireFreePath(path);
            Material material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = Path.GetFileNameWithoutExtension(path) };
            string color = original.HasProperty("_BaseColor") ? "_BaseColor" : "_Color";
            if (original.HasProperty(color)) material.SetColor("_BaseColor", original.GetColor(color));
            string texture = original.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
            if (original.HasProperty(texture))
            {
                material.SetTexture("_BaseMap", original.GetTexture(texture));
                material.SetTextureScale("_BaseMap", original.GetTextureScale(texture));
                material.SetTextureOffset("_BaseMap", original.GetTextureOffset(texture));
            }
            material.SetFloat("_Smoothness", 0.12f);
            AssetDatabase.CreateAsset(material, path);
            library.materials.Add(new BlenderIslandLibrary.MaterialBinding { name = original.name, material = material });
            return material;
        }

        private static Dictionary<string, GameObject> ManagedNodes(GameObject root)
        {
            Dictionary<string, GameObject> nodes = new Dictionary<string, GameObject>(StringComparer.Ordinal);
            foreach (FragmentBakeNode marker in root.GetComponentsInChildren<FragmentBakeNode>(true))
                if (marker.SourceKey != null && marker.SourceKey.StartsWith(InstancePrefix, StringComparison.Ordinal) &&
                    !nodes.TryAdd(marker.SourceKey.Substring(InstancePrefix.Length), marker.gameObject))
                    throw new InvalidOperationException("Duplicate managed instance ID: " + marker.SourceKey);
            return nodes;
        }

        private static void ValidateRemovedNodes(BlenderIslandPackage package, Dictionary<string, GameObject> previous)
        {
            HashSet<string> current = new HashSet<string>();
            foreach (BlenderIslandPackage.Node node in package.nodes) current.Add(node.id);
            foreach (KeyValuePair<string, GameObject> pair in previous)
            {
                Transform visual = pair.Value.transform.Find("Asset");
                if (visual != null && !PrefabUtility.IsAnyPrefabInstanceRoot(visual.gameObject))
                    throw new InvalidOperationException("Managed Asset child was replaced manually: " + pair.Key);
                if (current.Contains(pair.Key)) continue;
                foreach (Transform child in pair.Value.transform)
                    if (child != visual && !previous.ContainsValue(child.gameObject))
                        throw new InvalidOperationException("Move manual children out of the removed instance before importing: " + pair.Key);
                // Manual overrides within a nested asset must not be deleted silently either.
                if (visual != null && PrefabUtility.GetAddedGameObjects(visual.gameObject).Count > 0)
                    throw new InvalidOperationException("Removed instance contains manual additions: " + pair.Key);
            }
        }

        private static void UpdateNodes(GameObject root, BlenderIslandPackage package,
            Dictionary<string, BlenderIslandLibrary.AssetBinding> assets, Dictionary<string, GameObject> previous)
        {
            Dictionary<string, GameObject> current = new Dictionary<string, GameObject>(StringComparer.Ordinal);
            foreach (BlenderIslandPackage.Node node in package.nodes)
            {
                if (!previous.TryGetValue(node.id, out GameObject instance))
                {
                    instance = new GameObject(node.name);
                    SceneManager.MoveGameObjectToScene(instance, root.scene);
                    instance.AddComponent<FragmentBakeNode>().SetSourceKey(InstancePrefix + node.id);
                }
                instance.transform.SetParent(root.transform, false);
                instance.name = node.name;
                Transform visual = instance.transform.Find("Asset");
                GameObject prefab = node.asset != null ? assets[node.asset].prefab : null;
                if (visual != null && PrefabUtility.GetCorrespondingObjectFromSource(visual.gameObject) != prefab)
                {
                    if (PrefabUtility.GetAddedGameObjects(visual.gameObject).Count > 0)
                        throw new InvalidOperationException("Asset replacement would remove manual children: " + node.id);
                    UnityEngine.Object.DestroyImmediate(visual.gameObject);
                    visual = null;
                }
                if (visual == null && prefab != null)
                {
                    GameObject nested = (GameObject)PrefabUtility.InstantiatePrefab(prefab, instance.transform);
                    nested.name = "Asset";
                }
                current.Add(node.id, instance);
            }
            // Detaching surviving nodes first also handles reversing an existing parent/child relationship.
            foreach (BlenderIslandPackage.Node node in package.nodes)
            {
                Transform transform = current[node.id].transform;
                transform.SetParent(node.parent == null ? root.transform : current[node.parent].transform, false);
                transform.SetLocalPositionAndRotation(node.position, node.rotation);
                transform.localScale = node.scale;
            }
            foreach (KeyValuePair<string, GameObject> pair in previous)
                if (!current.ContainsKey(pair.Key) && pair.Value != null) UnityEngine.Object.DestroyImmediate(pair.Value);
        }

        private static void ApplyAuthoring(FragmentIslandAuthoring authoring, BlenderIslandPackage package, string path, bool isNew)
        {
            SerializedObject serialized = new SerializedObject(authoring);
            serialized.FindProperty("cellSize").floatValue = package.cellSize;
            if (isNew)
            {
                serialized.FindProperty("outputFolder").stringValue = Path.GetDirectoryName(path).Replace('\\', '/');
                serialized.FindProperty("outputName").stringValue = "Generated";
            }
            SerializedProperty footprint = serialized.FindProperty("footprint");
            footprint.arraySize = package.footprint.Count;
            for (int i = 0; i < footprint.arraySize; i++) footprint.GetArrayElementAtIndex(i).vector2Value = package.footprint[i];
            SerializedProperty ports = serialized.FindProperty("ports");
            ports.arraySize = package.ports.Count;
            for (int i = 0; i < ports.arraySize; i++)
            {
                FragmentIslandPort port = package.ports[i];
                SerializedProperty entry = ports.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("id").stringValue = port.id;
                entry.FindPropertyRelative("useCustomAttachment").boolValue = true;
                entry.FindPropertyRelative("attachmentPosition").vector3Value = port.attachmentPosition;
                entry.FindPropertyRelative("attachmentNormal").vector3Value = port.attachmentNormal;
                entry.FindPropertyRelative("attachmentWidth").floatValue = port.attachmentWidth;
                SerializedProperty boundary = entry.FindPropertyRelative("boundary");
                boundary.FindPropertyRelative("enabled").boolValue = true;
                boundary.FindPropertyRelative("closed").boolValue = false;
                SerializedProperty points = boundary.FindPropertyRelative("points");
                points.arraySize = port.boundary.points.Count;
                for (int j = 0; j < points.arraySize; j++) points.GetArrayElementAtIndex(j).vector3Value = port.boundary.points[j];
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        public static string StorePath(string path)
        {
            string project = Path.GetFullPath(".") + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(path);
            return (full.StartsWith(project, StringComparison.OrdinalIgnoreCase) ? full.Substring(project.Length) : full).Replace('\\', '/');
        }

        private static bool SameFile(string first, string second)
        {
            using (SHA256 hash = SHA256.Create())
            using (FileStream a = File.OpenRead(first))
            using (FileStream b = File.OpenRead(second))
                return Convert.ToBase64String(hash.ComputeHash(a)) == Convert.ToBase64String(hash.ComputeHash(b));
        }

        private static void RequireFreePath(string path)
        {
            if (File.Exists(path) || AssetDatabase.LoadMainAssetAtPath(path) != null) throw new IOException("Unlinked asset occupies path: " + path);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            if (string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, Path.GetFileName(path)))) throw new IOException("Could not create folder: " + path);
        }
    }
}
