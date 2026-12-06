# Neon City CI Repair Plan

**Status:** implementation in progress  
**Target branch:** `main` (explicitly approved by the repository owner)  
**Baseline commit:** `717323bd212d2f2d30e8f0ed824c18acc0132bec`  
**Unity:** `6000.6.11f1` · URP · Addressables `2.11.2`

## Scope

Repair the confirmed gameplay PlayMode failure, the Addressables dependency-bundle explosion, and the cached-bake integrity gap. Preserve the existing runtime streaming contract and the current gameplay assertions. Do not remove tests, weaken assertions, or convert all shared dependencies into one global bundle.

## Evidence at baseline

The full-validation artifact for run [47656513040](https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47656513040) showed:

- EditMode: 25/25 passed.
- PlayMode: 1/2 passed.
- The failing test was `GameplayBootSpawnsPlayerCarAndTrafficFromBakedCity`; its failure was `The player car must have its Input System PlayerInput component. Expected: not null. But was: null`.
- The test used `gameplay.Car.GetComponent<PlayerInput>()`.
- The configured player prefab is `Assets/Ezereal Assets/Ezereal Car Controller/Prefabs/Electric Truck - Ready To Drive.prefab`. Its serialized hierarchy contains a `PlayerInput` on the child GameObject `Ezereal Car Controller`, not on the prefab root. Its default action map is `Car`, and the referenced Input Actions asset contains `Accelerate`.
- The build layout contained 11,950 bundles: 11,724 in `NeonCity Shared Assets` and 225 chunk bundles. The shared group contained 11,724 assets (11,592 `.asset` and 132 `.mat`), almost all generated under per-chunk `Assets/NeonCity/BakedCity/Content/Chunk_<coords>_<hash>/Meshes` and `/Materials` folders.
- `CollectSharedDependencyGuids` was passed `Assets/NeonCity/BakedCity/Content` but excluded `Content/Chunks/` and `Content/Meshes/`; those prefixes do not match the actual generated layout.
- `LoadAndValidateCachedBake` validated that each cached `ChunkView.contentHash` was non-empty, but did not compare it with the corresponding `BakedChunkEntry.contentHash`.

The two earlier generator/FBX import failures are separate from the PlayMode failure. Their exact cause is not established by the available logs and must not be guessed.

## Implementation plan

### 1. Player vehicle Input System contract

- Change the PlayMode test to resolve `PlayerInput` from the spawned vehicle hierarchy, including inactive children where appropriate.
- Keep the action asset, enabled action map, `Accelerate` binding and actual forward movement assertions intact.
- Do not add a duplicate component to the prefab or alter the vendor controller unless new evidence proves the prefab is defective.

**Acceptance:** the packed PlayMode test verifies the actual child `PlayerInput`, reads the `Accelerate` action, and confirms that keyboard input moves the player vehicle.

### 2. Addressables dependency classification

- Exclude generated per-chunk content by its actual folder layout under `Content/Chunk_*`.
- Collect dependencies per prefab, de-duplicate each prefab's dependency list, and count how many distinct chunk prefabs use each external dependency.
- Promote only external dependencies referenced by more than one chunk prefab into `NeonCity Shared Assets`.
- Leave chunk-local generated meshes/materials and external dependencies used by only one chunk out of the shared group; Unity can package those dependencies with the referencing chunk.
- Preserve the existing chunk group packing mode and the existing shared group packing mode. Do not use a single PackTogether bundle as a shortcut.
- Add an EditMode regression test that creates two temporary chunk prefabs with local generated assets, one dependency shared by both prefabs, and one external dependency used by only one prefab. Assert that only the truly shared external dependency is returned.
- Confirm that bake cleanup removes obsolete entries left by the old classification.

**Acceptance:** the regression test proves the classification rule; a fresh 225-chunk bake and Build Layout show that generated chunk assets are no longer emitted as thousands of shared dependency bundles. Record the measured bundle count and sizes rather than assuming a target.

### 3. Cached bake content-hash integrity

- Compare each cached prefab's `ChunkView.contentHash` against the matching manifest entry's `contentHash` using ordinal equality.
- Reject a cache entry with an empty manifest hash, an empty prefab hash, or a mismatch so the CI pipeline falls back to a fresh deterministic bake.
- Add focused tests for exact match, mismatch, and missing expected hash.

**Acceptance:** a stale prefab cannot pass cache validation merely because it has a non-empty hash.

### 4. Separate FBX import failures

- Revisit runs 47553763528 and 47549995217 after the three confirmed issues are fixed.
- Inspect the workflow and Unity import/collider validation path for those runs.
- Keep this issue separate unless new logs demonstrate a shared cause.

## Verification gates

1. Run the focused EditMode regression tests.
2. Run the full EditMode suite.
3. Run packed PlayMode tests against freshly built Addressables.
4. Inspect the new Build Layout: bundle count, group membership, chunk dependencies, and bundle sizes.
5. Confirm the full Linux Player build succeeds.
6. Re-run the relevant FBX generator/import validation when its failure path can be reproduced.
7. Update this document with exact commit SHAs, workflow run links, test counts, bundle metrics, and any unresolved limitations.

## Safety constraints

- Work only on the approved `main` branch; do not rewrite history.
- Keep every code change narrowly scoped to the findings above.
- Do not disable tests or reduce assertions to obtain a green CI result.
- Do not claim a fix is complete without fresh GitHub Actions evidence.
- If a change fails verification, return to root-cause analysis before attempting another fix.

## Work log

### Initial investigation

- Confirmed baseline `main` HEAD: `717323bd212d2f2d30e8f0ed824c18acc0132bec`.
- Confirmed the PlayerInput component exists on a child of the configured player prefab; the test's root-only lookup is incorrect.
- Confirmed the Addressables path-prefix mismatch and the 11,724-entry shared-group bundle explosion.
- Confirmed the missing cached content-hash equality check.
- No code or asset changes had been made when this plan was written.


### Implementation committed

- `bb6d02e` — added this repair plan and baseline evidence.
- `c3e7172` — added EditMode regression coverage for shared-dependency classification and manifest/prefab content-hash equality.
- `8af17be` — corrected the PlayMode lookup to search the player prefab hierarchy, restricted shared Addressables promotion to external dependencies used by multiple chunk prefabs, and enforced manifest/prefab content-hash equality during cache validation.
- The shared-dependency collector now excludes the actual `Content/Chunk_*` folder layout and counts each GUID once per prefab. Unique external dependencies are no longer promoted to the global shared group.

### Verification status — blocked by GitHub runner allocation

The following full-validation runs were created for the two implementation commits:

- [Run 47675100386](https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47675100386) — failed before any runner was assigned.
- [Run 47675184648](https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47675184648) — first attempt and retry both failed before any runner was assigned.

For both runs, the job API reported `runner_id: 0`, an empty runner name, and `steps: []`. The job-log endpoint returned `404 BlobNotFound`; no Unity editor, bake, build, EditMode or PlayMode step ran. This is an infrastructure/runner-allocation failure, not evidence that the source changes passed or failed compilation.

**Not yet verified:** Unity compilation, the new EditMode regression tests, packed PlayMode, a fresh 225-chunk bake, Addressables Build Layout metrics, Linux Player build, and the separate FBX import failures.

**Current repository HEAD:** `8af17be9ef77a24d7d505b943102fd46750648f1` on `main`.

### Self-review

- Reviewed the complete three-commit diff against the plan.
- Confirmed the PlayMode assertion still checks the real Input Actions asset, active `Car` action map, `Accelerate` action and actual vehicle movement; only component lookup now matches the prefab hierarchy.
- Confirmed unique chunk-generated mesh/material dependencies are excluded by their actual content folder and only GUIDs referenced by multiple chunk prefabs are promoted.
- Confirmed cache validation compares hashes with ordinal equality before accepting the cached prefab.
- No changes were made to the player prefab, runtime streaming algorithm, bundle packing modes, tests' expected behavior, or build workflow.
- Review limitation: no independent reviewer/subagent was available in this session; this was an author self-review. Fresh CI execution remains the required final gate.


### Additional source review — compile guard and runner isolation

A follow-up source review found and corrected an invalid C# character literal in the path normalization code. The separator normalization must use the single-character backslash literal `'\\'`; a multi-character literal would stop compilation before the Unity tests ran.

The cache hash tests now call `ChunkView.HasMatchingContentHash` directly and also cover a missing prefab hash. This removes reflection from a public runtime contract test.

A minimal [runner probe workflow](../.github/workflows/runner-probe.yml) has been added. It contains only one no-checkout shell step on `ubuntu-latest` and `windows-latest`. It isolates GitHub hosted-runner allocation from Unity, Docker, GameCI, project secrets, and repository build steps.

### External runner investigation

- GitHub Status reported all systems operational on 6 December 2026, with no incident listed for that date. Its history lists a GitHub Actions incident on 4 December as resolved.
- GitHub Community discussions from 4 December and November describe the same signature seen here: private repository, `runner_id: 0`, blank runner name, zero steps, no logs, immediate job failure, and reruns that do not help. This is evidence of a hosted-runner dispatch class of failure, not proof of the cause in this repository.
- GitHub's official billing documentation confirms that private repositories draw hosted-runner usage from the owner's monthly included compute allowance, with additional usage subject to billing. The owner must check the billing account's current included usage and Actions budget/spending limit; this information is not exposed by the repository-content connection.

Useful references:
- [GitHub Status](https://www.githubstatus.com/)
- [GitHub Actions billing and usage](https://docs.github.com/en/actions/concepts/billing-and-usage)
- [GitHub Community: runner allocation failure, 4 December 2026](https://github.com/orgs/community/discussions/214765)

**Current verification gate remains blocked** until the independent runner probe or the full validation workflow actually obtains a runner and executes at least one step.
