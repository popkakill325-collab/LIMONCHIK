# Phase 0 — Profiler capture and baseline protocol

**Purpose:** measure the existing NeonCity bake/runtime paths before changing terrain sampling, facade geometry, traffic, collision, HLOD or Android quality settings.

This is instrumentation only. It does not claim or implement a performance optimization.

## Instrumentation now present in the feature branch

### Existing MeshBuilder markers (confirmed before this Phase 0 change)

- `GBC.MeshBuilder.Grid`
- `GBC.MeshBuilder.Grid.SampleVerticesAndNormals`
- `GBC.MeshBuilder.Grid.BuildIndices`
- `GBC.MeshBuilder.ToMesh`

These already existed in `Editor/MeshBuilder.cs`; they were retained rather than duplicated.

### Added Editor Bake markers and metrics

- `GBC.ChunkGenerator.Run` — one sample per iterator `MoveNext()`.
- `GBC.ChunkBuilder.Build` — one sample per iterator `MoveNext()`.
- `GBC.ChunkBuilder.BuildBuilding`
- `GBC.ChunkBuilder.AddBuildingWindows`
- `GBC.ChunkBuilder.BuildPrefabBatches`
- `GBC.ChunkBuilder.BuildHlod`
- `GBC.Bake.PersistMeshesAndMaterials`
- `GBC.Bake.SaveAsPrefabAsset`
- `GBC.WorldMath.Ground`

The Editor-only `WorldMath.GroundCallCount` is reset before each chunk's generation stage and before its geometry-build stage. It therefore produces separate per-chunk counts for generator and builder work.

`MeshBuilder` also accumulates Editor-only per-chunk values for Grid call count, total Grid elapsed time, sample/normal-loop elapsed time, and index-build elapsed time. The total Grid time includes its inner sections; do not add the nested values to the total.

### Added runtime Development Build markers

- `GBC.Traffic.FixedUpdate`
- `GBC.Traffic.Step`
- `GBC.Traffic.BuildVehicle`
- `GBC.Traffic.PrewarmBuildVehicle`

The traffic and Ground markers are compiled for the Editor and Development Players, not ordinary non-development Player builds. The Editor-only call-count fields are excluded from Player builds. In a Development Player, inspect the marker call counts in Unity Profiler.

## Bake timing semantics

Generator and Builder elapsed times are accumulated around each individual iterator `MoveNext()` call. Time spent yielded back to the Editor between calls is excluded. This reports active synchronous work, not total wall-clock time for the whole bake.

Persist and prefab-save timings measure their synchronous operations directly.

Each chunk writes rows for the applicable stages to:

`NeonCity_6000.6.11f1_URP_Project/Library/NeonCityBakeProfile.csv`

CSV columns:

`chunkX, chunkZ, stage, elapsedMs, groundCalls, meshCount, gridCalls, gridElapsedMs, gridSamplesMs, gridIndicesMs`

The full-validation workflow uploads this CSV as part of the `neon-city-linux-player-and-addressables` artifact. Unity Profiler markers remain available for deeper Timeline/Hierarchy inspection when the Editor or Development Player is attached to the Profiler.

## 3×3 validation branch

Branch: `validation/neoncity-phase0-3x3-final`

The validation-only `DefaultWorldConfig.asset` is set to inclusive bounds X=-1..1 and Z=-1..1 (9 chunks). The production feature branch's config is not changed by this temporary test configuration.

The validation branch's full workflow is triggered by a commit containing `[full-validation]`. Do not merge this branch; it exists only to validate the 3×3 configuration and collect the profile CSV.

## Android baseline — Honor 7A Pro

The repository/CI environment cannot access the physical phone. No device baseline has been collected.

Required capture once the phone is connected to a machine with Unity Profiler/ADB access:

1. Build the same project revision as an Android **Development Build** with **Autoconnect Profiler** enabled. Keep the device quality tier and resolution recorded; do not silently change quality settings between runs.
2. Install and launch the build on Honor 7A Pro. Record Android version, display resolution, selected Unity quality tier, build ID and whether the device is charging.
3. Use a fixed scene, camera position, traffic configuration and player position for every run. Allow a short warm-up, then capture a stable 60-second window; repeat three times.
4. Capture CPU Usage (Main Thread, Render Thread and marker hierarchy), GPU frame time where supported, frame time/FPS, GC Alloc per frame, managed/native memory and loaded mesh memory.
5. Record device temperature at the beginning/end and note any thermal throttling. Keep background applications and battery/charging conditions consistent.
6. Save the Profiler capture and record median plus worst/95th-percentile frame time across the runs. Mark unavailable GPU counters explicitly instead of estimating them.

The `GBC.WorldMath.Ground` marker call count and `GBC.Traffic.*` samples are intended to reveal runtime call frequency/cost in this Development Player. Do not use a Development Player result as a release-build performance claim.

## Current status — 2026-12-09

- Instrumentation source changes are committed on `fix/neoncity-mobile-generation-baseline`; latest source commit `c036445b7c8d772b7d16b68441a9e90a67e9dd7a`. The capture/report protocol is in commit `21314e952e69771fbc745608dd2c77e8083bc46b`.
- Two 3×3 validation branches were created from the instrumented source; the latest is `validation/neoncity-phase0-3x3-r2` (commit `ad68a5dc8c6bdba7396746fe5d6830d75de93a76`).
- Full validation runs **48301999641** and **48302394708** failed before runner assignment: `runner_id=0`, empty runner name, and no job steps. Run 48301999641 was retried once and failed identically. This is infrastructure-blocked; Unity did not launch.
- The PR fast-feedback runs for the instrumented feature branch (**48301320392**, **48302328409**, **48302519772**) failed before runner assignment; run 48301320392 was retried and failed identically. Each failed job has `runner_id=0`, empty runner name and `steps=[]`. No Unity compile or test ran.
- No Bake CSV exists yet because Unity did not execute.
- Honor 7A Pro baseline: **BLOCKED** — no physical device/ADB/Profiler connection is available in this execution environment.

## Acceptance

Phase 0 is not DONE until Unity import/compile succeeds, the 3×3 bake produces a complete manifest/Addressables group and CSV, and the Android Development Player baseline is captured on the physical Honor 7A Pro. Instrumentation being committed is only PARTIAL progress.
