import json
import math
import struct
import sys
from pathlib import Path


GLB_JSON = 0x4E4F534A
GLB_BIN = 0x004E4942
COMPONENTS = {
    5120: ("b", 1),
    5121: ("B", 1),
    5122: ("h", 2),
    5123: ("H", 2),
    5125: ("I", 4),
    5126: ("f", 4),
}
TYPE_WIDTH = {
    "SCALAR": 1,
    "VEC2": 2,
    "VEC3": 3,
    "VEC4": 4,
    "MAT2": 4,
    "MAT3": 9,
    "MAT4": 16,
}


def fail(path, message):
    raise AssertionError(f"{path.name}: {message}")


def read_glb(path):
    data = path.read_bytes()
    if len(data) < 20 or data[:4] != b"glTF":
        fail(path, "missing GLB v2 header")

    version, declared_length = struct.unpack_from("<II", data, 4)
    if version != 2:
        fail(path, f"expected GLB version 2, got {version}")
    if declared_length != len(data):
        fail(path, f"header length {declared_length} != actual {len(data)}")

    offset = 12
    json_chunk = None
    binary_chunk = None
    chunk_index = 0
    while offset < len(data):
        if offset + 8 > len(data):
            fail(path, "truncated chunk header")
        chunk_length, chunk_type = struct.unpack_from("<II", data, offset)
        offset += 8
        end = offset + chunk_length
        if chunk_length % 4:
            fail(path, "chunk length is not 4-byte aligned")
        if end > len(data):
            fail(path, "truncated GLB chunk")
        chunk = data[offset:end]
        offset = end

        if chunk_index == 0 and chunk_type != GLB_JSON:
            fail(path, "JSON must be the first GLB chunk")
        if chunk_type == GLB_JSON:
            if json_chunk is not None:
                fail(path, "duplicate JSON chunk")
            try:
                json_chunk = json.loads(chunk.decode("utf-8").rstrip(" \t\r\n\0"))
            except (UnicodeDecodeError, json.JSONDecodeError) as error:
                fail(path, f"invalid GLB JSON chunk: {error}")
        elif chunk_type == GLB_BIN:
            if binary_chunk is not None:
                fail(path, "duplicate BIN chunk")
            binary_chunk = chunk
        chunk_index += 1

    if offset != len(data):
        fail(path, "GLB has trailing bytes")
    if json_chunk is None:
        fail(path, "JSON chunk not found")
    return json_chunk, binary_chunk


def accessor_layout(gltf, binary, path, accessor_index):
    accessors = gltf.get("accessors", [])
    views = gltf.get("bufferViews", [])
    if not isinstance(accessor_index, int) or not 0 <= accessor_index < len(accessors):
        fail(path, f"accessor index out of range: {accessor_index}")

    accessor = accessors[accessor_index]
    component_type = accessor.get("componentType")
    if component_type not in COMPONENTS:
        fail(path, f"accessor {accessor_index} has unsupported componentType")
    if accessor.get("type") not in TYPE_WIDTH:
        fail(path, f"accessor {accessor_index} has unsupported type")
    count = accessor.get("count")
    if not isinstance(count, int) or count <= 0:
        fail(path, f"accessor {accessor_index} has invalid count")
    if "sparse" in accessor:
        fail(path, f"accessor {accessor_index} unexpectedly uses sparse data")

    view_index = accessor.get("bufferView")
    if not isinstance(view_index, int) or not 0 <= view_index < len(views):
        fail(path, f"accessor {accessor_index} has invalid bufferView")

    view = views[view_index]
    component_format, component_size = COMPONENTS[component_type]
    width = TYPE_WIDTH[accessor["type"]]
    element_size = component_size * width
    stride = view.get("byteStride", element_size)
    view_offset = view.get("byteOffset", 0)
    accessor_offset = accessor.get("byteOffset", 0)
    view_length = view.get("byteLength", 0)

    if view.get("buffer", 0) != 0:
        fail(path, f"bufferView {view_index} references a non-GLB buffer")
    if not isinstance(view_offset, int) or view_offset < 0:
        fail(path, f"bufferView {view_index} has invalid byteOffset")
    if not isinstance(view_length, int) or view_length <= 0:
        fail(path, f"bufferView {view_index} has invalid byteLength")
    if view_offset + view_length > len(binary):
        fail(path, f"bufferView {view_index} exceeds the binary chunk")
    if not isinstance(accessor_offset, int) or accessor_offset < 0:
        fail(path, f"accessor {accessor_index} has invalid byteOffset")
    if not isinstance(stride, int) or stride < element_size or stride % component_size:
        fail(path, f"accessor {accessor_index} has invalid byteStride")
    if (view_offset + accessor_offset) % component_size:
        fail(path, f"accessor {accessor_index} is not component-aligned")

    required = accessor_offset + (count - 1) * stride + element_size
    if required > view_length:
        fail(path, f"accessor {accessor_index} exceeds its bufferView")

    for key in ("min", "max"):
        values = accessor.get(key)
        if values is not None and (
            len(values) != width or not all(
                isinstance(value, (int, float)) and math.isfinite(value) for value in values
            )
        ):
            fail(path, f"accessor {accessor_index} has invalid {key} bounds")

    return accessor, component_format, component_size, width, stride, view_offset + accessor_offset


def read_accessor(gltf, binary, path, accessor_index):
    accessor, fmt, component_size, width, stride, start = accessor_layout(
        gltf, binary, path, accessor_index
    )
    element_format = "<" + fmt * width
    for index in range(accessor["count"]):
        yield struct.unpack_from(element_format, binary, start + index * stride)


def validate_binary(gltf, binary, path):
    buffers = gltf.get("buffers", [])
    views = gltf.get("bufferViews", [])
    accessors = gltf.get("accessors", [])

    if len(buffers) != 1 or "uri" in buffers[0]:
        fail(path, "expected one embedded GLB buffer and no external URI")
    if binary is None:
        fail(path, "embedded BIN chunk is missing")

    buffer_length = buffers[0].get("byteLength")
    if not isinstance(buffer_length, int) or buffer_length <= 0:
        fail(path, "buffer byteLength is invalid")
    if not buffer_length <= len(binary) <= buffer_length + 3:
        fail(path, "BIN chunk size does not match buffer byteLength/padding")

    for index, view in enumerate(views):
        if view.get("buffer", 0) != 0:
            fail(path, f"bufferView {index} references an unsupported buffer")
        offset = view.get("byteOffset", 0)
        length = view.get("byteLength", 0)
        if not isinstance(offset, int) or not isinstance(length, int):
            fail(path, f"bufferView {index} has non-integer bounds")
        if offset < 0 or length <= 0 or offset + length > buffer_length:
            fail(path, f"bufferView {index} is outside the declared buffer")

    for index in range(len(accessors)):
        accessor_layout(gltf, binary, path, index)


def validate_module_manifest(manifest, path):
    asset_type = manifest.get("assetType", "")
    module = manifest.get("module")
    expects_module = asset_type.startswith("building.module.")
    if expects_module != (module is not None):
        fail(path, "module metadata presence does not match assetType")
    if module is None:
        return

    role = module.get("role", "")
    if asset_type != "building.module." + role:
        fail(path, "module.role does not match assetType")
    if not module.get("family") or not module.get("variant"):
        fail(path, "module family/variant is missing")
    footprint = module.get("footprintMeters", [])
    lot_size = manifest.get("lotSizeMeters", [])
    if len(footprint) != 2 or len(lot_size) != 2 or any(
        not math.isfinite(float(value)) or float(value) <= 0 for value in footprint
    ):
        fail(path, "module footprint or lot size is invalid")
    if any(abs(float(footprint[i]) - float(lot_size[i])) > 0.001 for i in range(2)):
        fail(path, "module footprint does not match lotSizeMeters")
    if module.get("frontAxis") != manifest.get("frontAxis"):
        fail(path, "module frontAxis does not match asset frontAxis")
    if module.get("pivotType") != manifest.get("pivot", {}).get("type"):
        fail(path, "module pivotType does not match pivot.type")
    if not math.isfinite(float(module.get("gridMeters", 0))) or module["gridMeters"] <= 0:
        fail(path, "module gridMeters must be positive")
    if not math.isfinite(float(module.get("moduleHeightMeters", 0))) or module["moduleHeightMeters"] <= 0:
        fail(path, "moduleHeightMeters must be positive")

    snap_points = module.get("snapPoints", [])
    names = [point.get("name") for point in snap_points]
    if len(names) < 2 or len(names) != len(set(names)):
        fail(path, "module snap point names are missing or duplicated")
    for point in snap_points:
        position = point.get("positionMeters", [])
        normal = point.get("normal", [])
        if len(position) != 3 or len(normal) != 3:
            fail(path, "module snap point vectors must be Vector3")
        if not all(math.isfinite(float(value)) for value in position + normal):
            fail(path, "module snap point contains non-finite values")
        normal_length = math.sqrt(sum(float(value) ** 2 for value in normal))
        if abs(normal_length - 1.0) > 0.001:
            fail(path, "module snap point normal is not normalized")
        if not isinstance(point.get("accepts"), list):
            fail(path, "module snap point accepts must be an array")
    if not isinstance(module.get("compatibleWith"), list):
        fail(path, "module compatibleWith must be an array")
    if not isinstance(module.get("materialSet"), list):
        fail(path, "module materialSet must be an array")

    if module.get("family") == "jp_shop_house_5x10":
        snaps = {point["name"]: point for point in snap_points}
        bottom = snaps.get("stack_bottom")
        top = snaps.get("stack_top")
        height = float(module["moduleHeightMeters"])
        if bottom is None or top is None:
            fail(path, "shop-house module requires stack_bottom and stack_top")
        if bottom["positionMeters"] != [0, 0, 0] or top["positionMeters"] != [0, 0, height]:
            fail(path, "shop-house vertical snap points do not match module height")
        if bottom["normal"] != [0, 0, -1] or top["normal"] != [0, 0, 1]:
            fail(path, "shop-house vertical snap normals must face outward")


def validate_asset(glb_path, root):
    manifest_path = root / (glb_path.stem + ".neoncity.json")
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    gltf, binary = read_glb(glb_path)

    if gltf.get("asset", {}).get("version") != "2.0":
        fail(glb_path, "asset.version must be 2.0")
    if manifest.get("assetName") != glb_path.stem:
        fail(glb_path, "sidecar assetName does not match the GLB filename")
    if manifest.get("units") != "meters" or manifest.get("unityUnitsPerMeter") != 1.0:
        fail(glb_path, "asset must use meter units with unityUnitsPerMeter=1")
    if manifest.get("schemaVersion") != 1:
        fail(glb_path, "unsupported sidecar schemaVersion")

    parts = manifest.get("parts", [])
    if not parts:
        fail(glb_path, "sidecar contains no renderable parts")
    part_names = [part.get("nodeName") for part in parts]
    if any(not name for name in part_names) or len(part_names) != len(set(part_names)):
        fail(glb_path, "sidecar part node names are empty or duplicated")

    collider = manifest.get("collider", {})
    if collider.get("type") == "box":
        center = collider.get("center", [])
        size = collider.get("size", [])
        if len(center) != 3 or len(size) != 3:
            fail(glb_path, "box collider center/size must be Vector3")
        if not all(math.isfinite(float(value)) for value in center + size):
            fail(glb_path, "box collider contains non-finite values")
        if any(float(value) <= 0 for value in size):
            fail(glb_path, "box collider size must be positive")
    elif collider.get("type") == "mesh":
        collider_parts = collider.get("parts", [])
        if not collider_parts or not set(collider_parts).issubset(set(part_names)):
            fail(glb_path, "mesh collider references missing sidecar parts")
    else:
        fail(glb_path, f"unknown collider type {collider.get('type')}")

    validate_module_manifest(manifest, glb_path)
    validate_binary(gltf, binary, glb_path)

    meshes = gltf.get("meshes", [])
    nodes = gltf.get("nodes", [])
    mesh_nodes = [node for node in nodes if "mesh" in node]
    if not meshes or not mesh_nodes:
        fail(glb_path, "no renderable mesh data")
    if gltf.get("cameras") or gltf.get("animations"):
        fail(glb_path, "camera or animation data leaked into a static asset")

    node_names = [node.get("name") for node in nodes]
    if any(not name for name in node_names):
        fail(glb_path, "all exported nodes must have stable names")
    if len(node_names) != len(set(node_names)):
        fail(glb_path, "duplicate GLB node names are not allowed by the Unity importer")
    nodes_by_name = {node["name"]: node for node in nodes}
    missing_parts = set(part_names) - set(nodes_by_name)
    if missing_parts:
        fail(glb_path, f"sidecar parts missing from GLB: {sorted(missing_parts)}")
    for part_name in part_names:
        if "mesh" not in nodes_by_name[part_name]:
            fail(glb_path, f"sidecar part is not attached to a mesh: {part_name}")

    materials = gltf.get("materials", [])
    used_materials = set()
    total_primitives = 0
    total_triangles = 0
    total_vertices = 0
    winding_candidates = 0
    winding_examples = []

    for node in mesh_nodes:
        if not 0 <= node["mesh"] < len(meshes):
            fail(glb_path, f"node {node['name']} references an invalid mesh")

    for mesh_index, mesh in enumerate(meshes):
        primitives = mesh.get("primitives", [])
        if not primitives:
            fail(glb_path, "empty mesh primitive list")
        for primitive_index, primitive in enumerate(primitives):
            total_primitives += 1
            if primitive.get("mode", 4) != 4:
                fail(glb_path, "only triangle-list primitives are supported")
            attributes = primitive.get("attributes", {})
            if not all(key in attributes for key in ("POSITION", "NORMAL", "TEXCOORD_0")):
                fail(glb_path, "primitive requires POSITION, NORMAL and TEXCOORD_0")

            position_accessor = attributes["POSITION"]
            normal_accessor = attributes["NORMAL"]
            uv_accessor = attributes["TEXCOORD_0"]
            position_info = gltf["accessors"][position_accessor]
            normal_info = gltf["accessors"][normal_accessor]
            uv_info = gltf["accessors"][uv_accessor]
            if position_info["componentType"] != 5126 or position_info["type"] != "VEC3":
                fail(glb_path, "POSITION must be float VEC3")
            if normal_info["componentType"] != 5126 or normal_info["type"] != "VEC3":
                fail(glb_path, "NORMAL must be float VEC3")
            if uv_info["componentType"] != 5126 or uv_info["type"] != "VEC2":
                fail(glb_path, "TEXCOORD_0 must be float VEC2")

            positions = list(read_accessor(gltf, binary, glb_path, position_accessor))
            normals = list(read_accessor(gltf, binary, glb_path, normal_accessor))
            uvs = list(read_accessor(gltf, binary, glb_path, uv_accessor))
            vertex_count = len(positions)
            if len(normals) != vertex_count or len(uvs) != vertex_count:
                fail(glb_path, "POSITION/NORMAL/UV accessor counts do not match")
            if not all(math.isfinite(value) for vertex in positions + normals + uvs for value in vertex):
                fail(glb_path, "vertex attributes contain NaN or Infinity")
            for normal in normals:
                length = math.sqrt(sum(value * value for value in normal))
                if abs(length - 1.0) > 0.02:
                    fail(glb_path, "vertex normal is not normalized")

            position_min = position_info.get("min")
            position_max = position_info.get("max")
            if position_min is None or position_max is None:
                fail(glb_path, "POSITION accessor requires min/max bounds")
            for axis in range(3):
                actual_min = min(vertex[axis] for vertex in positions)
                actual_max = max(vertex[axis] for vertex in positions)
                if abs(actual_min - position_min[axis]) > 0.0001 or abs(actual_max - position_max[axis]) > 0.0001:
                    fail(glb_path, "POSITION accessor min/max do not match vertex data")

            if "indices" in primitive:
                index_accessor = gltf["accessors"][primitive["indices"]]
                if index_accessor["type"] != "SCALAR" or index_accessor["componentType"] not in (5121, 5123, 5125):
                    fail(glb_path, "indices must use an unsigned scalar accessor")
                indices = [value[0] for value in read_accessor(
                    gltf, binary, glb_path, primitive["indices"]
                )]
            else:
                indices = list(range(vertex_count))
            if len(indices) % 3:
                fail(glb_path, "triangle index count is not divisible by three")

            for index in indices:
                if index < 0 or index >= vertex_count:
                    fail(glb_path, "triangle index is outside the vertex array")
            for offset in range(0, len(indices), 3):
                a, b, c = indices[offset:offset + 3]
                if a == b or b == c or c == a:
                    fail(glb_path, "degenerate triangle repeats a vertex index")
                p0, p1, p2 = positions[a], positions[b], positions[c]
                u = tuple(p1[i] - p0[i] for i in range(3))
                v = tuple(p2[i] - p0[i] for i in range(3))
                cross = (
                    u[1] * v[2] - u[2] * v[1],
                    u[2] * v[0] - u[0] * v[2],
                    u[0] * v[1] - u[1] * v[0],
                )
                area = 0.5 * math.sqrt(sum(value * value for value in cross))
                if not math.isfinite(area) or area <= 1e-10:
                    fail(glb_path, "degenerate or non-finite triangle")

                # Diagnostic only: a strongly opposing averaged vertex normal can
                # indicate reversed triangle winding. Smooth shading and triangulated
                # non-planar polygons can make borderline cases ambiguous, so these
                # candidates are reported for inspection and never fail CI by themselves.
                averaged_normal = tuple(
                    normals[a][axis] + normals[b][axis] + normals[c][axis]
                    for axis in range(3)
                )
                averaged_length = math.sqrt(sum(value * value for value in averaged_normal))
                if averaged_length > 1e-6:
                    alignment = sum(cross[axis] * averaged_normal[axis] for axis in range(3)) / (
                        (2.0 * area) * averaged_length
                    )
                    if alignment < -0.25:
                        winding_candidates += 1
                        if len(winding_examples) < 8:
                            winding_examples.append(
                                f"mesh[{mesh_index}].primitive[{primitive_index}].triangle[{offset // 3}] "
                                f"normal_alignment={alignment:.3f}"
                            )

            if "material" in primitive:
                material_index = primitive["material"]
                if not isinstance(material_index, int) or not 0 <= material_index < len(materials):
                    fail(glb_path, "primitive references an invalid material")
                used_materials.add(material_index)
            elif materials:
                fail(glb_path, "primitive with materials must reference a material")

            total_vertices += vertex_count
            total_triangles += len(indices) // 3

    if materials and used_materials != set(range(len(materials))):
        fail(glb_path, "GLB contains unused materials")

    return len(meshes), len(mesh_nodes), total_primitives, total_vertices, total_triangles, len(materials), winding_candidates, winding_examples


def main():
    if len(sys.argv) != 2:
        raise SystemExit("usage: validate_glb_export.py OUTPUT_DIRECTORY")

    root = Path(sys.argv[1])
    glbs = sorted(root.glob("*.glb"))
    sidecars = sorted(root.glob("*.neoncity.json"))
    if not glbs:
        raise AssertionError("Blender export produced no GLB files")
    if {path.stem for path in glbs} != {
        path.name.removesuffix(".neoncity.json") for path in sidecars
    }:
        raise AssertionError("GLB and NeonCity sidecar file sets do not match")

    totals = [0, 0, 0, 0, 0, 0, 0]
    all_winding_examples = []
    for glb_path in glbs:
        stats = validate_asset(glb_path, root)
        totals = [total + value for total, value in zip(totals, stats[:7])]
        meshes, nodes, primitives, vertices, triangles, materials, winding_candidates, winding_examples = stats
        all_winding_examples.extend(glb_path.name + ": " + example for example in winding_examples)
        print(
            f"PASS {glb_path.name}: {meshes} meshes, {nodes} mesh nodes, "
            f"{primitives} primitives, {triangles} triangles, {materials} materials, "
            f"{winding_candidates} winding candidates"
        )

    print(
        f"Validated {len(glbs)} GLBs and {len(sidecars)} sidecars; "
        f"{totals[0]} meshes, {totals[2]} primitives, {totals[3]} vertices, "
        f"{totals[4]} triangles and {totals[5]} materials total. "
        f"Orientation candidates: {totals[6]} (diagnostic only)."
    )
    if totals[6]:
        print("Review these orientation candidates; they are diagnostic, not automatic failures:")
        for example in all_winding_examples:
            print("  " + example)


if __name__ == "__main__":
    main()
