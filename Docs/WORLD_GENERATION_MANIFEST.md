# World Generation & Streaming Manifest

**Status:** Engineering direction  
**Scope:** World planning, procedural city generation, editor-time baking, runtime streaming, asset placement, and performance  
**Applies to:** The NeonCity world-generation pipeline and all future extensions of it

---

## 1. Purpose

This document defines the target architecture and quality requirements for generating and delivering the game world.

The objective is not to maximize procedural complexity or produce the largest possible map. The objective is to create a convincing, coherent, performant, and reproducible city that can be expanded without turning content production or runtime maintenance into an increasingly expensive process.

The world-generation pipeline must support both authored quality and procedural scale. It must produce results that are visually intentional, structurally consistent, deterministic where required, and suitable for real gameplay.

This is an architectural direction, not a requirement to replace every existing system at once. Existing code should be extended or refactored only where doing so materially advances these goals.

## 2. Core Principles

1. **Composition before density.** Streets, blocks, landmarks, sightlines, and district transitions must form a readable city before additional props are added.
2. **Authored rules, procedural variation.** Procedural systems should distribute and vary designed content, not substitute randomness for design.
3. **Bake expensive work.** Geometry construction, placement resolution, and other expensive deterministic generation should happen in the editor/build pipeline whenever practical, not during ordinary gameplay.
4. **Stream prepared content.** Runtime world delivery should load and unload prepared chunk content asynchronously and predictably.
5. **Determinism is a production feature.** A seed and generator version must reproduce the same planned result unless an intentional version change is made.
6. **Visual quality is a system requirement.** Performance optimizations must preserve silhouettes, composition, material quality, lighting intent, and useful environmental detail.
7. **Measure before tuning.** Chunk size, load radii, object budgets, and LOD distances are parameters to profile, not values to optimize by intuition.
8. **Keep the architecture proportional.** Do not introduce a framework, manager, abstraction, or data layer without a concrete use case and measurable benefit.

## 3. Target Pipeline

The intended pipeline has five logical stages. These stages may be implemented by a small number of existing tools and systems; they do not imply a requirement for five separate runtime classes.

### 3.1 World Planning

The planner defines the city at a structural level:

- road network, intersections, road hierarchy, and connectivity;
- blocks and buildable parcels;
- district boundaries and transition zones;
- major landmarks and authored points of interest;
- public spaces, parks, waterfronts, and other large-scale features;
- deterministic placement constraints and reserved areas.

The planner must reason about the city as a connected layout. Independent random placement of buildings across a grid is not an acceptable substitute for a road-and-block plan.

Road data should remain available as structured world data. It must not exist only as rendered road meshes if gameplay systems need to reason about connectivity, lanes, intersections, navigation, or traffic routes.

### 3.2 District Rules

Districts define local architectural and environmental identity. Initial district categories may include:

- downtown / high-rise core;
- mixed-use and commercial streets;
- residential neighborhoods;
- industrial and logistics areas;
- parks and civic spaces;
- low-density outskirts.

Each district should define a constrained set of rules, such as:

- permitted building families and height ranges;
- parcel coverage and setback ranges;
- frontage and entrance orientation;
- street furniture and vegetation profiles;
- facade/material variation;
- density and spacing ranges;
- landmark frequency and visual hierarchy.

District rules should create recognizable character without making every generated block identical. Random variation must remain inside authored constraints.

District boundaries should be designed as transitions where appropriate. Abrupt changes between unrelated building styles should be used only when justified by the city's layout.

### 3.3 Asset Placement

The placement stage resolves planned parcels and rules into concrete assets and transforms.

It should support:

- modular building kits and complete building prefabs;
- deterministic facade, roof, and prop variation;
- correct alignment to roads, sidewalks, parcel edges, and terrain;
- reserved gameplay space for entrances, parking, interaction points, and navigation;
- exclusion zones and collision-aware placement;
- stable identifiers for generated objects that need to be referenced later.

Asset selection must be data-driven where this reduces duplication and makes content authoring easier. Asset metadata should describe practical placement constraints and intended use, rather than relying on fragile naming conventions.

The visual result must use production-quality source assets. Procedural geometry is appropriate for infrastructure, fillers, and systems where it provides sufficient quality, but it must not become a permanent substitute for authored hero assets or important landmarks.

### 3.4 Editor-Time Bake

The editor bake converts a planned world into runtime-ready content.

A bake should, as applicable:

- generate chunk geometry and prefabs;
- group compatible geometry by material and rendering characteristics;
- produce collision representations appropriate to gameplay;
- create or update chunk manifests and asset references;
- preserve stable IDs and generation metadata;
- validate missing assets, invalid placements, broken references, and incomplete chunks;
- report build statistics and actionable errors.

The bake must be repeatable. Rebuilding an unchanged input with the same generator version and seed should not create arbitrary differences.

A bake should not silently publish a partially generated world. Prefer a staged output process: build into a temporary location, validate the result, then publish the completed output. Failed bakes must leave the last known-good baked world usable.

Generated artifacts must have a clear ownership boundary. Source assets and authored inputs must not be overwritten by generated output.

### 3.5 Runtime Streaming

Runtime systems should consume baked content rather than reconstructing city geometry during normal play.

The streaming layer is responsible for:

- selecting chunks required around the active player or world target;
- loading chunks asynchronously;
- avoiding duplicate requests for the same chunk;
- cancelling or deprioritizing obsolete requests when the target moves;
- activating content only when required dependencies are ready;
- unloading distant chunks with hysteresis to prevent load/unload oscillation;
- releasing references and pooled objects safely;
- reporting loading failures without leaving the world in an invalid state.

Loading and unloading should be separate decisions. The load region should generally be smaller than the unload region so that a chunk near a boundary does not repeatedly activate and deactivate.

Where useful, prioritize upcoming chunks using movement direction, velocity, and measured load latency. Predictive loading must remain bounded; it must not cause unbounded memory growth or load large areas that the player is unlikely to reach.

The runtime must have explicit behavior for missing manifests, invalid chunk references, and failed asynchronous loads. A missing required world dependency must produce a clear diagnostic rather than silently disabling the world with no explanation.

## 4. Chunking and World Coordinates

Chunking is a delivery and culling strategy, not a reason to distort world scale.

- World dimensions and all spatial values must use Unity world units consistently; one world unit represents one meter.
- The current 96 m chunk dimension is a reasonable baseline for profiling, not an immutable architectural rule.
- Chunk boundaries must align with the world planner's coordinate system and remain stable for a given world configuration.
- Chunk-local content should use predictable local coordinates and explicit world-space conversion.
- Large structures that cross chunk boundaries must have a deliberate ownership and rendering strategy. They must not be duplicated accidentally or disappear when one neighboring chunk unloads.
- Chunk size and streaming radii must be selected using measured CPU cost, draw calls, memory, load latency, and visible pop-in.

Do not introduce a second scale conversion layer unless a specific subsystem requires it and the conversion is explicit, centralized, and validated.

## 5. Geometry, Rendering, and Collision

The bake pipeline should prepare content for the target rendering pipeline and platform.

### Geometry and batching

- Combine static geometry only where it improves the measured rendering workload.
- Group geometry by material and compatible rendering state; avoid creating one enormous mesh for an entire chunk when that harms culling or memory behavior.
- Preserve useful spatial granularity so that invisible geometry can be culled.
- Use GPU instancing for repeated compatible meshes where supported and beneficial.
- Avoid excessive material variants and unnecessary unique materials.
- Keep generated meshes and their source dependencies traceable.

### LOD and visibility

- Use LODs for assets whose screen-space contribution changes meaningfully with distance.
- Use impostors, simplified representations, or HLOD for distant city massing when profiling demonstrates a benefit.
- Avoid LOD transitions that visibly damage silhouettes or cause distracting popping.
- Apply frustum and occlusion culling where the scene and hardware benefit from them.
- Distant city content should preserve the skyline and district composition even when detailed geometry is reduced.

### Collision

- Collision geometry must reflect gameplay needs, not visual triangle count.
- Use simplified colliders for buildings and large obstacles.
- Small decorative objects should not receive collision by default unless they have a defined gameplay purpose.
- Collision ownership and lifetime must follow chunk loading and unloading.
- Traffic and navigation must use coherent road and obstacle data; visual meshes alone are not a navigation solution.

## 6. Runtime Objects and Traffic

Repeated dynamic objects should use pooling when profiling confirms that allocation and destruction are a meaningful cost.

Pooling must include complete lifecycle handling: reset transforms, velocity, physics state, event subscriptions, visual state, and any gameplay data before reuse.

Static environment content and dynamic actors must remain separate concerns. A chunk unload must not accidentally destroy persistent gameplay entities or objects owned by another system.

Traffic routing should consume structured road data. Random turns may provide variation, but they must respect road connectivity, legal transitions, and the intended traffic model.

## 7. World Data and Gameplay Metadata

Rendered geometry is not the authoritative representation of the city.

Where gameplay requires it, generated world data should expose stable metadata such as:

- stable object or location ID;
- district and parcel identity;
- building or prop category;
- road and lane relationship;
- entrance and interaction locations;
- parking or service locations;
- navigation and collision classification;
- asset identity and generation provenance.

Metadata should be stored in the most appropriate compact representation for its lifetime. Do not attach heavyweight runtime components to every decorative object merely to preserve information that could be stored in chunk data.

Stable IDs must be deterministic and resistant to unrelated placement changes. A minor change to one block should not invalidate references to every object in the city.

## 8. Determinism, Seeds, and Versioning

A generated world is defined by more than its seed.

The generation identity should include, at minimum:

- world seed;
- generator version;
- relevant world configuration;
- district-rule version or content revision;
- asset catalog revision where asset selection affects output.

A change to generation rules must be treated as a versioned content change. The project should be able to identify which generator version produced a baked world and determine when a rebake is required.

Randomness should be derived from stable inputs (for example, world seed plus chunk, parcel, and placement identity). Avoid a single global random sequence whose results shift across the entire map when one earlier random call is added.

## 9. Editor Tooling and Content Workflow

The world-generation tool should make iteration faster and safer for designers and technical artists.

The editor workflow should support:

- selecting a seed and world configuration;
- choosing district rules and density parameters;
- previewing the planned layout before a full bake;
- regenerating selected chunks or affected regions;
- inspecting placement and validation errors;
- viewing bake statistics and asset usage;
- identifying stale generated output;
- rebuilding deterministically.

A preview must be representative enough to evaluate layout and composition. It should not be mistaken for final baked output.

Incremental baking is desirable when dependency tracking can guarantee correctness. If a change affects shared rules, roads, or neighboring chunk boundaries, the bake must invalidate all dependent output rather than preserve stale geometry.

The editor should make destructive operations explicit. Generated content must be distinguishable from authored content, and cleanup tools must never delete source assets or unrelated project files.

## 10. Performance and Quality Budgets

Performance is a measured property of the complete experience, not a count of meshes or objects in isolation.

Track representative metrics, including:

- CPU main-thread and render-thread time;
- GPU frame time;
- draw calls and batches;
- visible and loaded chunk counts;
- resident mesh and texture memory;
- managed allocations and garbage collection;
- chunk load and unload latency;
- asynchronous loading spikes;
- collider count and physics cost;
- visible pop-in and streaming stalls.

Measure in representative locations: dense downtown streets, intersections with traffic, open areas, district transitions, and high-speed movement through the city.

Optimizations must be evaluated against visual quality. A lower draw-call count is not a win if it creates poor culling, excessive memory usage, or visible loss of detail. A faster bake is not a win if it produces inconsistent or broken content.

Budgets should be established from target hardware and actual profiling. Do not invent universal limits before the target platform and desired frame rate are known.

## 11. Failure Handling and Diagnostics

The pipeline must fail visibly and informatively.

- Missing or invalid manifests must identify the asset and configuration responsible.
- Failed chunk loads must be logged with chunk coordinates and dependency context.
- Bake validation must distinguish warnings from errors.
- Stale generated data must be detectable.
- Runtime systems must not assume that a requested chunk loaded successfully.
- Cleanup and rebake operations must preserve the last valid output until replacement output passes validation.

Diagnostics should help a developer find the broken dependency quickly. Avoid generic messages that report only that a system failed to initialize.

## 12. Implementation Strategy

Adopt this direction incrementally. Do not rewrite the generator merely to match the document.

Recommended order:

1. **Establish a reliable baseline.** Confirm the current planner, bake output, manifest references, chunk ownership, and runtime loading path. Fix broken integration before adding new features.
2. **Make generation deterministic and inspectable.** Record seed and generator version, stabilize placement randomness, and make bake output traceable.
3. **Strengthen city composition.** Introduce or improve road/block planning and district-aware rules before increasing prop density.
4. **Integrate production assets.** Connect the asset catalog and metadata to placement rules, with validation for missing or incompatible assets.
5. **Harden baking.** Add safe output publishing, dependency-aware invalidation, and useful validation reports.
6. **Harden streaming.** Add robust asynchronous lifecycle handling, load/unload hysteresis, bounded prefetch, and clear failure diagnostics.
7. **Profile and optimize.** Tune chunk dimensions, render grouping, instancing, LOD/HLOD, collision, and traffic pooling from measured bottlenecks.
8. **Expand content.** Extend the city through reusable district rules and authored landmarks, preserving visual identity and performance.

Each stage should leave the project in a usable state. Avoid combining a large architectural rewrite, asset migration, and visual redesign into one change.

## 13. Acceptance Criteria

A world-generation change is ready when the relevant criteria below are satisfied:

- The same generation inputs produce a reproducible result.
- Road, block, and district layouts are coherent and navigable.
- Generated content respects parcel, road, exclusion, and gameplay constraints.
- The bake completes without missing references or invalid output.
- A failed bake does not destroy the last valid baked world.
- Runtime loading and unloading do not create duplicate chunks, persistent leaks, or boundary oscillation.
- Missing dependencies produce actionable diagnostics.
- Chunk boundaries do not cause accidental duplication, gaps, or ownership errors.
- Visual quality remains coherent at both close and distant viewing ranges.
- Performance has been measured in representative high-load scenarios.
- The change does not add unnecessary runtime systems or abstractions.

## 14. Architectural Decision

The target approach is a **hybrid, editor-baked, district-aware procedural city with asynchronous runtime chunk streaming**.

Procedural generation is responsible for structured variation and scale. Authored content is responsible for visual identity and quality. The editor bake is responsible for converting the planned world into validated runtime assets. Runtime streaming is responsible for delivering those assets efficiently as the player moves through the city.

The system should evolve toward this model without discarding working code or introducing complexity for its own sake.

**The success criterion is the city experienced by the player: coherent, detailed, responsive, and performant. The generator is an implementation detail in service of that result.**
