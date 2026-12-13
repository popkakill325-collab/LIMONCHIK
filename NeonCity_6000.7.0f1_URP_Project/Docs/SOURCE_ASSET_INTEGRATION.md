# Source asset catalog and integration

## Source of truth

The original source packs remain preserved under:

- `ASSET_LIBRARY/SourcePacks/LowPolyJapaneseTownBuildings_GLB_v1.2.1 (1)`
- `ASSET_LIBRARY/SourcePacks/Suburb_Street_Starter_FREE_v2`
- `ASSET_LIBRARY/SourcePacks/City_Street_Props_FREE_v2`
- `ASSET_LIBRARY/SourcePacks/Free Shrubs Flowers and Mushrooms 3D Low Poly Pack`
- `ASSET_LIBRARY/SourcePacks/Free Low Poly Vehicles Pack by Rgsdev`
- `ASSET_LIBRARY/SourcePacks/KSK_Alley_Sample_v1.0.2`
- `ASSET_LIBRARY/SourcePacks/Low Poly Construction`

Do not edit or flatten the source packs. The editor setup copies a curated, runtime-ready selection into `Assets/NeonCity/Art/Models` with each pack's own subfolders and texture files. That generated import folder is ignored by Git because it can be rebuilt from the preserved source library. It is not a second hand-maintained asset library.

## Runtime catalog

`NeonCitySourceAssetSetup` rebuilds the local import folder when the catalog version changes, refreshes the AssetDatabase, reimports FBX models after palette textures are available, and assigns the resulting prefabs to `DefaultWorldConfig`.

The curated local catalog imports 175 model files across seven source groups. The catalog provides:

- Japanese town architecture: the pack's 57 base-model, colour-variant, modular and prop GLBs are imported as a group. Building pools use low-rise houses, wooden apartments, shop houses, kanban shops, danchi blocks, 5F/10F apartments, tower apartments, offices, tenant buildings, pencil buildings, warehouse/workshops and parking garages, including authored A/B/C colour variants where available.
- Modular mansion and danchi ground/floor/roof pieces.
- Suburban houses, fences/hedges, birch and pine trees, street lamps, mailboxes and bins.
- City street props: barriers, benches, bicycles, bike racks, bollards, bus-stop signs, dumpsters, hydrants, lamps, mailboxes, news boxes, parking meters, planters, stop signs, street lamps, trash cans and round trees.
- Vegetation: five bushes, six flowers, two grass clumps, four mushrooms and three stone/rock variants.
- Twenty-one individual parked/service-vehicle models from the CC0 vehicle pack (the aggregate `All vehicles.fbx` is deliberately not imported). Eleven conventional models (hatchback, limousine, muscle cars, pickup, roadster, SUV, sedan, sports car, taxi and van) are separately assigned to `NeonCityGameplayConfig.trafficPrefabs`; emergency, bus and heavy utility variants are kept out of ordinary moving traffic.
- KSK alley storefront and small street details.
- A curated industrial/construction group: barrels, barriers, bins, boxes, cones, container, crane, fences, fuel tanks, gas tanks, ladders, pallet, pipes, scaffolding, skip, spools, wheelbarrow and work lights.

The shared pools are grouped by use. `DistrictAssetSet` assigns distinct tall/low building and storefront pools to Downtown, Residential, Commercial, Industrial, GreenBelt and Suburban districts. Tree selection uses explicit species pools and stable variant indices. Street furniture and ground cover use typed `PropPrefabVariants` pools; parked cars use their own vehicle pool.

Unsupported `PhoneBox`, `Fountain` and `TrafficLight` placeholder slots were removed from the prop contract. Plazas use authored planters and seating; parks, meadows and forests receive real ground-cover models; industrial yards receive authored worksite objects. No missing slot is silently filled with box geometry.

## Materials and texture import

- Japanese Town GLBs embed their textures. The GLB files are imported by glTFast as self-contained assets; the generated GameObjects retain the embedded PBR material/texture references.
- City Street and Suburb Street FBX materials use their matching `T_DS_Palette` and emission palettes. Palette textures use point filtering and no mipmaps.
- KSK Alley FBX materials use `KSK_Palette`, `KSK_Palette_E` and `KSK_Palette_MR`.
- Vegetation imports retain its source material and use the pack's `Ekfs_bush_map` where referenced.
- The FBX postprocessor targets URP Lit, preserves material base colours and supported base/emission/metallic/normal maps, and enables GPU instancing.
- FBX models are reimported after palette textures have been imported so that the postprocessor can resolve the texture assets rather than relying on import order.

## Commands and validation

After the first Unity editor import completes:

- `Neon City > Configure Source Art` reassigns the catalog to `DefaultWorldConfig`.
- `Neon City > Rebuild Source Art Catalog` removes and reconstructs the generated local model import folder from `ASSET_LIBRARY`.
- `Neon City > Reimport Source Models and Palette Materials` forces a fresh model import and material pass.
- `Neon City > Validate Source Art` checks minimum pool sizes, missing prefab references, renderer materials, and that a Japanese GLB retains texture references.

The source-art selection EditMode tests exercise per-district building pools, house/storefront selection, tree species/variant selection, prop variants and district overrides.

## Runtime and remaining validation

The generator selects model variants deterministically from the world/chunk RNG streams. `ChunkBuilder` instantiates or spatially batches the selected imported prefab meshes and releases generated chunk meshes on unload.

Unity editor import, visual palette/material inspection, model front-axis and bounds review, EditMode/PlayMode execution, Player build, and Android profiling must still be run in Unity. The repository automation runner has previously failed before starting any workflow steps, so code changes alone are not reported as successful Unity validation.
