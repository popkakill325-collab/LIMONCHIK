import json
import struct
import sys
from pathlib import Path


def read_glb_json(path):
    data = path.read_bytes()
    if len(data) < 20 or data[:4] != b"glTF":
        raise AssertionError(f"{path.name}: missing GLB v2 header")
    version, declared_length = struct.unpack_from("<II", data, 4)
    if version != 2:
        raise AssertionError(f"{path.name}: expected glTF version 2, got {version}")
    if declared_length != len(data):
        raise AssertionError(
            f"{path.name}: header length {declared_length} != actual {len(data)}"
        )

    offset = 12
    while offset + 8 <= len(data):
        chunk_length, chunk_type = struct.unpack_from("<II", data, offset)
        offset += 8
        chunk = data[offset:offset + chunk_length]
        if len(chunk) != chunk_length:
            raise AssertionError(f"{path.name}: truncated GLB chunk")
        if chunk_type == 0x4E4F534A:  # JSON
            return json.loads(chunk.decode("utf-8").rstrip(" \\t\\r\\n\\0"))
        offset += chunk_length
    raise AssertionError(f"{path.name}: JSON chunk not found")


def main():
    if len(sys.argv) != 2:
        raise SystemExit("usage: validate_glb_export.py OUTPUT_DIRECTORY")

    root = Path(sys.argv[1])
    glbs = sorted(root.glob("*.glb"))
    sidecars = sorted(root.glob("*.neoncity.json"))
    if not glbs:
        raise AssertionError("Blender export produced no GLB files")
    if {p.stem for p in glbs} != {p.name.removesuffix(".neoncity.json") for p in sidecars}:
        raise AssertionError("GLB and NeonCity sidecar file sets do not match")

    total_meshes = 0
    for glb_path in glbs:
        manifest_path = root / (glb_path.stem + ".neoncity.json")
        manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
        gltf = read_glb_json(glb_path)

        assert manifest["units"] == "meters", glb_path.name
        assert manifest["unityUnitsPerMeter"] == 1.0, glb_path.name
        assert manifest["schemaVersion"] == 1, glb_path.name
        assert manifest["parts"], glb_path.name
        collider = manifest["collider"]
        if collider["type"] == "box":
            assert all(value > 0 for value in collider["size"]), glb_path.name
        elif collider["type"] == "mesh":
            assert collider["parts"], glb_path.name
            part_nodes = {part["nodeName"] for part in manifest["parts"]}
            assert set(collider["parts"]).issubset(part_nodes), glb_path.name
        else:
            raise AssertionError(f"{glb_path.name}: unknown collider type {collider['type']}")

        meshes = gltf.get("meshes", [])
        nodes = gltf.get("nodes", [])
        mesh_nodes = [node for node in nodes if "mesh" in node]
        assert meshes, f"{glb_path.name}: no mesh data"
        assert mesh_nodes, f"{glb_path.name}: no renderable mesh nodes"
        assert not any("collider" in node.get("name", "").lower() for node in nodes), (
            f"{glb_path.name}: collider leaked into visible node hierarchy"
        )
        assert not gltf.get("cameras"), f"{glb_path.name}: camera leaked into asset"
        assert not gltf.get("animations"), f"{glb_path.name}: unexpected animation data"

        for node in mesh_nodes:
            mesh_index = node["mesh"]
            assert 0 <= mesh_index < len(meshes), glb_path.name
            primitives = meshes[mesh_index].get("primitives", [])
            assert primitives, f"{glb_path.name}: empty mesh primitive"
            assert all(p.get("attributes") for p in primitives), glb_path.name

        node_names = {node.get("name") for node in nodes}
        expected_parts = {part["nodeName"] for part in manifest["parts"]}
        missing_parts = expected_parts - node_names
        assert not missing_parts, f"{glb_path.name}: sidecar parts missing from GLB: {missing_parts}"

        total_meshes += len(meshes)
        print(f"PASS {glb_path.name}: {len(meshes)} meshes, {len(mesh_nodes)} mesh nodes")

    print(f"Validated {len(glbs)} GLBs and {len(sidecars)} sidecars; {total_meshes} meshes total.")


if __name__ == "__main__":
    main()
