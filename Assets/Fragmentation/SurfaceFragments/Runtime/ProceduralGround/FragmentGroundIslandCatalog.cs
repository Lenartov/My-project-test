using System;
using System.Collections.Generic;
using UnityEngine;

namespace SurfaceFragments
{
    [CreateAssetMenu(menuName = "Surface Fragments/Ground Island Catalog")]
    public sealed class FragmentGroundIslandCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public string id;
            public FragmentRevealGroup prefab;
            [Min(0f)] public float weight = 1f;
            [Min(1)] public int maximumInstances = 1;
            [Tooltip("Platform top in prefab-root local space, excluding decoration height.")]
            public float surfaceHeight;
            public List<float> rotations = new List<float> { 0f, 90f, 180f, 270f };
        }

        internal sealed class Template
        {
            public Entry entry;
            public Vector2[] outline;
            public int[] triangles;
            public float bottom;
        }

        [SerializeField, Min(0)] private int minimumCount = 1;
        [SerializeField, Min(0)] private int maximumCount = 2;
        [SerializeField, Tooltip("Platform elevation in generator-local space. Touching procedural regions use this same height.")]
        private float surfaceElevation;
        [SerializeField, Min(0f), Tooltip("Small cut-off components are removed at open shores or transferred to larger procedural neighbors. Zero disables area-based cleanup.")]
        private float minimumRemnantArea = 2f;
        [SerializeField, Min(0f), Tooltip("Thin attachments beside authored islands are removed at open shores or transferred to larger land neighbors. Zero disables width-based cleanup.")]
        private float minimumRemnantWidth = 2f;
        [SerializeField] private List<Entry> entries = new List<Entry>();

        internal int MinimumCount => minimumCount;
        internal int MaximumCount => maximumCount;
        internal float SurfaceElevation => surfaceElevation;
        internal float MinimumRemnantArea => minimumRemnantArea;
        internal float MinimumRemnantWidth => minimumRemnantWidth;

        internal List<Template> ReadTemplates()
        {
            if (minimumCount < 0 || maximumCount < minimumCount || !float.IsFinite(surfaceElevation) ||
                !float.IsFinite(minimumRemnantArea) || minimumRemnantArea < 0f ||
                !float.IsFinite(minimumRemnantWidth) || minimumRemnantWidth < 0f || maximumCount == int.MaxValue)
                throw new ArgumentException("Use a valid island count range, finite surface elevation and nonnegative remnant area/width.");
            List<Template> result = new List<Template>();
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (Entry entry in entries)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.id) || !ids.Add(entry.id))
                    throw new ArgumentException("Catalog island IDs must be nonempty and unique.");
                if (entry.prefab == null || entry.prefab.gameObject.scene.IsValid() || !entry.prefab.enabled || !entry.prefab.gameObject.activeSelf)
                    throw new ArgumentException("Assign an enabled baked prefab asset for " + entry.id + ".");
                if (!float.IsFinite(entry.weight) || entry.weight < 0f || entry.maximumInstances < 1 ||
                    !float.IsFinite(entry.surfaceHeight) || entry.rotations == null || entry.rotations.Count == 0)
                    throw new ArgumentException("Invalid weight, instance limit, surface height or rotations for " + entry.id + ".");
                foreach (float rotation in entry.rotations)
                    if (!float.IsFinite(rotation)) throw new ArgumentException("Use finite rotations for " + entry.id + ".");
                Vector3 scale = entry.prefab.transform.localScale;
                if (!float.IsFinite(scale.x) || !float.IsFinite(scale.y) || !float.IsFinite(scale.z) ||
                    scale.x <= 0f || scale.y <= 0f || scale.z <= 0f)
                    throw new ArgumentException("The island root needs finite positive scale: " + entry.id);
                if (entry.prefab.GetComponentsInChildren<FragmentRevealGroup>(true).Length != 1)
                    throw new ArgumentException("Use one root reveal group per catalog prefab: " + entry.id);
                FragmentIslandPorts ports = entry.prefab.GetComponent<FragmentIslandPorts>();
                if (ports == null || ports.Footprint.Count < 3)
                    throw new ArgumentException("Author an explicit platform footprint on FragmentIslandPorts: " + entry.id);
                ports.ValidatePorts();
                Vector2[] outline = FragmentIslandFootprint.Prepare(ports.Footprint, out int[] triangles);
                FragmentRevealRenderer[] renderers = entry.prefab.GetComponentsInChildren<FragmentRevealRenderer>(true);
                if (renderers.Length == 0) throw new ArgumentException("The prefab has no baked fragment renderers: " + entry.id);
                float bottom = float.PositiveInfinity;
                foreach (FragmentRevealRenderer renderer in renderers)
                {
                    if (renderer.Data == null || renderer.Data.Mesh == null)
                        throw new ArgumentException("Missing baked mesh data in " + entry.id);
                    Matrix4x4 relative = entry.prefab.transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                    Bounds bounds = renderer.Data.Mesh.bounds;
                    for (int corner = 0; corner < 8; corner++)
                        bottom = Mathf.Min(bottom, relative.MultiplyPoint3x4(bounds.center + Vector3.Scale(bounds.extents,
                            new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1))).y);
                }
                result.Add(new Template { entry = entry, outline = outline, triangles = triangles, bottom = bottom });
            }
            result.Sort((first, second) => string.CompareOrdinal(first.entry.id, second.entry.id));
            if (maximumCount > 0 && !result.Exists(template => template.entry.weight > 0f))
                throw new ArgumentException("Add at least one catalog island with positive weight.");
            return result;
        }
    }
}
