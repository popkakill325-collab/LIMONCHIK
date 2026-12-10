# Neon City — desktop-first generation repair plan

> **Mandatory for every agent:** read [AGENTS.md](../AGENTS.md) and [SENIOR_ENGINEERING_REVIEW.md](SENIOR_ENGINEERING_REVIEW.md) before making changes. Every task must end with the point-by-point report defined in the senior review, section 7.


Status: active engineering plan. This document records the audit findings and the order in which they must be fixed. Do not mark an item complete until the corresponding Unity validation or device measurement exists.

## Guardrails

## Current milestone scope (2026-12-09)

The active repair milestone is desktop-first: the generated city must reach acceptable visual quality and stable performance on PC before Android rendering-quality work resumes. Android low-end rendering settings, Android Player validation, and physical-device profiling are deferred from this milestone by project-owner direction. This does not waive them for a later Android release gate; it only prevents spending the current repair effort on Android quality settings while the PC city is still unsatisfactory.

- Keep the existing editor-baked chunk pipeline and runtime Addressables streaming. Do not move mesh generation into runtime.
- Do not rewrite the generator, introduce ECS/DOTS/Burst, or split classes merely for architectural fashion.
- Owner-approved source-art integration is in scope for the 2026-12-11 repair pass. Selected source models are imported from `ASSET_LIBRARY/SourcePacks`; the source library and licence records remain untouched.
- Preserve the current world output unless a measured optimization proves the change safe.
- Separate source inspection, automated validation, and Android device measurements. Static inspection is not proof of performance.

## Findings and ordered work

### P0 — Remove the fixed 225-chunk assumption
- The bake window, CI pipeline, Addressables validation, and restored-cache validation previously assumed a 15×15 region (-7..7).
- `BakedCityManifest.TryValidate` already validates rectangular regions from its own bounds; runtime streaming does not need a hard-coded count.
- Put inclusive chunk bounds in `WorldConfig`. Bake window, first-play auto-bake, CI bake, Addressables checks, and cache checks consume the same values through `TryGetBakeChunkCount`, which validates bounds and the 4096-chunk cap without silently rewriting user settings.
- Validate a small 3×3 region first, then 5×5, then the default 15×15. The default may remain 225 chunks; it must not be a runtime or CI invariant.

### P0.2 — Capture baseline before algorithm changes

- The measurement implementation and capture semantics are documented in [PHASE0_PROFILER_CAPTURE.md](PHASE0_PROFILER_CAPTURE.md).
- Existing `MeshBuilder.Grid`, sample/normal, index and `ToMesh` markers are retained; they were already present in the active source.
- Added per-chunk generator/builder iterator timings, separate `Ground()` call counts, Grid timing/call totals, mesh-persistence and prefab-save timings. A CSV is written to `Library/NeonCityBakeProfile.csv` and attached to the full-validation artifact.
- Added Editor/Development Player markers for `WorldMath.Ground` and traffic `FixedUpdate`, `Step`, vehicle creation and prewarm creation.
- **Not DONE:** the instrumented source has not compiled or run in Unity. The 3×3 full-validation job and PR fast-feedback job both failed before runner assignment; no Unity steps executed. Honor 7A Pro profiling is blocked until the physical device is connected.

### P1 — Reduce redundant terrain sampling during Editor bake
- `MeshBuilder.Grid` samples the height delegate five times per vertex: once for position and four more times for the finite-difference normal.
- Height evaluation includes road/terrain shaping and noise work. This is a likely Editor bake CPU hotspot, not yet a measured one.
- A plain coordinate dictionary is not automatically a win: the four ±0.4 m normal samples generally do not coincide with the 4 m grid vertices, so most keys are unique. Replacing them with neighboring grid heights changes the normal sampling distance and can change terrain appearance.
- `WorldMath.Ground` now has exact boundary fast paths: on the road interior (`RoadF == 1`) it skips `BumpF` entirely; outside the road blend (`RoadF == 0`) it skips the final blend/clamp expression. An EditMode regression compares the optimized result against the original formula across 675 deterministic coordinate/seed combinations. This is a mathematically equivalent reduction in noise work; no bake-time speedup is claimed until CI timing is available.
- The current source pass reuses the already-selected road-line coordinate inside `RoadF` instead of evaluating `LnX/LnZ` a second time after the nearest-line search. The nearest-line tie rule and returned road-distance calculation are retained. A 675-case regression against the previous formula was added; it has **not** been run.
- This is a source-level reduction in repeated line/noise lookup, not a measured Bake-time improvement. `MeshBuilder.Grid` still performs five height samples per vertex, and the 0.4 m normal sampling distance remains unchanged.
- Keep profiling `GBC.MeshBuilder.Grid` and `WorldMath.Ground` as the next measurement step. Do not change the 0.4 m normal sampling distance.

### P1 — Separate visual and collision complexity
- Building collision is already simplified: `BuildBuilding` adds a box to one combined per-chunk collision mesh, independent of facade/render geometry. Do not spend time redoing this.
- The remaining obvious overlap is terrain: `surf_Terrain` currently uses its full render mesh as a MeshCollider. Measure its cooking and physics cost before introducing a coarser collision grid; the terrain has short-wavelength bumps, so reducing its sampling step can change vehicle contact behavior.
- Keep decorative props out of collision unless their prefab explicitly needs gameplay interaction. Validate collision correctness and cooking/build cost before changing the current output.

### DEFERRED — Establish a real low-end Android profile (after desktop milestone)
- Current repository evidence does not establish FPS, frame time, memory, thermal stability, or GPU load on a weak Android device.
- `QualitySettings.asset` selects quality index 2 (Medium) by default on Android; `m_CurrentQuality: 5` is not the Android default. The Medium tier has shadows enabled, 20 m shadow distance, no quality-level MSAA, and LOD bias 0.7.
- The active `NeonCity_URP.asset` is shared by all quality tiers (per-tier `customRenderPipeline` references are empty). It enables HDR, serializes MSAA as 2, supports a 2048 main-light shadow map, and has a 50 m pipeline shadow distance. These overlapping settings need validation in an Android Player; do not assume the QualitySettings values fully describe the effective URP configuration.
- Candidate measurements: shadows/distance, MSAA, reflection probes, LOD bias, texture formats, overdraw, draw calls, CPU main-thread time, GPU frame time, memory and thermal throttling.
- Test on a representative low-end physical Android device. Linux Player success is not Android validation.

### P2 — Simplify background traffic simulation
- Background traffic is already kinematic: `TrafficSystem.Build` sets `Rigidbody.isKinematic = true`, movement uses `MovePosition`/`MoveRotation`, and a car becomes dynamic only after a crash. The gameplay config currently sets `maxTraffic: 14` (the component fallback is 18, capped at 40).
- Do not rewrite traffic into a kinematic system; that recommendation is already implemented. Profile `FixedUpdate`, `GapAhead` (pairwise car checks), district lookups and crash debris before changing it.
- The current source pass changes vehicle setup to disable behaviours, then take one post-OnDisable component snapshot for nested bodies, renderers, colliders and wheel transforms. Wheel renderer bounds are accumulated by walking renderer ancestors once, avoiding a full component scan for every candidate wheel. This is a source-level reduction in repeated hierarchy queries/temporary component arrays; it has not been profiled, compiled or runtime-tested.
- The two-car warm start remains. Remaining pool capacity is lazy, so first-use Instantiate hitches are not solved.
- The spawn path now passes its already-resolved district into the cruise-speed calculation without querying the same loaded chunk's district blocks again. Normal fixed-step and intersection-crossing updates still resolve district changes. This removes one duplicate lookup per successful spawn, not a per-frame lookup.
- Keep the existing crash transition unless profiling or gameplay tests identify a real problem.

### P2 — Verify HLOD value
- HLOD adds generated geometry and LODGroup state per chunk.
- Measure draw-call/triangle reduction against additional memory, bake time, and transition artifacts.
- Keep the simpler far representation unless measurements justify more tiers.

### P2 — Clarify bake scheduling and budget
- `WorldConfig.chunkBudgetMs` was serialized and clamped but ignored; the Editor window instead used a separate fixed 8 ms constant.
- The Editor window now uses `chunkBudgetMs` as a cooperative per-Editor-update time slice. A single iterator step can exceed the target; the scheduler yields only between steps.
- CI still consumes the iterator synchronously. Its `yield return` points are progress boundaries, not frame boundaries; the setting does not throttle batch CI.
- Keep Editor scheduling and batch execution explicitly separate; do not describe the target as a hard per-chunk deadline.

### P3 — Reduce maintenance friction without broad refactors
- `ChunkBuilder` is large and coordinates geometry, batching, HLOD and collision output. Do not split it into many classes without a concrete testability or ownership benefit.
- Review duplicate Unity project roots and ensure there is one clearly documented active source of truth. Keep comparison snapshots out of active import/build paths where possible.
- Keep CI tiers purposeful: fast compile/EditMode/small-region validation separately from full bake/Addressables/player validation.
- Avoid invalidating large caches for unrelated files; scope cache keys to actual bake inputs.

## Validation gates
1. Unity compile/import must pass (fast feedback runs on pull requests and configured branch pushes).
2. 3×3 bake: 9 manifest entries, 9 unique Addressables addresses, valid chunk prefabs and collision metadata.
3. 5×5 bake: 25 entries and matching bounds.
4. 15×15 bake: 225 entries and matching bounds.
5. Restored cache must validate the configured region; incompatible cache must fall back to a clean bake.
6. Android Player build and physical low-end hardware validation are deferred until the desktop milestone is accepted; they remain mandatory before any Android performance claim.
7. Record before/after bake time, CPU/GPU frame time, memory and thermal behavior for performance changes.

## Current implementation status
- The bake region is a `WorldConfig` setting, validated centrally by `TryGetBakeChunkCount`; manual/automatic bake, CI, cache validation and PlayMode assertions use the same bounds.
- Fresh CI bake and restored-cache validation both call `BakedCityManifest.TryValidate`, so count/bounds checks are supplemented by complete coordinate coverage, unique addresses and non-empty content hashes. PlayMode uses the same validated chunk-count helper instead of duplicating arithmetic.
- Added EditMode cases for 3×3, 5×5, 15×15 and rejection above the 4096-chunk cap.
- Reworked the PlayMode streaming test to derive its initial preload, destination sweep, forward-prefetch slot and out-of-bounds destination from the manifest bounds and streamer-local coordinates. Small regions that cannot support both a full unload-radius sweep and an outer prefetch ring validate bounded unload rather than inventing out-of-region coordinates. The test also waits for all previous-area unload events before asserting them. This source change is **NOT RUN**.
- Connected `WorldConfig.chunkBudgetMs` to the interactive Editor update scheduler; one generator step may exceed the cooperative slice, while CI remains synchronous.
- Android defaults to Medium (index 2); the shared URP asset also has MSAA and shadow settings that are not represented by the quality tier alone. No rendering settings are changed without an Android Player check.
- Building collision is already box-simplified and background traffic is already kinematic except during crashes; those audit recommendations are closed by existing implementation, not by new code.
- The feature branch now relies on the PR trigger rather than running duplicate push + PR Unity jobs. Full validation remains available through workflow dispatch.
- A dedicated `validation/neoncity-mobile-3x3` branch was created with the current code and a 3×3 `DefaultWorldConfig` to run the first full bake gate. Runs `48292709975` (including retry) and `48293054790` both failed before runner assignment (`runner_id: 0`, empty runner name, `steps: []`); no Unity code executed.
- The latest PR Actions attempt (`48292984335`) also failed before executing any steps (`runner_id: 0`, `steps: []`); Unity compilation, EditMode, bake, Addressables and Android Player remain unverified.

- Phase 0 instrumentation is committed on `fix/neoncity-mobile-generation-baseline`; the latest source commit is `c036445b7c8d772b7d16b68441a9e90a67e9dd7a` (including a `Stopwatch` alias correction to avoid `Debug` ambiguity). The report/protocol document was added in `21314e952e69771fbc745608dd2c77e8083bc46b`.
- Validation-only branches `validation/neoncity-phase0-3x3-final` and `validation/neoncity-phase0-3x3-r2` use bounds X=-1..1 and Z=-1..1 (9 chunks). Full validation runs `48301999641` and `48302394708` both failed before runner assignment (`runner_id: 0`, empty runner name, `steps: []`); run `48301999641` was retried and failed the same way. The PR fast-feedback runs `48301320392` (including retry), `48302328409` (instrumentation source commit), and `48302519772` (latest docs commit) also failed before runner assignment. Each failed job reports `runner_id: 0`, empty runner name and no steps. Unity compile, tests, Bake, Addressables and Linux Player did not execute.
- The instrumentation writes per-chunk timings and counts to `Library/NeonCityBakeProfile.csv`; no CSV has been produced because Unity did not execute. The full-validation workflow includes this file in its artifact upload.
- Honor 7A Pro baseline remains BLOCKED: this environment has no physical device or ADB/Profiler connection.

- Keep the pull request in draft until compile and the 3×3/5×5/15×15 validation gates pass.


## Work log — 2026-12-09

### Traffic pool implementation (PARTIAL; not Unity-validated)

- `TrafficSystem.PreWarmPool()` retains a two-vehicle warm start. Remaining capacity is created lazily by the existing spawn path.
- A senior review rejected eager creation of the full `maxCars` pool: spreading up to 40 `Instantiate` operations across frames still adds startup work, delays traffic availability, and reserves memory before demand exists. The original two-vehicle warm start is restored.
- Valid visual prefabs are scanned once in `Start()` and cached. `Build()` selects from that validated list instead of repeating `GetComponentsInChildren<Renderer>()` and hierarchy checks for every vehicle.
- This removes repeated prefab-validity scans from the normal spawn path. It does not remove per-instance component setup in `Build()`, and it does not eliminate lazy `Instantiate` hitches after the initial two pooled vehicles. Crash-destroyed vehicles can still require a later replacement build; that edge case is unchanged.
- No vehicle movement, collision, crash, lane, or ground-height behavior was changed.
- Static source review only. Per the project owner's instruction, no Unity tests, CI jobs, bake, or Player build were run. Compile/runtime behavior and startup cost remain unverified; no performance gain is claimed.
- Source commits: `7386bb6b022458542e46574cd7ff09c3fc495696` (prefab validation cache), `d783db94216820e60ff4de062af853ab1fd39539` (restore bounded two-car warm start).

### Terrain sampling decision

- A local-normal reuse variant was briefly explored, then reverted because it changed the established 0.4 m normal sampling behavior, which the senior review explicitly requires preserving as the baseline.
- `MeshBuilder.Grid()` remains unchanged. Terrain sampling optimization is NOT STARTED; it requires a solution that preserves the 0.4 m sampling semantics or an explicitly reviewed visual trade-off.


### Source review pass — 2026-12-09 (PARTIAL; no Unity execution)

**1. План**
- P0: remove the remaining hard-coded region assumptions from the PlayMode streaming regression.
- P1 terrain: remove repeated road-line coordinate evaluation without altering terrain normal sampling.
- P2 traffic: reduce repeated prefab hierarchy queries during vehicle setup.

**2. Исходное состояние**
- `ChunkStreamerPlayModeTests` assumed a fixed destination at X=5, a forward-prefetch coordinate two cells beyond that, and a final unload position at X=12. Those coordinates were not derived from the baked manifest, so the test was not valid for arbitrary small, offset, or rotated configured regions.
- `WorldMath.RoadF` resolved the nearest road index and then evaluated the selected road centre line again to compute the road distance.
- `TrafficSystem.Build` made separate `GetComponentsInChildren` calls for behaviour, wheel collider, nested rigidbody, renderer, collider and transform arrays, and queried descendant renderers again for each wheel candidate.

**3. Реализация**
- `WorldMath.Near` now returns the selected centre-line coordinate with the selected index. `RoadF` reuses it, retaining the original strict comparison/tie rule and road-distance formula.
- Added `RoadFMatchesOriginalNearestLineSampling`: 675 deterministic combinations (3 seeds × 15 × 15 positions) compare the new result against the previous nearest-line formula. Test added, not run.
- `TrafficSystem.Build` disables the original Behaviour snapshot first, preserving the `OnDisable` phase, then takes a post-callback component snapshot for wheel colliders, nested bodies, render bounds and colliders. Wheel candidates are indexed once; renderer bounds are accumulated by walking each renderer's ancestor chain once rather than scanning the full component array per wheel. The vehicle movement, wheel rotation, collision and crash logic were not changed.
- `ChunkStreamerPlayModeTests` now derives initial coverage and sweep coordinates from manifest bounds in streamer-local space, transforms movement through the streamer's orientation, and handles small regions that cannot provide a full directional-prefetch route. It waits until the previous region is actually unloaded before checking unload events.

**4. Проверки**
- Source inspection: PARTIAL; manual static review only.
- Unity import/compile: NOT RUN.
- EditMode: NOT RUN.
- PlayMode: NOT RUN.
- Bake 3×3 / 5×5 / 15×15: NOT RUN.
- Addressables/cache: NOT RUN.
- Linux Player: NOT RUN.
- Android Player/device profiling: DEFERRED for this desktop-first milestone; NOT RUN.

**5. Измерения**
- Before/after Bake time: not measured.
- Before/after CPU/GPU frame time: not measured.
- Before/after allocations, traffic Build time, component traversal time: not measured.
- The RoadF source now avoids two repeated selected-line evaluations per Ground/RoadF call (one X and one Z); this is a source-level operation count, not a timing result.
- Traffic setup uses fewer separate hierarchy-query result arrays and avoids the old per-wheel full component scan; no measured performance claim is made.

**6. Риски**
- The new RoadF regression has not been executed in Unity; compilation and the full 675-case result remain unverified.
- Traffic component snapshot and wheel-bound aggregation preserve the old phase order by source inspection, but must be checked against actual vehicle prefabs, including nested wheel hierarchies and `OnDisable` side effects.
- PlayMode region-sweep logic has not been run against 3×3, 5×5 or 15×15 Addressables builds; its coroutine/timing behavior remains unverified.
- Terrain Grid five-sample normal calculation, facade vertex budget, lazy traffic instantiation, terrain MeshCollider, HLOD memory/quality and actual PC runtime performance remain unresolved measurement work.
- No city visual output or generated assets were changed.

**7. Статус / commits**
- P0 configurable region test assumptions: PARTIAL — source corrected, PlayMode unrun.
- P1 redundant RoadF selected-line evaluation: PARTIAL — source corrected and regression added, test unrun; no measured gain.
- P2 traffic vehicle setup scans: PARTIAL — source corrected, compile/runtime/profile unverified.
- Terrain Grid normal sampling: NOT STARTED; no safe measured approach available.
- Facade geometry and HLOD budgets: NOT STARTED pending geometry/profile/visual baseline.
- Desktop runtime performance and quality: BLOCKED pending permitted execution/profile evidence.
- Android profile/device validation: DEFERRED by current milestone scope.
- Commits: `ecd44a5419f7351e791477e4fc095b726c804d63` (RoadF); `08dc688816a97e1f365b9abb1e9ebd29c748f207` (RoadF regression); `41d813d7f27f22b27d7574fac8a5bba642f22562` and `d06a2f22181c2677768547f96369f2fd9b82a469` (Traffic Build hierarchy); `6c9f544db3e619ce24686bde150fe4212551d52b` and `98244eea5720cd6b464ff12b0f497e04cf89539e` (region-aware PlayMode regression).

- Follow-up traffic source correction: `45d5f8cdc5ce90fb7b4dd24cb36212ecdc4d6d3e` — avoid resolving the already-known district a second time during vehicle spawn. Static only; no timing claim.

---

## Senior source pass — 2026-12-09 (PARTIAL; no Unity execution)

**Branch:** `fix/neoncity-senior-pass-2026-12-09`  
**Base:** `e4bd8aa596f96090db00417cdb2327e6ab9c1100`  
**Implementation commit:** `1737e84341be8e6535463edda00a9c796aa0a9a4`

### 1. План и область проверки

Проведён единый статический проход по оставшимся пунктам P1/P2: terrain sampling, фасадная геометрия, traffic runtime path, terrain collision, HLOD и Editor Bake scheduling. Сохранены desktop-first scope, Editor Bake + Addressables, текущая генерация и визуальный контракт. Новые ассеты и переписывание архитектуры не выполнялись.

### 2. Подтверждённое исходное состояние

- `MeshBuilder.Grid` всё ещё выполняет пять вызовов height delegate на вершину: позиция и четыре выборки нормали на расстоянии 0.4 м.
- `AddBuildingWindows` создаёт отдельные четырёхвершинные quads. Геометрия уже сводится в общий слой материала, но vertex/index budget от этого не уменьшается.
- В `TrafficSystem.Step` два `Ground` вызова нужны для оценки наклона кузова. Третий вызов происходит через `ChunkStreamer.WorldPosition`, который рассчитывает высоту центра машины. Значит, текущий путь движения использует три выборки Ground на машину за физический тик.
- `ChunkStreamer.TryGetDistrictAtLocal` находит загруженный chunk через dictionary, после чего `ChunkView.TryGetDistrict` линейно перебирает `districtBlocks`. Этот запрос вызывается при обновлении скорости машины.
- `surf_Terrain` по-прежнему использует визуальный mesh в качестве `MeshCollider`. Building collision уже собирается отдельно в один box-based mesh на chunk.
- HLOD уже строит дальнее представление и LODGroup. Его реальная стоимость по triangles, mesh memory, draw calls и переходам LOD не измерена.
- `chunkBudgetMs` уже подключён к cooperative Editor update scheduling; CI iterator остаётся синхронным.

### 3. Реализация этого прохода

В `Assets/NeonCity/Editor/ChunkBuilder.cs`:
- Результат `HasStorefrontPrefab(building)` теперь вычисляется один раз на здание и повторно используется в цикле этажей и при выборе fallback. Это удаляет повторный одинаковый lookup конфигурации без изменения выбора префаба.
- `MeshRenderer`, созданный для HLOD, сохраняется из `AddComponent`; отдельный следующий `GetComponent<MeshRenderer>()` удалён.

Другие рассмотренные изменения намеренно не внесены:
- Не заменял 0.4 м finite-difference normals соседними vertex samples: это меняет нормали и визуальный профиль поверхности.
- Не заменял оконные quads на shader/material-представление: нужен отдельный визуальный и GPU-профиль, а текущие quads уже объединяются по материалу.
- Не снижал шаг и детализацию terrain MeshCollider: изменится физический контакт машин с рельефом.
- Не менял HLOD thresholds, число LOD или генерацию дальнего mesh без замеров памяти, triangles, draw calls и LOD artifacts.
- Не менял traffic height sampling и частоту district lookup: без точной дорожной выборки/кэш-контракта это изменит вертикальное положение, наклон или момент смены районной скорости.
- Не увеличивал pool сверх существующего двухмашинного warm start: оставлена защита от стартового Instantiate burst и необоснованного постоянного расхода памяти.

### 4. Проверки

- Статический просмотр изменённых методов и diff: выполнен.
- Unity import/compile: NOT RUN.
- EditMode: NOT RUN.
- PlayMode: NOT RUN.
- Bake 3×3: NOT RUN.
- Bake 5×5: NOT RUN.
- Bake 15×15: NOT RUN.
- Addressables/cache restore/fallback: NOT RUN.
- Linux Player: NOT RUN.
- Android Player: NOT RUN.
- Physical device profiling: NOT RUN.

Тесты и GitHub Actions в рамках этого прохода не запускались по прямому указанию владельца проекта. Этот отдельный branch не привязан к PR #13; PR #13 и `main` не изменялись.

### 5. Измерения

До/после Bake time, CPU/GPU frame time, allocations, mesh memory, triangles, draw calls, traffic Build time и physics cost: **не измерено**. Изменения не объявляются доказанной оптимизацией; для двух внесённых правок заявляется только устранение повторных source-level lookup-вызовов.

### 6. Риски

- Unity compile и runtime поведение новых строк не подтверждены.
- Геометрия, нормали, коллизии, физика и визуальные параметры HLOD этим проходом не менялись.
- Оставшийся traffic path содержит три Ground sampling на машину за FixedUpdate и линейный поиск district block; это требует отдельного решения, сохраняющего точность.
- Основные P1/P2 performance-пункты нельзя закрыть без baseline и последующего профилирования.

### 7. Итоговые статусы

- P0 configurable bake region: **PARTIAL** — единая конфигурация и проверки реализованы в исходниках; Unity Bake gates не запускались.
- P1 terrain sampling: **NOT DONE** — пять выборок на вершину остаются; безопасная замена требует сравнения нормалей и швов.
- P1 facade geometry: **NOT DONE** — vertex/index budget не сокращён; shader-based вариант не внедрён.
- Traffic runtime: **PARTIAL** — предыдущие source-level сокращения сохранены; три Ground sampling, district block scan и lazy Instantiate остаются.
- Terrain collision: **NOT STARTED** — render mesh остаётся MeshCollider; физический cost не измерен.
- HLOD: **PARTIAL** — удалён один повторный component lookup; параметры и геометрия не менялись, стоимость не измерена.
- Bake scheduling: **PARTIAL** — cooperative Editor budget подключён; Unity execution не проверялась.
- Desktop runtime performance: **BLOCKED** — нет разрешённого runtime профиля/замеров в этом проходе.
- Android profile/device validation: **DEFERRED** до принятия desktop milestone.

**Commit:** `1737e84341be8e6535463edda00a9c796aa0a9a4`.  
**PR #13:** оставлен без изменений и в Draft.

---

## Follow-up senior review — correctness defects found and repaired (2026-12-09)

**Branch:** `fix/neoncity-senior-pass-2026-12-09`  
**Previous review checkpoint:** `f14d427ef149265f1f23bcd94f0a3f7183ec2078`

### Finding SR-01 — nearest road candidate was accidentally skipped (P0 / correctness)

In the first `RoadF` lookup optimization, `lanePosition` served two roles:
1. the immutable sampled coordinate for the central candidate `i`;
2. the mutable coordinate of the currently best candidate.

The loop examines `i - 1` first and updates `lanePosition`. When it then reaches `k == i`, the expression read the already-overwritten `lanePosition`, so it evaluated `i - 1` a second time and did not evaluate the central road line at all.

**Impact:** `NearX/NearZ` could choose the wrong road index; this changes `RoadF`, road masks, and the terrain height blend. This is a real correctness defect, not merely a performance concern.

**Fix:** keep an immutable `centerPosition` sample and use that value when `k == i`; `lanePosition` remains only the mutable best-candidate output. Strict `<` tie behavior and the original candidate order are retained.

**Commit:** `1f84119bff72cbf19583242904dbb9d0a1e937ac`.

The existing `RoadFMatchesOriginalNearestLineSampling` EditMode regression compares 675 deterministic combinations against the original loop. It has not been run, per the no-test instruction. Manual source comparison confirms the corrected loop evaluates exactly `i-1, i, i+1` and returns the coordinate belonging to the selected index.

### Finding SR-02 — storefront optimization cached the predicate, not the prefab (P3)

The prior change cached `HasStorefrontPrefab(building)`, but the actual `Spawn` still called `cfg.StorefrontPrefabFor(...)` again. The lookup was therefore still repeated.

**Fix:** resolve the `GameObject storefrontPrefab` once for the building; derive the boolean from that reference and pass the same reference to `Spawn`. The selection/fallback behavior is unchanged.

**Commit:** `b34b007c31d72618be387e242bceea58f788580e`.

### Review verdict after corrections

- The P0 nearest-road correctness defect is repaired in source but remains uncompiled/unexecuted.
- Storefront lookup now actually reuses the prefab reference.
- HLOD renderer assignment no longer performs a redundant `GetComponent` after `AddComponent`.
- `MeshBuilder.Grid` still performs five height samples per vertex; no normal-sampling shortcut was accepted because it changes the established 0.4 m normal semantics.
- Facade window geometry, terrain collision mesh, HLOD geometry/thresholds, full traffic height sampling and district lookup are not fully optimized.
- These source changes are not a completed performance repair. No Unity compile, tests, Bake, Addressables build, Player run, or performance measurement has been performed.

### Static-only validation

- Verified the corrected `Near` source: immutable centre sample is used at `k == i`; mutable output is updated only when a candidate becomes the current best.
- Verified `RoadF` consumes the selected centre-line coordinates returned by `Near`.
- Verified `BuildBuilding` resolves the storefront prefab once and reuses the same reference for `Spawn`.
- Unity compile: NOT RUN.
- EditMode / PlayMode: NOT RUN.
- Bake / Addressables / Player: NOT RUN.
- Performance measurements: NOT MEASURED.

**Current branch head before this report:** `b34b007c31d72618be387e242bceea58f788580e`.

---

## Senior optimization pass — exact road-sample reuse in procedural grids (2026-12-09)

**Implementation commit:** `2917315974cdb3eaf9cfbc8ca1592cf94a8f255e`  
**Allocation refinement:** `7499e653bdd5fb93e1ec0b8f9f7e0f916fd11b46`

### Engineering basis

Unity's production guidance says to profile the actual workload, distinguish CPU from GPU limits, and avoid assuming that batching/combining is always beneficial. Static batching can increase memory and reduce culling efficiency; mobile GPU/CPU costs must be considered separately.

References consulted:
- Unity Studio Production engineers, mobile profiling, frame budgets, thermal headroom and CPU/GPU diagnosis: https://unity.com/blog/games/optimize-your-mobile-game-performance-tips-on-profiling-memory-and-code-architecture-from
- Unity + Arm, mobile game profiling, LOD and asset costs: https://unity.com/blog/games/tackling-profiling-for-mobile-games-with-unity-and-arm
- Unity rendering guidance, batching trade-offs and Frame Debugger: https://unity.com/how-to/gpu-optimization
- Unity profiling guidance: https://unity.com/how-to/best-practices-for-profiling-game-performance

### Problem confirmed in this codebase

`ChunkBuilder.Build` calls `MeshBuilder.Grid` with `WorldMath.Ground` for:
- the chunk terrain grid (4 m step);
- every block sidewalk/forest grid (4 m step);
- every lot surface grid (4 m step);
- each road surface grid (2 m step).

For every vertex, `Grid` evaluates Ground at the centre and at four offsets (`±0.4 m`) to preserve the established finite-difference normal. Each Ground call independently resolves the nearest X and Z road lines. The X nearest-road result depends only on X, and the Z result only on Z, but the old implementation repeated both searches for every vertex and all five samples.

This is redundant work with a separable dependency; it does not require changing terrain resolution or normal semantics.

### Implementation

- Added `WorldMath.RoadSample`, `SampleRoadX` and `SampleRoadZ`. Each sample contains the exact selected road index and exact selected centre-line coordinate from the existing `Near` algorithm.
- Added the specialized `WorldMath.RoadF/Ground` overloads that consume those pre-resolved samples. They use the same road-width lookup, blend formula, noise functions and branch conditions as the original methods.
- Added `MeshBuilder.GridGround`. It precomputes three X road samples per grid column (centre, -0.4 m, +0.4 m) and three Z samples per row (centre, -0.4 m, +0.4 m), then reuses them for every vertex in the corresponding row/column.
- Switched all four `ChunkBuilder` Ground-grid call sites to `GridGround`.
- Packed the three samples for each axis coordinate into a readonly struct. This uses two arrays per grid rather than six arrays and avoids a dictionary/hash-table cache.

### What this preserves

- Same `Near` function and candidate order.
- Same exact road index and centre-line position for each queried coordinate.
- Same `RoadF` distance and blend.
- Same `HgtB` and `BumpF` evaluations.
- Same five Ground positions per vertex.
- Same 0.4 m finite-difference normal sampling.
- Same vertex positions, UVs, normals and triangle indices by construction of the source path.
- Generic `Grid(Func<float,float,float>, ...)` remains available for non-Ground callers.

### Deterministic source-level work reduction (not a timing claim)

For a grid with `nx × nz` cells:
- Old road candidate evaluations: `30 × (nx + 1) × (nz + 1)`.
- New road candidate evaluations: `9 × (nx + nz + 2)`.

Example, a 24×24-cell grid:
- Old: 18,750 candidate evaluations.
- New: 450 candidate evaluations.
- 41.7× fewer nearest-road candidate evaluations for this part of Ground.

A 48×48-cell grid:
- Old: 72,030.
- New: 882.
- 81.7× fewer.

This is an operation-count comparison derived from the loops, **not measured Bake-time or frame-time improvement**. Ground still runs five times per vertex; the repeated road search work is what is removed.

### Static review and remaining verification

- All four ChunkBuilder Ground grid call sites use the specialized path.
- No `Grid(Ground, ...)` call remains in ChunkBuilder.
- The generic Grid path remains unchanged in behavior.
- Both Ground overloads increment the same Editor call counter and use the same ProfilerMarker.
- Source inspection confirms the specialized RoadF computes the same expression using the selected indices/positions.
- Unity import/compile: NOT RUN.
- EditMode/PlayMode: NOT RUN (owner instruction).
- Bake/Addressables/Player: NOT RUN.
- Numerical vertex/normal equivalence: not executed in Unity.
- Bake time and allocations: NOT MEASURED.

### Deliberately not changed in this pass

- **Facade windows:** each rectangle already uses the minimum four unique vertices and six indices for a standalone quad and is accumulated into a shared material mesh. Reducing the quad count without changing appearance requires a facade atlas/procedural shader or a reviewed density/LOD policy; blindly dropping windows would be a visual downgrade, while a shader replacement is a material/rendering redesign. No speculative conversion was made.
- **Traffic Ground:** the two front/back samples determine pitch and the centre sample determines exact vehicle height. Replacing the centre sample with an average changes vertical placement on non-linear terrain. No such approximation was introduced.
- **District lookup:** the current loaded chunk contains only a small baked block list (four in the reviewed layout). A spatial index would add persistent memory and maintenance for a tiny bounded scan; not justified without a measured hotspot.
- **Terrain collision and HLOD:** visual/physics fidelity and renderer cost still need measured evidence before reducing collision resolution or changing LOD thresholds.

### Status

- P1 terrain road-search redundancy: **SOURCE IMPLEMENTED; static-reviewed; runtime unverified**.
- P1 five Ground/noise evaluations per vertex: **STILL PRESENT**; not falsely marked solved.
- Facade geometry: **NOT CHANGED**; requires visual/material strategy.
- Traffic Ground and district lookup: **NOT CHANGED**; current shortcuts would alter placement or add unjustified complexity.
- Performance result: **NOT MEASURED**.

### Traffic source pass — reuse the axis-aligned road sample (2026-12-09)

**Implementation commit:** `c097a31c5822f4bee724098f99b282904b12f79c`

`TrafficSystem.Step` aligns cars to the terrain using three Ground evaluations per fixed step: front, rear and vehicle centre. The front/rear samples are needed for pitch; the centre sample is needed for exact body height. All three points lie on one axis-aligned lane.

The previous implementation independently resolved both nearest-road axes for all three Ground calls (six axis lookups). The revised implementation:
- resolves the centre X and Z road samples once;
- reuses the unchanged axis sample for front and rear;
- resolves only the changing axis for those two points;
- passes the already computed centre height to a new `ChunkStreamer.WorldPosition(x,z,groundHeight)` overload, avoiding a hidden second API-level evaluation and keeping the evaluated height explicit.

**Preserved:** all three Ground evaluations, exact front/rear offsets (0.8 m), pitch formula, centre height, transform, yaw, and Rigidbody movement. No terrain approximation or interpolation was introduced.

**Source-level count:** nearest-road axis resolutions per vehicle step fall from six to four. Ground/noise evaluations remain three. This is not a measured frame-time claim.

Static source review: performed. Unity compile/runtime and timing: not run. No tests or CI were started.


---

## Runtime input, vehicle movement and diagnostic HUD repair (2026-12-09)

**Implementation commit:** this commit.

### Senior review finding — confirmed root cause

The active project contains the Electric Truck - Ready To Drive prefab. Its root PlayerInput component references Input Actions asset GUID 67d1239777fa0e944b8dee2f1d7df18d, uses notification behavior 0 (Send Messages), and enables the Car action map. The prefab's EzerealCarController methods are correctly named for those actions (OnAccelerate, OnBrake, OnSteer, etc.).

However, the Input Actions asset and its .meta were only present under the separate LIMONCHIK-CLAUDE Unity project. They were missing from the active NeonCity_6000.6.11f1_URP_Project/Assets tree. Unity project asset references do not cross project-root boundaries. Therefore the active prefab's PlayerInput action reference was unresolved: no Car action map could be loaded, so no input callbacks reached the vehicle controller. This is the confirmed source-level defect behind an unresponsive car.

The prefab's serialized driveType: -1 is not invalid: DriveTypes.RWD = -1. Its currentGear: 1 is also valid: AutomaticGears.Drive = 1. These values were checked against the actual enum declarations and were not changed.

### Fix

- Restored the exact referenced Input Actions asset into the active project's matching asset folder.
- Restored its original .meta GUID unchanged, so the existing PlayerInput prefab reference resolves without editing the prefab.
- Kept the existing Input System architecture: PlayerInput + Send Messages + Car action map. This matches the callback signatures documented by Unity.
- Added a lightweight runtime FPS/frame-time overlay to the active scene's world root. It survives the Explorer-camera-to-player-camera handoff.
- Added Russian driving hints shown once the player car has spawned. F2 hides/shows the hints.
- Localized the Explorer HUD labels into Russian. Its existing FPS display remains active while exploring, preventing duplicate FPS panels.

### Keyboard controls

- W / Up — газ.
- S / Down — тормоз.
- A / Left and D / Right — поворот.
- Space — ручной тормоз.
- Ctrl — понизить передачу (D → N → R).
- Shift — повысить передачу (R → N → D).
- Left Alt — запуск/выключение двигателя.
- V — смена камеры.
- F2 — скрыть/показать подсказки.

### Verification status

- Source inspection: performed.
- Input Actions GUID cross-reference: checked against the PlayerInput component in the active vehicle prefab.
- Action names and controller callback names: matched.
- Enum serialization values: checked.
- Unity import/compile and in-game driving: NOT RUN. The source fix resolves the missing asset reference, but actual motion still requires a Unity runtime check.


## Source-art migration — 2026-12-11

- [x] Mirror a curated 38-model FBX/GLB set from the private source library into `Assets/NeonCity/Art/Models`.
- [x] Add Unity glTFast 6.21.0 for the Japanese Town GLB-only source pack.
- [x] Add the source palettes and configure FBX material import to URP Lit.
- [x] Replace procedural box building/tree/prop visuals with imported prefab placement.
- [x] Remove stale `BakedCity/Content` chunk outputs and clear the stale baked-chunk Addressables group.
- [x] Remove the generated box HLOD substitute. Authored source LOD variants are not yet wired to runtime LODGroups.
- [ ] Unity package resolution and full asset import.
- [ ] Visual inspection of model pivots, dimensions, palette appearance and city composition.
- [ ] Fresh 3×3 Bake, Addressables validation, 5×5 and 15×15 Bake gates.
- [ ] Runtime/PlayMode verification of chunk streaming, building collisions and traffic.
- [ ] Authored LOD integration and profiling before any performance claim.

The source model migration is **source-implemented but not Unity-validated**. Do not mark the desktop milestone complete until the validation gates above pass.
