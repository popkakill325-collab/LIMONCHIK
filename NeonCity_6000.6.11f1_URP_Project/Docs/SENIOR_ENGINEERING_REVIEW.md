# NeonCity — senior engineering review

**Architecture decision:** the owner has explicitly replaced the Editor Bake + Addressables design with deterministic, seed-based runtime generation.

## 1. Target architecture

- `WorldConfig.seed` defines the world.
- A chunk is identified by its integer `(chunkX, chunkZ)` coordinate.
- The same seed and coordinate must reproduce the same roads, districts, lots, buildings, trees, props and shop IDs.
- The world is unbounded in gameplay. No finite min/max chunk region is part of the runtime contract.
- `ChunkStreamer` requests chunks around the target, builds them progressively, and destroys them beyond the unload radius.
- `ChunkGenerator`, `ChunkBuilder` and `MeshBuilder` are runtime code, not Editor-only tools.
- Imported models in `Assets/NeonCity/Art/Models` remain the authored geometry source. The original source packs stay in `ASSET_LIBRARY`.

## 2. Systems

### Generation

`ChunkGenerator` produces pure chunk data. Random streams are isolated by world seed, block and lot so adding content in one lot does not reshuffle remote areas. Road coordinates and terrain heights are global functions; neighboring chunks must sample identical seam positions.

### Geometry

`ChunkBuilder` turns chunk data into runtime meshes, colliders and imported model instances. It batches eligible static prefab meshes by material and spatial sector. Runtime code must use `Destroy`, never `DestroyImmediate`.

### Streaming

`ChunkStreamer` loads the initial area around the actual player target, generates one chunk at a time, prioritizes nearby/forward chunks and incrementally unloads distant chunks. The active chunk count is bounded by the streaming radii; the world itself is not bounded.

### Gameplay integration

Road, district and shop queries operate only on currently loaded chunks. Traffic and shop interaction must tolerate chunks loading and unloading around the player. Persistent gameplay changes must be stored separately from transient generated GameObjects.

## 3. Critical engineering risks

1. **Frame spikes:** an iterator yield is only a scheduling boundary. Individual mesh, collider, prefab-batching or lot-generation operations can still exceed the frame budget.
2. **Runtime memory:** every generated mesh and instantiated prefab must have an explicit owner and be released when its chunk unloads.
3. **Seed isolation:** the current noise implementation uses static `NoiseUtil.Seed`. Generation is serialized through one streamer. Do not parallelize chunk generation without removing that shared mutable state.
4. **Seam correctness:** terrain heights, normals, road widths, lane positions and generated object ownership must match across negative/positive coordinates and chunk boundaries.
5. **Asset readiness:** `DefaultWorldConfig` must hold imported source-art references in a real Player build. Editor auto-setup is not proof that the serialized Player configuration is complete.
6. **Persistence:** seed reproduces the base world, not player edits. Chunk-local changes need stable identifiers and a separate save/delta format.

## 4. Required validation

- EditMode deterministic test: same seed + coordinate yields the same content signature; different seed or coordinate changes it.
- Negative-coordinate and boundary tests for chunk selection and road ownership.
- PlayMode: generate origin chunk, move several chunks, observe new generation, unload old chunks, and verify no duplicate chunk instances.
- PlayMode: road, district, shop and traffic queries remain valid after chunk handoff.
- Repeated travel test with several seeds; inspect seams and stable shop IDs.
- Player build with no Addressables package, no baked manifest and no generated chunk assets.
- Android ARM64 Development build, then CPU/GPU/memory profiling on an actual low-end device.

## 5. Performance acceptance

Do not claim a mobile target from Editor or desktop FPS. Capture:
- chunk generation time by stage;
- worst frame during data generation and mesh/collider creation;
- active chunk count, runtime mesh count and triangle count;
- managed allocations and GC spikes;
- resident memory before/after long travel;
- unload latency and mesh destruction behaviour.

Any optimization must preserve deterministic output and be backed by before/after measurements.

## 6. Current status (2026-12-11)

- Runtime generator and builder already existed as source code, but were placed in the Editor-only folder.
- The previous runtime streamer depended on a baked manifest and Addressables.
- This change moves the existing generator/builder/mesh builder to the Player assembly and replaces Addressables streaming with runtime chunk construction.
- CI is being changed to compile and run deterministic EditMode and runtime-generation PlayMode tests.
- Unity execution and Android device profiling remain unverified until the new CI run and device tests complete.

## 7. Completion report format

For each task report:
1. Scope and plan item.
2. Files changed and why.
3. Runtime behaviour implemented.
4. Evidence and exact commit.
5. EditMode / PlayMode / Player / Android validation, each with its actual result.
6. Before/after measurements, or explicitly `NOT MEASURED`.
7. Risks and remaining work.
8. Status using `DONE`, `PARTIAL`, `BLOCKED`, `NOT STARTED` or `NOT APPLICABLE`.

Code written is not evidence that compilation, tests, Player builds or device profiling passed.
