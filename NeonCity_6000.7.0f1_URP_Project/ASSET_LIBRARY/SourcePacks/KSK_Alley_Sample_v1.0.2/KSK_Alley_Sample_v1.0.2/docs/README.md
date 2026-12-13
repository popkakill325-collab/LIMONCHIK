# K-Street Kit: Alley

**Low-poly, flat-colour Korean back-alley 3D assets: shops, homes, street props, a street-food stall, modular road and sidewalk tiles and three vehicles. FBX, GLB and OBJ, one shared palette texture.**

Version 1.0.2 · [License](LICENSE.txt) · [한국어 README](README_KO.md)

This release contains **131 objects**: 15 buildings, 30 building colour variants, 15 road & sidewalk modules, 3 vehicles and 68 props.

## What this is

K-Street Kit: Alley is a set of static 3D models for a modern Korean neighbourhood: a convenience store, a snack bar (bunsik), a PC café, a karaoke building, a pharmacy, villas, a brick house, a hanok, and the street furniture around them. The details are what make it read as Korea without a photo: gas pipes climbing the wall, outdoor AC units on brackets, shutter boxes, a yellow water tank on the roof, flyers on a wall, onggi jars in a yard, a pojangmacha stall with tteokbokki and odeng.

Modular road and sidewalk tiles lay out the street itself, and a 1-ton cargo truck, a compact hatchback and a village minibus park along it. Every building also comes in two extra colour schemes: the same shape with different wall, trim and sign colours.

Everything is built in one consistent style:

- **Low-poly, flat colours, flat shading.** No texture painting and no PBR detail maps.
- **One palette texture for the whole pack.** Every object uses the same 256 × 256 palette image (16 × 16 cells) and one material (windows use one extra glass material). Recolour the pack by editing one PNG.
- **Real-world scale.** 1 unit = 1 metre. A door is about 2 m tall.
- **One mesh per object**, transforms applied, origin on the ground.
- **Triangle counts are listed for every object** in the tables below, so you can budget your scene before you buy.

"Game-ready" here means exactly this: you can drop a file into an engine and place it. It does **not** include LODs, colliders, rigs, animation, interiors, characters or a Unity/Unreal project with prefabs. The vehicles are single static meshes like everything else; their wheels are part of the mesh.

## Quick start

1. Copy `textures/` and the folder for your format (`fbx/`, `glb/` or `obj/`) into your project. Keep the two folders side by side: FBX and OBJ files point to `../textures/`.
2. Pick the format for your engine: **FBX** in Unity (the URP/Lit materials are set up on import), **GLB** in Unreal and Godot (textures embedded, materials complete; in Unreal turn *Build Nanite* off). Each route was checked in that engine; see [Engine notes](#engine-notes).
3. Place objects. Buildings sit on a ground footprint, props and vehicles stand on their base, so you can put them straight onto the ground plane (Y = 0 in the exported files). Road and sidewalk tiles also have their base at Y = 0, with the road surface 0.05 m and the sidewalk 0.17 m above it; `docs/ROAD_TILES.md` explains how they fit together.

## What is in the download

```
fbx/          one FBX per object, plus the demo street KSK_Alley_Demo_v010.fbx
glb/          one GLB per object, plus the demo street (textures embedded)
obj/          one OBJ + MTL per object
textures/     KSK_Palette.png  KSK_Palette_MR.png  KSK_Palette_E.png  KSK_palette.json
blend/bpy_v2/ editable Blender source, one .blend per object
blend/demo/   the demo street KSK_Alley_Demo_v010.blend (it links the objects from ../bpy_v2/, keep both folders together)
              demo_layout_v010.json: the position and rotation of every piece in the demo street
docs/         README (English and Korean), LICENSE.txt, spec_table.md, FORMATS.md (formats and import settings), ROAD_TILES.md (how the road tiles fit)
preview/      hero image, overview and contents sheets
MANIFEST.txt  every file with its size
```

The `.blend` files are the editable sources. They use one flat-colour material per colour instead of the palette, so you can recolour parts of an object directly in Blender.

## Conventions

| | |
|---|---|
| Scale | 1 unit = 1 m. Doors about 2.0–2.1 m, storeys about 2.8–3.0 m. FBX files are written in the FBX default unit (cm) and arrive at real size in Unity and Unreal at import scale 1 (checked in both). |
| Orientation | In Blender the front of every object faces **−Y** and **+Z** is up. FBX, GLB and OBJ are exported **Y-up** with transforms baked into the mesh, and the front faces **+Z** in those files. As imported, the front faces +Z in Unity and Godot and +Y in Unreal (whose own forward is +X). |
| Origin | See "Origin and orientation by kind" in the list below. The lowest point of every object is at ground level. |
| Road tiles | Roads are 7.6 m across, straight pieces 4 m long, sidewalks 3 m deep. Sizes, matching edges, surface heights and turning are in `docs/ROAD_TILES.md`. |
| Shading | Flat. Normals are exported. |
| Materials | `KSK_Mat_Palette` on every object. Objects with windows or vinyl have a second material, `KSK_Mat_Glass` (alpha 0.5, alpha blend). Never more than two. |
| UVs | Each face is mapped to a small square in the middle of its colour's palette cell, so colours do not bleed. UVs overlap on purpose. |
| Text on signs | Korean business words (for example 편의점, 약국) built as 3D letters. No font files are included. Houses carry no text. |
| Brands | None. No real shop names, logos or brand colour schemes. |

## The palette texture

`textures/` holds the one set of texture images used by every object:

| File | Contents |
|---|---|
| `KSK_Palette.png` | Base colour (sRGB), 256 × 256, 16 × 16 cells of 16 px. Unused cells are neutral grey, free for your own colours. |
| `KSK_Palette_MR.png` | glTF metallic-roughness layout, linear: red = 255, green = roughness, blue = metallic. |
| `KSK_Palette_E.png` | Emission colour for the few glowing materials (sign lights, bulbs). Black elsewhere. The materials use emission strength 4. |
| `KSK_palette.json` | Maps every original material name to its cell, UV, colour, roughness, metallic, transmission and emission. |

**Import settings, in any engine: nearest (point) filtering, no mipmaps, no compression.** Every face samples inside the middle third of its cell, so bilinear filtering is fine up close, but deep mip levels mix neighbouring cells. Block-compressed formats (DXT, ETC, ASTC) smear colours at the cell borders; the three images are only a few kilobytes, so leave them uncompressed. The GLB files already ask for nearest filtering.

**Recolouring:** open `KSK_Palette.png` and paint the 16 × 16 cell that `KSK_palette.json` lists for a material; every object that uses it changes.

**Format limits:** the GLB files carry the base colour, metallic-roughness and emission textures. FBX and OBJ link the base colour and emission textures only; roughness and metallic arrive as constants (a format limit), so wire `KSK_Palette_MR.png` into your material yourself or use GLB. `docs/FORMATS.md` has a table of what each format carries. Glass is a plain alpha 0.5 blend, not refraction, so it looks the same in every engine.

Palette UVs overlap, so there is no unique lightmap UV. If you bake static lighting, let your engine generate lightmap UVs on import. With dynamic lighting nothing is needed.

## Engine notes

Every note below was checked in that engine: Unity 6.3 LTS, Unreal Engine 5.8, Godot 4.7.2 and Blender 5.2. Recommended formats: FBX in Unity, GLB in Unreal and Godot.

### Unity (URP)

Checked in Unity 6.3 LTS (6000.3.27f2) with the Universal 3D template: all 131 objects load from FBX, OBJ and GLB with the triangle counts and sizes in this README, the lowest point at 0, no rotation and a scale of 1. The fronts face +Z, Unity's forward direction.

1. **FBX (recommended).** Copy `fbx/` and `textures/` into `Assets/`, side by side. Unity's default import settings (*Scale Factor 1*, *Convert Units* on) give real size, and the materials arrive ready to use as URP/Lit: `KSK_Mat_Palette` with the palette as Base Map and the emission map, and `KSK_Mat_Glass` already *Transparent* at alpha 0.5.
2. Select the three palette images and set *Filter Mode: Point*, *Generate Mip Maps* off and *Compression: None*, with *sRGB* off for `KSK_Palette_MR.png`. Unity's defaults (bilinear, mipmaps, DXT1 compression) shift the colours slightly.
3. Optional, one shared pair of materials for the whole pack: create a URP/Lit material named exactly `KSK_Mat_Palette` (Base Map = `KSK_Palette.png`, Metallic 0, Smoothness about 0.2, Emission on with `KSK_Palette_E.png` at HDR intensity 2, which is ×4 like the GLB files) and a second one named `KSK_Mat_Glass` (*Surface Type: Transparent*, the same Base Map, alpha 0.5). Select all the FBX files, open the *Materials* tab, set *Location: Use External Materials (Legacy)*, *Naming: From Model's Material*, *Search: Project-Wide* and click *Apply*. All 131 objects then use your two materials. Without this step each FBX keeps its own copies, which glow at ×1 and use Unity's default Smoothness 0.5.
4. **GLB.** Install glTFast (`com.unity.cloud.gltfast`; checked with 6.20.0) from the Package Manager and copy `glb/`. glTFast makes its own glTF materials (`Shader Graphs/glTF-pbrMetallicRoughness`) with the base colour, metallic-roughness and emission maps and transparent glass. It does not read the emission strength, so signs glow at ×1, and it filters the palette bilinearly with mipmaps instead of the nearest filtering the files ask for.
5. **OBJ** imports with URP/Lit materials and transparent glass, but without the emission map.
6. **Demo:** `KSK_Alley_Demo_v010.fbx` (or `.glb`) comes in as one model: 344 placed objects that share 152 meshes. Drag it into a scene.
7. In FBX and OBJ, Unity drops 32 zero-area triangles from each of `KSK_Bld_Bunsik_01`–`03` and `KSK_Prop_Pojangmacha_01`, so it counts 32 fewer for those four. Nothing visible changes.

The palette's metallic-roughness image is in glTF layout (green = roughness, blue = metallic), which URP's Lit shader does not read directly. Almost everything in the pack is matte, so Metallic 0 / Smoothness 0.2 is enough.

### Unreal Engine 5

Checked in Unreal Engine 5.8.4 with the Blank template and the default import settings (Interchange): all 131 objects import from GLB and FBX as one static mesh each, with the triangle counts in this README, real size in centimetres (a door is about 200 cm), Z up and the lowest point at 0. The fronts face +Y; Unreal's own forward is +X, so turn an actor −90° around Z if it should face +X.

1. **Turn Nanite off.** Unreal 5.8 builds every imported mesh as Nanite, and a Nanite mesh that uses a translucent material is drawn with its simplified fallback mesh. Every building, colour variant and vehicle and several props carry the glass material, so with Nanite on their sign letters and small parts come out broken. Untick *Build Nanite* in the import options, or select the meshes afterwards and turn *Nanite Support* off. The meshes are small enough not to need it.
2. **GLB (recommended).** *Content Browser → Import*. The materials arrive complete as instances of Unreal's glTF materials: base colour, metallic-roughness and emission maps, emission strength 4, and glass translucent at 0.5. (Unreal makes a second copy of the palette and MR images for the glass material.)
3. **FBX.** Keep `textures/` next to `fbx/` and import with *Import Uniform Scale* 1. The materials are instances of `FBXLegacyPhongSurfaceMaterial` with the palette and the emission map (×1), and the glass is translucent at opacity 0.5. FBX carries no roughness or metallic map; use GLB, or build a material that reads `KSK_Palette_MR.png` (green = roughness, blue = metallic). Unreal logs "no smoothing group information" for each FBX; the normals are imported, so the warning can be ignored.
4. **Palette textures:** Unreal imports them with mipmaps, filtering and BC compression. For exact colours set *Filter: Nearest*, *Mip Gen Settings: NoMipmaps* and *Compression Settings: UserInterface2D (RGBA)*, with *sRGB* off for the MR image (the glTF importer already turns it off).
5. **OBJ:** Unreal reads OBJ as centimetres with Y up, so the objects arrive 100× too small and lying on their backs, and the glass comes in opaque. Use GLB or FBX in Unreal.
6. **Demo:** *File → Import Into Level* with `KSK_Alley_Demo_v010.glb` places the whole street (344 objects). Importing it in the Content Browser instead makes one static mesh per placed object.
7. For baked lighting, turn on *Generate Lightmap UVs*: the palette UVs overlap.

### Godot 4

Checked with the default import settings: all 131 objects load from GLB, FBX and OBJ with the triangle counts and sizes in this README, the lowest point at 0, no rotation and a scale of 1.

1. **GLB (recommended).** Copy `glb/` into your project. Each file imports as a scene with one mesh, and the materials arrive complete: `KSK_Mat_Palette` gets albedo, metallic (blue channel) and roughness (green channel) from the palette images and emission at energy 4, and `KSK_Mat_Glass` is alpha 0.5 with *Transparency: Alpha Depth Pre-Pass*. The texture filter is already *Nearest Mipmap*.
2. Godot writes the three images embedded in each GLB out as PNG files next to it (`<name>_KSK_Palette.png`, `_KSK_Palette_E.png` and `_KSK_Palette_MR.png`). The first time they are used in 3D, it switches them to VRAM compression with mipmaps. For exact palette colours, select those PNG files, set *Compress > Mode* to *Lossless* and *Detect 3D > Compress To* to *Disabled* in the Import dock, then click *Reimport*.
3. The demo scene `KSK_Alley_Demo_v010.glb` imports as one scene: 344 placed objects that share 152 meshes. Drag it into a 3D scene.
4. **FBX.** Copy `fbx/` and `textures/` side by side. Sizes, materials and emission come in as with GLB, but roughness and metallic arrive as constants (1 and 0), and Godot does not read the glass opacity, so `KSK_Mat_Glass` comes in opaque. Give it *Transparency: Alpha* and an albedo alpha of 0.5, for example as an external material in the file's *Advanced Import Settings*.
5. **OBJ.** Copy `obj/` and `textures/` side by side. Each OBJ imports as a mesh resource: drag it into a scene or assign it to a `MeshInstance3D`. The materials come in matte (roughness 1, metallic 0) and glass at alpha 0.5. Godot does not read the emission map, so for glowing signs set *Emission* to `KSK_Palette_E.png` at energy 4.
6. FBX and OBJ use Godot's default texture filter (linear with mipmaps). Every face samples the middle of its palette cell, so the colours stay clean; set the material's *Texture Filter* to *Nearest* for exactly the GLB look.

### Blender

1. *File → Import → glTF 2.0 (.glb)* opens the objects with the palette material intact. FBX files arrive with the importer's usual 90° rotation and 0.01 scale on the object; apply transforms once.
2. To edit an object, open its `.blend` from `blend/bpy_v2/` (or *File → Append → Object*). These files use one flat-colour material per colour, not the palette.
3. Every FBX, GLB and OBJ file was re-imported into Blender 5.2 and compared with its source: triangle count, size, material count and texture links match (GLB files are also checked for ground-level origin and palette cells).

### At a glance

| Kind | Objects | Triangles per object |
|---|---:|---:|
| Buildings | 15 | 4,760 – 10,368 |
| Building colour variants | 30 | 4,760 – 10,368 |
| Road & sidewalk modules | 15 | 84 – 598 |
| Vehicles | 3 | 2,096 – 2,868 |
| Props | 68 | 56 – 2,986 |
| **Total** | **131** |  |

#### Origin and orientation by kind

| Kind | Origin |
|---|---|
| Buildings | Centre of the ground footprint (signs and awnings may overhang). Front faces −Y in Blender. |
| Building colour variants | Same as the original building. |
| Road & sidewalk modules | Centre of the tile's base. Tiles sit on a 4 m grid. |
| Vehicles | Centre of the base, on the ground. Front faces −Y in Blender. |
| Props | Centre of the base, on the ground (Z = 0). Front faces −Y in Blender. |

### Buildings — shops & services (10 objects, 4,760 – 8,084 triangles)

| File | Object | Triangles | Size W × D × H (m) |
|---|---|---:|---|
| `KSK_Bld_ConvenienceStore_01` | Convenience store | 5,608 | 6.73 × 5.97 × 4.72 |
| `KSK_Bld_Bunsik_01` | Snack bar (bunsik), 2 floors | 7,136 | 5.63 × 7.12 × 8.52 |
| `KSK_Bld_PcBang_01` | PC cafe (PC bang), 2-floor shop building | 5,568 | 6.43 × 5.88 × 8.98 |
| `KSK_Bld_Noraebang_01` | Karaoke room (noraebang), 2-floor shop building | 5,004 | 5.63 × 5.52 × 8.98 |
| `KSK_Bld_Chicken_01` | Fried-chicken shop | 4,808 | 5.13 × 6.17 × 5.20 |
| `KSK_Bld_Pharmacy_01` | Pharmacy | 4,996 | 4.23 × 5.36 × 4.73 |
| `KSK_Bld_HairSalon_01` | Hair salon | 4,760 | 4.42 × 4.96 × 5.43 |
| `KSK_Bld_ShopBlock_01` | 3-floor neighbourhood shop building (real-estate office) | 8,084 | 8.73 × 7.36 × 13.43 |
| `KSK_Bld_Laundry_01` | Dry cleaner (setakso) | 6,264 | 5.93 × 6.37 × 8.16 |
| `KSK_Bld_Supermarket_01` | Neighbourhood grocery (dongne supermarket) | 7,656 | 6.73 × 6.92 × 8.16 |

### Buildings — homes (5 objects, 9,000 – 10,368 triangles)

| File | Object | Triangles | Size W × D × H (m) |
|---|---|---:|---|
| `KSK_Bld_Villa_01` | Villa (3 floors + semi-basement) | 10,368 | 8.03 × 6.13 × 11.28 |
| `KSK_Bld_BrickHouse_01` | Red-brick detached house | 9,000 | 7.96 × 9.08 × 7.92 |
| `KSK_Bld_OneRoom_01` | Multi-unit one-room building (pilotis, 4 floors) | 10,036 | 10.08 × 7.63 × 14.08 |
| `KSK_Bld_RooftopHouse_01` | 2-floor house with a rooftop room (oktapbang) | 9,684 | 8.80 × 7.46 × 9.83 |
| `KSK_Bld_Hanok_01` | Tiled-roof house (hanok) with yard wall and gate | 9,024 | 8.79 × 8.69 × 5.68 |

### Building colour variants (30 objects, 4,760 – 10,368 triangles)

| Building | Variant files | Triangles |
|---|---|---:|
| Convenience store | `KSK_Bld_ConvenienceStore_02`, `KSK_Bld_ConvenienceStore_03` | 5,608 / 5,608 |
| Snack bar (bunsik), 2 floors | `KSK_Bld_Bunsik_02`, `KSK_Bld_Bunsik_03` | 7,136 / 7,136 |
| PC cafe (PC bang), 2-floor shop building | `KSK_Bld_PcBang_02`, `KSK_Bld_PcBang_03` | 5,568 / 5,568 |
| Karaoke room (noraebang), 2-floor shop building | `KSK_Bld_Noraebang_02`, `KSK_Bld_Noraebang_03` | 5,004 / 5,004 |
| Fried-chicken shop | `KSK_Bld_Chicken_02`, `KSK_Bld_Chicken_03` | 4,808 / 4,808 |
| Pharmacy | `KSK_Bld_Pharmacy_02`, `KSK_Bld_Pharmacy_03` | 4,996 / 4,996 |
| Hair salon | `KSK_Bld_HairSalon_02`, `KSK_Bld_HairSalon_03` | 4,760 / 4,760 |
| 3-floor neighbourhood shop building (real-estate office) | `KSK_Bld_ShopBlock_02`, `KSK_Bld_ShopBlock_03` | 8,084 / 8,084 |
| Dry cleaner (setakso) | `KSK_Bld_Laundry_02`, `KSK_Bld_Laundry_03` | 6,264 / 6,264 |
| Neighbourhood grocery (dongne supermarket) | `KSK_Bld_Supermarket_02`, `KSK_Bld_Supermarket_03` | 7,656 / 7,656 |
| Villa (3 floors + semi-basement) | `KSK_Bld_Villa_02`, `KSK_Bld_Villa_03` | 10,368 / 10,368 |
| Red-brick detached house | `KSK_Bld_BrickHouse_02`, `KSK_Bld_BrickHouse_03` | 9,000 / 9,000 |
| Multi-unit one-room building (pilotis, 4 floors) | `KSK_Bld_OneRoom_02`, `KSK_Bld_OneRoom_03` | 10,036 / 10,036 |
| 2-floor house with a rooftop room (oktapbang) | `KSK_Bld_RooftopHouse_02`, `KSK_Bld_RooftopHouse_03` | 9,684 / 9,684 |
| Tiled-roof house (hanok) with yard wall and gate | `KSK_Bld_Hanok_02`, `KSK_Bld_Hanok_03` | 9,024 / 9,024 |

Same shapes as the original building with different wall, trim and sign colours.

### Road & sidewalk modules (15 objects, 84 – 598 triangles)

| File | Object | Triangles | Size W × D × H (m) |
|---|---|---:|---|
| `KSK_Road_Straight_01` | Road, straight (4 m) | 84 | 4.00 × 7.60 × 0.05 |
| `KSK_Road_Drain_01` | Road with storm drains (4 m) | 324 | 4.00 × 7.60 × 0.06 |
| `KSK_Road_Hump_01` | Road with speed hump (4 m) | 448 | 4.00 × 7.60 × 0.13 |
| `KSK_Road_Crosswalk_01` | Road with crosswalk (8 m) | 216 | 8.00 × 7.60 × 0.05 |
| `KSK_Road_Corner_01` | Road corner (90°) | 152 | 7.60 × 7.60 × 0.05 |
| `KSK_Road_Tee_01` | T junction | 124 | 7.60 × 7.60 × 0.05 |
| `KSK_Road_Cross_01` | Crossroads | 188 | 7.60 × 7.60 × 0.05 |
| `KSK_Road_End_01` | Dead end | 96 | 4.00 × 7.60 × 0.05 |
| `KSK_Walk_Straight_01` | Sidewalk, straight (4 m) | 346 | 4.00 × 3.00 × 0.18 |
| `KSK_Walk_Short_01` | Sidewalk, short (3 m) | 276 | 3.00 × 3.00 × 0.18 |
| `KSK_Walk_Half_01` | Sidewalk, half (2 m) | 206 | 2.00 × 3.00 × 0.18 |
| `KSK_Walk_Long_01` | Sidewalk, long (6.6 m, closes a junction side) | 598 | 7.60 × 3.00 × 0.18 |
| `KSK_Walk_Ramp_01` | Sidewalk with lowered-curb ramp (4 m) | 394 | 4.00 × 3.00 × 0.17 |
| `KSK_Walk_CornerOut_01` | Sidewalk corner, rounded curb | 274 | 3.00 × 3.00 × 0.18 |
| `KSK_Walk_CornerIn_01` | Sidewalk corner, inside fill | 288 | 3.00 × 3.00 × 0.18 |

### Vehicles (3 objects, 2,096 – 2,868 triangles)

| File | Object | Triangles | Size W × D × H (m) |
|---|---|---:|---|
| `KSK_Veh_Truck1t_01` | 1-ton cargo truck | 2,852 | 2.08 × 5.13 × 2.32 |
| `KSK_Veh_Hatch_01` | Compact hatchback | 2,096 | 1.88 × 3.65 × 1.62 |
| `KSK_Veh_Minibus_01` | Village minibus | 2,868 | 2.59 × 7.47 × 3.00 |

### Props — street furniture (15 objects, 220 – 2,092 triangles)

| File | Object | Triangles | Size W × D × H (m) |
|---|---|---:|---|
| `KSK_Prop_UtilityPole_01` | Concrete utility pole | 864 | 2.90 × 0.52 × 9.00 |
| `KSK_Prop_StreetLamp_01` | Street lamp | 532 | 1.72 × 0.40 × 6.02 |
| `KSK_Prop_Hydrant_01` | Fire hydrant | 576 | 0.50 × 0.36 × 0.83 |
| `KSK_Prop_Manhole_01` | Manhole cover | 492 | 0.72 × 0.72 × 0.01 |
| `KSK_Prop_Bollard_01` | Sidewalk bollard | 272 | 0.28 × 0.28 × 0.81 |
| `KSK_Prop_Cone_01` | Traffic cone | 220 | 0.38 × 0.38 × 0.71 |
| `KSK_Prop_RecycleBins_01` | Recycling bin set | 1,096 | 1.68 × 0.58 × 1.00 |
| `KSK_Prop_StandingSign_01` | A-frame sign | 412 | 0.56 × 0.55 × 0.98 |
| `KSK_Prop_BusStop_01` | Bus stop shelter | 872 | 3.66 × 1.54 × 2.65 |
| `KSK_Prop_PayPhone_01` | Public phone booth | 694 | 1.06 × 1.06 × 2.22 |
| `KSK_Prop_Mailbox_01` | Red post box | 296 | 0.47 × 0.45 × 1.24 |
| `KSK_Prop_RoadSign_01` | Road sign | 356 | 0.66 × 0.30 × 2.38 |
| `KSK_Prop_Bicycle_01` | Bicycle | 2,092 | 1.79 × 0.60 × 1.06 |
| `KSK_Prop_BannerStand_01` | X-stand banner | 236 | 0.70 × 0.40 × 2.00 |
| `KSK_Prop_Helmet_01` | Delivery helmet | 520 | 0.30 × 0.31 × 0.29 |

### Props — pojangmacha (street-food stall) set (13 objects, 276 – 2,986 triangles)

| File | Object | Triangles | Size W × D × H (m) |
|---|---|---:|---|
| `KSK_Prop_Pojangmacha_01` | Pojangmacha street-food stall | 2,986 | 3.30 × 2.70 × 2.38 |
| `KSK_Prop_PlasticStool_01` | Plastic stool | 276 | 0.38 × 0.38 × 0.52 |
| `KSK_Prop_GasCylinder_01` | LPG gas cylinder | 704 | 0.63 × 0.41 × 0.91 |
| `KSK_Prop_DisplayCase_01` | Counter display case | 876 | 0.62 × 0.44 × 0.45 |
| `KSK_Prop_TteokbokkiTray_01` | Tteokbokki griddle tray | 916 | 0.83 × 0.57 × 0.17 |
| `KSK_Prop_OdengPot_01` | Fish-cake (odeng) pot | 1,628 | 1.02 × 0.55 × 0.40 |
| `KSK_Prop_TwigimTray_01` | Fried-snack (twigim) tray | 1,012 | 0.50 × 0.36 × 0.15 |
| `KSK_Prop_KimbapPlate_01` | Kimbap plate | 744 | 0.33 × 0.33 × 0.08 |
| `KSK_Prop_SojuBottles_01` | Soju bottles | 492 | 0.14 × 0.13 × 0.25 |
| `KSK_Prop_DeliveryScooter_01` | Delivery scooter | 1,776 | 1.80 × 0.67 × 1.34 |
| `KSK_Prop_TteokPlate_01` | Tteokbokki serving plate | 568 | 0.22 × 0.22 × 0.06 |
| `KSK_Prop_TwigimPlate_01` | Twigim serving plate | 472 | 0.22 × 0.22 × 0.06 |
| `KSK_Prop_OdengCup_01` | Odeng broth cup | 512 | 0.07 × 0.08 × 0.23 |

### Props — in front of the convenience store (5 objects, 400 – 1,072 triangles)

| File | Object | Triangles | Size W × D × H (m) |
|---|---|---:|---|
| `KSK_Prop_ParasolTable_01` | Parasol table set | 1,072 | 1.90 × 1.90 × 2.46 |
| `KSK_Prop_CoffeeMachine_01` | Coffee vending machine | 892 | 0.60 × 0.59 × 1.82 |
| `KSK_Prop_BoxPile_01` | Delivery box pile | 400 | 1.04 × 0.98 × 1.08 |
| `KSK_Prop_TrashBags_01` | Trash bags | 471 | 1.01 × 0.95 × 0.54 |
| `KSK_Prop_BeerCrate_01` | Beer crate | 424 | 0.44 × 0.34 × 0.30 |

### Props — villa alley (7 objects, 56 – 1,496 triangles)

| File | Object | Triangles | Size W × D × H (m) |
|---|---|---:|---|
| `KSK_Prop_Pyeongsang_01` | Pyeongsang (wooden platform bench) | 792 | 1.50 × 1.47 × 0.55 |
| `KSK_Prop_RubberPlanter_01` | Rubber tub planter | 562 | 1.33 × 1.26 × 0.97 |
| `KSK_Prop_CatFeeder_01` | Stray-cat feeding station | 496 | 0.58 × 0.46 × 0.51 |
| `KSK_Prop_ShoeRack_01` | Shoe rack | 1,496 | 0.62 × 0.30 × 0.86 |
| `KSK_Prop_StepStone_01` | Step stone | 56 | 0.60 × 0.40 × 0.15 |
| `KSK_Prop_FlyerWall_01` | Flyer wall | 252 | 1.30 × 0.30 × 2.03 |
| `KSK_Prop_AcUnit_01` | Outdoor AC unit | 644 | 0.86 × 0.38 × 0.68 |

### Props — dedicated to one building (28 objects, 304 – 2,904 triangles)

| File | Object | Goes with | Triangles | Size W × D × H (m) |
|---|---|---|---:|---|
| `KSK_Prop_DryingRack_01` | Laundry drying rack | `KSK_Bld_BrickHouse_01` | 684 | 1.13 × 1.02 × 1.03 |
| `KSK_Prop_YardTap_01` | Yard water tap | `KSK_Bld_BrickHouse_01` | 502 | 1.30 × 1.03 × 0.92 |
| `KSK_Prop_BriquettePile_01` | Coal briquette pile | `KSK_Bld_BrickHouse_01` | 1,148 | 0.52 × 0.41 × 0.43 |
| `KSK_Prop_RecycleSacks_01` | Recycling sacks | `KSK_Bld_BrickHouse_01` | 320 | 1.10 × 0.94 × 1.05 |
| `KSK_Prop_ParcelLocker_01` | Parcel locker | `KSK_Bld_OneRoom_01` | 1,376 | 1.44 × 0.55 × 1.85 |
| `KSK_Prop_BikeRack_01` | Bike rack | `KSK_Bld_OneRoom_01` | 704 | 1.90 × 0.57 × 0.75 |
| `KSK_Prop_BigBins_01` | Large wheelie bins | `KSK_Bld_OneRoom_01` | 560 | 1.34 × 0.76 × 1.15 |
| `KSK_Prop_EScooter_01` | Shared e-scooter | `KSK_Bld_OneRoom_01` | 956 | 0.54 × 0.85 × 1.17 |
| `KSK_Prop_StyroPlanters_01` | Styrofoam planters | `KSK_Bld_RooftopHouse_01` | 996 | 1.61 × 0.45 × 0.60 |
| `KSK_Prop_HoseReel_01` | Hose reel | `KSK_Bld_RooftopHouse_01` | 1,456 | 0.82 × 0.68 × 0.76 |
| `KSK_Prop_CampSet_01` | Camping table set | `KSK_Bld_RooftopHouse_01` | 836 | 1.53 × 1.34 × 0.90 |
| `KSK_Prop_RoofShed_01` | Rooftop storage locker | `KSK_Bld_RooftopHouse_01` | 452 | 1.28 × 0.85 × 1.86 |
| `KSK_Prop_JarSet_01` | Onggi jar stand (jangdokdae) | `KSK_Bld_Hanok_01` | 1,544 | 1.60 × 0.95 × 0.92 |
| `KSK_Prop_Millstone_01` | Millstone and mortar | `KSK_Bld_Hanok_01` | 340 | 1.30 × 0.60 × 0.87 |
| `KSK_Prop_BroomStand_01` | Broom rack | `KSK_Bld_Hanok_01` | 880 | 0.75 × 0.35 × 1.30 |
| `KSK_Prop_PotShelf_01` | Pot shelf | `KSK_Bld_Hanok_01` | 2,192 | 1.00 × 0.35 × 1.00 |
| `KSK_Prop_ListingBoard_01` | Real-estate listing board | `KSK_Bld_ShopBlock_01` | 596 | 1.14 × 0.40 × 1.57 |
| `KSK_Prop_MailboxRow_01` | Mailbox row | `KSK_Bld_ShopBlock_01` | 752 | 1.00 × 0.24 × 1.32 |
| `KSK_Prop_AcRack_01` | AC unit rack | `KSK_Bld_ShopBlock_01` | 684 | 0.94 × 0.55 × 2.00 |
| `KSK_Prop_AshtrayStand_01` | Ashtray stand | `KSK_Bld_ShopBlock_01` | 308 | 0.35 × 0.36 × 0.91 |
| `KSK_Prop_ClothesRack_01` | Clothes rail | `KSK_Bld_Laundry_01` | 644 | 1.30 × 0.51 × 1.76 |
| `KSK_Prop_LaundryBaskets_01` | Laundry baskets | `KSK_Bld_Laundry_01` | 1,048 | 1.28 × 0.67 × 0.34 |
| `KSK_Prop_BlanketBundle_01` | Blanket bundles | `KSK_Bld_Laundry_01` | 352 | 1.30 × 0.62 × 0.63 |
| `KSK_Prop_DetergentJugs_01` | Detergent jugs | `KSK_Bld_Laundry_01` | 304 | 0.66 × 0.21 × 0.51 |
| `KSK_Prop_FruitStand_01` | Fruit stand | `KSK_Bld_Supermarket_01` | 2,904 | 1.14 × 0.66 × 0.92 |
| `KSK_Prop_VegStand_01` | Vegetable stand | `KSK_Bld_Supermarket_01` | 1,168 | 1.00 × 0.75 × 0.46 |
| `KSK_Prop_DrinkCrates_01` | Drink crates | `KSK_Bld_Supermarket_01` | 1,552 | 0.96 × 0.38 × 0.60 |
| `KSK_Prop_RiceSacks_01` | Rice sacks | `KSK_Bld_Supermarket_01` | 336 | 1.54 × 0.57 × 0.60 |

## How it was made

Every mesh in this pack was built from scratch with **Blender Python (bpy) scripts**: boxes, cylinders and polygons assembled part by part, with automatic checks for floating parts, overlapping faces, sign-letter margins and scale. The palette texture is generated by script too.

AI was used in two places, and this README says so plainly:

- The scripts themselves were written with the help of an **AI coding assistant**.
- **AI image generation** was used to make concept and reference images during design. The concept images are not part of this pack.

No text-to-3D or image-to-3D model output, and no AI-generated texture, is in the files you download.

## License

Royalty-free use in games, videos, apps and other personal or commercial projects, no credit required. You may not resell, redistribute or repack the assets, or use them to train AI models. The full text is in [LICENSE.txt](LICENSE.txt); it is a plain-language licence, not legal advice.

## Version history

### 1.0.2 (2026-11-03)
- Gaps you could see through are closed. One-room building `KSK_Bld_OneRoom_01/_02/_03`: each floor's wall now reaches the band above it (a 5 cm slot ran under every band). Brick house `KSK_Bld_BrickHouse_01/_02/_03` and the rooftop room of `KSK_Bld_RooftopHouse_01/_02/_03`: the gable walls now rise to the roof (a wedge of up to 27 cm and 15 cm was open under it). PC cafe `KSK_Bld_PcBang_01/_02/_03`: the shutter box reaches the floor above (3 cm). Shop building `KSK_Bld_ShopBlock_01/_02/_03`: the two middle piers stand on the sill (10 cm).
- Enclosed balconies of the brick house and the dry cleaner `KSK_Bld_Laundry_01/_02/_03`: the windows and end panels now close the balcony (the wall behind showed through gaps of 5 to 23 cm).
- These parts floated and now touch what holds them: delivery scooter front end and windshield, bicycle cranks, pedals and kickstand, hatchback side mirrors, exhaust hoods (snack bar, dry cleaner, supermarket), rain-hood spot lamps, barber pole cap, pharmacy side-window shelves, pojangmacha gas cylinder top and plates, yard tap scoop, X-stand banner, rice sack label, rooftop locker latch, dustpan, wheelie bin handles, tteokbokki tray eggs and sauce, e-scooter brake lever, twigim tongs, helmet shell, liner and visor, hydrant top.
- Rooftop house: the satellite dish arm now matches the other buildings (it was left out of the 1.0.1 change).
- Upper floors of the snack bar, PC cafe, karaoke, dry cleaner and shop building (`KSK_Bld_Bunsik`, `PcBang`, `Noraebang`, `Laundry`, `ShopBlock`, all three colours): the floor now joins its front wall, closing a 1 cm slit that ran through the building. The front wall panels lost their bevels, so the thin lines around the upper windows are gone. On the ten shop types the back wall reaches both side walls (a 5 mm slit showed the interior at the back corners).
- Fixtures off the windows. Karaoke `KSK_Bld_Noraebang_01/_02/_03`: the side sign panel moved along the wall and no longer covers the upstairs window. One-room building: the foil pipes run between the window columns instead of over 12 windows (five pipes, was four), and three air-conditioner units moved beside them. Villa `KSK_Bld_Villa_01/_02/_03`: the entrance canopy is 15 cm lower and the stair window above it 16 cm higher, so the canopy no longer crosses the window.
- Gas meters now sit on their pipes on the snack bar, convenience store, chicken shop, pharmacy, dry cleaner, supermarket, one-room building and shop building (which also gains a header over its four meters). The hair salon pipe and the villa's side pipe had no meter and now have one.
- Air conditioners: the hair salon, pharmacy, PC cafe, karaoke and villa units gain foil lines into the wall. The four units on the shop building's side wall no longer form a 2 x 2 grid, and the two units of the dry cleaner, brick house and villa no longer stack in one column.
- Hanok `KSK_Bld_Hanok_01/_02/_03`: two stone steps lead from the yard up to the stone base (there was no way up). Cat feeder `KSK_Prop_CatFeeder_01`: the side and back panels reach the sloped roof (a wedge of 4 to 5 cm was open). Pojangmacha `KSK_Prop_Pojangmacha_01`: the tarp side and back walls reach the roof bars (20 mm).
- Triangle total 391,461 (was 391,909); the changed buildings gain or lose up to 336 triangles each, see the object table. Object names, origins, footprints and materials are unchanged, and the demo street keeps the same layout.

### 1.0.1 (2026-11-02)
- One-room building `KSK_Bld_OneRoom_01/_02/_03`: the outside steel stair is rebuilt as a switchback in two side-by-side lanes. Every step now has at least 1.9 m of clear head room (in 1.0.0 the next flight up passed 0.16 m above some steps). Also fixed on this building: the roof CCTV camera sits on its arm (it hung 14 mm below), the gas meters moved off the first-landing door and the gas branch pipes end before the doors.
- Rooftop house `KSK_Bld_RooftopHouse_01/_02/_03`: the outside stair is rebuilt the same way, and the air-conditioner unit and its pipe that hung over the stair moved to the right-hand (+X) wall.
- Chicken shop `KSK_Bld_Chicken_01/_02/_03`: the three gooseneck lamp shades sit on the ends of their arms (they floated 3 cm off).
- Fruit stand `KSK_Prop_FruitStand_01`: the top layer of fruit rests on the layer below (it floated 4 cm), so the stand is 0.92 m tall (was 0.95 m).
- Demo street `KSK_Alley_Demo_v010` replaces `_v009`: the same street with the fixed objects; four houses, the pay phone and one set of recycling bins moved by up to 1 m so the wider buildings keep clear of their neighbours.
- The new stairs stand further out on the left-hand (-X) side, so these two buildings are wider: one-room 10.08 m (was 9.23 m), rooftop house 8.80 m (was 7.84 m). Leave that much room on the -X side if you placed them tight against something.
- These parts floated 2 cm or more and now touch what holds them: shelves and goods in the convenience store, pharmacy and supermarket (the supermarket's drinks fridge is now an open cabinet with a lit back and shelves behind its glass), the villa's roof and floor bands, hair salon mirrors and curtains, shutter handles (PC room, karaoke), satellite dish arms (seven building types), bike rack hoops, hose reel, pay phone, recycling bins, standing sign, street-stall light, utility pole transformer fins, the top cabbage on the vegetable stand, truck mirrors and the minibus front bumper.
- Triangle total 391,909 (was 390,721). Object names, origins and materials are unchanged.

### 1.0.0 (2026-11-01)
- First release. See "What is in the download" and the object tables above.

## Support

Made by haroong. Questions, a problem with a file or a licence question: duscjf0098@gmail.com
