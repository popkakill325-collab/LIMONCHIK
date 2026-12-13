# Neon City

Unity **6000.7.0f1**, URP **17.7.0**.

The city is an infinite, deterministic runtime world. It is not baked in the Editor and does not use Addressables.

## Run

1. Open `NeonCity_6000.7.0f1_URP_Project` in Unity 6000.7.0f1.
2. Allow Unity to import the FBX/GLB source models.
3. Open `Assets/Scenes/NeonCity.unity` and press Play.

The scene starts the gameplay bootstrap. The streamer generates the chunk around the actual player spawn, then fills the nearby streaming radius. There is no Bake command or generated city asset to prepare.

## World seed

Open `Assets/NeonCity/Config/DefaultWorldConfig.asset`.

- `seed` is the world identity. The same seed and chunk coordinates reproduce the same roads, districts, lots, buildings, trees, street props and shop IDs.
- `loadRadius` controls the nearby generation radius.
- `unloadRadius` controls when distant chunks are destroyed. It must remain larger than `loadRadius`.

Chunk size is **96 × 96 metres** and the road rhythm is **48 metres**. The world has no configured min/max chunk bounds.

## Runtime pipeline

`ChunkStreamer` requests chunks around its target. For every coordinate it runs:

1. `ChunkGenerator` — deterministic road/block/district/lot/gameplay data from seed and coordinate.
2. `ChunkBuilder` — runtime terrain, roads, surfaces, imported building/prop instances, colliders and mesh batches.
3. `ChunkView` — metadata used by road, district, shop and traffic queries.

Generation is coroutine-driven and one chunk is built at a time. When the player moves away, the chunk root and its generated meshes are destroyed. The world can recreate the same content later from the same seed.

## Assets

Imported models are kept under `Assets/NeonCity/Art/Models`; original source packs remain in `ASSET_LIBRARY/SourcePacks`. `NeonCitySourceAssetSetup` is Editor-only import/assignment tooling. It assigns imported references to `DefaultWorldConfig`; it does not generate or bake the city.

The runtime must use the authored source models. Do not replace missing buildings, trees or props with permanent primitive placeholders.

## Unity 6.7 package policy

Unity 6.7 creates `ProjectSettings/PackageManager.policy` on the first Editor open. Review the generated default trusted-package policy and commit it after the first open so all collaborators use the same threshold. Do not loosen package trust just to bypass an unsigned or untrusted package; resolve its source first.

## Validation

GitHub Actions compiles the project and runs EditMode determinism tests plus PlayMode tests that generate and unload chunks in a running Player scene.

A successful CI run is not a substitute for profiling a real low-end Android device. Record worst-frame chunk generation time, active chunks, runtime mesh count, allocations/GC and memory over long travel before claiming mobile performance.
