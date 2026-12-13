# Runtime world generation — implementation plan

**Owner decision (2026-12-11):** no Editor Bake, no Addressables, no BakedCityManifest, no pre-generated chunk cache. Generate from seed while the Player runs.

## Stage 1 — runtime architecture

- Move the existing `ChunkGenerator`, `ChunkBuilder` and `MeshBuilder` into `NeonCity.Runtime`.
- Convert `ChunkStreamer` from Addressables prefab loading to coroutine-driven runtime generation.
- Generate a chunk from `(seed, chunkX, chunkZ)`, attach generated meshes and gameplay metadata to one chunk root.
- Keep the existing 96 m chunk size and 48 m road rhythm.
- Remove finite world bounds. The streamer's loaded set is bounded by load/unload radii, not by a map rectangle.
- Destroy generated meshes and objects when a chunk unloads.
- Spawn gameplay at a deterministic origin-road location and request that chunk through the same streaming path.

## Stage 2 — seed and correctness

- Add a generation signature test for identical seed/coordinate pairs.
- Verify that a different seed and a different coordinate produce different signatures.
- Check negative coordinates and both sides of road/chunk boundaries.
- Keep road ownership and road-line coordinates global so adjacent chunks have no duplicate or missing segments.
- Preserve stable shop IDs derived from seed, coordinate and entrance position.

## Stage 3 — runtime integration

- Keep traffic and shop queries based on the loaded chunk metadata.
- Verify that the player/streaming target handoff does not cause a false-direction prefetch.
- Verify that traffic only spawns on currently loaded road metadata.
- Persist the world seed and player-owned modifications separately. Generated chunk GameObjects are transient.

## Stage 4 — mobile performance

- Measure generation data, mesh construction, collider creation, prefab instantiation/batching and unload separately.
- Bound generation work per frame. A coroutine alone is not sufficient if a single operation still creates a large frame spike.
- Track loaded chunks, meshes, vertices, triangles, GameObjects, managed allocations and resident memory.
- Test long-distance travel and repeated unload/reload cycles on a low-end Android device.
- Do not claim mobile performance improvements without device measurements.

## Acceptance gates

1. Runtime assembly compiles with no Addressables dependency.
2. EditMode determinism tests pass for same/different seeds and coordinates.
3. PlayMode generates chunks from a clean scene without any prebuilt chunk assets.
4. Moving across multiple chunk boundaries generates new content and releases distant content.
5. Road, district, shop and traffic queries continue working during travel.
6. Player build works without Addressables, Bake, a manifest or a bake cache.
7. Android ARM64 build and real-device profiling are completed before mobile performance is marked DONE.

## Current implementation status

- Existing procedural data generator and geometry builder are being moved from the Editor folder to the runtime assembly.
- The streamer is being replaced with seed-driven generation and unload.
- CI is being changed from Bake/Addressables validation to compilation plus runtime-generated chunk tests.
- Unity execution and device profiling are **NOT YET VERIFIED**.
