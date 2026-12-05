# GBC — Engineering Instructions for Coding Agents

These instructions apply to the entire repository and to every coding agent working on it. Read this file before changing project code, assets, packages, build pipelines, or rendering settings.

## 1. Mission and engineering principle

GBC is the project's technical direction for preparing and running a large 3D world efficiently in Unity. The goal is a real, shippable game/world pipeline, not a technology demo and not a custom engine built for its own sake.

**Primary rule: use Unity's built-in capabilities and mature, maintained tools before writing custom technology.** Write project-specific code only for orchestration, automation, validation, world/sector rules, integration, or a measured gap that existing tools do not solve adequately.

Do not reimplement Unity's renderer, physics engine, lightmapper, asset importer, or profiler merely to claim ownership of those systems.

### Required decision order

1. Check whether the installed Unity version already provides the capability.
2. Check official Unity packages compatible with this project's exact Editor, URP, and target platforms.
3. Check established external tools with a compatible license, active maintenance, reproducible output, and a viable CI/command-line workflow.
4. Only then consider a custom implementation.
5. Before introducing a dependency, explain why existing options are insufficient and verify the dependency in the actual project.

Do not add a package just because it exists. Avoid overlapping tools that solve the same problem, abandoned dependencies, unpinned versions, and Asset Store plugins whose compatibility has not been tested.

## 2. Verify repository state before acting

The repository may contain branches or project snapshots at different stages of development. **Never assume that a feature present on another branch is present on the checked-out branch.**

Before changing code:
- Inspect the active branch, current project structure, Unity version, `Packages/manifest.json`, URP assets, and relevant scripts.
- Treat plans and this document as target requirements, not proof that a feature is already implemented.
- Inspect existing code and package APIs before creating new classes, systems, assets, or dependencies.
- Preserve existing user work and avoid unrelated refactors.
- Follow the branch and pull-request workflow requested for the task. Do not merge or push to `main` unless explicitly instructed.

Target environment for the current GBC direction is **Unity 6000.6.11f1 with URP 17.6.0**, but verify actual project files before relying on these versions. Re-check package and API compatibility whenever the Editor or URP version changes.

## 3. Core world architecture: Static World, Dynamic Interaction

The intended architecture is:

### Prepared before runtime
- Deterministic world generation and geometry construction.
- Meshes, materials, texture resources, and render metadata.
- LOD variants and simplified collision geometry.
- Static lighting data where the scene and chunk-loading design support it.
- Chunk/sector boundaries and Addressables content.

### During runtime
- Load and release prepared chunks through the existing streaming architecture.
- Update only dynamic entities and required interactions.
- Move vehicles and other entities without rebuilding static world geometry.
- Avoid runtime regeneration of static city meshes or repeated asset preparation.
- Keep visual geometry separate from physical collision geometry.

Do not move expensive static-world preparation into runtime without a demonstrated gameplay requirement and profiling evidence.

## 4. Rendering requirements

Use the following Unity capabilities first. Build GBC-specific integration around them; do not write a replacement renderer.

### GPU Instancing and repeated assets
- Prefer shared Mesh and Material assets for identical objects. Reuse references; do not create needless duplicate assets or per-instance material copies.
- Use Unity GPU Instancing where the shader/material and render path support it.
- Evaluate `Graphics.RenderMeshInstanced` for controlled instance submission.
- Evaluate Entities Graphics or BatchRendererGroup only when profiling and scale justify their complexity.
- Understand the interaction between SRP Batcher and GPU Instancing. Do not assume enabling both makes every object faster; benchmark the actual shader and render path.
- Verify the result in Frame Debugger and Profiler. Material instancing flags alone do not prove that draw calls were batched.

### Palette Atlas and material consolidation
- Unity does not provide a universal one-click feature named “Palette Atlas”. Use supported building blocks such as Texture Atlas, Texture2DArray, and appropriate URP shaders.
- Preserve material semantics: base color, normal maps, metallic/roughness or mask maps, alpha modes, texture tiling, and UV transforms.
- Atlas generation must remap UVs correctly and must not silently break tiling or texture sampling.
- Keep the number of materials low where practical, but do not merge incompatible opaque, cutout, and transparent materials merely to reduce a counter.
- External atlas/mesh-combining tools are candidates for evaluation, not mandatory dependencies. Test their output on representative project assets before adoption.

### Mesh combining and chunk granularity
- Use Unity Mesh APIs such as `Mesh.CombineMeshes` or a verified external combiner where appropriate.
- Combine static geometry by material and by sensible chunk/sector boundaries.
- Do not combine an entire city into one giant mesh: that can destroy useful culling granularity, increase memory pressure, and make streaming harder.
- Keep dynamic objects separate from static combined geometry.
- Preserve bounds, lightmap UVs, normals, tangents, and material/submesh assignments.

### Face culling and mesh correctness
- Treat backface culling as the default for ordinary opaque surfaces.
- Use double-sided rendering only for geometry that genuinely needs it, such as thin foliage cards or intentionally visible interior surfaces.
- Validate normals, tangents, triangle winding, and face orientation during import/build.
- Do not “fix” incorrect normals by enabling double-sided rendering across an entire asset.

## 5. Culling and visibility

Use Unity's built-in camera frustum culling by default; do not write a duplicate per-renderer frustum system without evidence that the built-in path is insufficient.

Use the right level of control:
- **Distance/visibility groups:** evaluate `CullingGroup` and `LODGroup`.
- **Screen-size detail:** use `LODGroup` transitions based on projected screen size, not arbitrary world-distance thresholds alone.
- **Chunk visibility:** use the existing chunk/streaming architecture and introduce sector-level activation only where needed.
- **Large custom instance batches:** evaluate Entities Graphics or BatchRendererGroup before creating a custom renderer.
- **Occlusion:** Unity Occlusion Culling relies on baked visibility data. Dynamically loaded Addressables chunks need an explicit data ownership, loading, and validation strategy; enabling the scene checkbox alone is not a complete solution.

Keep sectors small enough to preserve useful culling, but not so small that renderer, object, and management overhead becomes excessive. Profile the trade-off.

## 6. Static lighting

Prefer Unity's built-in Progressive Lightmapper, lightmaps, baked Ambient Occlusion, Light Probes, and Reflection Probes.

- Bake static world lighting instead of recalculating global illumination every frame.
- Keep dynamic entities out of static lightmap assumptions; use suitable probes and dynamic lighting where needed.
- For Addressables-loaded chunks, explicitly design and test lightmap UV generation, lightmap index/scale-offset assignment, probe data, and lifetime. A successful scene bake does not by itself prove streamed chunks will display correctly.
- Do not add a custom global illumination system.
- Validate visual seams, shadowing, probe transitions, memory use, and Android performance before enabling the system for the full world.

## 7. FBX Asset Pipeline

The production mesh format for the Japanese asset library is **FBX**. Use Blender's pinned FBX exporter and Unity's built-in ModelImporter. Do not add glTFast or another importer for this pipeline unless a separately approved format requirement appears. The `.neoncity.json` sidecar is authoritative for units, bounds, pivots, collider contracts, material-slot mapping, and PBR values that FBX cannot preserve reliably.

Keep procedural source geometry and source definitions immutable during export. Generate FBX + matching sidecar pairs into a deterministic output directory; never commit transient CI staging files or overwrite source files.

### Candidate tools
- **Blender FBX exporter:** primary deterministic export implementation; pin the Blender version in CI and validate exact exporter settings.
- **Unity ModelImporter / Editor scripts:** use for native FBX import, prefab creation, shared URP material conversion, collider generation, and bake integration.
- **meshoptimizer:** evaluate only where a post-import mesh optimization step has a measurable benefit and preserves required material slots, normals, UVs, and collider geometry.

Do not add glTF-specific tools such as gltfpack or glTF Transform to the production pipeline. Verify tool versions, CLI options, licenses, and output compatibility before use. Do not silently overwrite source geometry.

### Required validation stages
The pipeline should be designed to check:
- Invalid, degenerate, or non-finite geometry.
- Mesh and triangle counts, duplicate vertices, and unused data where safe to remove.
- UV presence, bounds, and expected channel usage.
- Normals, tangents, and triangle winding.
- Material count, unused materials, texture references, alpha modes, and texture dimensions/formats.
- Duplicate or nearly coplanar surfaces that may cause Z-fighting.
- Mesh bounds, pivots, scale, and prefab hierarchy.
- Generated collider suitability and LOD availability where required.

Do not automatically delete surfaces solely because they overlap or are near-coplanar. Distinguish exact accidental duplicates from intentional layered geometry, decals, transparent sorting issues, and depth-buffer precision artifacts. Report uncertain cases for inspection.

## 8. Mesh Decimation and LOD

Prefer established simplification tools and Unity's `LODGroup`; do not implement a mesh simplifier from scratch unless a verified tool cannot meet a required quality or licensing constraint.

- Preserve the original as the high-detail source/LOD0.
- Generate LOD1–LOD3 only when appropriate for the asset; not every object needs four levels.
- Choose reduction targets per asset class and projected screen contribution, not one universal triangle cap.
- Preserve silhouette, important openings, hard edges, normals, material boundaries, and visual identity.
- Check UVs and shading after simplification. Do not assume a lower triangle count guarantees a faster scene.
- Configure `LODGroup` transitions and cross-fades according to actual camera behavior and target-device tests.
- Compare generated LODs side-by-side at intended viewing distances. Reject reductions that visibly damage the silhouette or create distracting popping.

## 9. Collision geometry and physics

Use Unity's built-in 3D physics. Do not build a custom physics engine.

- Keep collision geometry separate from render geometry.
- Prefer Box, Sphere, Capsule, and Compound Colliders for ordinary gameplay objects.
- Use MeshCollider only when the shape materially requires it; prefer simplified static collision meshes for static environment.
- Keep static environment objects static and avoid unnecessary Rigidbody components.
- Use Trigger colliders for detection volumes that do not need physical blocking.
- Avoid attaching complex collision meshes to every visual prop by default.
- Remember Unity's constraints for dynamic Rigidbody objects and non-convex MeshColliders; choose collision shapes accordingly.
- Validate collision coverage, physical seams between chunks, and load/unload behavior.

## 10. Profiling, performance budgets, and proof

Performance claims must be measured, not inferred from code changes or object counts.

Use Unity Profiler, ProfilerRecorder, Frame Debugger, Memory Profiler, and Unity Performance Testing tools where appropriate. Prefer official Unity tools before adding another profiling dependency.

### Required measurements
Capture at least:
- CPU frame time and GPU frame time.
- Main thread/render thread time and relevant job-system time.
- Draw calls, batches, SetPass calls, triangles, and vertices.
- Managed allocations and garbage collection.
- Total and peak RAM; GPU memory/VRAM where the platform exposes reliable measurements.
- Addressables load latency, unload latency, bundle/memory residency, and chunk transition hitches.
- Physics time and active collider counts.

### Required target classes
- A representative desktop reference platform (the project owner has specified RTX 5060 Ti as a control GPU).
- Budget Android hardware as the principal optimization target.

### Required scale tests
Create repeatable stress scenarios with 50,000, 100,000, and 250,000 repeated objects. Record object type, mesh/material count, visibility distribution, camera path, resolution, quality settings, and device. Keep synthetic stress tests clearly distinguished from normal gameplay scenes.

Compare before/after runs on the same hardware, build type, scene, camera path, and settings. Report averages and meaningful worst-case/frame-time percentiles where possible. Do not claim a percentage improvement without a recorded baseline and comparable measurements.

## 11. CI and reproducibility

Use GitHub Actions for deterministic asset checks, FBX processing, code validation, and automated Unity tests when licensing and runner constraints permit.

- Pin Unity, package, and external CLI tool versions.
- Make asset processing deterministic and safe to rerun.
- Cache generated data only when its cache key includes every relevant input; never use stale baked data after source/config changes.
- Preserve build logs and validation reports as CI artifacts.
- Separate fast feedback from full bake/build/device validation.
- A successful C# compile is not proof that Addressables, lighting, rendering, Android behavior, or performance are correct.
- Clearly report skipped tests, cache misses, unavailable target devices, and unverified behavior.

## 12. Implementation workflow for agents

For every GBC rendering/asset/performance task:

1. Inspect the active branch, actual code, scene, assets, and installed packages.
2. Identify the built-in Unity feature or mature tool that should perform the low-level work.
3. Check exact Unity/URP/platform compatibility, license, maintenance status, and CI support.
4. Define the smallest project-specific integration needed.
5. Preserve source assets and existing workflows; avoid unnecessary new classes and dependencies.
6. Implement a representative vertical slice before processing the entire world.
7. Validate correctness in Editor and in a Player build where relevant.
8. Profile on target hardware before claiming a performance benefit.
9. Record what is implemented, what is partial, what is untested, and any new dependency or limitation.

### Non-negotiable quality rules
- Do not sacrifice visible quality for arbitrary polygon, draw-call, or material-count targets.
- Do not convert every object to an instance batch without checking shader compatibility, material variation, shadows, and interaction needs.
- Do not over-combine meshes and destroy culling granularity.
- Do not enable double-sided rendering as a substitute for fixing mesh data.
- Do not claim baked lighting, LOD, instancing, occlusion, or Android performance is complete until it is verified in the actual project.
- Do not present planned or documented features as implemented features.
- Do not claim “100x” or any other measured gain without reproducible profiling evidence.

**GBC ownership boundary:** Unity and trusted tools provide the rendering, physics, lightmapping, import, simplification, and profiling primitives. GBC owns deterministic preparation, orchestration, integration, validation, chunk/sector policy, content quality rules, and reproducible performance tests.
