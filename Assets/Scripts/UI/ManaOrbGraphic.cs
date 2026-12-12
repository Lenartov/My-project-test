using UnityEngine;
using UnityEngine.UI;

namespace RealtimeCardPrototype
{
    internal sealed class ManaOrbGraphic : MaskableGraphic
    {
        private const float Radius = 51f;
        private const float MotionDuration = 1.1f;
        private static readonly Color32 Ink = new Color32(28, 16, 33, 255);
        private static readonly Color32 Gold = new Color32(255, 226, 156, 255);
        private static readonly Color32 Bronze = new Color32(154, 85, 45, 255);
        private int current = -1;
        private int maximum;
        private float level;
        private float startLevel;
        private float targetLevel;
        private float elapsed = MotionDuration;
        private float phase;
        private bool gaining;

        internal void SetMana(int amount, int capacity)
        {
            if (current == amount && maximum == capacity) return;
            targetLevel = capacity > 0 ? (float)amount / capacity : 0f;
            if (current < 0)
            {
                level = startLevel = targetLevel;
            }
            else
            {
                gaining = amount > current;
                startLevel = level;
                elapsed = 0f;
            }
            current = amount;
            maximum = capacity;
            SetVerticesDirty();
        }

        internal void Tick(float seconds)
        {
            if (elapsed >= MotionDuration && (level <= 0f || level >= 1f)) return;
            phase = Mathf.Repeat(phase + seconds * 2.4f, 2f * Mathf.PI);
            elapsed = Mathf.Min(MotionDuration, elapsed + seconds);
            level = Mathf.SmoothStep(startLevel, targetLevel, elapsed / 0.32f);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Disc(mesh, Vector2.zero, 59f, Ink, Ink);
            Disc(mesh, Vector2.zero, 57f, Bronze, Gold);
            Disc(mesh, Vector2.zero, 53f, Ink, Ink);
            Disc(mesh, Vector2.zero, Radius, new Color32(47, 44, 95, 255), new Color32(9, 15, 45, 255));
            if (level > 0f) DrawLiquid(mesh);
            if (gaining && elapsed < MotionDuration) DrawBubbles(mesh);

            // A dark glass edge and a pair of curved reflections keep the volume legible at any level.
            Arc(mesh, 0f, 360f, 40f, 51f, Color.clear, new Color32(5, 7, 52, 150));
            Arc(mesh, 107f, 158f, 41f, 46f, new Color32(214, 248, 255, 65), new Color32(230, 252, 255, 210));
            Arc(mesh, 284f, 329f, 45f, 47f, Color.clear, new Color32(120, 240, 255, 220));
            Disc(mesh, new Vector2(-25f, 29f), 3.2f, new Color32(192, 244, 255, 130), Color.white);
        }

        private float Surface(float x)
        {
            float ripple = Mathf.Sin(phase + x * 0.065f) * 1.7f;
            float impact = Mathf.Sin(elapsed * 17f + x * 0.075f) * (gaining ? 4f : 8f);
            ripple += impact * (1f - elapsed / MotionDuration);
            return Mathf.Lerp(-Radius, Radius, level) + ripple * Mathf.Clamp01(6f * Mathf.Min(level, 1f - level));
        }

        private void DrawLiquid(VertexHelper mesh)
        {
            const int columns = 64;
            for (int i = 0; i <= columns; i++)
            {
                float angle = Mathf.PI * i / columns;
                float x = -Radius * Mathf.Cos(angle);
                float edge = Mathf.Max(0f, Radius * Mathf.Sin(angle));
                float surface = Surface(x);
                float top = Mathf.Clamp(surface, -edge, edge);
                float crest = Mathf.Clamp(surface - 2.4f, -edge, edge);
                int index = mesh.currentVertCount;
                mesh.AddVert(new Vector2(x, -edge), new Color32(28, 25, 166, 255), Vector2.zero);
                mesh.AddVert(new Vector2(x, Mathf.Lerp(-edge, crest, 0.55f)), new Color32(15, 102, 242, 255), Vector2.zero);
                mesh.AddVert(new Vector2(x, crest), new Color32(31, 222, 255, 255), Vector2.zero);
                mesh.AddVert(new Vector2(x, top), new Color32(186, 255, 255, 255), Vector2.zero);
                if (i == 0) continue;
                for (int j = index; j < index + 3; j++)
                {
                    mesh.AddTriangle(j - 4, j - 3, j);
                    mesh.AddTriangle(j, j - 3, j + 1);
                }
            }
        }

        private void DrawBubbles(VertexHelper mesh)
        {
            for (int i = 0; i < 6; i++)
            {
                float t = (elapsed - i * 0.065f) / 0.75f;
                if (t <= 0f || t >= 1f) continue;
                float x = (i % 2 == 0 ? -1f : 1f) * (21f + i * 2f) + 3f * Mathf.Sin(t * 7f + i);
                float edge = Mathf.Sqrt(Radius * Radius - x * x) - 4f;
                float top = Mathf.Min(edge, Surface(x) - 4f);
                if (top <= -edge) continue;
                float radius = (2f + i % 3) * Mathf.Sin(t * Mathf.PI);
                Disc(mesh, new Vector2(x, Mathf.Lerp(-edge, top, t)), radius,
                    new Color32(73, 222, 255, 75), new Color32(229, 255, 255, 245));
            }
        }

        private static void Disc(VertexHelper mesh, Vector2 center, float radius, Color bottom, Color top)
        {
            int origin = mesh.currentVertCount;
            int steps = radius < 5f ? 12 : 64;
            mesh.AddVert(center, Color.Lerp(bottom, top, 0.5f), Vector2.zero);
            for (int i = 0; i <= steps; i++)
            {
                float angle = i * 2f * Mathf.PI / steps;
                Vector2 direction = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
                mesh.AddVert(center + direction * radius, Color.Lerp(bottom, top, direction.y * 0.5f + 0.5f), Vector2.zero);
                if (i > 0) mesh.AddTriangle(origin, origin + i, origin + i + 1);
            }
        }

        private static void Arc(VertexHelper mesh, float from, float to, float inner, float outer, Color inside, Color outside)
        {
            int steps = Mathf.CeilToInt((to - from) / 5f);
            for (int i = 0; i <= steps; i++)
            {
                float angle = Mathf.Lerp(from, to, (float)i / steps) * Mathf.Deg2Rad;
                Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                int index = mesh.currentVertCount;
                mesh.AddVert(direction * inner, inside, Vector2.zero);
                mesh.AddVert(direction * outer, outside, Vector2.zero);
                if (i == 0) continue;
                mesh.AddTriangle(index - 2, index, index - 1);
                mesh.AddTriangle(index - 1, index, index + 1);
            }
        }
    }
}
