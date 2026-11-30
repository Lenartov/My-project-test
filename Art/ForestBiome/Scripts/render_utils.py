import bpy
from mathutils import Vector


def material(name, color):
    result = bpy.data.materials.new(name)
    result.diffuse_color = (*color, 1)
    result.use_nodes = True
    shader = result.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = (*color, 1)
    shader.inputs["Roughness"].default_value = 0.85
    return result


def scene_with_camera(name, objects, filepath, width=1200, height=850, ground_z=-0.95):
    scene = bpy.data.scenes.new(name)
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = width
    scene.render.resolution_y = height
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.filepath = str(filepath)
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    world = bpy.data.worlds.new(name + "_World")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.60, 0.67, 0.60, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.55
    scene.world = world
    for obj in objects:
        scene.collection.objects.link(obj)
    bpy.context.window.scene = scene
    bpy.context.view_layer.update()
    points = [obj.matrix_world @ Vector(corner) for obj in objects if obj.type == "MESH" for corner in obj.bound_box]
    minimum = Vector(tuple(min(v[i] for v in points) for i in range(3)))
    maximum = Vector(tuple(max(v[i] for v in points) for i in range(3)))
    target = (minimum + maximum) * 0.5
    camera_data = bpy.data.cameras.new(name + "_Camera")
    camera = bpy.data.objects.new(name + "_Camera", camera_data)
    scene.collection.objects.link(camera)
    camera.location = target + Vector((14, -20, 17))
    camera.rotation_euler = (target - camera.location).to_track_quat("-Z", "Y").to_euler()
    camera_data.type = "ORTHO"
    camera_data.sensor_fit = "HORIZONTAL"
    rotation = camera.rotation_euler.to_quaternion()
    right, up = rotation @ Vector((1, 0, 0)), rotation @ Vector((0, 1, 0))
    span_x = max(p.dot(right) for p in points) - min(p.dot(right) for p in points)
    span_y = max(p.dot(up) for p in points) - min(p.dot(up) for p in points)
    camera_data.ortho_scale = max(span_x, span_y * width / height) * 1.22
    scene.camera = camera
    floor_mesh = bpy.data.meshes.new(name + "_Floor")
    radius = max((maximum - minimum).length * 3, 30)
    floor_mesh.from_pydata([(-radius, -radius, ground_z), (radius, -radius, ground_z), (radius, radius, ground_z), (-radius, radius, ground_z)], [], [(0, 1, 2, 3)])
    floor = bpy.data.objects.new(name + "_Floor", floor_mesh)
    scene.collection.objects.link(floor)
    floor.data.materials.append(material(name + "_Floor", (0.68, 0.73, 0.64)))
    floor["preview_only"] = True
    for suffix, offset, power, size in (("Key", (-3, -4, 10), 1500, 8), ("Fill", (6, 3, 8), 900, 10)):
        light_data = bpy.data.lights.new(name + "_" + suffix, "AREA")
        light_data.energy, light_data.shape, light_data.size = power, "DISK", size
        light = bpy.data.objects.new(name + "_" + suffix, light_data)
        scene.collection.objects.link(light)
        light.location = target + Vector(offset)
        light.rotation_euler = (target - light.location).to_track_quat("-Z", "Y").to_euler()
    return scene


def render(scene):
    bpy.context.window.scene = scene
    bpy.context.view_layer.update()
    bpy.ops.render.render(write_still=True, scene=scene.name)
