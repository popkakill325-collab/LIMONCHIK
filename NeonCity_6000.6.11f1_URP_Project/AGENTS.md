# NeonCity project instructions

Architecture decision: deterministic, seed-based runtime generation.

- Read `Docs/SENIOR_ENGINEERING_REVIEW.md` and `Docs/MOBILE_GENERATION_REPAIR_PLAN.md` before major changes.
- Work on the branch explicitly requested by the owner. For the current task, that is `main` only.
- Generate each chunk at runtime from `WorldConfig.seed` and integer chunk coordinates.
- Keep `ChunkGenerator`, `ChunkBuilder` and `MeshBuilder` in the runtime assembly.
- Stream generated chunks around the player; unload distant chunks and release their runtime meshes.
- No Editor Bake, Addressables, baked manifests, generated chunk prefabs, bake cache or finite world bounds.
- Preserve the imported source models and use them in generated geometry. No permanent box placeholders.
- Maintain seam consistency, stable IDs and reproducible generation. Save the seed and player/world modifications as gameplay state.
- Do not claim compile, test, build or device-profile success unless the exact validation ran and passed.
