# LIMONCHIK Asset Library

Compact source library for Unity import. Each pack keeps its original folder boundary and its source licence evidence.

## Format policy

- **FBX is preferred** whenever a pack provides FBX.
- **GLB is retained only when the pack has no FBX** (currently Low Poly Japanese Town Buildings).
- Keep only the selected model format plus required textures/palettes, pack previews, licence files and useful import/scale notes.
- Remove duplicate model exports, Blender source projects, Godot demo projects, web viewers, import caches and unrelated export formats.

## Indexes

- [Pack previews and publisher galleries](PREVIEWS.md)
- [Licence summary](LICENSES/LICENSES_SUMMARY.md)
- [Third-party notices and handling](LICENSES/THIRD_PARTY_NOTICES.md)
- [Unity runtime import mapping](../Docs/SOURCE_ASSET_INTEGRATION.md)

## Unity runtime imports

The active Unity project mirrors a curated subset into `Assets/NeonCity/Art/Models`. FBX is used for the street, vegetation, vehicles and construction packs. The Japanese Town source pack has no FBX export, so its complete building models remain GLB and are imported through Unity glTFast. Source folders and licence records are left unchanged.

## Important

Keep this repository private. Several publishers allow use in a finished commercial game but prohibit redistribution of raw asset files. Do not publish this library, expose source files to players, or repackage the packs. Private repository visibility is not itself a licence grant. Restrict access to authorised LIMONCHIK collaborators and follow each publisher's terms.
