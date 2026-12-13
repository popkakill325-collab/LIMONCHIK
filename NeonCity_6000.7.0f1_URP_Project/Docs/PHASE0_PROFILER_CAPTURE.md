# Runtime generation profiler capture

**Purpose:** measure the actual runtime chunk-generation path before tuning mesh density, batching, collider policy, traffic or Android quality settings.

## Required captures

Use a Development Player and the Unity Profiler on a real device. Record these stages independently:
- chunk data generation (`ChunkGenerator.Run`);
- ground/surface grid mesh construction (`MeshBuilder.GridGround`);
- lot, road and building geometry (`ChunkBuilder.Build`);
- prefab instantiation and mesh batching;
- collider creation;
- chunk unload and destruction.

Record:
- total chunk generation time and worst single-frame time;
- loaded chunk count and number of in-flight chunks;
- runtime meshes, vertices, triangles and GameObjects per chunk;
- managed allocations and GC spikes;
- memory before travel, after a long route and after unloading;
- the same values for at least three seeds and positive/negative coordinates.

## Test route

1. Start from the origin with a fixed seed.
2. Wait for the initial chunk and streaming ring to finish.
3. Travel at normal gameplay speed across at least ten chunk boundaries.
4. Reverse direction and revisit previously unloaded areas.
5. Repeat with at least three seeds, including negative chunk coordinates.
6. Confirm the same seed reproduces the same district/road/building signature.

## Interpretation

Editor FPS is not an Android performance result. Development Player timings are useful for diagnosis but are not release-build claims. Do not claim an optimization unless the same device, build configuration, seed set and route were captured before and after the change.
