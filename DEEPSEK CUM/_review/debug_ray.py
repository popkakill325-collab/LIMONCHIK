import os
import sys

import bpy
from mathutils import Vector

PROJECT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, PROJECT)
import neon_city_kit as kit

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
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

frame = cam_data.view_frame(scene=scene)  # (x,y,z) corners at -1 distance
# frame order: top-right, bottom-right, bottom-left, top-left (camera local)
depsgraph = bpy.context.evaluated_depsgraph_get()
print("frame", frame)
for nx, ny in [(0.0, 0.0), (0.1, 0.4), (0.2, 0.2), (0.15, 0.55), (-0.2, 0.2)]:
    # nx in [-1,1] left-right, ny in [-1,1] bottom-top
    px = frame[0].x * nx
    py = frame[0].y * ny
    origin = loc
    direction = (cam.matrix_world.to_3x3() @ Vector((px, py, frame[0].z))).normalized()
    hit, pos, normal, index, obj, matrix = scene.ray_cast(depsgraph, origin, direction)
    print("ray", nx, ny, "->", hit, obj.name if obj else None, [round(v, 2) for v in pos])
