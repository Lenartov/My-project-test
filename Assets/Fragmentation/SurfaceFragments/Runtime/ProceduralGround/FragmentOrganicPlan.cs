using System;
using System.Collections.Generic;
using UnityEngine;

namespace SurfaceFragments
{
    // A geometry-independent planning stage. The hex lattice is sampling resolution, not a visible tile set.
    public sealed class FragmentOrganicPlan
    {
        [Serializable]
        public sealed class Settings
        {
            public int seed = 12345;
            public int regionCount = 24;
            public float radius = 65f;
            public float sampleSize = 0.65f;
            public float silhouetteVariation = 0.6f;
            public float sizeVariation = 0.55f;
            public float elongation = 0.75f;
            public float bend = 0.8f;
            public int lakeCount = 2;
            public float lakeRadius = 8f;
            public float minimumLandWidth = 6f;
            public float apronWidth = 4f;
            public int smoothing = 16;
            public bool useCatalogIslandCount = false;
            public int minimumIslands = 2;
            public int maximumIslands = 3;
        }

        public sealed class Region
        {
            public string id;
            public Vector2 center;
            public float area;
            public FragmentRevealGroup prefab;
            public float yaw;
            public Vector2 position;
            public Vector2[] footprint;
            public float reservationRadius;
            internal FragmentGroundIslandCatalog.Template template;
            internal float speed;
            internal float angle;
        }

        public sealed class Cell
        {
            public Vector2 center;
            public int owner = -1;
            public int[] corners;
            internal int q;
            internal int r;
            internal bool land;
            internal bool locked;
            internal bool settled;
            internal float distance = float.PositiveInfinity;
        }

        public struct Border
        {
            public int start;
            public int end;
            public int first;
            public int second;
        }

        private struct Ellipse
        {
            public Vector2 center;
            public Vector2 axes;
            public float angle;
        }

        private struct Arrival
        {
            public int cell;
            public int owner;
            public float time;
            public int order;
        }

        private sealed class ArrivalHeap
        {
            private readonly List<Arrival> values = new List<Arrival>();
            public int Count => values.Count;

            private static bool Before(Arrival a, Arrival b) => a.time < b.time || a.time == b.time && a.order < b.order;

            public void Add(Arrival value)
            {
                int index = values.Count;
                values.Add(value);
                while (index > 0)
                {
                    int parent = (index - 1) / 2;
                    if (!Before(value, values[parent])) break;
                    values[index] = values[parent];
                    index = parent;
                }
                values[index] = value;
            }

            public Arrival Pop()
            {
                Arrival result = values[0];
                Arrival last = values[values.Count - 1];
                values.RemoveAt(values.Count - 1);
                if (values.Count == 0) return result;
                int index = 0;
                while (index * 2 + 1 < values.Count)
                {
                    int child = index * 2 + 1;
                    if (child + 1 < values.Count && Before(values[child + 1], values[child])) child++;
                    if (!Before(values[child], last)) break;
                    values[index] = values[child];
                    index = child;
                }
                values[index] = last;
                return result;
            }
        }

        private static readonly Vector2Int[] Directions =
        {
            new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(-1, 1),
            new Vector2Int(-1, 0), new Vector2Int(0, -1), new Vector2Int(1, -1)
        };
        private static readonly Vector2Int[] Corners =
        {
            new Vector2Int(2, 0), new Vector2Int(1, 1), new Vector2Int(-1, 1),
            new Vector2Int(-2, 0), new Vector2Int(-1, -1), new Vector2Int(1, -1)
        };

        public readonly List<Region> regions = new List<Region>();
        public readonly List<Cell> cells = new List<Cell>();
        public readonly List<Vector2> vertices = new List<Vector2>();
        public readonly List<Border> borders = new List<Border>();
        public Rect bounds { get; private set; }
        public int requestedIslands { get; private set; }
        public int placedIslands { get; private set; }
        public int placedLakes => lakes.Count;
        public int requestedLakes { get; private set; }

        private readonly Settings settings;
        private readonly System.Random random;
        private readonly Dictionary<Vector2Int, int> cellLookup = new Dictionary<Vector2Int, int>();
        private readonly List<Ellipse> lobes = new List<Ellipse>();
        private readonly List<Ellipse> lakes = new List<Ellipse>();
        private readonly ArrivalHeap heap = new ArrivalHeap();
        private readonly Vector2 noiseOffset;
        private int order;

        private FragmentOrganicPlan(Settings settings)
        {
            this.settings = settings;
            random = new System.Random(settings.seed);
            noiseOffset = new Vector2(Next(100f, 10000f), Next(100f, 10000f));
        }

        public static FragmentOrganicPlan Build(Settings settings, FragmentGroundIslandCatalog catalog)
        {
            Validate(settings);
            FragmentOrganicPlan plan = new FragmentOrganicPlan(settings);
            plan.CreateLand();
            plan.PlaceIslands(catalog);
            plan.PlaceLakes();
            plan.ClassifyLand();
            plan.SeedRegions();
            plan.GrowRegions();
            plan.CleanLabels();
            plan.CreateGeometry();
            return plan;
        }

        public static void Validate(Settings value)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            if (!float.IsFinite(value.radius) || value.radius <= 0f || !float.IsFinite(value.sampleSize) || value.sampleSize <= 0f ||
                !float.IsFinite(value.lakeRadius) || value.lakeRadius <= 0f || !float.IsFinite(value.minimumLandWidth) || value.minimumLandWidth <= 0f ||
                !float.IsFinite(value.apronWidth) || value.apronWidth < 0f || value.regionCount < 1 || value.lakeCount < 0 || value.smoothing < 0 || value.smoothing > 64)
                throw new ArgumentException("Use positive radius, sample size, lake radius and land width; nonnegative apron/counts; smoothing in [0, 64].");
            if (value.minimumIslands < 0 || value.maximumIslands < value.minimumIslands || value.maximumIslands == int.MaxValue)
                throw new ArgumentException("Use a nonnegative Minimum Islands and Maximum Islands at least as large as the minimum.");
            float[] fractions = { value.silhouetteVariation, value.sizeVariation, value.elongation, value.bend };
            foreach (float fraction in fractions)
                if (!float.IsFinite(fraction) || fraction < 0f || fraction > 1f)
                    throw new ArgumentException("Shape, size, elongation and bend must be in [0, 1].");
            if (value.radius / value.sampleSize > 220f)
                throw new ArgumentException("The interactive preview supports up to 220 sampling cells per radius. Increase Sample Size or reduce Map Scale.");
            if (value.minimumLandWidth < value.sampleSize * 3f)
                throw new ArgumentException("Minimum Land Width must cover at least three sampling cells.");
        }

        private float Next(float minimum, float maximum) => Mathf.Lerp(minimum, maximum, (float)random.NextDouble());

        private void CreateLand()
        {
            float radius = settings.radius;
            float phase = Next(0f, Mathf.PI * 2f);
            float orientation = Next(0f, 360f);
            for (int index = 0; index < 5; index++)
            {
                float t = (index - 2f) * 0.34f;
                lobes.Add(new Ellipse
                {
                    center = FragmentIslandFootprint.Rotate(new Vector2(t * radius,
                        Mathf.Sin(index * 1.4f + phase) * radius * 0.48f * settings.silhouetteVariation), orientation),
                    axes = new Vector2(radius * Next(0.4f, 0.51f), radius * Next(0.36f, 0.54f)),
                    angle = -orientation * Mathf.Deg2Rad + Next(-0.7f, 0.7f) * settings.silhouetteVariation
                });
            }
            int extent = Mathf.CeilToInt(radius * 1.5f / settings.sampleSize);
            for (int q = -extent; q <= extent; q++)
                for (int r = -extent; r <= extent; r++)
                {
                    Vector2 center = new Vector2(q * 1.5f, (r + q * 0.5f) * Mathf.Sqrt(3f)) * settings.sampleSize;
                    if (CoastDistance(center) < -settings.sampleSize * 3f) continue;
                    cellLookup.Add(new Vector2Int(q, r), cells.Count);
                    cells.Add(new Cell { center = center, q = q, r = r });
                }
        }

        private static float EllipseDistance(Vector2 point, Ellipse ellipse)
        {
            Vector2 relative = point - ellipse.center;
            float sine = Mathf.Sin(ellipse.angle), cosine = Mathf.Cos(ellipse.angle);
            Vector2 local = new Vector2(cosine * relative.x + sine * relative.y, -sine * relative.x + cosine * relative.y);
            return (1f - new Vector2(local.x / ellipse.axes.x, local.y / ellipse.axes.y).magnitude) * Mathf.Min(ellipse.axes.x, ellipse.axes.y);
        }

        private float CoastDistance(Vector2 point)
        {
            float distance = -settings.radius * 10f;
            float smoothing = settings.radius * 0.16f;
            foreach (Ellipse lobe in lobes)
            {
                float other = EllipseDistance(point, lobe);
                float h = Mathf.Clamp01(0.5f + 0.5f * (distance - other) / smoothing);
                distance = Mathf.Lerp(other, distance, h) + smoothing * h * (1f - h);
            }
            return distance;
        }

        private void PlaceIslands(FragmentGroundIslandCatalog catalog)
        {
            if (catalog == null) return;
            List<FragmentGroundIslandCatalog.Template> templates = catalog.ReadTemplates();
            requestedIslands = settings.useCatalogIslandCount
                ? random.Next(catalog.MinimumCount, catalog.MaximumCount + 1)
                : random.Next(settings.minimumIslands, settings.maximumIslands + 1);
            if (requestedIslands > settings.regionCount)
                throw new ArgumentException("Region Count must include the selected number of custom islands. Increase it or reduce Maximum Islands.");
            int[] instances = new int[templates.Count];
            for (int island = 0; island < requestedIslands; island++)
            {
                float total = 0f;
                for (int index = 0; index < templates.Count; index++)
                    if (instances[index] < templates[index].entry.maximumInstances) total += templates[index].entry.weight;
                if (total <= 0f) break;
                float choice = Next(0f, total);
                int selected = -1;
                for (int index = 0; index < templates.Count; index++)
                {
                    if (instances[index] >= templates[index].entry.maximumInstances || templates[index].entry.weight <= 0f) continue;
                    choice -= templates[index].entry.weight;
                    if (choice <= 0f) { selected = index; break; }
                }
                if (selected < 0) throw new InvalidOperationException("Catalog weighted selection failed.");
                FragmentGroundIslandCatalog.Template template = templates[selected];
                Vector3 scale = template.entry.prefab.transform.localScale;
                float yaw = template.entry.rotations[random.Next(template.entry.rotations.Count)];
                Vector2[] footprint = new Vector2[template.outline.Length];
                float radius = 0f;
                for (int point = 0; point < footprint.Length; point++)
                {
                    footprint[point] = FragmentIslandFootprint.Rotate(Vector2.Scale(template.outline[point], new Vector2(scale.x, scale.z)), yaw);
                    radius = Mathf.Max(radius, footprint[point].magnitude);
                }
                radius += settings.apronWidth + settings.sampleSize * 2f;
                List<int> candidates = new List<int>();
                for (int index = 0; index < cells.Count; index++)
                {
                    Vector2 center = cells[index].center;
                    if (CoastDistance(center) < radius + settings.minimumLandWidth) continue;
                    bool overlap = false;
                    foreach (Region existing in regions)
                        if (Vector2.Distance(center, existing.position) < radius + existing.reservationRadius + settings.minimumLandWidth)
                        { overlap = true; break; }
                    if (!overlap) candidates.Add(index);
                }
                if (candidates.Count == 0) continue;
                Vector2 position = cells[candidates[random.Next(candidates.Count)]].center;
                for (int point = 0; point < footprint.Length; point++) footprint[point] += position;
                regions.Add(new Region { id = template.entry.id + "_" + island, center = position, position = position,
                    yaw = yaw, prefab = template.entry.prefab, footprint = footprint, reservationRadius = radius, template = template });
                instances[selected]++;
            }
            placedIslands = regions.Count;
        }

        private void PlaceLakes()
        {
            requestedLakes = settings.lakeCount;
            for (int index = 0; index < settings.lakeCount; index++)
            {
                float radius = settings.lakeRadius * Next(0.85f, 1.25f);
                Ellipse lake = new Ellipse { axes = new Vector2(radius * Next(1f, 1.65f), radius), angle = Next(0f, Mathf.PI) };
                float extent = Mathf.Max(lake.axes.x, lake.axes.y);
                List<int> candidates = new List<int>();
                for (int cell = 0; cell < cells.Count; cell++)
                {
                    Vector2 center = cells[cell].center;
                    if (CoastDistance(center) < extent + settings.minimumLandWidth + settings.sampleSize * 2f) continue;
                    bool fits = true;
                    foreach (Region region in regions)
                        if (Vector2.Distance(center, region.position) < extent + region.reservationRadius + settings.minimumLandWidth) { fits = false; break; }
                    foreach (Ellipse other in lakes)
                        if (Vector2.Distance(center, other.center) < extent + Mathf.Max(other.axes.x, other.axes.y) + settings.minimumLandWidth) { fits = false; break; }
                    if (fits) candidates.Add(cell);
                }
                if (candidates.Count == 0) continue;
                lake.center = cells[candidates[random.Next(candidates.Count)]].center;
                lakes.Add(lake);
            }
        }

        private void ClassifyLand()
        {
            foreach (Cell cell in cells)
            {
                cell.land = CoastDistance(cell.center) >= 0f;
                foreach (Ellipse lake in lakes)
                    if (EllipseDistance(cell.center, lake) >= 0f) { cell.land = false; break; }
                if (!cell.land) continue;
                for (int region = 0; region < regions.Count; region++)
                    if (Vector2.Distance(cell.center, regions[region].position) <= regions[region].reservationRadius)
                    { cell.owner = region; cell.locked = true; break; }
            }
            // Keep the main connected landmass. No accidental disconnected sampling crumbs become islands.
            HashSet<int> largest = new HashSet<int>();
            bool[] visited = new bool[cells.Count];
            for (int index = 0; index < cells.Count; index++)
            {
                if (!cells[index].land || visited[index]) continue;
                HashSet<int> component = new HashSet<int>();
                Queue<int> pending = new Queue<int>();
                pending.Enqueue(index); visited[index] = true;
                while (pending.Count > 0)
                {
                    int current = pending.Dequeue(); component.Add(current);
                    for (int side = 0; side < 6; side++)
                        if (Neighbor(current, side, out int other) && cells[other].land && !visited[other])
                        { visited[other] = true; pending.Enqueue(other); }
                }
                if (component.Count > largest.Count) largest = component;
            }
            for (int index = 0; index < cells.Count; index++)
                if (cells[index].land && !largest.Contains(index))
                {
                    if (cells[index].locked) throw new InvalidOperationException("A reserved platform became disconnected from the main landmass.");
                    cells[index].land = false;
                }
        }

        private bool Neighbor(int index, int side, out int other)
        {
            Cell cell = cells[index];
            return cellLookup.TryGetValue(new Vector2Int(cell.q + Directions[side].x, cell.r + Directions[side].y), out other);
        }

        private void SeedRegions()
        {
            if (regions.Count > settings.regionCount) throw new ArgumentException("Region Count must include the requested catalog platforms.");
            List<int> seeds = new List<int>();
            for (int index = 0; index < cells.Count; index++)
                if (cells[index].locked) { cells[index].distance = 0f; seeds.Add(index); }
            while (regions.Count < settings.regionCount)
            {
                int best = -1;
                float bestScore = -1f;
                for (int sample = 0; sample < 400; sample++)
                {
                    int index = random.Next(cells.Count);
                    Cell cell = cells[index];
                    if (!cell.land || cell.owner >= 0 || CoastDistance(cell.center) < settings.sampleSize * 2f) continue;
                    float nearest = settings.radius * settings.radius;
                    foreach (int seed in seeds) nearest = Mathf.Min(nearest, (cell.center - cells[seed].center).sqrMagnitude);
                    float score = nearest * Next(0.55f, 1f);
                    if (score > bestScore) { best = index; bestScore = score; }
                }
                if (best < 0) throw new ArgumentException("Too many regions for the available land. Reduce Region Count or Sample Size.");
                int owner = regions.Count;
                float angle = Next(0f, Mathf.PI * 2f);
                Region region = new Region { id = "Organic_" + owner.ToString("D3"), center = cells[best].center, angle = angle };
                regions.Add(region);
                LockSeed(best, owner, seeds);
                int length = Mathf.RoundToInt(Mathf.Sqrt(cells.Count / (float)settings.regionCount) * Next(0.5f, 1.6f) * settings.elongation);
                GrowStroke(best, owner, angle, length, seeds);
                GrowStroke(best, owner, angle + Mathf.PI, length / 2, seeds);
            }
            foreach (Region region in regions)
            {
                region.speed = Mathf.Exp(Next(-0.65f, 0.65f) * settings.sizeVariation);
                if (region.prefab != null) region.angle = Next(0f, Mathf.PI * 2f);
            }
            foreach (int seed in seeds) heap.Add(new Arrival { cell = seed, owner = cells[seed].owner, time = 0f, order = order++ });
        }

        private void LockSeed(int cell, int owner, List<int> seeds)
        {
            cells[cell].owner = owner; cells[cell].locked = true; cells[cell].distance = 0f;
            seeds.Add(cell);
        }

        private void GrowStroke(int start, int owner, float angle, int length, List<int> seeds)
        {
            int current = start;
            float turn = Next(-1f, 1f) * settings.bend;
            for (int step = 0; step < length; step++)
            {
                float heading = angle + Mathf.Sin(step / (float)Mathf.Max(1, length) * Mathf.PI * 1.5f) * turn * 1.8f;
                Vector2 direction = new Vector2(Mathf.Cos(heading), Mathf.Sin(heading));
                int next = -1; float score = -2f;
                for (int side = 0; side < 6; side++)
                {
                    if (!Neighbor(current, side, out int other) || !cells[other].land || cells[other].owner >= 0) continue;
                    bool clearance = true;
                    for (int edge = 0; edge < 6; edge++)
                        if (Neighbor(other, edge, out int near) && cells[near].owner >= 0 && cells[near].owner != owner)
                        { clearance = false; break; }
                    if (!clearance) continue;
                    float alignment = Vector2.Dot((cells[other].center - cells[current].center).normalized, direction);
                    if (alignment > score) { score = alignment; next = other; }
                }
                if (next < 0 || score < 0.25f) break;
                LockSeed(next, owner, seeds); current = next;
            }
        }

        private void GrowRegions()
        {
            while (heap.Count > 0)
            {
                Arrival arrival = heap.Pop();
                Cell cell = cells[arrival.cell];
                if (cell.settled || cell.owner != arrival.owner || cell.distance != arrival.time) continue;
                cell.settled = true;
                Region region = regions[arrival.owner];
                for (int side = 0; side < 6; side++)
                {
                    if (!Neighbor(arrival.cell, side, out int next) || !cells[next].land || cells[next].locked || cells[next].settled) continue;
                    Cell target = cells[next];
                    // Only settled predecessors expand. Tentative arrivals may compete without disconnecting a region.
                    Vector2 middle = (cell.center + target.center) * 0.5f;
                    float noise = Mathf.PerlinNoise(noiseOffset.x + middle.x / (settings.radius * 0.16f),
                        noiseOffset.y + middle.y / (settings.radius * 0.16f));
                    float heading = region.angle + (noise - 0.5f) * settings.bend * 5f;
                    Vector2 direction = (target.center - cell.center).normalized;
                    float alignment = Mathf.Abs(Vector2.Dot(direction, new Vector2(Mathf.Cos(heading), Mathf.Sin(heading))));
                    float cost = (1f + settings.elongation * (1f - alignment) * 2.5f) * (0.8f + noise * 0.4f) / region.speed;
                    float time = arrival.time + cost;
                    if (time >= target.distance) continue;
                    target.distance = time;
                    target.owner = arrival.owner;
                    heap.Add(new Arrival { cell = next, owner = arrival.owner, time = time, order = order++ });
                }
            }
            foreach (Cell cell in cells)
                if (cell.land && cell.owner < 0) throw new InvalidOperationException("Land assignment left an unreachable cell.");
        }

        private void CleanLabels()
        {
            for (int pass = 0; pass < 4; pass++)
                for (int index = 0; index < cells.Count; index++)
                {
                    Cell cell = cells[index];
                    if (!cell.land || cell.locked) continue;
                    int[] owners = new int[6];
                    int transitions = 0;
                    for (int side = 0; side < 6; side++) owners[side] = Neighbor(index, side, out int other) && cells[other].land ? cells[other].owner : -1;
                    for (int side = 0; side < 6; side++)
                        if (owners[side] == cell.owner && owners[(side + 5) % 6] != cell.owner) transitions++;
                    // Removing an articulation cell would split a long/bent region.
                    if (transitions != 1) continue;
                    int winner = cell.owner, maximum = 0;
                    for (int side = 0; side < 6; side++)
                    {
                        if (owners[side] < 0) continue;
                        int count = 0;
                        for (int edge = 0; edge < 6; edge++) if (owners[edge] == owners[side]) count++;
                        if (count > maximum) { maximum = count; winner = owners[side]; }
                    }
                    if (maximum >= 4) cell.owner = winner;
                }
        }

        private void CreateGeometry()
        {
            Dictionary<Vector2Int, int> cornerLookup = new Dictionary<Vector2Int, int>();
            Dictionary<ulong, Border> edges = new Dictionary<ulong, Border>();
            foreach (Cell cell in cells)
            {
                if (!cell.land) continue;
                cell.corners = new int[6];
                for (int corner = 0; corner < 6; corner++)
                {
                    Vector2Int key = new Vector2Int(cell.q * 3, cell.r * 2 + cell.q) + Corners[corner];
                    if (!cornerLookup.TryGetValue(key, out int vertex))
                    {
                        vertex = vertices.Count; cornerLookup.Add(key, vertex);
                        vertices.Add(new Vector2(key.x * 0.5f, key.y * Mathf.Sqrt(3f) * 0.5f) * settings.sampleSize);
                    }
                    cell.corners[corner] = vertex;
                }
                for (int side = 0; side < 6; side++)
                {
                    int a = cell.corners[side], b = cell.corners[(side + 1) % 6];
                    ulong key = ((ulong)(uint)Mathf.Min(a, b) << 32) | (uint)Mathf.Max(a, b);
                    if (edges.TryGetValue(key, out Border edge))
                    { edge.second = cell.owner; edges[key] = edge; }
                    else edges.Add(key, new Border { start = a, end = b, first = cell.owner, second = -1 });
                }
            }
            List<int>[] links = new List<int>[vertices.Count];
            for (int index = 0; index < links.Length; index++) links[index] = new List<int>();
            foreach (Border edge in edges.Values)
            {
                if (edge.first == edge.second) continue;
                borders.Add(edge); links[edge.start].Add(edge.end); links[edge.end].Add(edge.start);
            }
            Vector2[] original = vertices.ToArray();
            Vector2[] next = new Vector2[vertices.Count];
            for (int pass = 0; pass < settings.smoothing; pass++)
            {
                for (int index = 0; index < vertices.Count; index++)
                {
                    next[index] = vertices[index];
                    if (links[index].Count != 2) continue;
                    Vector2 average = (vertices[links[index][0]] + vertices[links[index][1]]) * 0.5f;
                    Vector2 candidate = Vector2.Lerp(vertices[index], average, 0.45f);
                    next[index] = original[index] + Vector2.ClampMagnitude(candidate - original[index], settings.sampleSize * 0.7f);
                }
                for (int index = 0; index < vertices.Count; index++) vertices[index] = next[index];
            }
            Vector2 minimum = vertices[0], maximum = vertices[0];
            foreach (Vector2 vertex in vertices) { minimum = Vector2.Min(minimum, vertex); maximum = Vector2.Max(maximum, vertex); }
            bounds = Rect.MinMaxRect(minimum.x, minimum.y, maximum.x, maximum.y);
            double[] areas = new double[regions.Count];
            double[] sumsX = new double[regions.Count];
            double[] sumsY = new double[regions.Count];
            foreach (Cell cell in cells)
            {
                if (!cell.land) continue;
                Vector2 center = Vector2.zero;
                foreach (int corner in cell.corners) center += vertices[corner] / 6f;
                for (int side = 0; side < 6; side++)
                {
                    Vector2 a = vertices[cell.corners[side]] - center;
                    Vector2 b = vertices[cell.corners[(side + 1) % 6]] - center;
                    double area = ((double)a.x * b.y - (double)a.y * b.x) * 0.5d;
                    if (area <= 0d) throw new InvalidOperationException("Contour smoothing inverted a sampling face.");
                    Vector2 triangleCenter = center + (a + b) / 3f;
                    areas[cell.owner] += area;
                    sumsX[cell.owner] += triangleCenter.x * area;
                    sumsY[cell.owner] += triangleCenter.y * area;
                }
            }
            for (int index = 0; index < regions.Count; index++)
            {
                if (areas[index] <= 0d) throw new InvalidOperationException("A planned region lost all its land.");
                regions[index].area = (float)areas[index];
                regions[index].center = new Vector2((float)(sumsX[index] / areas[index]), (float)(sumsY[index] / areas[index]));
            }
            // A concave region's centroid can be in a lake or a neighbor. Put its display label on owned land.
            float[] nearest = new float[regions.Count];
            Vector2[] anchors = new Vector2[regions.Count];
            for (int index = 0; index < nearest.Length; index++) nearest[index] = float.PositiveInfinity;
            foreach (Cell cell in cells)
            {
                if (!cell.land) continue;
                float distance = (cell.center - regions[cell.owner].center).sqrMagnitude;
                if (distance >= nearest[cell.owner]) continue;
                nearest[cell.owner] = distance; anchors[cell.owner] = cell.center;
            }
            for (int index = 0; index < regions.Count; index++) regions[index].center = anchors[index];
        }
    }
}
