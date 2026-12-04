import os
import sys

import bpy
from mathutils import Vector
from bpy_extras.object_utils import world_to_camera_view

PROJECT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, PROJECT)
import neon_city_kit as kit

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.resolution_x = 1200
scene.render.resolution_y = 1500
collection = bpy.data.collections.new("Debug")
scene.collection.children.link(collection)
building = kit.jp_shop_house_module_library(7)["buildings"][0]
root, _ = kit.build_asset(building, collection, (0, 0, 0), collider=False)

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
bpy.context.view_layer.update()

for obj in collection.objects:
    if obj.type != "MESH":
        continue
    coords = [obj.matrix_world @ Vector(corner) for corner in obj.bound_box]
    pts = [world_to_camera_view(scene, cam, p) for p in coords]
    xs = [p.x for p in pts]
    ys = [p.y for p in pts]
    if min(xs) < 0.36 and max(xs) > 0.05 and min(ys) < 0.30 and max(ys) > 0.0:
        print("CANDIDATE", obj.name, [round(min(xs), 2), round(min(ys), 2),
                                      round(max(xs), 2), round(max(ys), 2)])
