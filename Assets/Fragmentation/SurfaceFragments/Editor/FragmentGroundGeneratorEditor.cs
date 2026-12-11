using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace SurfaceFragments.Editor
{
    [CustomEditor(typeof(FragmentGroundGenerator), true)]
    public sealed class FragmentGroundGeneratorEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            FragmentGroundGenerator generator = (FragmentGroundGenerator)target;
            if (GUILayout.Button("Open Organic Map Plan (2D)")) FragmentOrganicPlanWindow.Open(generator);
            bool frontier = generator is FragmentFrontierGenerator;
            bool organic = generator is FragmentOrganicGenerator;
            serializedObject.Update();
            List<string> excluded = new List<string> { "m_Script" };
            if (organic || frontier) excluded.AddRange(new[] { "fieldSize", "shapeIrregularity", "mapCornerRadius",
                "heightLevels", "heightStep", "heightChangeChance", "voidHeightThreshold" });
            if (organic) excluded.AddRange(new[] { "seed", "regionCount" });
            bool materialPalette = serializedObject.FindProperty("grassMaterial").objectReferenceValue != null &&
                serializedObject.FindProperty("soilMaterial").objectReferenceValue != null;
            if (materialPalette) excluded.AddRange(new[] { "grassColor", "soilColor" });
            DrawPropertiesExcluding(serializedObject, excluded.ToArray());
            serializedObject.ApplyModifiedProperties();
            if (materialPalette)
                EditorGUILayout.HelpBox("Grass Material and Soil Material control color and lighting. Edit those assets for live appearance changes; regenerate after replacing either material reference.", MessageType.Info);
            bool valid = true;
            try
            {
                double estimate = generator.EstimateVertices();
                string description = organic
                    ? "Organic ground uses the same plan as the 2D window. Custom platforms and their terrain aprons share one reveal group. Organic Settings contains the island count range; Use Catalog Island Count uses the catalog range instead. "
                    : frontier
                    ? "Frontier growth: flat tiles join the open perimeter without cutting existing land. Region Count sets the total tile count; Tile Span controls their size. Catalog platforms rotate to meet a shared edge. "
                    : "Voronoi ground: Shape Irregularity controls polygon variation; Map Corner Radius rounds only the four outer map corners. Height Change Chance affects whole regions. Regions at or below Void Height Threshold are omitted; set water height separately. ";
                EditorGUILayout.HelpBox(description + "Approximate geometry budget: " + estimate.ToString("N0") +
                    " vertices (actual count depends on clipped boundaries). Regenerate after changing parameters.",
                    estimate > 1000000 ? MessageType.Warning : MessageType.Info);
            }
            catch (ArgumentException exception)
            {
                valid = false;
                EditorGUILayout.HelpBox(exception.Message, MessageType.Warning);
            }

            using (new EditorGUI.DisabledScope(!Application.isPlaying || !generator.isActiveAndEnabled))
            {
                using (new EditorGUI.DisabledScope(!valid))
                    if (GUILayout.Button(generator.GeneratedMap == null ? "Generate Field" : "Regenerate Field"))
                    {
                        generator.GenerateField();
                        GUIUtility.ExitGUI();
                    }
                if (generator.GeneratedMap == null) return;
                EditorGUILayout.LabelField("Procedural Fragments", generator.GeneratedFragmentCount.ToString("N0"));
                EditorGUILayout.LabelField("Procedural Vertices", generator.GeneratedVertexCount.ToString("N0"));
                EditorGUILayout.LabelField("Authored Islands", generator.GeneratedAuthoredIslandCount.ToString());
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Open All")) generator.OpenAll();
                    if (GUILayout.Button("Close All")) generator.CloseAll();
                }
                if (GUILayout.Button("Select Generated Map")) Selection.activeObject = generator.GeneratedMap;
                for (int index = 0; index < generator.GeneratedMap.Nodes.Count; index++)
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        FragmentIslandMap.Node node = generator.GeneratedMap.Nodes[index];
                        IReadOnlyList<FragmentBoundaryPath> boundary = generator.GetRegionBoundaryPaths(index);
                        EditorGUILayout.LabelField(node.id + " (" + boundary.Count + " edges, h " +
                            boundary[0].points[0].y.ToString("0.##") + "): " + generator.GeneratedMap.GetVisibility(node.id));
                        bool close = generator.GeneratedMap.CanCloseIsland(node.id);
                        using (new EditorGUI.DisabledScope(!close && !generator.GeneratedMap.CanOpenIsland(node.id)))
                            if (GUILayout.Button(close ? "Close" : "Open", GUILayout.Width(65)))
                            {
                                if (close) generator.GeneratedMap.CloseIsland(node.id);
                                else generator.OpenRegion(node.id);
                            }
                        if (GUILayout.Button("Select", GUILayout.Width(55))) Selection.activeObject = node.island;
                    }
                if (GUILayout.Button("Clear Field"))
                {
                    generator.ClearField();
                    GUIUtility.ExitGUI();
                }
            }
        }

        public override bool RequiresConstantRepaint() => Application.isPlaying;

        private void OnSceneGUI()
        {
            FragmentGroundGenerator generator = (FragmentGroundGenerator)target;
            if (!Application.isPlaying || generator.GeneratedMap == null) return;
            Color previous = Handles.color;
            for (int index = 0; index < generator.GeneratedMap.Nodes.Count; index++)
            {
                FragmentRevealGroup group = generator.GeneratedMap.Nodes[index].island;
                Handles.color = Color.HSVToRGB((index * 0.618034f) % 1f, 0.65f, 1f);
                foreach (FragmentBoundaryPath boundary in generator.GetRegionBoundaryPaths(index))
                    Handles.DrawAAPolyLine(2f, generator.transform.TransformPoint(boundary.points[0] + Vector3.up * 0.025f),
                        generator.transform.TransformPoint(boundary.points[1] + Vector3.up * 0.025f));
                Handles.Label(group.transform.position + generator.transform.up * 0.05f, group.name);
            }
            Handles.color = previous;
        }
    }
}
