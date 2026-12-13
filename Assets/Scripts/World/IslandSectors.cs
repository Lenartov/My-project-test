using System;
using UnityEngine;

namespace RealtimeCardPrototype
{
    internal static class BattleLines
    {
        internal static LineRenderer Create(Transform owner, Material material, string name, float width, Color color)
        {
            LineRenderer line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(owner, false);
            line.positionCount = 2;
            line.sharedMaterial = material;
            line.widthMultiplier = width;
            line.startColor = line.endColor = color;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        internal static void Arc(LineRenderer line, float radius, float start, float width)
        {
            line.useWorldSpace = false;
            line.loop = width == 360f;
            int segments = Mathf.CeilToInt(width / 5f);
            line.positionCount = line.loop ? segments : segments + 1;
            float gap = line.loop ? 0f : Mathf.Min(3f, width * 0.1f);
            for (int i = 0; i < line.positionCount; i++)
            {
                float angle = (start + gap + (width - 2f * gap) * i / segments) * Mathf.Deg2Rad;
                line.SetPosition(i, new Vector3(Mathf.Sin(angle) * radius, 0.045f, Mathf.Cos(angle) * radius));
            }
        }
    }

    internal sealed class IslandSectors
    {
        private sealed class Arc
        {
            internal float End;
            internal float Base;
            internal float ExposedUntil;
            internal float FlashUntil;
            internal LineRenderer Edge;
            internal LineRenderer Guard;
        }

        private readonly Transform root;
        private readonly float start;
        private readonly Arc[] arcs;
        internal int Preview = -1;
        internal bool Open;

        internal IslandSectors(Transform root, Material material, float radius, float start,
            params (float width, float multiplier)[] layout)
        {
            if (layout.Length < 1 || layout.Length > 6 || !float.IsFinite(start))
                throw new ArgumentException("Expected one to six sectors and a finite start angle.");
            this.root = root;
            this.start = start;
            arcs = new Arc[layout.Length];
            float offset = 0f;
            for (int i = 0; i < layout.Length; i++)
            {
                (float width, float multiplier) = layout[i];
                if (!(width > 0f && width <= 360f && multiplier > 0f && float.IsFinite(multiplier)))
                    throw new ArgumentException("Invalid sector width or multiplier.");
                Arc arc = new Arc { Base = multiplier, End = offset + width };
                arcs[i] = arc;
                arc.Edge = BattleLines.Create(root, material, "Sector", 0.025f, Color.white);
                BattleLines.Arc(arc.Edge, radius, start + offset, width);
                if (multiplier < 1f)
                {
                    arc.Guard = BattleLines.Create(root, material, "Guard", 0.022f, Color.white);
                    BattleLines.Arc(arc.Guard, radius + 0.06f, start + offset, width);
                }
                offset += width;
            }
            if (!Mathf.Approximately(offset, 360f)) throw new ArgumentException("Sectors must cover one circle.");
        }

        internal int Index(Vector3 entry)
        {
            Vector3 local = root.InverseTransformPoint(entry);
            float angle = Mathf.Repeat(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg - start, 360f);
            for (int i = 0; i < arcs.Length - 1; i++)
                if (angle < arcs[i].End) return i;
            return arcs.Length - 1;
        }

        internal float Multiplier(int index)
        {
            Arc arc = arcs[index];
            return (Open && index == 0) || arc.ExposedUntil > Time.time ? Mathf.Max(IslandBalance.Vulnerable, arc.Base) : arc.Base;
        }

        internal void Expose(int index) => arcs[index].ExposedUntil = Time.time + IslandBalance.ExposureSeconds;
        internal void Flash(int index) => arcs[index].FlashUntil = Time.time + 0.18f;

        internal void Refresh()
        {
            for (int i = 0; i < arcs.Length; i++)
            {
                Arc arc = arcs[i];
                float power = Multiplier(i);
                if (arc.Guard != null) arc.Guard.enabled = power < 1f;
                float width = power > 1f ? 0.052f + 0.009f * Mathf.Sin(Time.time * 6f) : 0.025f;
                arc.Edge.widthMultiplier = i == Preview || arc.FlashUntil > Time.time ? 0.095f : width;
            }
        }
    }
}
