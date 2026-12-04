"""Isolated Blender loop-normal audit for known GLB normal-alignment candidates.

Run in a separate Blender process. This script never exports or mutates production
asset meshes; it recreates only the source Parts that exhibited GLB candidates.
"""
import math
import os
import sys
import tempfile
from pathlib import Path

import numpy as np
import bpy
import bmesh
from mathutils import Vector

sys.path.insert(0, os.getcwd())
sys.path.insert(0, os.path.join(os.getcwd(), "tests"))
import neon_city_kit as kit
import validate_glb_export as glb_validator


def audit_mesh(mesh, label):
    mesh.update()
    mesh.calc_loop_triangles()

    # Blender 4.5 exposes split corner normals through Mesh.corner_normals.
    # Mesh.calc_normals_split() and MeshLoop.normal were removed; reading the
    # evaluated corner-normal collection avoids relying on the old API.
    corner_normals = np.empty(len(mesh.loops) * 3, dtype=np.float32)
    mesh.corner_normals.foreach_get("vector", corner_normals)
    corner_normals = corner_normals.reshape(len(mesh.loops), 3)

    candidates = []
    for triangle in mesh.loop_triangles:
        loop_indices = triangle.loops
        vertex_indices = [mesh.loops[index].vertex_index for index in loop_indices]
        points = [mesh.vertices[index].co for index in vertex_indices]
        geometric = (points[1] - points[0]).cross(points[2] - points[0])
        averaged = Vector(corner_normals[list(loop_indices)].sum(axis=0))
        if geometric.length > 1e-10 and averaged.length > 1e-6:
            alignment = geometric.dot(averaged) / (geometric.length * averaged.length)
            if alignment < -0.25:
                candidates.append((triangle.polygon_index, alignment))

    print(
        "[Blender source-loop audit] {}: {} candidates / {} triangles".format(
            label, len(candidates), len(mesh.loop_triangles)
        )
    )
    for polygon_index, alignment in candidates[:8]:
        print("  polygon[{}] alignment={:.3f}".format(polygon_index, alignment))
    return len(candidates)


def report_mesh_validation(mesh, label):
    """Run Blender's own validity repair check on a disposable mesh copy."""
    probe = mesh.copy()
    before = (len(probe.vertices), len(probe.edges), len(probe.polygons))
    try:
        changed = probe.validate(verbose=True, clean_customdata=False)
        after = (len(probe.vertices), len(probe.edges), len(probe.polygons))
        print(
            "[Blender mesh validation] {}: changed={} verts/edges/faces {} -> {}".format(
                label, changed, before, after
            )
        )
        return changed
    finally:
        bpy.data.meshes.remove(probe)


def audit_part(part):
    mesh = bpy.data.meshes.new("NormalAudit_" + part.name)
    mesh.from_pydata([tuple(vertex) for vertex in part.verts], [], part.faces)
    mesh.update()

    uv_layer = mesh.uv_layers.new(name="UVMap")
    for polygon, face_uvs in zip(mesh.polygons, part.uvs):
        for loop_index, uv in zip(polygon.loop_indices, face_uvs):
            uv_layer.data[loop_index].uv = uv

    if report_mesh_validation(mesh, part.name + " before BMesh"):
        raise RuntimeError("Invalid source mesh before BMesh triangulation: " + part.name)
    source_candidates = audit_mesh(mesh, part.name + " before BMesh")

    bm = bmesh.new()
    try:
        bm.from_mesh(mesh)
        bmesh.ops.triangulate(
            bm,
            faces=list(bm.faces),
            quad_method="BEAUTY",
            ngon_method="BEAUTY",
        )
        bm.to_mesh(mesh)
    finally:
        bm.free()
    mesh.update()
    if report_mesh_validation(mesh, part.name + " after BMesh"):
        raise RuntimeError("Invalid mesh after BMesh triangulation: " + part.name)
    triangulated_candidates = audit_mesh(mesh, part.name + " after BMesh")
    bpy.data.meshes.remove(mesh)
    return source_candidates, triangulated_candidates


def exported_candidate_count(glb_path):
    gltf, binary = glb_validator.read_glb(Path(glb_path))
    candidates = 0
    for mesh in gltf.get("meshes", []):
        for primitive in mesh.get("primitives", []):
            attributes = primitive.get("attributes", {})
            if "POSITION" not in attributes or "NORMAL" not in attributes or "indices" not in primitive:
                continue
            positions = np.asarray(list(glb_validator.read_accessor(
                gltf, binary, Path(glb_path), attributes["POSITION"]
            )), dtype=np.float64)
            normals = np.asarray(list(glb_validator.read_accessor(
                gltf, binary, Path(glb_path), attributes["NORMAL"]
            )), dtype=np.float64)
            indices = np.asarray(list(glb_validator.read_accessor(
                gltf, binary, Path(glb_path), primitive["indices"]
            )), dtype=np.int64).reshape(-1)
            for offset in range(0, len(indices), 3):
                vertex_indices = indices[offset:offset + 3]
                if len(vertex_indices) != 3:
                    continue
                points = positions[vertex_indices]
                geometric = np.cross(points[1] - points[0], points[2] - points[0])
                averaged = normals[vertex_indices].sum(axis=0)
                denominator = np.linalg.norm(geometric) * np.linalg.norm(averaged)
                if denominator > 1e-10 and float(np.dot(geometric, averaged) / denominator) < -0.25:
                    candidates += 1
    return candidates


def export_probe(part, export_yup, output_path):
    mesh = bpy.data.meshes.new("NormalExportProbe_" + part.name)
    mesh.from_pydata([tuple(vertex) for vertex in part.verts], [], part.faces)
    mesh.update()

    materials = []
    for material_name in part.mats:
        material = bpy.data.materials.new(material_name + "_Probe")
        material.use_nodes = True
        mesh.materials.append(material)
        materials.append(material)

    uv_layer = mesh.uv_layers.new(name="UVMap")
    for polygon, material_index, face_uvs in zip(mesh.polygons, part.fmat, part.uvs):
        polygon.material_index = material_index
        for loop_index, uv in zip(polygon.loop_indices, face_uvs):
            uv_layer.data[loop_index].uv = uv

    bm = bmesh.new()
    try:
        bm.from_mesh(mesh)
        bmesh.ops.triangulate(
            bm,
            faces=list(bm.faces),
            quad_method="BEAUTY",
            ngon_method="BEAUTY",
        )
        bm.to_mesh(mesh)
    finally:
        bm.free()
    mesh.update()

    root = bpy.data.objects.new("JP_CityBicycle_01_Probe", None)
    obj = bpy.data.objects.new("JP_CityBicycle_01__Drivetrain_Probe", mesh)
    bpy.context.scene.collection.objects.link(root)
    bpy.context.scene.collection.objects.link(obj)
    obj.parent = root
    obj.location = part.origin

    bpy.ops.object.select_all(action="DESELECT")
    root.select_set(True)
    obj.select_set(True)
    bpy.context.view_layer.objects.active = root
    result = bpy.ops.export_scene.gltf(
        filepath=str(output_path),
        export_format="GLB",
        use_selection=True,
        export_apply=True,
        export_yup=export_yup,
        export_materials="EXPORT",
        export_cameras=False,
        export_lights=False,
        export_draco_mesh_compression_enable=False,
    )
    if "FINISHED" not in result or not output_path.is_file():
        raise RuntimeError("Isolated GLB export probe failed: " + str(output_path))

    candidates = exported_candidate_count(output_path)

    bpy.data.objects.remove(obj, do_unlink=True)
    bpy.data.objects.remove(root, do_unlink=True)
    bpy.data.meshes.remove(mesh)
    for material in materials:
        bpy.data.materials.remove(material)
    return candidates


def main():
    wheels = kit.Part("JP_CityBicycle_01__Wheels")
    x, front_y, rear_y, wheel_z = 0.16, -0.70, 0.70, 0.36
    for y in (front_y, rear_y):
        wheels.torus_x((x, y, wheel_z), 0.335, 0.038, "NC_JP_bike_rubber", 20, 6)
        wheels.frustum("x", (y, wheel_z), 0.02, 0.30, 0.055, 0.055, 10, "NC_JP_metal")
        for spoke in range(4):
            angle_a = 2.0 * math.pi * spoke / 8.0
            angle_b = angle_a + math.pi
            start = (x, y + 0.30 * math.cos(angle_a), wheel_z + 0.30 * math.sin(angle_a))
            end = (x, y + 0.30 * math.cos(angle_b), wheel_z + 0.30 * math.sin(angle_b))
            wheels.rod(start, end, 0.008, "NC_JP_metal", 6)

    drivetrain = kit.Part("JP_CityBicycle_01__Drivetrain")
    drivetrain.frustum("x", (0.02, 0.39), 0.0, 0.32, 0.17, 0.17, 16, "NC_JP_metal")
    drivetrain.rod((x, 0.02, 0.12), (x, 0.02, 0.66), 0.022, "NC_JP_metal", 8)

    awning = kit.Part("JP_ShopHouse__Shop_Awning")
    awning.box(-0.08, -1.05, 3.05, 5.08, -0.06, 3.24, "NC_JP_shop_green")
    awning.box(-0.08, -1.05, 3.24, 5.08, -0.06, 3.32, "NC_JP_shop_cream")
    for offset in (0.18, 1.38, 2.58, 3.78):
        awning.box(
            offset, -1.08, 2.90, offset + 0.52, -1.02, 3.06,
            "NC_JP_shop_cream" if offset < 2.0 else "NC_JP_shop_green",
        )

    source_total = 0
    triangulated_total = 0
    for part in (wheels, drivetrain, awning):
        source_count, triangulated_count = audit_part(part)
        source_total += source_count
        triangulated_total += triangulated_count
    print(
        "[Blender source-loop audit] totals before/after BMesh: {}/{}".format(
            source_total, triangulated_total
        )
    )
    if source_total:
        raise RuntimeError("Source Blender loop normals oppose triangle winding")

    with tempfile.TemporaryDirectory(prefix="neoncity-glb-probe-") as temp_dir:
        for export_yup in (True, False):
            output_path = Path(temp_dir) / ("drivetrain_yup.glb" if export_yup else "drivetrain_zup.glb")
            candidates = export_probe(drivetrain, export_yup, output_path)
            print(
                "[Blender GLB export probe] export_yup={}: {} candidates".format(
                    export_yup, candidates
                )
            )


if __name__ == "__main__":
    main()
