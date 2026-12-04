"""Focused review renderer for the GO-1 shop-house deliverables.

Run inside Blender:
    blender -b --factory-startup --python _review/render_go1.py -- --out _review/out
"""
import math
import os
import sys

import bpy
from mathutils import Vector

PROJECT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
if PROJECT not in sys.path:
    sys.path.insert(0, PROJECT)

import neon_city_kit as kit  # noqa: E402


def parse_out():
    argv = sys.argv
    if "--" in argv:
        args = argv[argv.index("--") + 1:]
        for i, value in enumerate(args):
            if value == "--out" and i + 1 < len(args):
                return os.path.abspath(args[i + 1])
    return os.path.join(PROJECT, "_review", "out")


def render_engine(scene):
    engines = set()
    try:
        engines = {item.identifier for item in
                   bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items}
    except Exception:
        pass
    if "BLENDER_EEVEE_NEXT" in engines:
        scene.render.engine = "BLENDER_EEVEE_NEXT"
    elif "BLENDER_EEVEE" in engines:
        scene.render.engine = "BLENDER_EEVEE"
    else:
        scene.render.engine = "CYCLES"
        scene.cycles.samples = 48


def setup_scene(out_dir):
    scene = bpy.context.scene
    scene.render.resolution_x = 1400
    scene.render.resolution_y = 1200
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.film_transparent = False
    scene.render.filepath = out_dir
    scene.view_settings.view_transform = "Standard"
    try:
        scene.view_settings.look = "Medium High Contrast"
    except Exception:
        pass
    render_engine(scene)
    if hasattr(scene, "eevee") and hasattr(scene.eevee, "taa_render_samples"):
        scene.eevee.taa_render_samples = 64

    world = bpy.data.worlds.new("GO1_World")
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.52, 0.60, 0.68, 1.0)
    bg.inputs["Strength"].default_value = 0.95
    scene.world = world

    sun_data = bpy.data.lights.new("GO1_Sun", type="SUN")
    sun_data.energy = 3.4
    sun_data.angle = math.radians(12.0)
    sun_data.color = (1.0, 0.96, 0.88)
    sun = bpy.data.objects.new("GO1_Sun", sun_data)
    scene.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(52), math.radians(-8), math.radians(-46))

    # Broad soft fill and rim are sun lamps, not close area lights: this avoids
    # the blown-out rectangular highlight that a nearby area light creates on the floor.
    fill_data = bpy.data.lights.new("GO1_Fill", type="SUN")
    fill_data.energy = 0.9
    fill_data.angle = math.radians(35.0)
    fill_data.color = (0.72, 0.80, 0.94)
    fill = bpy.data.objects.new("GO1_Fill", fill_data)
    scene.collection.objects.link(fill)
    fill.rotation_euler = (math.radians(58), math.radians(6), math.radians(132))

    rim_data = bpy.data.lights.new("GO1_Rim", type="SUN")
    rim_data.energy = 1.1
    rim_data.angle = math.radians(20.0)
    rim = bpy.data.objects.new("GO1_Rim", rim_data)
    scene.collection.objects.link(rim)
    rim.rotation_euler = (math.radians(62), math.radians(10), math.radians(22))

    cam_data = bpy.data.cameras.new("GO1_Camera")
    cam_data.type = "PERSP"
    cam_data.lens = 50.0
    cam_data.clip_start = 0.05
    cam_data.clip_end = 300.0
    camera = bpy.data.objects.new("GO1_Camera", cam_data)
    scene.collection.objects.link(camera)
    scene.camera = camera

    ground = bpy.data.meshes.new("GO1_GroundMesh")
    ground.from_pydata(
        [(-40, -40, -0.02), (40, -40, -0.02), (40, 60, -0.02), (-40, 60, -0.02)],
        [], [(0, 1, 2, 3)]
    )
    ground.update()
    ground.materials.append(kit.get_material("NC_JP_concrete"))
    ground_obj = bpy.data.objects.new("GO1_Ground", ground)
    scene.collection.objects.link(ground_obj)
    return scene, camera


def aim(camera, location, target, lens):
    camera.location = location
    camera.data.lens = lens
    camera.rotation_euler = (Vector(target) - Vector(location)).to_track_quat("-Z", "Y").to_euler()


def render_building(scene, camera, asset, ground_x, out_dir):
    collection = bpy.data.collections.new("Review_" + asset.name)
    scene.collection.children.link(collection)
    root, _ = kit.build_asset(asset, collection, (ground_x, 0.0, 0.0), collider=False)
    bounds = asset.bounds()
    width = bounds[3] - bounds[0]
    height = bounds[5] - bounds[2]
    cx = ground_x + width * 0.5
    target_h = height * 0.48

    views = {
        "hero": ((cx + 8.0, -17.0, height * 0.55), (cx, 2.0, height * 0.42), 44.0, 1200, 1500),
        "front": ((cx, -26.0, height * 0.50), (cx, 0.0, height * 0.46), 55.0, 1000, 1500),
        "side": ((ground_x + width + 14.0, 4.6, height * 0.50), (cx, 4.6, height * 0.44), 46.0, 1400, 1200),
        "detail": ((cx + 3.1, -4.4, 2.2), (cx - 0.4, 0.0, 1.6), 56.0, 1400, 1300),
        "aerial": ((cx + 11.0, -13.0, height * 1.30), (cx, 3.0, height * 0.32), 40.0, 1400, 1200),
    }
    stem = asset.name.replace(" ", "_")
    for name, (loc, tgt, lens, rx, ry) in views.items():
        scene.render.resolution_x = rx
        scene.render.resolution_y = ry
        aim(camera, loc, tgt, lens)
        scene.render.filepath = os.path.join(out_dir, f"{stem}_{name}.png")
        bpy.ops.render.render(write_still=True)
        print("RENDERED", scene.render.filepath)

    for obj in list(collection.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    bpy.data.collections.remove(collection, do_unlink=True)


def main():
    out_dir = parse_out()
    os.makedirs(out_dir, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene, camera = setup_scene(out_dir)
    library = kit.jp_shop_house_module_library(seed=7)
    for index, building in enumerate(library["buildings"]):
        render_building(scene, camera, building, index * 9.0, out_dir)
    print("DONE", out_dir)


main()
