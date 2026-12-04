"""Isolated Blender loop-normal audit for known GLB normal-alignment candidates.

Run in a separate Blender process. This script never exports or mutates production
asset meshes; it recreates only the source Parts that exhibited GLB candidates.
"""
import math
import os
import sys

import bpy
import bmesh
from mathutils import Vector

sys.path.insert(0, os.getcwd())
import neon_city_kit as kit


def audit_mesh(mesh, label):
    mesh.update()
    mesh.calc_normals_split()
    mesh.calc_loop_triangles()

    candidates = []
    for triangle in mesh.loop_triangles:
        loop_indices = triangle.loops
        vertex_indices = [mesh.loops[index].vertex_index for index in loop_indices]
        points = [mesh.vertices[index].co for index in vertex_indices]
        geometric = (points[1] - points[0]).cross(points[2] - points[0])
        averaged = sum(
            (mesh.loops[index].normal for index in loop_indices),
            Vector((0.0, 0.0, 0.0)),
        )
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


def audit_part(part):
    mesh = bpy.data.meshes.new("NormalAudit_" + part.name)
    mesh.from_pydata([tuple(vertex) for vertex in part.verts], [], part.faces)
    mesh.update()

    uv_layer = mesh.uv_layers.new(name="UVMap")
    for polygon, face_uvs in zip(mesh.polygons, part.uvs):
        for loop_index, uv in zip(polygon.loop_indices, face_uvs):
            uv_layer.data[loop_index].uv = uv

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

    triangulated_candidates = audit_mesh(mesh, part.name + " after BMesh")
    bpy.data.meshes.remove(mesh)
    return source_candidates, triangulated_candidates


def main():
    wheels = kit.Part("JP_CityBicycle_01__Wheels")
    x, front_y, rear_y, wheel_z = 0.16, -0.70, 0.70, 0.36
    for y in (front_y, rear_y):
        wheels.torus_x((x, y, wheel_z), 0.335, 0.038, "NC_JP_bike_rubber", 20, 6)
        wheels.frustum("x", (y, wheel_z), 0.02, 0.30, 0.055, 0.055, 10, "NC_JP_metal")
        for spoke in range(8):
            angle = 2.0 * math.pi * spoke / 8.0
            end = (x, y + 0.30 * math.cos(angle), wheel_z + 0.30 * math.sin(angle))
            wheels.rod((x, y, wheel_z), end, 0.008, "NC_JP_metal", 6)

    drivetrain = kit.Part("JP_CityBicycle_01__Drivetrain")
    drivetrain.frustum("x", (0.02, 0.39), 0.0, 0.32, 0.17, 0.17, 16, "NC_JP_metal")
    drivetrain.rod((x, 0.02, 0.39), (x, 0.02, 0.66), 0.022, "NC_JP_metal", 8)
    drivetrain.rod((x, 0.02, 0.39), (x, 0.02, 0.12), 0.022, "NC_JP_metal", 8)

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


if __name__ == "__main__":
    main()
