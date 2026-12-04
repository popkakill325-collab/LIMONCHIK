import os
import sys
from collections import Counter

import bpy
from mathutils import Vector

PROJECT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, PROJECT)
import neon_city_kit as kit

OUT = os.path.join(PROJECT, "_review", "debug_id.png")
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.resolution_x = 1200
scene.render.resolution_y = 1500
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = "PNG"
scene.render.engine = "BLENDER_WORKBENCH"
scene.display.shading.light = "FLAT"
scene.display.shading.color_type = "OBJECT"
scene.display.shading.show_shadows = False
scene.display.shading.show_cavity = False
scene.render.film_transparent = False

collection = bpy.data.collections.new("Debug")
scene.collection.children.link(collection)
building = kit.jp_shop_house_module_library(7)["buildings"][0]
root, _ = kit.build_asset(building, collection, (0, 0, 0), collider=False)

colors = {}
meshes = [o for o in collection.objects if o.type == "MESH"]
for index, obj in enumerate(meshes):
    r = ((index % 8) + 1) / 10.0
    g = (((index // 8) % 8) + 1) / 10.0
    b = (((index // 64) % 8) + 1) / 10.0
    obj.color = (r, g, b, 1.0)
    colors[(round(r, 2), round(g, 2), round(b, 2))] = obj.name

cam_data = bpy.data.cameras.new("Cam")
cam_data.lens = 44.0
cam = bpy.data.objects.new("Cam", cam_data)
collection.objects.link(cam)
scene.camera = cam
height = building.bounds()[5]
cx = 2.5
loc = Vector((cx + 8.0, -17.0, height * 0.55))
target = Vector((cx, 2.0, height * 0.42))
cam.location = loc
cam.rotation_euler = (target - loc).to_track_quat("-Z", "Y").to_euler()
scene.render.filepath = OUT
bpy.ops.render.render(write_still=True)

image = bpy.data.images.load(OUT)
width, height_px = image.size
pixels = list(image.pixels)
counter = Counter()
for y in range(0, int(height_px * 0.32)):
    for x in range(0, int(width * 0.42), 2):
        offset = (y * width + x) * 4
        color = (round(pixels[offset], 1), round(pixels[offset + 1], 1),
                 round(pixels[offset + 2], 1))
        if color in colors:
            counter[color] += 1
for color, count in counter.most_common(12):
    print("ID", color, count, colors.get(color))
