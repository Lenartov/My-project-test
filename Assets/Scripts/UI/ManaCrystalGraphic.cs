using UnityEngine;
using UnityEngine.UI;

namespace RealtimeCardPrototype
{
    internal sealed class ManaCrystalGraphic : MaskableGraphic
    {
        private float progress;
        private bool full;

        public void SetProgress(float fraction, bool isFull)
        {
            if (progress == fraction && full == isFull) return;
            progress = fraction;
            full = isFull;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Color32 accent = full ? new Color32(255, 213, 97, 255) : new Color32(85, 240, 255, 255);
            Arc(mesh, 0f, 68f, 1f, new Color32(14, 35, 82, 245), new Color32(4, 12, 35, 235));
            Arc(mesh, 60f, 66f, 1f, new Color32(46, 73, 110, 255), new Color32(78, 111, 151, 255));
            Arc(mesh, 60f, 66f, progress, accent, Color.white);
            Arc(mesh, 66f, 76f, progress, new Color32(accent.r, accent.g, accent.b, 95), Color.clear);
        }

        private static void Arc(VertexHelper mesh, float inner, float outer, float fraction,
            Color32 innerColor, Color32 outerColor)
        {
            const int segments = 96;
            int count = Mathf.CeilToInt(fraction * segments);
            for (int i = 0; i <= count; i++)
            {
                float angle = Mathf.Min(i / (float)segments, fraction) * Mathf.PI * 2f;
                Vector2 direction = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
                int index = mesh.currentVertCount;
                mesh.AddVert(direction * inner, innerColor, Vector2.zero);
                mesh.AddVert(direction * outer, outerColor, Vector2.zero);
                if (i == 0) continue;
                mesh.AddTriangle(index - 2, index - 1, index + 1);
                mesh.AddTriangle(index - 2, index + 1, index);
            }
        }
    }
}
