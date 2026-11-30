using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace SurfaceFragments.Editor
{
    internal sealed class BlenderIslandPackage
    {
        internal sealed class Node
        {
            public string id;
            public string parent;
            public string asset;
            public string name;
            public Vector3 position;
            public Quaternion rotation;
            public Vector3 scale;
        }

        internal sealed class Asset
        {
            public string id;
            public string payload;
            public string signature;
        }

        public string jsonPath;
        public string id;
        public float cellSize;
        public readonly List<Node> nodes = new List<Node>();
        public readonly List<Vector2> footprint = new List<Vector2>();
        public readonly List<FragmentIslandPort> ports = new List<FragmentIslandPort>();
        public readonly Dictionary<string, Asset> assets = new Dictionary<string, Asset>(StringComparer.Ordinal);
        public readonly Dictionary<string, Color> colors = new Dictionary<string, Color>(StringComparer.Ordinal);

        public static BlenderIslandPackage Read(string path)
        {
            BlenderIslandPackage package = new BlenderIslandPackage { jsonPath = Path.GetFullPath(path) };
            JObject island = JObject.Parse(File.ReadAllText(package.jsonPath));
            Header(island, "fragment_island");
            if (Text(island, "coordinate_space") != "unity_y_up_z_forward_meters")
                throw new ArgumentException("Unsupported coordinate space.");
            package.id = FileId(Text(island, "island_id"));
            package.cellSize = Number(island["bake"]?["cell_size"]);
            if (package.cellSize <= 0f) throw new ArgumentException("Cell Size must be greater than zero.");
            string directory = Path.GetDirectoryName(package.jsonPath);
            string libraryPath = Resolve(directory, Text(island, "asset_library"));
            JObject library = JObject.Parse(File.ReadAllText(libraryPath));
            Header(library, "island_asset_library");
            foreach (JObject entry in Objects(library, "assets"))
            {
                string id = FileId(Text(entry, "asset_id"));
                Asset asset = new Asset { id = id, payload = Resolve(Path.GetDirectoryName(libraryPath), Text(entry, "model_path")),
                    signature = (string)entry["content_hash"] };
                if (!asset.payload.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Expected an FBX payload: " + id);
                if (!package.assets.TryAdd(id, asset)) throw new ArgumentException("Duplicate asset ID: " + id);
            }
            if (library["materials"] is JObject palette)
                foreach (JProperty entry in palette.Properties())
                {
                    JArray color = VectorArray(entry.Value, 4);
                    package.colors.Add(entry.Name, new Color(Number(color[0]), Number(color[1]), Number(color[2]), Number(color[3])));
                }
            Dictionary<string, Node> ids = new Dictionary<string, Node>(StringComparer.Ordinal);
            foreach (JObject entry in Objects(island, "nodes"))
            {
                Node node = new Node { id = Text(entry, "instance_id"), parent = OptionalText(entry, "parent_id"), asset = OptionalText(entry, "asset_id"),
                    name = Text(entry, "name"), position = Vector(entry["position"]), scale = Vector(entry["scale"]) };
                JArray rotation = VectorArray(entry["rotation"], 4);
                node.rotation = new Quaternion(Number(rotation[0]), Number(rotation[1]), Number(rotation[2]), Number(rotation[3]));
                float length = node.rotation.x * node.rotation.x + node.rotation.y * node.rotation.y + node.rotation.z * node.rotation.z + node.rotation.w * node.rotation.w;
                if (Mathf.Abs(length - 1f) > 0.001f || node.scale.x == 0f || node.scale.y == 0f || node.scale.z == 0f)
                    throw new ArgumentException("Expected a unit quaternion and nonzero scale: " + node.id);
                if (!ids.TryAdd(node.id, node)) throw new ArgumentException("Duplicate instance ID: " + node.id);
                package.nodes.Add(node);
            }
            if (package.nodes.Count == 0) throw new ArgumentException("Island nodes must not be empty.");
            foreach (Node node in package.nodes)
            {
                HashSet<string> ancestors = new HashSet<string> { node.id };
                string parent = node.parent;
                while (parent != null)
                {
                    if (!ids.TryGetValue(parent, out Node ancestor)) throw new ArgumentException("Unknown parent: " + parent);
                    if (!ancestors.Add(parent)) throw new ArgumentException("Parent cycle at: " + parent);
                    parent = ancestor.parent;
                }
            }
            foreach (JToken point in Array(island, "footprint"))
            {
                JArray pair = VectorArray(point, 2);
                package.footprint.Add(new Vector2(Number(pair[0]), Number(pair[1])));
            }
            FragmentIslandFootprint.Prepare(package.footprint, out _);
            foreach (JObject entry in Objects(island, "ports"))
            {
                FragmentIslandPort port = new FragmentIslandPort { id = Text(entry, "port_id"), useCustomAttachment = true,
                    attachmentPosition = Vector(entry["position"]), attachmentNormal = Vector(entry["outward_normal"]),
                    attachmentWidth = Number(entry["width"]), boundary = new FragmentBoundaryPath() };
                if (Mathf.Abs(port.attachmentNormal.y) > 0.0001f || Mathf.Abs(port.attachmentNormal.sqrMagnitude - 1f) > 0.001f)
                    throw new ArgumentException("Port normal must be a unit XZ vector: " + port.id);
                foreach (JToken point in Array(entry, "boundary")) port.boundary.points.Add(Vector(point));
                if (port.boundary.points.Count == 1) throw new ArgumentException("Boundary needs zero or at least two points: " + port.id);
                package.ports.Add(port);
            }
            FragmentIslandPorts.ValidateDefinitions(package.ports, package.id);
            return package;
        }

        private static void Header(JObject json, string format)
        {
            if ((string)json["format"] != format || json["version"]?.Type != JTokenType.Integer || (int)json["version"] != 1)
                throw new ArgumentException("Unsupported " + format + " format/version.");
        }

        private static string Text(JObject json, string field)
        {
            string value = OptionalText(json, field);
            if (value == null) throw new ArgumentException("Missing string: " + field);
            return value;
        }

        private static string OptionalText(JObject json, string field)
        {
            JToken token = json[field];
            if (token == null || token.Type == JTokenType.Null) return null;
            if (token.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)token)) throw new ArgumentException("Invalid string: " + field);
            return (string)token;
        }

        private static JArray Array(JObject json, string field) => json[field] as JArray ?? throw new ArgumentException("Missing array: " + field);
        private static IEnumerable<JObject> Objects(JObject json, string field)
        {
            foreach (JToken entry in Array(json, field))
            {
                if (!(entry is JObject value)) throw new ArgumentException("Expected objects in array: " + field);
                yield return value;
            }
        }
        private static JArray VectorArray(JToken token, int size)
        {
            if (!(token is JArray array) || array.Count != size) throw new ArgumentException("Expected an array of " + size + " numbers.");
            return array;
        }

        private static float Number(JToken token)
        {
            if (token == null || token.Type != JTokenType.Float && token.Type != JTokenType.Integer) throw new ArgumentException("Expected a finite number.");
            float value = (float)token;
            if (!float.IsFinite(value)) throw new ArgumentException("Expected a finite number.");
            return value;
        }

        private static Vector3 Vector(JToken token)
        {
            JArray value = VectorArray(token, 3);
            return new Vector3(Number(value[0]), Number(value[1]), Number(value[2]));
        }

        private static string FileId(string value)
        {
            if (value == "." || value == ".." || value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new ArgumentException("Asset/island ID is not a valid filename: " + value);
            return value;
        }

        private static string Resolve(string directory, string relative)
        {
            string prefix = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string resolved = Path.GetFullPath(Path.Combine(prefix, relative));
            if (Path.IsPathRooted(relative) || !resolved.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Package path escapes its directory: " + relative);
            return resolved;
        }
    }
}
