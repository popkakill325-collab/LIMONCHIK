"""Audit source loop normals and mesh validity in an isolated Blender process.

This is a geometry-source check only. FBX export/import fidelity is covered by
the generated FBX validator and Unity's native ModelImporter integration tests.
"""
import os
import sys

import bpy
import bmesh
import numpy as np
from mathutils import Vector

sys.path.insert(0, os.getcwd())
sys.path.insert(0, os.path.join(os.getcwd(), "tests"))
import neon_city_kit as kit


def audit_mesh(mesh, label):
    mesh.update()
    mesh.calc_loop_triangles()
    corner_normals = np.empty(len(mesh.loops) * 3, dtype=np.float32)
    mesh.corner_normals.foreach_get("vector", corner_normals)
    corner_normals = corner_normals.reshape(len(mesh.loops), 3)

    candidates = []
    for triangle in mesh.loop_triangles:
        loops = triangle.loops
        vertices = [mesh.loops[index].vertex_index for index in loops]
        points = [mesh.vertices[index].co for index in vertices]
        geometric = (points[1] - points[0]).cross(points[2] - points[0])
        averaged = Vector(corner_normals[list(loops)].sum(axis=0))
        if geometric.length > 1e-10 and averaged.length > 1e-6:
            alignment = geometric.dot(averaged) / (geometric.length * averaged.length)
            if alignment < -0.25:
                candidates.append((triangle.polygon_index, alignment))

    print("[Blender source-loop audit] {}: {} candidates / {} triangles".format(
        label, len(candidates), len(mesh.loop_triangles)))
    for polygon_index, alignment in candidates[:8]:
        print("  polygon[{}] alignment={:.3f}".format(polygon_index, alignment))
    return len(candidates)


def report_mesh_validation(mesh, label):
    probe = mesh.copy()
    before = (len(probe.vertices), len(probe.edges), len(probe.polygons))
    try:
        changed = probe.validate(verbose=True, clean_customdata=False)
        after = (len(probe.vertices), len(probe.edges), len(probe.polygons))
        print("[Blender mesh validation] {}: changed={} verts/edges/faces {} -> {}".format(
            label, changed, before, after))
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
            bm, faces=list(bm.faces), quad_method="BEAUTY", ngon_method="BEAUTY")
        bm.to_mesh(mesh)
    finally:
        bm.free()
    mesh.update()

    if report_mesh_validation(mesh, part.name + " after BMesh"):
        raise RuntimeError("Invalid mesh after BMesh triangulation: " + part.name)
    triangulated_candidates = audit_mesh(mesh, part.name + " after BMesh")
    bpy.data.meshes.remove(mesh)
    return source_candidates, triangulated_candidates


def main():
    bicycle = kit.jp_city_bicycle()
    wheels = next(part for part in bicycle.parts if part.name == "Wheels")
    drivetrain = next(part for part in bicycle.parts if part.name == "Drivetrain")
    shop_house = kit.jp_shop_house()
    awning = next(part for part in shop_house.parts if part.name == "Shop_Awning")

    source_total = 0
    triangulated_total = 0
    for part in (wheels, drivetrain, awning):
        source_count, triangulated_count = audit_part(part)
        source_total += source_count
        triangulated_total += triangulated_count

    print("[Blender source-loop audit] totals before/after BMesh: {}/{}".format(
        source_total, triangulated_total))
    if source_total:
        raise RuntimeError("Source Blender loop normals oppose triangle winding")


if __name__ == "__main__":
    main()
