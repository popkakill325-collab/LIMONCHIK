# Source asset integration

## Runtime model library

The curated source models live under:

- `Assets/NeonCity/Art/Models/JapaneseTown`
- `Assets/NeonCity/Art/Models/SuburbStreet`
- `Assets/NeonCity/Art/Models/CityStreetProps`
- `Assets/NeonCity/Art/Models/Vehicles`
- `Assets/NeonCity/Art/Models/Construction`
- `Assets/NeonCity/Art/Models/palette`

The original packs remain preserved under `ASSET_LIBRARY/SourcePacks`. Runtime references point at the imported Unity assets in `Assets/NeonCity/Art/Models`; the original source packs are not copied or rewritten by generation.

## Assignment

`NeonCitySourceAssetSetup` is editor-only import/setup tooling. It assigns the curated building, house, tree, vehicle and prop prefabs to `DefaultWorldConfig` after Unity has imported the models. It is not part of the world-generation runtime.

The runtime generator uses the same `WorldConfig` references for every generated chunk. A chunk is not an asset or prefab: `ChunkGenerator` creates deterministic data from (seed, chunkX, chunkZ), and `ChunkBuilder` creates meshes and visual instances in the running Player.

## Model placement and LOD

- Buildings are positioned from imported renderer bounds and the generated lot footprint.
- Trees, street furniture and vehicles are selected from the imported model arrays.
- Reusable static meshes are combined into spatial batches where the prefab hierarchy permits it.
- Distant buildings currently use their imported source model. Authored LOD variants are not yet mapped into runtime LODGroups.

No substitute box buildings or box trees should be introduced as a permanent fallback. Missing source models should be reported explicitly rather than silently replaced with primitive geometry.

## Validation still required

Unity must import the FBX/GLB assets without missing importer dependencies. Verify material/palette appearance, front orientation, pivot/bounds and scale in the running scene. Then profile chunk creation and destruction on a low-end Android device. No performance gain is claimed until measured.
