using System;
using System.IO;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SurfaceFragments.Editor
{
    public sealed class BlenderIslandImportWindow : EditorWindow
    {
        [SerializeField] private BlenderIslandLibrary library;
        [SerializeField] private string jsonPath;
        private string message;
        private MessageType messageType;
        private bool busy;
        private GameObject generated;
        private Vector2 scroll;

        private static string PrefKey => "SurfaceFragments.BlenderImport." + Application.dataPath;

        [MenuItem("Tools/Surface Fragments/Blender Island Import")]
        public static void Open()
        {
            BlenderIslandImportWindow window = GetWindow<BlenderIslandImportWindow>("Blender Island Import");
            window.minSize = new Vector2(460f, 280f);
        }

        private void OnEnable()
        {
            if (library == null)
                library = AssetDatabase.LoadAssetAtPath<BlenderIslandLibrary>(AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(PrefKey + ".Library")));
            if (string.IsNullOrEmpty(jsonPath)) jsonPath = EditorPrefs.GetString(PrefKey + ".Json");
        }

        private void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("Blender → Source → Baked Island", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Export the Blender package, then update its island here. Existing IDs keep their source objects and linked output. " +
                "Managed placement, ports, footprint and Cell Size come from JSON; reveal settings stay in Unity.", MessageType.Info);
            using (new EditorGUI.DisabledScope(busy))
            {
                EditorGUI.BeginChangeCheck();
                library = (BlenderIslandLibrary)EditorGUILayout.ObjectField("Library", library, typeof(BlenderIslandLibrary), false);
                using (new EditorGUILayout.HorizontalScope())
                {
                    jsonPath = EditorGUILayout.TextField("Island JSON", jsonPath);
                    if (GUILayout.Button("Browse", GUILayout.Width(65)))
                    {
                        string selected = EditorUtility.OpenFilePanel("Blender island JSON", string.IsNullOrEmpty(jsonPath) ? Application.dataPath : Path.GetDirectoryName(Path.GetFullPath(jsonPath)), "json");
                        if (!string.IsNullOrEmpty(selected)) jsonPath = BlenderIslandImporter.StorePath(selected);
                    }
                }
                if (EditorGUI.EndChangeCheck()) SavePreferences();
                if (library != null)
                {
                    foreach (BlenderIslandLibrary.IslandBinding island in library.islands)
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            EditorGUILayout.LabelField(island.islandId);
                            if (GUILayout.Button("Use", GUILayout.Width(50))) { jsonPath = island.jsonPath; SavePreferences(); }
                            if (GUILayout.Button("Source", GUILayout.Width(60))) Selection.activeObject = island.sourcePrefab;
                        }
                }
                using (new EditorGUI.DisabledScope(Application.isPlaying || library == null || string.IsNullOrWhiteSpace(jsonPath)))
                    if (GUILayout.Button(busy ? "Updating…" : "Update From Blender & Bake", GUILayout.Height(30))) QueueImport(library, jsonPath);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Create Library")) CreateLibrary();
                    if (GUILayout.Button("Inspect Library") && library != null) Selection.activeObject = library;
                }
            }
            if (Application.isPlaying) EditorGUILayout.HelpBox("Stop Play Mode before importing.", MessageType.Info);
            if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, messageType);
            if (generated != null && GUILayout.Button("Select Generated Prefab")) Selection.activeObject = generated;
            EditorGUILayout.EndScrollView();
        }

        public static void QueueImport(BlenderIslandLibrary targetLibrary, string path)
        {
            Open();
            BlenderIslandImportWindow window = GetWindow<BlenderIslandImportWindow>();
            if (window.busy) throw new InvalidOperationException("An island import is already running.");
            window.library = targetLibrary;
            window.jsonPath = path;
            window.SavePreferences();
            window.busy = true;
            window.message = "Updating source and baking…";
            window.messageType = MessageType.Info;
            // Leave the Inspector GUI event before reimporting assets and reloading its target.
            EditorApplication.delayCall += () => window.RunImport(targetLibrary, path);
        }

        private void RunImport(BlenderIslandLibrary targetLibrary, string path)
        {
            try
            {
                BlenderIslandImporter.ImportResult result = BlenderIslandImporter.UpdateAndBake(targetLibrary, path);
                generated = result.generated;
                message = "Updated " + result.islandId + ". Imported models: " + result.importedModels +
                    ". Shared meshes reused: " + result.reusedMeshes + ", new/rebuilt: " + result.rebuiltMeshes + ".\n" + AssetDatabase.GetAssetPath(result.generated);
                messageType = MessageType.Info;
            }
            catch (OperationCanceledException exception)
            {
                message = exception.Message;
                messageType = MessageType.Warning;
            }
            catch (Exception exception) when (exception is ArgumentException || exception is IOException || exception is InvalidOperationException ||
                exception is JsonException || exception is UnauthorizedAccessException)
            {
                message = exception.Message + "\nImport stopped. Check the package or library and retry.";
                messageType = MessageType.Error;
                Debug.LogError("Blender island import: " + exception.Message, targetLibrary);
            }
            finally
            {
                busy = false;
                Repaint();
            }
        }

        private void CreateLibrary()
        {
            string path = EditorUtility.SaveFilePanelInProject("Blender island library", "BlenderIslandLibrary", "asset", "Save this editor library in an Editor folder.");
            if (string.IsNullOrEmpty(path)) return;
            if (!path.Contains("/Editor/"))
            {
                message = "Choose an Editor folder so import metadata stays out of game builds.";
                messageType = MessageType.Warning;
                return;
            }
            if (File.Exists(path))
            {
                message = "This file already exists. Select the existing library instead.";
                messageType = MessageType.Warning;
                return;
            }
            library = CreateInstance<BlenderIslandLibrary>();
            AssetDatabase.CreateAsset(library, path);
            SavePreferences();
        }

        private void SavePreferences()
        {
            EditorPrefs.SetString(PrefKey + ".Library", library != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(library)) : string.Empty);
            EditorPrefs.SetString(PrefKey + ".Json", jsonPath ?? string.Empty);
        }

        internal static bool FindSourceLink(GameObject source, out BlenderIslandLibrary foundLibrary, out string foundJson)
        {
            PrefabStage stage = PrefabStageUtility.GetPrefabStage(source);
            string path = stage != null ? stage.assetPath : AssetDatabase.GetAssetPath(source);
            if (string.IsNullOrEmpty(path)) path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(source);
            foundLibrary = null;
            foundJson = null;
            foreach (string guid in AssetDatabase.FindAssets("t:BlenderIslandLibrary"))
            {
                BlenderIslandLibrary candidate = AssetDatabase.LoadAssetAtPath<BlenderIslandLibrary>(AssetDatabase.GUIDToAssetPath(guid));
                foreach (BlenderIslandLibrary.IslandBinding island in candidate.islands)
                    if (island.sourcePrefab != null && AssetDatabase.GetAssetPath(island.sourcePrefab) == path)
                    {
                        if (foundLibrary != null) throw new InvalidOperationException("Source is registered in several Blender libraries: " + path);
                        foundLibrary = candidate;
                        foundJson = island.jsonPath;
                    }
            }
            return foundLibrary != null;
        }
    }
}
