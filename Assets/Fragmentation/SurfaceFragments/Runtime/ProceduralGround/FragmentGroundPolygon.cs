using System.Collections.Generic;
using UnityEngine;

namespace SurfaceFragments
{
    internal static class FragmentGroundPolygon
    {
        internal struct Vertex
        {
            public Vector2 point;
            // Region across the incoming edge; -1 is the outside rim, -2 an internal fragment cut.
            public int neighbor;
        }

        public static List<Vertex> Rectangle(Vector2 min, Vector2 max, int neighbor)
        {
            return new List<Vertex>
            {
                new Vertex { point = min, neighbor = neighbor },
                new Vertex { point = new Vector2(min.x, max.y), neighbor = neighbor },
                new Vertex { point = max, neighbor = neighbor },
                new Vertex { point = new Vector2(max.x, min.y), neighbor = neighbor }
            };
        }

        public static List<Vertex> Clip(List<Vertex> source, Vector2 normal, float offset, int neighbor)
        {
            List<Vertex> result = new List<Vertex>(source.Count + 1);
            if (source.Count == 0) return result;
            Vertex previous = source[source.Count - 1];
            double previousDistance = (double)normal.x * previous.point.x + (double)normal.y * previous.point.y - offset;
            foreach (Vertex current in source)
            {
                double distance = (double)normal.x * current.point.x + (double)normal.y * current.point.y - offset;
                if ((previousDistance <= 0d) != (distance <= 0d))
                {
                    float t = (float)(previousDistance / (previousDistance - distance));
                    result.Add(new Vertex { point = Vector2.LerpUnclamped(previous.point, current.point, t),
                        neighbor = previousDistance <= 0d ? current.neighbor : neighbor });
                }
                if (distance <= 0d) result.Add(current);
                previous = current;
                previousDistance = distance;
            }
            for (int index = result.Count - 1; index > 0; index--)
                if ((result[index].point - result[index - 1].point).sqrMagnitude < 1e-12f) result.RemoveAt(index);
            if (result.Count > 1 && (result[0].point - result[result.Count - 1].point).sqrMagnitude < 1e-12f)
            {
                Vertex first = result[0];
                first.neighbor = result[result.Count - 1].neighbor;
                result[0] = first;
                result.RemoveAt(result.Count - 1);
            }
            return result;
        }

        public static Vector2 Outward(Vector2 a, Vector2 b)
        {
            Vector2 edge = b - a;
            return new Vector2(-edge.y, edge.x).normalized;
        }

        public static float Area(List<Vertex> polygon)
        {
            double area = 0d;
            for (int index = 0; index < polygon.Count; index++)
            {
                Vector2 a = polygon[index].point;
                Vector2 b = polygon[(index + 1) % polygon.Count].point;
                area += (double)a.x * b.y - (double)b.x * a.y;
            }
            return (float)System.Math.Abs(area * 0.5d);
        }
    }
}
