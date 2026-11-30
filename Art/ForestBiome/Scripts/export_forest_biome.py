import bpy
import json
import hashlib
from pathlib import Path
from mathutils import Matrix, Vector

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "Export"
MODELS = OUT / "Models"
MODELS.mkdir(parents=True, exist_ok=True)
C = Matrix(((1, 0, 0), (0, 0, 1), (0, 1, 0)))

if bpy.context.object and bpy.context.object.mode != "OBJECT":
    bpy.ops.object.mode_set(mode="OBJECT")


def point(value):
    return list(C @ Vector(value))


prototypes = sorted((o for o in bpy.data.objects if o.get("is_asset_prototype")), key=lambda o: o["asset_id"])
library = {"format": "island_asset_library", "version": 1, "assets": [], "materials": {}}
reference = {"source_blend": Path(bpy.data.filepath).name, "assets": [], "materials": {}}
state_path = OUT / "AssetExportState.json"
state = json.loads(state_path.read_text(encoding="utf-8")) if state_path.exists() else {}


def signature(obj):
    evaluated = obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
    mesh = evaluated.to_mesh(preserve_all_data_layers=True, depsgraph=bpy.context.evaluated_depsgraph_get())
    try:
        data = {"vertices": [list(v.co) for v in mesh.vertices],
                "faces": [[list(p.vertices), p.material_index, p.use_smooth] for p in mesh.polygons],
                "normals": [list(n.vector) for n in mesh.corner_normals],
                "uv": [[list(item.uv) for item in layer.data] for layer in mesh.uv_layers],
                "colors": [[list(item.color) for item in layer.data] for layer in mesh.color_attributes],
                "matrix": [list(row) for row in obj.matrix_local],
                "slots": [slot.material.name if slot.material else None for slot in obj.material_slots]}
        return hashlib.sha256(json.dumps(data, separators=(",", ":"), allow_nan=False).encode()).hexdigest()
    finally:
        evaluated.to_mesh_clear()


def guide_points(guide, root):
    if len(guide.data.splines) != 1 or guide.data.splines[0].type != "POLY":
        raise ValueError("Expected one POLY spline: " + guide.name)
    matrix = root.matrix_world.inverted() @ guide.matrix_world
    return [point(matrix @ Vector(p.co[:3])) for p in guide.data.splines[0].points]


bpy.context.window.scene = bpy.data.scenes["Forest_Canonical"]
bpy.context.view_layer.update()
asset_ids = set()
canonical_meshes = {}
for obj in prototypes:
    asset_id = obj["asset_id"]
    if asset_id in asset_ids:
        raise ValueError("Duplicate asset_id: " + asset_id)
    asset_ids.add(asset_id)
    canonical_meshes[asset_id] = obj.data
    legacy = "legacy_source_object" in obj
    content_hash = signature(obj)
    saved = state.setdefault(asset_id, {})
    if legacy and "legacy_baseline" not in saved:
        saved["legacy_baseline"] = content_hash
    reuse_legacy = legacy and content_hash == saved["legacy_baseline"] and "exported_signature" not in saved
    relative = ("Legacy/" if reuse_legacy else "Models/") + asset_id + ".fbx"
    library["assets"].append({"asset_id": asset_id, "model_path": relative, "content_hash": content_hash})
    slots = [s.material.name for s in obj.material_slots]
    reference["assets"].append({"asset_id": asset_id, "legacy_source_object": obj.get("legacy_source_object"),
                                 "material_names": slots,
                                 "vertices": [point(obj.matrix_local @ v.co) for v in obj.data.vertices]})
    for slot in obj.material_slots:
        reference["materials"][slot.material.name] = list(slot.material.diffuse_color)
    if reuse_legacy or saved.get("exported_signature") == content_hash and (OUT / relative).exists():
        continue
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.fbx(filepath=str(OUT / relative), use_selection=True, object_types={"MESH"},
                             apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
                             axis_forward="-Z", axis_up="Y", use_mesh_modifiers=True,
                             mesh_smooth_type="FACE", add_leaf_bones=False, bake_anim=False, path_mode="AUTO")
    print("EXPORTED_MODEL", asset_id, flush=True)
    saved["exported_signature"] = content_hash

# Inactive scenes can retain unevaluated identity matrices after loading a blend.
bpy.context.window.scene = bpy.data.scenes["Forest_Islands"]
bpy.context.view_layer.update()
island_ids = set()
for root in sorted((o for o in bpy.data.objects if o.get("island_id")), key=lambda o: o["island_id"]):
    if root["island_id"] in island_ids:
        raise ValueError("Duplicate island_id: " + root["island_id"])
    island_ids.add(root["island_id"])
    guides = [obj for obj in root.children_recursive if obj.get("metadata_role") == "footprint"]
    if len(guides) > 1:
        raise ValueError("Multiple footprint guides: " + root.name)
    footprint = [[p[0], p[2]] for p in guide_points(guides[0], root)] if guides else json.loads(root["footprint_json"])
    data = {"format": "fragment_island", "version": 1, "coordinate_space": "unity_y_up_z_forward_meters",
            "island_id": root["island_id"], "asset_library": "library.assets.json",
            "bake": {"cell_size": root["cell_size"]}, "nodes": [], "footprint": footprint, "ports": []}
    node_ids = set()

    def append_nodes(parent, parent_id):
        for obj in parent.children:
            if obj.get("metadata_role") or "port_id" in obj or obj.type not in {"MESH", "EMPTY"}:
                continue
            instance_id = obj.get("instance_id")
            if not instance_id or instance_id in node_ids:
                raise ValueError("Missing/duplicate instance_id: " + obj.name)
            node_ids.add(instance_id)
            asset_id = obj.get("asset_id") if obj.type == "MESH" else None
            if obj.type == "MESH" and asset_id not in asset_ids:
                raise ValueError("Unknown asset_id: " + obj.name)
            if obj.type == "MESH" and obj.data != canonical_meshes[asset_id]:
                raise ValueError("Mesh is no longer linked to its canonical asset; register a new asset_id: " + obj.name)
            location, rotation, scale = obj.matrix_local.decompose()
            q = (C @ rotation.to_matrix() @ C).to_quaternion()
            data["nodes"].append({"instance_id": instance_id, "parent_id": parent_id, "asset_id": asset_id,
                                   "name": instance_id, "position": point(location),
                                   "rotation": [q.x, q.y, q.z, q.w], "scale": point(scale)})
            append_nodes(obj, instance_id)

    append_nodes(root, None)
    for obj in root.children_recursive:
        if "port_id" not in obj or obj.get("metadata_role"):
            continue
        port_id = obj["port_id"]
        matrix = root.matrix_world.inverted() @ obj.matrix_world
        normal = matrix.to_3x3() @ Vector((0, 0, 1))
        normal.z = 0
        if normal.length == 0:
            raise ValueError("Point the port arrow outward in XY: " + obj.name)
        normal.normalize()
        boundaries = [guide for guide in root.children_recursive if guide.get("metadata_role") == "reveal_boundary" and (
            guide.get("port_id") == port_id or guide.name == obj.name + "_Boundary" or guide.name.endswith("__" + port_id + "_Boundary"))]
        if len(boundaries) > 1:
            raise ValueError("Multiple boundary guides: " + port_id)
        boundary = guide_points(boundaries[0], root) if boundaries else json.loads(obj.get("boundary_json", "[]"))
        data["ports"].append({"port_id": port_id, "position": point(matrix.translation),
                              "outward_normal": point(normal), "width": obj["width"], "boundary": boundary})
    data["nodes"].sort(key=lambda n: n["instance_id"])
    data["ports"].sort(key=lambda p: p["port_id"])
    (OUT / (root["island_id"] + ".island.json")).write_text(json.dumps(data, indent=2), encoding="utf-8")

library["materials"] = reference["materials"]
(OUT / "library.assets.json").write_text(json.dumps(library, indent=2), encoding="utf-8")
(OUT / "BlenderMeshReference.json").write_text(json.dumps(reference, separators=(",", ":")), encoding="utf-8")
state_path.write_text(json.dumps(state, indent=2), encoding="utf-8")
print("EXPORT_COMPLETE", str(OUT), flush=True)
