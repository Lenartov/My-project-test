import bpy
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
ROOT.mkdir(parents=True, exist_ok=True)


def mesh_fingerprint(mesh):
    data = {
        "vertices": [list(v.co) for v in mesh.vertices],
        "polygons": [list(p.vertices) for p in mesh.polygons],
        "material_indices": [p.material_index for p in mesh.polygons],
        "materials": [m.name if m else None for m in mesh.materials],
    }
    return hashlib.sha256(json.dumps(data, sort_keys=True).encode()).hexdigest()


inventory = {
    "blender_version": bpy.app.version_string,
    "source": bpy.data.filepath,
    "scenes": [s.name for s in bpy.data.scenes],
    "collections": [c.name for c in bpy.data.collections],
    "objects": [],
    "materials": {m.name: list(m.diffuse_color) for m in bpy.data.materials},
    "engines": [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items],
}
for obj in bpy.data.objects:
    entry = {
        "name": obj.name,
        "type": obj.type,
        "parent": obj.parent.name if obj.parent else None,
        "matrix_local": [list(row) for row in obj.matrix_local],
        "dimensions": list(obj.dimensions),
        "location": list(obj.location),
        "collections": [c.name for c in obj.users_collection],
    }
    if obj.type == "MESH":
        entry.update(mesh=obj.data.name, vertices=len(obj.data.vertices), polygons=len(obj.data.polygons),
                     materials=[m.name if m else None for m in obj.data.materials], fingerprint=mesh_fingerprint(obj.data))
    inventory["objects"].append(entry)

(ROOT / "SourceInventory.json").write_text(json.dumps(inventory, indent=2), encoding="utf-8")
print("SOURCE_INVENTORY " + json.dumps(inventory, separators=(",", ":")), flush=True)
