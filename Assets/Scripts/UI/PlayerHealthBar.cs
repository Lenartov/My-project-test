using UnityEngine;
using UnityEngine.UI;

namespace RealtimeCardPrototype
{
    internal sealed class PlayerHealthBar : MaskableGraphic
    {
        private const float FillDuration = 0.23f;
        private const float TrailDelay = 0.18f;
        private const float TrailDuration = 0.44f;
        private const float ResetDelay = 0.34f;
        private const float HealDuration = 0.55f;
        private const float RippleDuration = 1.1f;
        private const float HalfWidth = 140f;
        private const float Radius = 16f;
        private static readonly Color32 Ink = new Color32(28, 16, 33, 255);
        private static readonly Color32 Gold = new Color32(255, 226, 156, 255);
        private static readonly Color32 Bronze = new Color32(154, 85, 45, 255);
        private static readonly Color32 Shadow = new Color32(16, 10, 27, 105);

        private float fill = 1f;
        private float trail = 1f;
        private float target = 1f;
        private float startFill;
        private float startTrail;
        private float elapsed = RippleDuration;
        private float phase;
        private bool resetting;
        private bool healing;

        internal bool ShowingDefeat => resetting && elapsed < ResetDelay;

        internal void SetHealth(float fraction, bool initial)
        {
            target = fraction;
            if (initial)
            {
                fill = trail = target;
                SetVerticesDirty();
            }
        }

        internal void PlayHit(bool defeated)
        {
            if (ShowingDefeat && !defeated) return;
            healing = false;
            startFill = fill;
            startTrail = trail;
            elapsed = 0f;
            resetting = defeated;
        }

        internal void PlayHeal()
        {
            healing = true;
            if (ShowingDefeat) return;

            startFill = startTrail = fill;
            trail = fill;
            elapsed = 0f;
            resetting = false;
        }

        internal void Tick(float seconds)
        {
            if (elapsed >= RippleDuration && (fill <= 0f || fill >= 1f)) return;
            phase = Mathf.Repeat(phase + seconds * 2.4f, Mathf.PI * 2f);
            elapsed = Mathf.Min(RippleDuration, elapsed + seconds);
            if (elapsed >= TrailDelay + TrailDuration)
            {
                fill = trail = target;
                SetVerticesDirty();
                return;
            }

            // The prototype restores HP immediately on defeat. Show the last hit before refilling.
            if (resetting)
            {
                fill = Mathf.SmoothStep(startFill, 0f, elapsed / FillDuration);
                trail = Mathf.SmoothStep(startTrail, 0f, elapsed / ResetDelay);
                if (elapsed >= ResetDelay)
                    fill = trail = Mathf.SmoothStep(0f, target, (elapsed - ResetDelay) / FillDuration);
            }
            else
            {
                fill = Mathf.SmoothStep(startFill, target, elapsed / FillDuration);
                trail = healing ? fill : Mathf.SmoothStep(startTrail, target, (elapsed - TrailDelay) / TrailDuration);
            }
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            float pulse = Mathf.Sin(Mathf.PI * Mathf.Clamp01(elapsed / 0.32f));
            Vector2 axis = rectTransform.rect.center;
            Capsule(mesh, axis + Vector2.down * 3f, 147f, 24f, Shadow, Shadow);
            Capsule(mesh, axis, 146f, 23f, Ink, Ink);
            Capsule(mesh, axis, 144f, 21f, Bronze, Gold);
            Capsule(mesh, axis, 142f, 19f, Ink, new Color32(66, 28, 44, 255));

            if (trail > fill)
            {
                float opacity = Mathf.Clamp01((trail - fill) * 35f);
                Color trailTop = Gold;
                trailTop.a = opacity;
                Capsule(mesh, axis, HalfWidth, Radius, new Color(0.99f, 0.44f, 0.18f, opacity), trailTop, trail);
            }
            if (fill > 0f) DrawLiquid(mesh, axis, pulse);
            Capsule(mesh, axis + Vector2.up * 10f, HalfWidth - 6f, 3f, Color.clear,
                new Color32(255, 239, 213, 105));

            for (int i = 1; i <= 3; i++)
            {
                float x = axis.x + HalfWidth * (i * 0.5f - 1f);
                Capsule(mesh, new Vector2(x, axis.y - 13f), 1f, 3f, Gold, Bronze);
                Capsule(mesh, new Vector2(x, axis.y + 13f), 1f, 3f, Bronze, Gold);
            }
        }

        private void DrawLiquid(VertexHelper mesh, Vector2 axis, float pulse)
        {
            const int rows = 32;
            float cutoff = HalfWidth * (2f * fill - 1f);
            float amplitude = Mathf.Clamp01((HalfWidth - Mathf.Abs(cutoff)) / Radius);
            float impact = Mathf.Sin(elapsed * 18f) * Mathf.Exp(-4f * elapsed) * 13f;
            float healTime = resetting ? elapsed - ResetDelay : elapsed;
            float glow = healing && healTime >= 0f ? Mathf.SmoothStep(1f, 0f, healTime / HealDuration) : 0f;
            Color top = Color.Lerp(new Color32(255, 82, 95, 255), new Color32(113, 255, 166, 255), glow);
            top = Color.Lerp(top, Color.white, pulse * 0.55f);
            Color bottom = Color.Lerp(new Color32(160, 9, 47, 255), new Color32(3, 158, 92, 255), glow);
            Color crest = Color.Lerp(top, new Color32(255, 220, 184, 255), 0.85f * amplitude);

            // Clip each horizontal slice to the rounded glass, including the bright liquid edge.
            for (int i = 0; i <= rows; i++)
            {
                float angle = Mathf.PI * i / rows;
                float height = -Mathf.Cos(angle);
                float span = HalfWidth - Radius + Radius * Mathf.Sin(angle);
                float wave = 2.2f * Mathf.Sin(phase + height * 3.5f) + impact * Mathf.Sin(height * 2.6f);
                float surface = cutoff + amplitude * (wave + 3f * (height * height - 0.33f));
                Vector2 row = axis + Vector2.up * (height * Radius);
                Color tint = Color.Lerp(bottom, top, (height + 1f) * 0.5f);
                int index = mesh.currentVertCount;
                mesh.AddVert(row - Vector2.right * span, tint, Vector2.zero);
                mesh.AddVert(row + Vector2.right * Mathf.Clamp(surface - 7f, -span, span), tint, Vector2.zero);
                mesh.AddVert(row + Vector2.right * Mathf.Clamp(surface - 1.8f, -span, span), top, Vector2.zero);
                mesh.AddVert(row + Vector2.right * Mathf.Clamp(surface, -span, span), crest, Vector2.zero);
                if (i == 0) continue;
                for (int j = index; j < index + 3; j++)
                {
                    mesh.AddTriangle(j - 4, j, j - 3);
                    mesh.AddTriangle(j - 3, j, j + 1);
                }
            }
        }

        private static void Capsule(VertexHelper mesh, Vector2 center, float halfWidth, float halfHeight,
            Color bottom, Color top, float fraction = 1f)
        {
            if (fraction <= 0f) return;
            int steps = halfHeight <= 3f ? 4 : 24;
            float radius = Mathf.Min(halfWidth, halfHeight);
            float cutoff = halfWidth * (2f * fraction - 1f);
            for (int i = 0; i <= steps; i++)
            {
                float angle = Mathf.PI * i / steps;
                float height = -Mathf.Cos(angle);
                float span = halfWidth - radius + radius * Mathf.Sin(angle);
                Vector2 row = center + Vector2.up * (height * halfHeight);
                Color32 tint = Color.Lerp(bottom, top, (height + 1f) * 0.5f);
                int index = mesh.currentVertCount;
                mesh.AddVert(row - Vector2.right * span, tint, Vector2.zero);
                mesh.AddVert(row + Vector2.right * Mathf.Clamp(cutoff, -span, span), tint, Vector2.zero);
                if (i == 0) continue;
                mesh.AddTriangle(index - 2, index, index + 1);
                mesh.AddTriangle(index - 2, index + 1, index - 1);
            }
        }
    }
}
