using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace SurfaceFragments.Editor
{
    [CustomEditor(typeof(FragmentGroundGenerator))]
    public sealed class FragmentGroundGeneratorEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            FragmentGroundGenerator generator = (FragmentGroundGenerator)target;
            DrawDefaultInspector();
            bool valid = true;
            try
            {
                double estimate = generator.EstimateVertices();
                EditorGUILayout.HelpBox("Voronoi ground: Shape Irregularity controls polygon variation; Height Change Chance affects whole regions. Regions at or below Void Height Threshold are omitted; set water height separately. Approximate geometry budget: " + estimate.ToString("N0") +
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
                EditorGUILayout.LabelField("Fragments", generator.GeneratedFragmentCount.ToString("N0"));
                EditorGUILayout.LabelField("Vertices", generator.GeneratedVertexCount.ToString("N0"));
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
                        EditorGUILayout.LabelField(node.id + " (" + generator.GetRegionOutline(index).Count + " sides, h " +
                            node.island.transform.localPosition.y.ToString("0.##") + "): " + generator.GeneratedMap.GetVisibility(node.id));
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
                IReadOnlyList<Vector2> outline = generator.GetRegionOutline(index);
                Vector3[] points = new Vector3[outline.Count + 1];
                float elevation = group.transform.localPosition.y + 0.025f;
                for (int point = 0; point < outline.Count; point++)
                    points[point] = generator.transform.TransformPoint(new Vector3(outline[point].x, elevation, outline[point].y));
                points[outline.Count] = points[0];
                Handles.color = Color.HSVToRGB((index * 0.618034f) % 1f, 0.65f, 1f);
                Handles.DrawAAPolyLine(2f, points);
                Handles.Label(group.transform.position + generator.transform.up * 0.05f, group.name);
            }
            Handles.color = previous;
        }
    }
}
