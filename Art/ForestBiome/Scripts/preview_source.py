import bpy
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from render_utils import scene_with_camera, render

root = bpy.data.objects["Island_Source"]
bpy.context.view_layer.update()
copies = []
for obj in root.children:
    if obj.type != "MESH":
        continue
    clone = obj.copy()
    matrix = root.matrix_world.inverted() @ obj.matrix_world
    clone.parent = None
    clone.matrix_world = matrix
    copies.append(clone)
folder = Path(__file__).resolve().parents[1] / "Previews"
folder.mkdir(exist_ok=True)
scene = scene_with_camera("Original_Style_Reference", copies, folder / "Original_Island.png", 1000, 850)
render(scene)
