import math
import os
import sys

import bpy
from mathutils import Vector

PROJECT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, PROJECT)
import neon_city_kit as kit

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.resolution_x = 700
scene.render.resolution_y = 900
scene.render.image_settings.file_format = "PNG"
scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in {
    i.identifier for i in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items
} else "BLENDER_EEVEE_NEXT"
scene.view_settings.view_transform = "Standard"

world = bpy.data.worlds.new("W")
world.use_nodes = True
world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.52, 0.6, 0.68, 1)
world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.75
scene.world = world

sun_data = bpy.data.lights.new("Sun", type="SUN")
sun_data.energy = 3.0
sun = bpy.data.objects.new("Sun", sun_data)
scene.collection.objects.link(sun)
sun.rotation_euler = (math.radians(52), math.radians(-8), math.radians(-46))

fill_data = bpy.data.lights.new("Fill", type="AREA")
fill_data.energy = 900.0
fill_data.shape = "DISK"
fill_data.size = 8.0
fill = bpy.data.objects.new("Fill", fill_data)
scene.collection.objects.link(fill)
fill.location = (-6.0, -7.0, 7.0)
fill.rotation_euler = (Vector((2.5, 3.0, 3.5)) - Vector(fill.location)).to_track_quat("-Z", "Y").to_euler()

ground_mesh = bpy.data.meshes.new("G")
ground_mesh.from_pydata([(-40, -40, -0.02), (40, -40, -0.02), (40, 60, -0.02), (-40, 60, -0.02)], [], [(0, 1, 2, 3)])
ground_mesh.update()
ground_mesh.materials.append(kit.get_material("NC_JP_concrete"))
ground = bpy.data.objects.new("G", ground_mesh)
scene.collection.objects.link(ground)

collection = bpy.data.collections.new("B")
scene.collection.children.link(collection)
building = kit.jp_shop_house_module_library(7)["buildings"][0]
kit.build_asset(building, collection, (0, 0, 0), collider=False)

cam_data = bpy.data.cameras.new("Cam")
cam_data.lens = 44.0
cam = bpy.data.objects.new("Cam", cam_data)
collection.objects.link(cam)
scene.camera = cam
h = building.bounds()[5]
loc = Vector((10.5, -17.0, h * 0.55))
target = Vector((2.5, 2.0, h * 0.42))
cam.location = loc
cam.rotation_euler = (target - loc).to_track_quat("-Z", "Y").to_euler()

variants = [("all", True, True), ("noground", False, True), ("nofill", True, False)]
for name, use_ground, use_fill in variants:
    ground.hide_render = not use_ground
    fill.hide_render = not use_fill
    scene.render.filepath = os.path.join(PROJECT, "_review", "env_" + name + ".png")
    bpy.ops.render.render(write_still=True)
    print("RENDERED", name)
