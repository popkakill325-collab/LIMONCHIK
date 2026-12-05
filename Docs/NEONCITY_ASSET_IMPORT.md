# NeonCity — FBX asset pipeline for Unity

## Production format
The Japanese asset library uses FBX as its only production mesh format. Unity imports FBX through its built-in Model Importer; glTFast is not required.

Each asset is a matching pair:
- `AssetName.fbx`: named mesh hierarchy, UVs, normals and material slots.
- `AssetName.neoncity.json`: schema v1 metadata, meter units, pivot, bounds, part names, module snap contracts and collider contract.

## Blender export
CI pins Blender 4.5.17. Export includes selected root and mesh children only; axis settings are `-Z` forward / `Y` up; unit scale is enabled, global scale is 1, FBX unit scale is retained, space transform is enabled, experimental bake-space-transform is disabled, modifiers and normals are exported, source meshes are triangulated, leaf bones and animation are disabled, and custom properties are retained. No image textures are currently used.

Do not change axis or unit settings without passing the Unity integration tests.

## Unity import
Copy FBX and matching sidecar into `Assets/NeonCity/Source/JapanStreet/`, allow the native ModelImporter to finish, select FBX assets, then run `Tools → NeonCity → Build Prefabs From Selected FBXs`. Prefabs are saved to `Assets/NeonCity/Generated/Prefabs/`.

The editor importer enforces global scale 1, readable mesh data for collider construction, imported normals, mesh compression off and material import enabled. It validates sidecar node names, applies collider metadata and adds `NeonCityAssetDescriptor`.

## Materials / URP
FBX carries material slots and supported material properties from Blender. Unity's native importer reads them, then the NeonCity editor importer creates shared URP/Lit material assets and transfers base color, metallic, smoothness, emission and any supported base/normal textures. Generated materials are stored in `Assets/NeonCity/Generated/Materials/`; renderers in generated prefabs reference those shared materials. The integration test rejects missing material slots and non-URP shaders.

## Collider contract
- Box center/size convert Blender Z-up to Unity Y-up: position `(x, z, -y)`, size `(sx, sz, sy)`.
- Each mesh-collider part must have a MeshFilter; a non-convex MeshCollider is added to that node.
- Road and sidewalk collision surfaces remain separate.
- Mesh data stays readable for the current MeshCollider path.

## Acceptance gates
CI must confirm valid binary FBX headers and sidecar pairs; native Unity ModelImporter GameObjects; all declared nodes and render meshes; metric bounds and collider transforms; prefab root scale `(1,1,1)`; material slots; and URP visual compatibility in the actual Unity project.

## References
- [Blender 4.5.17 FBX exporter](https://github.com/blender/blender/blob/v4.5.17/scripts/addons_core/io_scene_fbx/export_fbx_bin.py)
- [Blender FBX exporter API](https://docs.blender.org/api/current/bpy.ops.export_scene.html)
- [Unity ModelImporter API](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/ModelImporter.html)
