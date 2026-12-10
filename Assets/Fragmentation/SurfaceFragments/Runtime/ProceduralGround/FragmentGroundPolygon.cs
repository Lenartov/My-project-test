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

        public static List<Vertex> Clockwise(IReadOnlyList<Vector2> points)
        {
            List<Vertex> result = new List<Vertex>();
            double signedArea = 0d;
            for (int index = 0; index < points.Count; index++)
            {
                Vector2 next = points[(index + 1) % points.Count];
                signedArea += (double)points[index].x * next.y - (double)next.x * points[index].y;
                result.Add(new Vertex { point = points[index], neighbor = -1 });
            }
            if (signedArea > 0d) result.Reverse();
            return result;
        }

        public static List<List<Vertex>> Decompose(IReadOnlyList<Vector2> points, float relativeTolerance = 0.000001f)
        {
            Vector2[] prepared = FragmentIslandFootprint.Prepare(points, out int[] triangles, relativeTolerance);
            List<Vertex> polygon = Clockwise(prepared);
            bool convex = true;
            for (int index = 0; index < polygon.Count; index++)
            {
                Vector2 first = polygon[(index + 1) % polygon.Count].point - polygon[index].point;
                Vector2 second = polygon[(index + 2) % polygon.Count].point - polygon[(index + 1) % polygon.Count].point;
                if ((double)first.x * second.y - (double)first.y * second.x > 0d) { convex = false; break; }
            }
            List<List<Vertex>> result = new List<List<Vertex>>();
            if (convex) result.Add(polygon);
            else
                for (int index = 0; index < triangles.Length; index += 3)
                    result.Add(Clockwise(new[] { prepared[triangles[index]], prepared[triangles[index + 1]], prepared[triangles[index + 2]] }));
            return result;
        }

        public static List<List<Vertex>> Subtract(List<Vertex> source, List<Vertex> cutter, float epsilon)
        {
            List<List<Vertex>> result = new List<List<Vertex>>();
            List<Vertex> intersection = Intersection(source, cutter);
            if (intersection.Count < 3 || Area(intersection) <= epsilon * epsilon)
            {
                result.Add(source);
                return result;
            }
            List<Vertex> inside = source;
            for (int edge = 0; edge < cutter.Count && inside.Count >= 3; edge++)
            {
                Vector2 a = cutter[edge].point;
                Vector2 b = cutter[(edge + 1) % cutter.Count].point;
                Vector2 normal = Outward(a, b);
                float offset = Vector2.Dot(normal, a);
                List<Vertex> outside = Clip(inside, -normal, -offset, -1);
                if (outside.Count >= 3 && Area(outside) > epsilon * epsilon) result.Add(outside);
                inside = Clip(inside, normal, offset, -1);
            }
            return result;
        }

        public static List<Vertex> Intersection(List<Vertex> source, List<Vertex> cutter)
        {
            List<Vertex> intersection = source;
            for (int edge = 0; edge < cutter.Count && intersection.Count >= 3; edge++)
            {
                Vector2 a = cutter[edge].point;
                Vector2 b = cutter[(edge + 1) % cutter.Count].point;
                Vector2 normal = Outward(a, b);
                intersection = Clip(intersection, normal, Vector2.Dot(normal, a), -1);
            }
            return intersection;
        }

        public static bool SharedSegment(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float epsilon,
            out float start, out float end)
        {
            Vector2 direction = b - a;
            float length = direction.magnitude;
            start = end = 0f;
            if (length <= epsilon) return false;
            direction /= length;
            Vector2 normal = new Vector2(-direction.y, direction.x);
            if (Mathf.Abs(Vector2.Dot(c - a, normal)) > epsilon || Mathf.Abs(Vector2.Dot(d - a, normal)) > epsilon) return false;
            float first = Vector2.Dot(c - a, direction);
            float second = Vector2.Dot(d - a, direction);
            start = Mathf.Max(0f, Mathf.Min(first, second));
            end = Mathf.Min(length, Mathf.Max(first, second));
            return end - start > epsilon;
        }

        public static bool Contains(List<Vertex> polygon, Vector2 point, float epsilon)
        {
            for (int edge = 0; edge < polygon.Count; edge++)
                if (Vector2.Dot(Outward(polygon[edge].point, polygon[(edge + 1) % polygon.Count].point),
                    point - polygon[edge].point) > epsilon) return false;
            return true;
        }
    }
}
