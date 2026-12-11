# Neon City source-art integration

## Imported production models

The active Unity project imports a curated source set from the private `ASSET_LIBRARY/SourcePacks` library into `Assets/NeonCity/Art/Models`. The source archives and their licence records remain untouched.

| Runtime group | Source pack | Imported content |
|---|---|---|
| Japanese buildings | Low Poly Japanese Town Buildings | 15 complete GLB buildings: houses, shop-houses, apartment blocks, offices, tower, warehouse and parking garage |
| Homes and vegetation | Suburb Street Starter FREE v2 | Cottage, ranch house, birch, pine, suburban street lamp, green bin, white mailbox and mint hatchback |
| Urban props | City Street Props FREE v2 | Bench, hydrant, mailbox, trash can, bus-stop sign, planter, street lamp and round tree; industrial district uses the dumpster model |
| Construction | Low Poly Construction | Container |
| Parked vehicles | Free Low Poly Vehicles Pack by Rgsdev | Hatchback, sedan, SUV and van; selected by the generator variant index |

The Japanese Town pack has no FBX export, so its original GLB models are retained. The other selected categories use FBX. The Japanese palette folder is mirrored at `Art/Models/palette` to preserve the original GLB-relative texture paths.

## Runtime placement

- Building model selection is deterministic by district, height class and generator variant index.
- Imported renderer bounds define the building footprint and ground alignment.
- The model keeps its authored proportions and is uniformly scaled to fit the lot footprint. Its source-authored height controls the visible silhouette.
- Building collision is a separate, invisible combined mesh based on the imported model bounds. It is not rendered as a proxy building.
- Trees and supported street props are spawned from imported models. No procedural box fallback is generated.
- Missing visual models are skipped with a one-time warning rather than fabricated from primitive boxes.

## Unsupported procedural prop types

The current source library has no matching model for `PhoneBox`, `Fountain` or `TrafficLight`. These three decorative prop kinds are intentionally omitted by this pass. They are not replaced with primitive geometry.

## HLOD / distance quality

The previous generated box HLOD for buildings, trees and props was removed because it represented the city with substitute box geometry. This pass does not yet bind the source pack's separate LOD GLB variants into runtime LODGroups. Distant buildings therefore use their imported source model until a real authored LOD mapping is added and validated. No performance claim is made for this change.

## Import and validation

The project pins Unity glTFast `com.unity.cloud.gltfast` 6.21.0 for GLB import. FBX palettes are attached to imported materials through an Editor `AssetPostprocessor` and converted to URP Lit materials. Palette textures use point filtering.

District overrides use Suburb Street props in the Suburban district and the dumpster model in Industrial; all other districts inherit the shared City Street Props set unless a matching source model is absent.

Editor commands:
- `Neon City > Configure Source Art` binds the imported model references to `DefaultWorldConfig.asset`.
- `Neon City > Validate Source Art` checks the required model and palette imports.
- `Neon City > Reimport Source Models and Palette Materials` reimports the FBX models after palette texture changes.

## Cleanup performed

The stale `Assets/NeonCity/BakedCity/Content` tree was removed. It contained 7,852 tracked generated chunk/prefab/mesh files but no current manifest in `DefaultWorldConfig`. The stale nine-entry `NeonCity Baked Chunks` Addressables group was cleared. The next Editor Bake must create a fresh manifest/content set from the configured source models.

## Verification status

Git tree and source mapping were statically inspected. Unity package resolution, FBX/GLB import, material appearance, model bounds, new Bake output, Addressables build, PlayMode and runtime LOD behaviour have not yet been executed. Keep this branch out of main until those gates pass.
