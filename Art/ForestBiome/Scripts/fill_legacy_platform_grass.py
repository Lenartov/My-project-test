import bpy
import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUTPUT = ROOT / "ForestBiome_Grass.blend"
if OUTPUT.exists():
    raise FileExistsError("The grass revision already exists; preserve manual edits before replacing it.")

sys.path.insert(0, str(Path(__file__).resolve().parent))
from render_utils import scene_with_camera, render

prototype = bpy.data.objects["Platform_Legacy_A"]
mesh = prototype.data
grass = bpy.data.materials["Island_Grass_Edge"]
slots = [index for index, mat in enumerate(mesh.materials) if mat and mat.name == "Island_Clearing_Sand"]
if not slots:
    raise RuntimeError("The legacy platform no longer has its expected clearing material slot.")
source_geometry = ([tuple(v.co) for v in mesh.vertices], [tuple(p.vertices) for p in mesh.polygons],
                   [p.material_index for p in mesh.polygons])
changed = []
for obj in bpy.data.objects:
    if obj.type != "MESH" or obj.data != mesh:
        continue
    for index in slots:
        # Object bindings keep the shared mesh and its submesh partition intact.
        obj.material_slots[index].link = "OBJECT"
        obj.material_slots[index].material = grass
    changed.append(obj.name)
if not changed:
    raise RuntimeError("No legacy platform instances were updated.")
if source_geometry != ([tuple(v.co) for v in mesh.vertices], [tuple(p.vertices) for p in mesh.polygons],
                       [p.material_index for p in mesh.polygons]):
    raise RuntimeError("Material replacement unexpectedly changed geometry.")

preview = bpy.data.scenes["Island_Forest_Clearing_Small_Preview"]
preview.render.filepath = str(ROOT / "Previews/Island_Forest_Clearing_Small_Grass.png")
overview = bpy.data.scenes["Forest_Overview"]
overview.render.filepath = str(ROOT / "Previews/Forest_Overview_Grass.png")

bpy.context.window.scene = bpy.data.scenes["Scene"]
bpy.context.view_layer.update()
old_root = bpy.data.objects["Island_Source"]
copies = []
for obj in old_root.children:
    if obj.type != "MESH":
        continue
    clone = obj.copy()
    matrix = old_root.matrix_world.inverted() @ obj.matrix_world
    clone.parent = None
    clone.matrix_world = matrix
    clone["preview_only"] = True
    copies.append(clone)
original_preview = scene_with_camera("Original_Grass_Preview", copies, ROOT / "Previews/Original_Island_Grass.png", 1000, 850)

report = {"source": bpy.data.filepath, "output": str(OUTPUT), "mesh": mesh.name,
          "changed_objects": changed, "grass_material": grass.name,
          "clearing_faces": sum(p.material_index in slots for p in mesh.polygons),
          "shared_geometry_unchanged": True, "unity_imported": False}
(ROOT / "GrassPatchReport.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
bpy.context.window.scene = preview
bpy.ops.wm.save_as_mainfile(filepath=str(OUTPUT))
for scene in (preview, original_preview, overview):
    render(scene)
print("GRASS_REVISION_SAVED", json.dumps(report), flush=True)
