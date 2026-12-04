# NeonCity — импорт сгенерированных японских ассетов в Unity

## Формат поставки

Unity-проект закрепляет `com.unity.cloud.gltfast` версии `6.19.0`. glTFast использует Editor ScriptedImporter для `.glb`/ `.gltf` и импортирует GLB как нативные Unity prefab assets; see [glTFast Editor Import documentation](https://github.com/Unity-Technologies/com.unity.cloud.gltfast/blob/main/Packages/com.unity.cloud.gltfast/Documentation~/ImportEditor.md).

Каждый ассет состоит из двух соседних файлов:

- `AssetName.glb` — визуальная геометрия, уже в метрах.
- `AssetName.neoncity.json` — schema v1: тип, единицы, pivot, bounds, размер лота, имена узлов и collider contract.

Не переименовывайте файлы по отдельности. Базовое имя пары должно совпадать.

## Импорт

1. Скачайте workflow artifact `neoncity-jp-asset-library` из последнего успешного прогона `NeonCity Generator Validation` (второй artifact `neoncity-jp-reference-street` содержит только текущий review render).
2. Распакуйте GLB и соответствующие JSON sidecar в Unity-проект, например в `Assets/NeonCity/Source/JapanStreet/`.
3. Дождитесь окончания glTFast import. Исходные GLB и JSON не изменяйте.
4. В окне Project выделите нужные `.glb` файлы (sidecar должны лежать рядом).
5. Выполните `Tools → NeonCity → Build Prefabs From Selected GLBs`.
6. Готовые prefab появятся в `Assets/NeonCity/Generated/Prefabs/`.

Импортёр работает с копией импортированного GLB и не меняет исходный asset. Для каждого prefab добавляется `NeonCityAssetDescriptor`.

## CPU mesh data requirement

The project defines `GLTFAST_KEEP_MESH_DATA` for Standalone, iOS and Android in `ProjectSettings/ProjectSettings.asset`. This is required by the mesh-collider import path: do not remove the symbol while generated GLB geometry is used as a `MeshCollider.sharedMesh`. It retains CPU-side mesh data for physics integration; profile memory after the final asset catalogue is established.

## Collider contract

- `box`: центр и размер из manifest преобразуются из Blender Z-up в Unity Y-up: позиция `(x, z, -y)`, размер `(sx, sz, sy)`.
- `mesh`: каждый указанный manifest node должен иметь MeshFilter; на его GameObject создаётся non-convex MeshCollider на том же Mesh.

Уличные поверхности используют mesh collider contract для отдельных поверхностей Asphalt, Sidewalks и Curbs. Не заменяйте их общим BoxCollider на весь дорожный модуль — он закрыл бы проезжую часть невидимой стеной.

## Оси и метрические требования

В генераторе фасад здания лежит вдоль локальной `-Y` Blender. Экспорт glTF с Y-up преобразует эту ось в Unity forward (`+Z`). `frontAxis` в manifest остаётся описанием исходной Blender-системы координат; Unity importer не должен переинтерпретировать его как уже Unity-ориентированную ось.

Корень итогового prefab должен иметь scale `(1,1,1)`. Все размеры и позиции ассета задаются в метрах; коэффициент `worldScale` к этому pipeline не применяется.

## Не считать завершённым без проверки

- Unity импортирует GLB как GameObject с ожидаемыми namespaced mesh nodes.
- BoxCollider имеет правильное положение после Blender → glTF → Unity преобразования.
- MeshCollider назначен только поверхностям из sidecar и имеет sharedMesh.
- Prefab root scale равен единице, а descriptor содержит корректные bounds.
- Эталонный квартал должен быть собран и проверен в Unity с реальной игровой камерой. Сам факт успешного экспорта GLB не является художественной приёмкой.


## Модульный контракт

Для ассетов с полем `module` Unity сохраняет в `NeonCityAssetDescriptor` исходный контракт модульной сборки: `family`, `role`, `variant`, footprint/grid/height, `snapPoints`, нормали и списки `accepts`, `compatibleWith`, `materialSet`. Эти данные остаются в prefab как сериализуемые метаданные; координаты точек стыковки хранятся в исходной системе Blender Z-up и в метрах. Преобразование в Unity Y-up выполняется только при использовании координат для размещения, а не при чтении sidecar.


## Export contract and measured baseline

The generator uses Blender's glTF 2.0 exporter and Principled BSDF materials. Keep the output as binary GLB: geometry and material data stay in one asset, while the NeonCity sidecar remains adjacent under the same base filename. The Unity importer relies on stable named mesh nodes; do not merge or rename those nodes without updating the sidecar contract and import tests.

Current production catalog baseline (CI artifact, 2026-12-04): 22 GLBs, 3,152,980 bytes total, 43,892 triangles, 220 meshes, 358 primitives, 82,106 vertices and 187 materials. Every primitive has UVs and normals; the catalog has no duplicate node names, duplicate faces, unused material slots or degenerate triangles. Khronos validation reports 0 errors and 0 warnings, and the exported-normal diagnostic finds 0 winding candidates. The current generator emits no external texture files. This is small enough that no mesh optimizer is justified yet; preserve the baseline and profile again when the catalog grows or a target device shows a measurable bottleneck.

### Geometry, winding and triangulation validation

- glTF triangle winding is defined by the exported triangle index order. Compare each triangle's geometric normal with its vertex NORMAL data in the same coordinate space. Primitive-local positions and normals can be compared directly; if transformed to world space, transform normals with the inverse-transpose normal matrix and account for the sign of the global transform determinant when evaluating facing.
- The generator explicitly triangulates each mesh with BMesh before export (BEAUTY quad/ngon methods); the exporter handles any remaining quads and n-gons. A polygon-level normal is not an oracle for each exported triangle. Smooth/interpolated vertex normals can also make a few borderline triangles ambiguous, so use a conservative angular threshold and report candidates rather than failing the build automatically.
- Do not automatically rewrite polygon winding or enable double-sided materials to hide a mismatch. First inspect the source face orientation, exported triangle indices, node transform determinant, and exported NORMAL accessor. A mismatch in only one of these layers requires a different fix.
- The custom GLB validator reports strongly opposing triangle/averaged-vertex-normal pairs as diagnostic candidates only. These are review signals, not confirmed defects, until the corresponding mesh is inspected in context.
- The isolated Blender audit builds the actual generator parts for Wheels, Drivetrain and Shop_Awning, checks `Mesh.validate()` on disposable copies before and after BMesh triangulation, and fails if Blender would repair the mesh. The production export step also fails on any glTF exporter `Mesh ... is not valid` warning. The full catalog's Python contract test rejects duplicate faces in every generated part.
- Cone/frustum generation supports an apex at either endpoint. Zero-radius ends are points, not caps; emit triangular side faces and omit the degenerate cap. Both endpoint orderings must produce the same outward-facing geometry.

References:
- [Khronos glTF 2.0 — coordinate system, geometry and facing](https://registry.khronos.org/glTF/specs/2.0/glTF-2.0.html)
- [Blender glTF 2.0 exporter manual (current)](https://docs.blender.org/manual/en/latest/addons/scene_gltf2.html)
- [Blender exporter implementation — mesh gathering](https://github.com/blender/blender/tree/blender-v4.5-release/scripts/addons_core/io_scene_gltf2)

### Independent glTF specification validation

CI runs the custom NeonCity asset-contract validator and the official Khronos glTF Validator independently. The Khronos check validates each exported GLB against the glTF 2.0 specification; specification errors fail CI, while warnings/information/hints are printed for review. Keep this check separate from project-specific rules such as stable node names, sidecar pairing, required UVs and collider contracts.

The Node wrapper uses the official `gltf-validator` npm package pinned to an exact version in the workflow. It is a CI-only tool and is not a Unity runtime dependency.

The current solid-color material library has no image textures, so Khronos reports informational `UNUSED_OBJECT` findings for `TEXCOORD_0`. These are not specification errors. UVs are intentionally retained as texture-ready mesh data; remove them only if the material/asset pipeline formally adopts a no-UV contract and the resulting memory/build impact is measured.

Reference:
- [KhronosGroup glTF-Validator — Node.js API](https://github.com/KhronosGroup/glTF-Validator/tree/main/node)
- [KhronosGroup glTF-Validator — validation report schema](https://github.com/KhronosGroup/glTF-Validator/blob/main/docs/validation.schema.json)

### Pinned Blender exporter toolchain

CI uses the official Blender 4.5.17 Linux x64 archive rather than relying on the Ubuntu distribution package. The runner image's package version is not the pinned production toolchain and must not silently change the exported assets.

- Archive: [Blender 4.5.17 Linux x64](https://download.blender.org/release/Blender4.5/blender-4.5.17-linux-x64.tar.xz)
- SHA-256: `b7d09d1aa7c346fed1e56390e815dbf1589d47324734fbad9e2007fe75ca0b8d`
- Verify the checksum before extraction; do not trust a mutable `apt install blender` version for production asset generation.
- Treat Blender exporter upgrades as asset-pipeline changes: regenerate the full catalog, run Khronos validation, inspect the normal/winding diagnostics, and complete Unity GLB import/prefab/collider integration before accepting the version.

### Tooling decisions

- **Blender glTF 2.0 exporter:** keep using the built-in exporter. Materials must remain within the supported Principled BSDF/PBR path; the generator triangulates source meshes with BMesh before export, so validate the exported triangles rather than assuming Blender polygon topology survives unchanged.
- **Unity glTFast 6.19:** keep the existing Editor importer. The custom NeonCity importer runs after glTFast has produced the source GameObject and creates a metric prefab with its sidecar descriptor and collider contract.
- **gltfpack / meshoptimizer:** evaluated but not added to CI or the project. Its default optimization can merge meshes and prune nodes. If it is tested later, start with `-kn -km -ke` to preserve named nodes, materials and extras, then rerun the complete Unity import integration test. Do not enable compression or quantization until glTFast compatibility and visual precision are verified.

### Official references

- [Blender glTF 2.0 exporter manual (current)](https://docs.blender.org/manual/en/latest/addons/scene_gltf2.html)
- [Unity glTFast 6.19 Editor import](https://docs.unity3d.com/Packages/com.unity.cloud.gltfast@6.19/manual/ImportEditor.html)
- [Khronos glTF 2.0 specification](https://registry.khronos.org/glTF/specs/2.0/glTF-2.0.html)
- [meshoptimizer gltfpack options](https://github.com/zeux/meshoptimizer/blob/master/gltf/README.md)


## Unity 6.0 (6000.6.11f1) mesh data and collider policy

Do not treat `GLTFAST_KEEP_MESH_DATA` as a general rendering optimization. It preserves CPU-side mesh data and can increase memory use. Keep it enabled only while the project needs the imported GLB meshes for its collider workflow or other CPU-side mesh operations; verify the exact build-target behavior before removing it.

Unity 6.0 documentation distinguishes the general Mesh Read/Write setting from the conditions that require it. Non-default MeshCollider cooking options, convex colliders with negative transform scale, and skewed/sheared collider transforms require readable mesh data. Unity also documents that mesh collider data must be available in Player builds, so the current project define must not be removed based only on Editor success. Re-evaluate this after the collider pipeline is changed to dedicated collision meshes or primitive colliders.

For this mostly static city catalogue:

- Prefer BoxCollider/CapsuleCollider for simple building and prop collision volumes.
- Keep non-convex MeshCollider for static, irregular road/sidewalk surfaces where a primitive would materially distort collision.
- Do not use non-convex MeshCollider on moving rigidbodies. Do not mark an entire building render mesh as a collider merely because it is available.
- Keep collision geometry simpler than render geometry. If a dedicated collision mesh is introduced, omit render-only normals/UVs from that collision mesh where the importer pipeline permits it.
- Retain Unity's default mesh-cooking validation unless profiling demonstrates a need to change it. Disabling mesh cleaning or vertex welding transfers those correctness obligations to the asset validator.

References:
- [Unity 6.0 — Prepare a Mesh for Mesh colliders](https://docs.unity.com/en-us/engine/6000.6/manual/physics-section/physics-overview/collision-section/collider-shapes/mesh-colliders/prepare-mesh-for-mesh-collider)
- [Unity 6.0 — MeshCollider component reference](https://docs.unity.com/en-us/engine/6000.6/manual/physics-section/physics-overview/collision-section/collider-shapes/mesh-colliders/class-mesh-collider)
- [Unity 6.0 — Mesh.isReadable](https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/mesh/isreadable)
- [Blender current glTF 2.0 exporter manual](https://docs.blender.org/manual/en/latest/addons/scene_gltf2.html)
