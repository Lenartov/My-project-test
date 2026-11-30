using UnityEngine;

namespace SurfaceFragments
{
    [DisallowMultipleComponent]
    public sealed class FragmentIslandMapShowcase : MonoBehaviour
    {
        [SerializeField] private FragmentIslandMapGenerator generator;
        [SerializeField] private Camera viewCamera;
        [SerializeField] private bool revealAllOnGeneration = true;

        private void Awake()
        {
            generator.MapGenerated += OnMapGenerated;
        }

        private void OnDestroy()
        {
            if (generator != null) generator.MapGenerated -= OnMapGenerated;
        }

        private void OnMapGenerated(FragmentIslandMap map)
        {
            FrameLayout(generator.GeneratedLayout);
            if (revealAllOnGeneration)
                foreach (FragmentIslandMap.Node node in map.Nodes) map.OpenIsland(node.id);
        }

        public void FrameLayout(FragmentIslandLayout layout)
        {
            Bounds bounds = new Bounds(generator.transform.TransformPoint(layout.Placements[0].position), Vector3.zero);
            for (int i = 0; i < layout.Placements.Count; i++)
                foreach (Vector2 point in layout.GetFootprint(i))
                {
                    Vector3 bottom = generator.transform.TransformPoint(new Vector3(point.x, layout.Placements[i].position.y - 1f, point.y));
                    bounds.Encapsulate(bottom);
                    bounds.Encapsulate(bottom + Vector3.up * 6f);
                }
            Quaternion rotation = Quaternion.Euler(52f, -25f, 0f);
            Vector3 right = rotation * Vector3.right;
            Vector3 up = rotation * Vector3.up;
            float halfWidth = 0f;
            float halfHeight = 0f;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = Vector3.Scale(bounds.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                halfWidth = Mathf.Max(halfWidth, Mathf.Abs(Vector3.Dot(corner, right)));
                halfHeight = Mathf.Max(halfHeight, Mathf.Abs(Vector3.Dot(corner, up)));
            }
            viewCamera.orthographic = true;
            viewCamera.orthographicSize = Mathf.Max(halfHeight, halfWidth / viewCamera.aspect) * 1.12f;
            viewCamera.transform.SetPositionAndRotation(bounds.center - rotation * Vector3.forward * (bounds.size.magnitude + 15f), rotation);
        }
    }
}
