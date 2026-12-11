# LIMONCHIK engineering instructions

Before changing the Unity project, inspect:
1. `NeonCity_6000.6.11f1_URP_Project/AGENTS.md`
2. `NeonCity_6000.6.11f1_URP_Project/Docs/SENIOR_ENGINEERING_REVIEW.md`
3. `NeonCity_6000.6.11f1_URP_Project/Docs/MOBILE_GENERATION_REPAIR_PLAN.md`

## Repository workflow
- Respect the owner's explicit branch instruction. The current instruction is to work directly on `main`; do not create feature branches or PRs for this task.
- Inspect existing code and preserve working functionality. Do not duplicate systems or replace the production generator with a toy implementation.
- Do not claim Unity compilation, tests, Player builds, device validation or performance gains unless those exact checks ran and passed.
- Keep changes focused and reviewable. Never use generated documentation as a substitute for working code.
- Preserve `ASSET_LIBRARY/` and imported source models unless the owner explicitly requests removal.

## World architecture
- World generation is runtime-only and deterministic from `WorldConfig.seed`.
- `ChunkGenerator`, `ChunkBuilder` and `MeshBuilder` belong to the Player/runtime assembly.
- `ChunkStreamer` creates nearby chunks on demand and destroys them after they leave the unload radius.
- Do not reintroduce Editor Bake, BakedCityManifest, Addressables chunk loading, pre-generated city caches or a finite world boundary.
- Keep chunk seams deterministic: global road coordinates and terrain sampling must agree across neighboring chunk edges.
- Keep the runtime coroutine-driven and memory-bounded; profile actual low-end Android devices before claiming performance targets.

## Completion report
Report the exact commit, changed systems, evidence, validation actually performed, remaining risks and blockers. Use DONE / PARTIAL / BLOCKED / NOT STARTED / NOT APPLICABLE accurately.
