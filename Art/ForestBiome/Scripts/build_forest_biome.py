import bpy
import bmesh
import hashlib
import json
import math
import random
import sys
from collections import Counter
from pathlib import Path
from mathutils import Matrix, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
from render_utils import material, scene_with_camera, render

ROOT = Path(__file__).resolve().parents[1]
PREVIEWS = ROOT / "Previews"
PREVIEWS.mkdir(exist_ok=True)
OUTPUT = ROOT / "ForestBiome_Working.blend"
SOURCE = json.loads((ROOT / "SourceInventory.json").read_text(encoding="utf-8"))
RNG = random.Random(7319)


def palette(*names):
    return [bpy.data.materials[name] for name in names]


BARK = palette("Island_Bark", "Island_Bark_Light", "Island_Bark_Shadow")
OAK = palette("Island_Oak_Green", "Island_Oak_Light", "Island_Oak_Sun", "Island_Oak_Shadow")
BUSH = palette("Island_Bush", "Island_Bush_Light", "Island_Bush_Sun")
LEAF = palette("Island_Leaf", "Island_Leaf_Light", "Island_Pine_Light")
BIRCH = [material("Forest_Birch_Bark", (0.72, 0.76, 0.65)),
         material("Forest_Birch_Bark_Light", (0.88, 0.88, 0.74)),
         material("Forest_Birch_Bark_Shadow", (0.48, 0.53, 0.45))]
WOOD = [material("Forest_Wood_Cut", (0.63, 0.37, 0.13)),
        material("Forest_Wood_Cut_Light", (0.78, 0.50, 0.22))]
STONE = [material("Forest_Stone", (0.24, 0.29, 0.27)),
         material("Forest_Stone_Light", (0.36, 0.41, 0.35)),
         material("Forest_Stone_Shadow", (0.15, 0.19, 0.18))]

canonical_scene = bpy.data.scenes.new("Forest_Canonical")
canonical_collection = bpy.data.collections.new("Forest_Canonical_Assets")
canonical_scene.collection.children.link(canonical_collection)
ASSETS = {}
NEW_ASSETS = []


class Geometry:
    def __init__(self):
        self.vertices = []
        self.faces = []
        self.materials = []
        self.slots = []

    def vertex(self, point):
        self.vertices.append(tuple(point))
        return len(self.vertices) - 1

    def face(self, indices, mat):
        if mat not in self.materials:
            self.materials.append(mat)
        self.faces.append(tuple(indices))
        self.slots.append(self.materials.index(mat))

    def cap(self, indices, center, mats, reverse=False, wood=False):
        if wood:
            inner = [self.vertex(Vector(center) + (Vector(self.vertices[i]) - Vector(center)) * 0.65) for i in indices]
            for i in range(len(indices)):
                quad = (indices[i], indices[(i + 1) % len(indices)], inner[(i + 1) % len(inner)], inner[i])
                self.face(tuple(reversed(quad)) if reverse else quad, mats[i % len(mats)])
            indices = inner
        middle = self.vertex(center)
        for i in range(len(indices)):
            tri = (middle, indices[i], indices[(i + 1) % len(indices)])
            self.face(tuple(reversed(tri)) if reverse else tri, mats[(i + 1) % len(mats)])

    def tube(self, points, radii, mats, sides=7, wood_caps=False, bands=()):
        points = [Vector(p) for p in points]
        rings = []
        for i, center in enumerate(points):
            tangent = (points[min(i + 1, len(points) - 1)] - points[max(0, i - 1)]).normalized()
            reference = Vector((0, 1, 0)) if abs(tangent.z) > 0.85 else Vector((0, 0, 1))
            u = tangent.cross(reference).normalized()
            v = tangent.cross(u).normalized()
            rings.append([self.vertex(center + radii[i] * (math.cos(j * math.tau / sides) * u + math.sin(j * math.tau / sides) * v)) for j in range(sides)])
        for i in range(len(rings) - 1):
            for j in range(sides):
                mat = mats[(j + i // 3) % len(mats)]
                if i in bands and j in (1, 2, 5):
                    mat = BARK[2]
                self.face((rings[i][j], rings[i][(j + 1) % sides], rings[i + 1][(j + 1) % sides], rings[i + 1][j]), mat)
        self.cap(rings[0], points[0], WOOD if wood_caps else mats, reverse=True, wood=wood_caps)
        self.cap(rings[-1], points[-1], WOOD if wood_caps else mats, wood=wood_caps)

    def ico(self, center, scale, mats, subdivisions=2, jitter=0.045, stone=False):
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=subdivisions, radius=1)
        bm.verts.ensure_lookup_table()
        offset = len(self.vertices)
        for vert in bm.verts:
            factor = 1 + RNG.uniform(-jitter, jitter)
            p = Vector((vert.co.x * scale[0], vert.co.y * scale[1], vert.co.z * scale[2])) * factor
            if stone:
                p.x += p.z * 0.19
                p.z = max(p.z, -scale[2] * 0.65)
            self.vertex(Vector(center) + p)
        for face in bm.faces:
            mid = face.calc_center_median()
            if stone:
                mat = mats[1] if mid.z > 0.3 else mats[RNG.choice((0, 0, 2))]
            else:
                mat = mats[1] if mid.z > 0.35 else mats[RNG.choice((0, 0, 1, len(mats) - 1))]
            self.face([offset + v.index for v in face.verts], mat)
        bm.free()

    def leaf(self, start, end, width, thickness, mats):
        start, end = Vector(start), Vector(end)
        direction = end - start
        side = direction.cross(Vector((0, 0, 1))).normalized() * width
        middle = start + direction * 0.48
        outline = [self.vertex(start), self.vertex(middle + side), self.vertex(end), self.vertex(middle - side)]
        upper = self.vertex(middle + Vector((0, 0, thickness)))
        lower = self.vertex(middle - Vector((0, 0, thickness * 0.6)))
        for i in range(4):
            self.face((outline[i], outline[(i + 1) % 4], upper), mats[i % len(mats)])
            self.face((outline[(i + 1) % 4], outline[i], lower), mats[0])

    def finish(self, asset_id, grounded=True):
        if grounded:
            bottom = min(p[2] for p in self.vertices)
            self.vertices = [(x, y, z - bottom) for x, y, z in self.vertices]
        mesh = bpy.data.meshes.new(asset_id + "_Mesh")
        mesh.from_pydata(self.vertices, [], self.faces)
        for mat in self.materials:
            mesh.materials.append(mat)
        for poly, slot in zip(mesh.polygons, self.slots):
            poly.material_index = slot
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
        bm.to_mesh(mesh)
        bm.free()
        mesh.update()
        obj = bpy.data.objects.new(asset_id, mesh)
        canonical_collection.objects.link(obj)
        obj["asset_id"] = asset_id
        obj["is_asset_prototype"] = True
        obj["pipeline_stage"] = "blender_authoring"
        ASSETS[asset_id] = obj
        NEW_ASSETS.append(asset_id)
        print("ASSET_CREATED", asset_id, len(mesh.vertices), len(mesh.polygons), flush=True)
        return obj


def birch():
    g = Geometry()
    heights = [0, 0.12, 0.52, 0.56, 1.02, 1.06, 1.55, 1.59, 2.10, 2.14, 2.65, 3.15, 3.5]
    points = [(0.07 * h, 0.025 * math.sin(h * 2), h) for h in heights]
    g.tube(points, [0.16 * (1 - h / 4.1) for h in heights], BIRCH, sides=8, bands=(2, 4, 6, 8))
    branches = [((0.08, 0, 1.25), (-0.49, 0.04, 1.9)),
                ((0.13, 0, 1.65), (0.66, -0.15, 2.45)),
                ((0.17, 0, 2.10), (-0.19, 0.36, 2.85)),
                ((0.23, 0, 2.6), (0.48, 0.04, 3.3))]
    for start, end in branches:
        midpoint = Vector(start).lerp(Vector(end), 0.55)
        g.tube([start, midpoint, end], [0.06, 0.035, 0.018], BIRCH, sides=6)
    for center, scale in [((-0.5, 0.05, 2.07), (0.49, 0.43, 0.57)),
                          ((0.67, -0.12, 2.55), (0.48, 0.42, 0.60)),
                          ((-0.14, 0.34, 2.95), (0.43, 0.43, 0.57)),
                          ((0.35, 0.02, 3.52), (0.43, 0.42, 0.55))]:
        g.ico(center, scale, OAK)
    return g.finish("Tree_Birch_Slender_A")


def bent_tree():
    g = Geometry()
    g.tube([(0, 0, 0), (-0.12, 0.01, 0.3), (-0.38, 0.04, 1.0), (-0.23, 0.04, 1.62), (0.35, 0.05, 2.17), (1.02, 0.02, 2.56)],
           [0.29, 0.20, 0.155, 0.13, 0.09, 0.035], BARK, sides=8)
    for points in [[(-0.34, 0, 1.0), (-0.9, 0.04, 1.6), (-1.33, 0.12, 1.92)],
                   [(-0.25, 0.03, 1.55), (-0.3, 0.43, 2.0), (-0.1, 0.55, 2.37)],
                   [(0.12, 0.03, 1.95), (0.68, -0.32, 2.26), (1.35, -0.32, 2.45)]]:
        g.tube(points, [0.105, 0.065, 0.022], BARK, sides=6)
    for center, scale in [((-1.2, 0.12, 2.18), (0.76, 0.60, 0.40)),
                          ((-0.26, 0.49, 2.5), (0.85, 0.63, 0.47)),
                          ((0.64, 0.0, 2.72), (0.97, 0.68, 0.46)),
                          ((1.4, -0.25, 2.64), (0.66, 0.55, 0.36))]:
        g.ico(center, scale, OAK)
    for angle in (0.3, 2.4, 4.5):
        g.tube([(0, 0, 0.12), (0.47 * math.cos(angle), 0.47 * math.sin(angle), 0.035)], [0.11, 0.055], BARK, sides=5)
    return g.finish("Tree_Broadleaf_Bent_A")


def fern():
    g = Geometry()
    for angle, radius, height in [(-0.25, 0.85, 0.95), (0.85, 0.77, 1.18), (2.0, 0.94, 1.05), (3.2, 0.87, 0.94), (4.5, 0.82, 0.91)]:
        direction = Vector((math.cos(angle), math.sin(angle), 0))
        side = Vector((-direction.y, direction.x, 0))
        points = [direction * (radius * t) + Vector((0, 0, 0.07 + height * math.sin(t * 1.7))) for t in (0, 0.22, 0.45, 0.7, 1)]
        g.tube(points, [0.035, 0.03, 0.024, 0.016, 0.007], BUSH, sides=5)
        for t in (0.25, 0.43, 0.62, 0.8):
            stem = direction * (radius * t) + Vector((0, 0, 0.07 + height * math.sin(t * 1.7)))
            length = 0.30 * (1 - t * 0.6)
            for sign in (-1, 1):
                tip = stem + sign * side * length + direction * 0.16 + Vector((0, 0, 0.05))
                g.leaf(stem, tip, 0.075 * (1 - t * 0.35), 0.027, BUSH)
        g.leaf(points[-2], points[-1] + direction * 0.1, 0.06, 0.025, BUSH)
    return g.finish("Bush_FernFan_A")


def spreading_bush():
    g = Geometry()
    for angle in (0.1, 1.6, 3.25, 4.7):
        direction = Vector((math.cos(angle), math.sin(angle), 0))
        side = Vector((-direction.y, direction.x, 0))
        end = direction * 0.8 + Vector((0, 0, 0.24))
        g.tube([(0, 0, 0.05), direction * 0.35 + Vector((0, 0, 0.22)), end], [0.045, 0.03, 0.012], BARK, sides=5)
        for t in (0.3, 0.6, 0.88):
            base = direction * (0.8 * t) + Vector((0, 0, 0.18 + t * 0.13))
            for sign in (-1, 1):
                g.leaf(base, base + direction * 0.22 + side * sign * (0.24 - t * 0.05) + Vector((0, 0, 0.11)), 0.13, 0.04, LEAF)
        g.leaf(end, end + direction * 0.27 + Vector((0, 0, 0.12)), 0.11, 0.035, LEAF)
    return g.finish("Bush_Spreading_A")


def rock(asset_id, scale):
    g = Geometry()
    g.ico((0, 0, 0), scale, STONE, subdivisions=2, jitter=0.13, stone=True)
    return g.finish(asset_id)


def fallen_log():
    g = Geometry()
    g.tube([(-1.25, -0.02, 0.31), (-0.55, 0, 0.34), (0.3, 0.03, 0.38), (1.18, 0.07, 0.34)],
           [0.28, 0.3, 0.28, 0.23], BARK, sides=9, wood_caps=True)
    g.tube([(-0.25, 0.1, 0.50), (-0.12, 0.27, 0.77), (0.08, 0.34, 0.84)], [0.10, 0.075, 0.045], BARK, sides=6, wood_caps=True)
    return g.finish("Log_Fallen_A")


def stump():
    g = Geometry()
    g.tube([(0, 0, 0), (0.015, 0, 0.18), (0.03, 0, 0.55), (0.01, 0, 0.68)], [0.42, 0.32, 0.28, 0.30], BARK, sides=9, wood_caps=True)
    for angle in (0.0, 1.4, 2.8, 4.2, 5.3):
        g.tube([(0, 0, 0.13), (0.61 * math.cos(angle), 0.61 * math.sin(angle), 0.02)], [0.12, 0.055], BARK, sides=5)
    return g.finish("Stump_A")


def platform(asset_id, polygon):
    g = Geometry()
    grass = palette("Island_Grass_Edge", "Island_Grass_Fresh", "Island_Grass_Deep")
    soil = palette("Island_Grass_Edge", "Island_Soil_Upper", "Island_Soil_Main", "Island_Soil_Dark")
    levels = (0, -0.10, -0.34, -0.65, -0.9)
    rings = [[g.vertex((x, y, z)) for x, y in polygon] for z in levels]
    g.face(rings[0], grass[0])
    g.face(list(reversed(rings[-1])), soil[-1])
    n = len(polygon)
    for level in range(len(rings) - 1):
        for i in range(n):
            g.face((rings[level][i], rings[level + 1][i], rings[level + 1][(i + 1) % n], rings[level][(i + 1) % n]), soil[level])
    for mat in grass:
        if mat not in g.materials:
            g.materials.append(mat)
    obj = g.finish(asset_id, grounded=False)
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    top = [f for f in bm.faces if all(abs(v.co.z) < 0.00001 for v in f.verts)]
    bmesh.ops.triangulate(bm, faces=top)
    edges = {e for f in bm.faces if all(abs(v.co.z) < 0.00001 for v in f.verts) for e in f.edges}
    bmesh.ops.subdivide_edges(bm, edges=list(edges), cuts=2, use_grid_fill=True)
    top = [f for f in bm.faces if all(abs(v.co.z) < 0.00001 for v in f.verts)]
    bmesh.ops.triangulate(bm, faces=top)
    for face in bm.faces:
        if all(abs(v.co.z) < 0.00001 for v in face.verts):
            mat = grass[RNG.choices((0, 1, 2), weights=(8, 1, 1))[0]]
            face.material_index = obj.data.materials.find(mat.name)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()
    obj["footprint_json"] = json.dumps(polygon)
    return obj


print("BUILD_START", flush=True)
birch()
fern()
print("STYLE_PAIR_READY", flush=True)
bent_tree()
spreading_bush()
rock("Rock_Flat_A", (0.74, 0.57, 0.40))
rock("Rock_Standing_A", (0.43, 0.38, 0.87))
fallen_log()
stump()
PENTAGON = [(-5, -4), (5, -4), (5, 1), (2, 4), (-5, 4)]
L_SHAPE = [(-6, -5), (6, -5), (6, -1), (-1, -1), (-1, 5), (-6, 5)]
platform("Platform_Forest_Pentagon_A", PENTAGON)
platform("Platform_Forest_L_A", L_SHAPE)

LEGACY = {"Tree_Oak_Legacy_A": "Tree_003", "Tree_Pine_Legacy_A": "Tree_004",
          "Bush_Berry_Legacy_A": "Bush_003", "Bush_Flower_Legacy_A": "Bush_005",
          "Chest_Legacy_A": "Chest_002", "Platform_Legacy_A": "Ground_Demo"}
for asset_id, name in LEGACY.items():
    source = bpy.data.objects[name]
    obj = bpy.data.objects.new(asset_id, source.data)
    canonical_collection.objects.link(obj)
    obj.scale = source.scale
    obj["asset_id"], obj["is_asset_prototype"], obj["legacy_source_object"] = asset_id, True, name
    ASSETS[asset_id] = obj


def instance(asset_id, name, collection, position=(0, 0, 0), rotation=0, scale=1, parent=None):
    source = ASSETS[asset_id]
    obj = bpy.data.objects.new(name, source.data)
    collection.objects.link(obj)
    obj.parent = parent
    obj.location = position
    obj.rotation_euler.z = math.radians(rotation)
    factor = (scale, scale, scale) if isinstance(scale, (int, float)) else scale
    obj.scale = tuple(source.scale[i] * factor[i] for i in range(3))
    obj["asset_id"] = asset_id
    obj["instance_id"] = name
    return obj


def guide_curve(name, points, collection, parent, closed=False):
    curve = bpy.data.curves.new(name, "CURVE")
    curve.dimensions = "3D"
    spline = curve.splines.new("POLY")
    spline.points.add(len(points) - 1)
    for p, co in zip(spline.points, points):
        p.co = (*co, 1)
    spline.use_cyclic_u = closed
    obj = bpy.data.objects.new(name, curve)
    collection.objects.link(obj)
    obj.parent, obj.hide_render, obj.show_in_front = parent, True, True
    obj["metadata_role"] = "footprint" if closed else "reveal_boundary"
    return obj


def port(collection, root, port_id, anchor, normal, boundary):
    obj = bpy.data.objects.new(root.name + "__" + port_id, None)
    collection.objects.link(obj)
    obj.parent = root
    obj.location = (anchor[0], anchor[1], 0)
    obj.empty_display_type = "SINGLE_ARROW"
    obj.empty_display_size = 0.6
    obj.rotation_euler = Vector((normal[0], normal[1], 0)).to_track_quat("Z", "Y").to_euler()
    obj["port_id"] = port_id
    obj["outward_normal"] = [normal[0], 0, normal[1]]
    obj["width"] = sum((Vector(b) - Vector(a)).length for a, b in zip(boundary, boundary[1:]))
    obj["boundary_json"] = json.dumps([[x, 0, y] for x, y in boundary])
    guide_curve(obj.name + "_Boundary", [(x, y, 0.02) for x, y in boundary], collection, root)


island_scene = bpy.data.scenes.new("Forest_Islands")
ISLANDS = []


def island(island_id, location, polygon, platform_id, platform_scale=1):
    collection = bpy.data.collections.new(island_id)
    island_scene.collection.children.link(collection)
    root = bpy.data.objects.new(island_id, None)
    collection.objects.link(root)
    root.location = location
    root.empty_display_type, root.empty_display_size = "PLAIN_AXES", 1
    root["island_id"] = island_id
    root["presentation_offset"] = list(location)
    root["cell_size"] = 0.35
    root["footprint_json"] = json.dumps(polygon)
    root["coordinate_note"] = "Geometry and guides use Blender Z-up; footprint is local XY / Unity XZ. Unity conversion is pending."
    guide_curve(island_id + "_Footprint", [(x, y, 0.03) for x, y in polygon], collection, root, True)
    meshes = [instance(platform_id, "platform_001", collection, scale=platform_scale, parent=root)]
    ISLANDS.append({"id": island_id, "root": root, "collection": collection, "meshes": meshes})
    return ISLANDS[-1]


def populate(item, rows):
    for asset_id, name, x, y, angle, scale in rows:
        item["meshes"].append(instance(asset_id, name, item["collection"], (x, y, 0), angle, scale, item["root"]))


small = island("Island_Forest_Clearing_Small", (-14, 0, 0), [(-3, -3), (3, -3), (3, 3), (-3, 3)],
               "Platform_Legacy_A", (6 / 8.4, 6 / 8.4, 1))
populate(small, [
    ("Tree_Pine_Legacy_A", "pine_001", -1.8, 1.5, 15, 0.85),
    ("Tree_Birch_Slender_A", "birch_001", 1.4, 1.5, -25, 0.9),
    ("Bush_FernFan_A", "fern_001", -1.7, -1.8, 20, 0.8),
    ("Bush_Spreading_A", "shrub_001", 1.8, -1.6, 15, 0.85),
    ("Rock_Flat_A", "rock_flat_001", -0.2, 1.7, -15, 0.65),
    ("Rock_Standing_A", "rock_standing_001", -2.2, -0.1, 25, 0.65),
    ("Chest_Legacy_A", "chest_001", 0.2, -0.35, -8, 0.8),
    ("Bush_Flower_Legacy_A", "flowers_001", 0.4, -2.1, 10, 0.8),
    ("Bush_Berry_Legacy_A", "berries_001", -0.1, 2.35, -10, 0.7),
])
for name, anchor, normal, line in [("West", (-3, 0), (-1, 0), [(-3, -3), (-3, 3)]),
                                   ("East", (3, 0), (1, 0), [(3, -3), (3, 3)]),
                                   ("North", (0, 3), (0, 1), [(-3, 3), (3, 3)]),
                                   ("South", (0, -3), (0, -1), [(-3, -3), (3, -3)])]:
    port(small["collection"], small["root"], name, anchor, normal, line)

pent = island("Island_Forest_Grove_Pentagon", (0, 0, 0), PENTAGON, "Platform_Forest_Pentagon_A")
populate(pent, [
    ("Tree_Oak_Legacy_A", "oak_001", -3.2, 1.8, 12, 1),
    ("Tree_Pine_Legacy_A", "pine_001", -3.1, -2.0, -10, 1),
    ("Tree_Birch_Slender_A", "birch_001", 0.1, 2.1, 18, 0.95),
    ("Tree_Broadleaf_Bent_A", "bent_001", 0.2, -1.4, -8, 0.95),
    ("Bush_FernFan_A", "fern_001", 3.1, -2.3, 35, 0.9),
    ("Bush_FernFan_A", "fern_002", -3.6, 0.0, -25, 0.7),
    ("Bush_Spreading_A", "shrub_001", -0.8, 0.3, 15, 0.85),
    ("Rock_Flat_A", "rock_flat_001", -1.7, -3.0, -5, 0.8),
    ("Rock_Standing_A", "rock_standing_001", 3.4, 0.0, 20, 0.8),
    ("Stump_A", "stump_001", 1.7, 0.8, 0, 1),
    ("Bush_Berry_Legacy_A", "berries_001", -1.5, 2.8, 5, 0.8),
    ("Bush_Flower_Legacy_A", "flowers_001", 3.8, -0.7, 0, 0.8),
])
for i, (a, b) in enumerate(zip(PENTAGON, PENTAGON[1:] + PENTAGON[:1])):
    delta = Vector(b) - Vector(a)
    normal = Vector((delta.y, -delta.x)).normalized()
    port(pent["collection"], pent["root"], ("South", "East", "Diagonal", "North", "West")[i],
         ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2), normal, [a, b])

bend = island("Island_Forest_Bend_L", (16, 0, 0), L_SHAPE, "Platform_Forest_L_A")
populate(bend, [
    ("Tree_Oak_Legacy_A", "oak_001", -4.2, -3.2, 12, 0.95),
    ("Tree_Pine_Legacy_A", "pine_001", -4.3, 3.3, -10, 1),
    ("Tree_Birch_Slender_A", "birch_001", -2.4, 2.8, -20, 0.9),
    ("Tree_Broadleaf_Bent_A", "bent_001", 0.1, -3.0, -5, 0.9),
    ("Bush_FernFan_A", "fern_001", 4.5, -2.0, 35, 0.8),
    ("Bush_Spreading_A", "shrub_001", -3.8, 0.6, 10, 0.9),
    ("Log_Fallen_A", "log_001", 3.4, -4.0, -8, 1),
    ("Rock_Flat_A", "rock_flat_001", 5.2, -3.6, 5, 0.75),
    ("Rock_Standing_A", "rock_standing_001", -5.1, -0.3, 25, 0.9),
    ("Stump_A", "stump_001", -2.2, -1.8, 15, 0.9),
    ("Bush_Flower_Legacy_A", "flowers_001", -4.9, 1.9, 0, 0.75),
    ("Bush_Berry_Legacy_A", "berries_001", -2.5, 4.2, -5, 0.7),
])
for name, anchor, normal, line in [("SouthWest", (-4.2, -5), (0, -1), [(-6, -5), (0, -5)]),
                                   ("SouthEast", (4.2, -5), (0, -1), [(0, -5), (6, -5)]),
                                   ("WestLower", (-6, -3.4), (-1, 0), [(-6, -5), (-6, 0)]),
                                   ("WestUpper", (-6, 2.6), (-1, 0), [(-6, 0), (-6, 5)]),
                                   ("North", (-3.5, 5), (0, 1), [(-6, 5), (-1, 5)]),
                                   ("East", (6, -3), (1, 0), [(6, -5), (6, -1)])]:
    port(bend["collection"], bend["root"], name, anchor, normal, line)
print("COMPOSITIONS_READY", flush=True)

# Preview instances share the same mesh datablocks as the canonical models.
gallery_objects = []
gallery_collection = bpy.data.collections.new("Forest_Gallery_Instances")
gallery_order = ["Tree_Birch_Slender_A", "Tree_Broadleaf_Bent_A", "Bush_FernFan_A", "Bush_Spreading_A",
                 "Rock_Flat_A", "Rock_Standing_A", "Log_Fallen_A", "Stump_A"]
labels = ["01 / Birch", "02 / Bent tree", "03 / Fern", "04 / Spreading shrub", "05 / Flat rock", "06 / Standing rock", "07 / Fallen log", "08 / Stump"]
for index, asset_id in enumerate(gallery_order):
    x, y = (index % 4 - 1.5) * 3.8, 2.0 if index < 4 else -2.0
    obj = instance(asset_id, "Gallery_" + asset_id, gallery_collection, (x, y, 0))
    obj["preview_only"] = True
    gallery_objects.append(obj)
gallery = scene_with_camera("Forest_Asset_Gallery", gallery_objects, PREVIEWS / "Forest_Assets.png", 1600, 1000, -0.025)
label_material = material("Forest_Preview_Ink", (0.08, 0.13, 0.10))
for index, label in enumerate(labels):
    text = bpy.data.curves.new("Gallery_Label_" + str(index), "FONT")
    text.body, text.size, text.align_x = label, 0.23, "CENTER"
    text.materials.append(label_material)
    obj = bpy.data.objects.new(text.name, text)
    gallery.collection.objects.link(obj)
    obj.location = ((index % 4 - 1.5) * 3.8, (2 if index < 4 else -2) - 1.25, 0.005)
    obj["preview_only"] = True

previews = []
bpy.context.window.scene = island_scene
bpy.context.view_layer.update()
for item in ISLANDS:
    clones = []
    inverse = item["root"].matrix_world.inverted()
    for original in item["meshes"]:
        clone = original.copy()
        matrix = inverse @ original.matrix_world
        clone.parent = None
        clone.matrix_world = matrix
        clone["preview_only"] = True
        clones.append(clone)
    previews.append(scene_with_camera(item["id"] + "_Preview", clones, PREVIEWS / (item["id"] + ".png"), 1100, 900))
overview_objects = [obj for item in ISLANDS for obj in item["meshes"]]
overview = scene_with_camera("Forest_Overview", overview_objects, PREVIEWS / "Forest_Overview.png", 1800, 900)
for item in ISLANDS:
    overview.collection.objects.link(item["root"])
for obj in overview.objects:
    if obj.type == "LIGHT":
        obj.data.energy = 0
sun_data = bpy.data.lights.new("Forest_Overview_Sun", "SUN")
sun_data.energy, sun_data.angle = 2.2, math.radians(12)
sun = bpy.data.objects.new("Forest_Overview_Sun", sun_data)
overview.collection.objects.link(sun)
sun.rotation_euler = Vector((3, 4, -10)).to_track_quat("-Z", "Y").to_euler()

report = {"new_assets": [], "islands": [], "legacy_aliases": LEGACY, "original_objects_unchanged": False,
          "unity_imported": False, "fbx_exported": False, "working_file": str(OUTPUT)}
for asset_id in NEW_ASSETS:
    obj = ASSETS[asset_id]
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bad_edges = sum(not e.is_manifold for e in bm.edges)
    degenerate = sum(f.calc_area() < 1e-9 for f in bm.faces)
    volume = bm.calc_volume(signed=True)
    bm.free()
    if bad_edges or degenerate or volume <= 0:
        raise RuntimeError(f"Invalid new geometry: {asset_id}, nonmanifold={bad_edges}, degenerate={degenerate}, volume={volume}")
    report["new_assets"].append({"asset_id": asset_id, "mesh": obj.data.name, "vertices": len(obj.data.vertices),
                                  "polygons": len(obj.data.polygons), "nonmanifold_edges": bad_edges, "degenerate_faces": degenerate, "volume": volume})
for original in SOURCE["objects"]:
    obj = bpy.data.objects[original["name"]]
    if [list(row) for row in obj.matrix_local] != original["matrix_local"]:
        raise RuntimeError("Original transform changed: " + obj.name)
    if original["type"] != "MESH":
        continue
    data = {"vertices": [list(v.co) for v in obj.data.vertices], "polygons": [list(p.vertices) for p in obj.data.polygons],
            "material_indices": [p.material_index for p in obj.data.polygons], "materials": [m.name if m else None for m in obj.data.materials]}
    fingerprint = hashlib.sha256(json.dumps(data, sort_keys=True).encode()).hexdigest()
    if fingerprint != original["fingerprint"]:
        raise RuntimeError("Original mesh changed: " + obj.name)
for name, color in SOURCE["materials"].items():
    if list(bpy.data.materials[name].diffuse_color) != color:
        raise RuntimeError("Original material changed: " + name)
report["original_objects_unchanged"] = True
for item in ISLANDS:
    ids = [o["instance_id"] for o in item["meshes"]]
    if len(ids) != len(set(ids)):
        raise RuntimeError("Duplicate instance IDs: " + item["id"])
    for obj in item["meshes"]:
        if obj.data != ASSETS[obj["asset_id"]].data:
            raise RuntimeError("Unlinked model data: " + obj.name)
    ports = [o["port_id"] for o in item["root"].children if "port_id" in o]
    report["islands"].append({"island_id": item["id"], "decoration_count": len(item["meshes"]) - 1,
                               "asset_uses": dict(Counter(o["asset_id"] for o in item["meshes"])), "ports": ports,
                               "footprint": json.loads(item["root"]["footprint_json"])})
(ROOT / "BuildReport.json").write_text(json.dumps(report, indent=2), encoding="utf-8")

bpy.context.window.scene = gallery
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type == "VIEW_3D":
            area.spaces.active.shading.type = "SOLID"
            area.spaces.active.shading.color_type = "MATERIAL"
            area.spaces.active.overlay.show_extras = False
            area.spaces.active.region_3d.view_perspective = "CAMERA"
bpy.ops.wm.save_as_mainfile(filepath=str(OUTPUT))
print("WORKING_COPY_SAVED", str(OUTPUT), flush=True)
for scene in [gallery] + previews + [overview]:
    render(scene)
print("BUILD_COMPLETE", json.dumps({"new_assets": len(NEW_ASSETS), "islands": len(ISLANDS), "decorations": sum(len(i["meshes"]) - 1 for i in ISLANDS)}), flush=True)
