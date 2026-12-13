# K-Street Kit: Alley — Formats and import settings

How the files in this pack are set up, and the import settings that keep the flat colours clean in any engine. The full object list with triangle counts and sizes is in `README.md` and `spec_table.md`; the road and sidewalk tiles have their own guide, `ROAD_TILES.md`.

## 1. Folders

| Folder | Contents |
|---|---|
| `fbx/` | One binary FBX (version 7.4) per object, plus the demo scene. Textures are referenced from `../textures/`. |
| `glb/` | One GLB per object, plus the demo scene. The palette textures are embedded, so each GLB works on its own. |
| `obj/` | One OBJ + MTL per object. The MTL files reference `../textures/`. There is no OBJ of the demo scene. |
| `textures/` | The one palette set shared by every object: `KSK_Palette.png`, `KSK_Palette_MR.png`, `KSK_Palette_E.png` and `KSK_palette.json`. |
| `blend/` | Editable Blender sources: `bpy_v2/` holds one `.blend` per object, `demo/` the demo scene, which links the objects from `bpy_v2/` (keep the two folders together). |
| `docs/` | README (English and Korean), licence, spec table, this note and the road tile guide. |
| `preview/` | Preview images. |

Keep `textures/` next to `fbx/` and `obj/` when you copy them into a project, because those files point to `../textures/`.

## 2. Units, axes and origin

- **Units:** 1 unit = 1 metre. FBX files are written in the FBX default unit (centimetres) with a unit scale factor, so Unity and Unreal import them at real size with scale 1 (checked in Unity 6.3 and Unreal 5.8). OBJ has no unit; Unreal reads it as centimetres, so use FBX or GLB there.
- **Up axis:** FBX, GLB and OBJ are **Y-up**. The Blender sources are Z-up; on export Blender `(x, y, z)` becomes `(x, z, −y)`, and the transforms are baked into the mesh, so every object has no rotation and a scale of 1.
- **Front:** **−Y** in Blender, **+Z** in the Y-up files. As imported, the front faces +Z in Unity (its forward) and Godot, and +Y in Unreal from FBX and GLB (Unreal's forward is +X, so turn an actor −90° around Z to face it).
- **Origin:**
  - Buildings: centre of the ground footprint, at ground level. Signs and awnings may stick out past the footprint, so walls can still be placed flush against each other.
  - Props and vehicles: centre of their base, on the ground. A part that sticks out to one side can put the bounding box a few centimetres off the origin.
  - Road and sidewalk tiles: centre of the tile's base (surface heights are in `ROAD_TILES.md`).
  - The lowest point of every object is at height 0.
- **Meshes:** one mesh per object, flat shaded, normals included.

## 3. The palette texture

Every object samples the same small palette instead of having its own textures.

- `KSK_Palette.png` is 256 × 256 px: 16 × 16 cells of 16 px. One cell holds one colour. Unused cells are neutral grey, free for your own colours.
- Every face is UV-mapped to a square one third of a cell wide, centred in its colour's cell. That margin is why colours do not bleed into each other. The UVs overlap on purpose.

| File | Colour space | Contents |
|---|---|---|
| `KSK_Palette.png` | sRGB | Base colour. Alpha is 255 everywhere. |
| `KSK_Palette_MR.png` | Linear (non-colour) | glTF metallic-roughness layout: red = 255 (no occlusion), green = roughness, blue = metallic. Also works as an ORM map. |
| `KSK_Palette_E.png` | sRGB | Emission colour, meant to be used with an emission strength of 4. Only the two light colours (the fluorescent sign light and the warm bulb) are lit; every other cell is black. |
| `KSK_palette.json` | — | For every original material: its cell `[column, row]` (row 0 is the top row), UV centre, colour (hex and linear RGB), roughness, metallic, transmission, emission, whether it is glass, and a group (wall, stone, wood, metal, plastic, cloth, sign, food, glass, light, misc, demo). |

**Import settings for the three images, in any engine:**

- **Filter:** nearest (point). Bilinear also looks fine up close, because every face samples well inside its cell.
- **Mipmaps:** off, or nearest mip filtering. Deep mip levels average neighbouring cells together.
- **Compression:** none. Block compression (DXT/BC, ETC, ASTC) smears colours across cell borders, and the three images are only a few kilobytes together.
- **sRGB:** on for `KSK_Palette.png` and `KSK_Palette_E.png`, off for `KSK_Palette_MR.png`.

The GLB files already ask for nearest filtering.

**Recolouring:** look up a material's cell in `KSK_palette.json` and paint that 16 × 16 cell in `KSK_Palette.png`. Every object that uses the colour changes. FBX and OBJ read the image from `textures/`, so they pick up your edit. Each GLB carries its own embedded copy, so for GLB assign your edited image in the engine material.

## 4. Materials: never more than two per object

- **`KSK_Mat_Palette`** (slot 0) is on every object.
- **`KSK_Mat_Glass`** (slot 1) is added only where an object has glass or clear vinyl: every building and colour variant, the vehicles and the props with windows or vinyl. Road and sidewalk tiles never have it. It uses the same palette with alpha 0.5 and alpha blending. Original materials with transmission of 0.5 or more (glass, dark glass, blue glass, clear vinyl) use it; everything else is opaque.
- So the whole pack needs only two materials in your engine, and each object costs one or two draw calls.
- The `.blend` sources keep their original flat-colour materials without textures; the palette is applied only when exporting. Edit colours there if you work in Blender.

## 5. What each format carries

| | GLB | FBX | OBJ + MTL |
|---|---|---|---|
| Base colour texture | Embedded | Linked (`../textures/KSK_Palette.png`) | Linked (`map_Kd`) |
| Emission texture | Embedded, strength 4 (`KHR_materials_emissive_strength`) | Linked | Linked (`map_Ke`) |
| Metallic-roughness texture | Embedded | Not linked: roughness and metallic arrive as constants | Not linked: `Pr 0.5`, `Pm 0` |
| Glass | Alpha blend, alpha 0.5 | Opacity 0.5 | `d 0.5` |
| Demo scene included | Yes | Yes | No |

The metallic-roughness texture is missing from FBX and OBJ because of format limits. Connect `KSK_Palette_MR.png` yourself (green = roughness, blue = metallic) or use the GLB files. The MTL files write `Ks 0` (no specular colour), because some OBJ importers, Godot's among them, read `Ks` as metallic. Glass is a plain alpha blend, not refraction, so it looks the same in every engine.

## 6. Engine import settings

### Unity (URP)

Checked in Unity 6.3 LTS (6000.3.27f2), Universal 3D template, default import settings: all 131 objects load from FBX, OBJ and GLB with the listed triangle counts and sizes, the lowest point at 0, no rotation and a scale of 1, front +Z.

- **FBX (recommended):** copy `textures/` and `fbx/` into `Assets/`, side by side. The defaults (*Scale Factor 1*, *Convert Units* on) give real size. Materials arrive as URP/Lit: `KSK_Mat_Palette` with the palette as Base Map and the emission map (×1), `KSK_Mat_Glass` already *Transparent* at alpha 0.5; Smoothness is Unity's default 0.5.
- **Palette images:** Unity imports them bilinear, with mipmaps and DXT1 compression. Set them as in section 3 (*Filter Mode: Point*, *Generate Mip Maps* off, *Compression: None*, sRGB as listed).
- **One shared pair of materials (optional):** make two URP/Lit materials. `KSK_Mat_Palette`: Base Map = `KSK_Palette.png`, Metallic 0, Smoothness about 0.2, Emission = `KSK_Palette_E.png` at HDR intensity 2 (×4). `KSK_Mat_Glass`: *Surface Type: Transparent*, the same Base Map, alpha 0.5. Then select the FBX files and, in the *Materials* tab, set *Location: Use External Materials (Legacy)*, *Naming: From Model's Material*, *Search: Project-Wide* and *Apply*: every object uses the two materials and no others are created.
- **GLB:** with glTFast (`com.unity.cloud.gltfast`, checked with 6.20.0) the materials use glTFast's `Shader Graphs/glTF-pbrMetallicRoughness` with base colour, MR and emission maps and transparent glass. glTFast ignores `KHR_materials_emissive_strength` (signs glow at ×1) and the files' nearest-filter sampler (it uses bilinear with mipmaps).
- **OBJ:** URP/Lit with the palette and transparent glass (`d 0.5`); `map_Ke` is not read.
- Unity removes 32 zero-area triangles from each of `KSK_Bld_Bunsik_01`–`03` and `KSK_Prop_Pojangmacha_01` in FBX and OBJ (GLB keeps them). They are invisible.
- URP's Lit shader expects metallic in red and smoothness in alpha, so it cannot read the glTF-layout MR image directly. The pack is almost entirely matte, so Metallic 0 / Smoothness 0.2 is enough.

### Unreal Engine 5

Checked in Unreal Engine 5.8.4, Blank template, default Interchange import: GLB and FBX give one static mesh per object with the listed triangle counts, real size in centimetres, Z up, lowest point 0 and the front facing +Y.

- **Nanite:** 5.8 builds every imported mesh as Nanite, and a Nanite mesh with a translucent material is drawn with its simplified fallback mesh (27–55 % of the triangles here), which breaks sign letters and small parts on everything that has glass. Untick *Build Nanite* on import or turn *Nanite Support* off afterwards.
- **GLB (recommended):** Unreal's glTF material instances with base colour, MR and emission maps, emission strength 4 (`KHR_materials_emissive_strength`), glass translucent at 0.5 and two-sided; the MR image comes in with sRGB off.
- **FBX:** *Import Uniform Scale 1*; the files are in centimetres, so a door arrives about 200 cm tall. Materials are `FBXLegacyPhongSurfaceMaterial` instances with the palette and emission maps (×1); glass is translucent at opacity 0.5. Connect the MR image yourself (green = roughness, blue = metallic) if you need it. The "no smoothing group information" warning on import is harmless.
- **Textures:** for exact colours *Mip Gen Settings: NoMipmaps*, *Filter: Nearest*, *Compression Settings: UserInterface2D (RGBA)*; *sRGB* off for `KSK_Palette_MR.png`. The defaults are mipmapped, filtered and BC-compressed.
- **OBJ:** read as centimetres and Y-up, so objects arrive at 1/100 size lying on their backs, with opaque glass. Use GLB or FBX.
- **Demo:** *File → Import Into Level* with the demo GLB places all 344 objects; a Content Browser import makes one mesh per placed object instead.
- For baked lighting, turn on *Generate Lightmap UVs*.

### Godot 4

Checked in Godot 4.7.2 with the default import settings.

- **GLB:** the materials arrive complete: albedo, metallic (blue channel) and roughness (green channel) from the MR image, emission at energy 4, glass at alpha 0.5 with *Transparency: Alpha Depth Pre-Pass*, texture filter *Nearest Mipmap*. Godot writes each GLB's three images out as PNG files next to it and switches them to VRAM compression with mipmaps the first time they are used in 3D; for exact colours set them to *Compress: Lossless* with *Detect 3D* disabled and reimport.
- **FBX:** keep `textures/` next to `fbx/`. Base colour and emission are linked; roughness and metallic arrive as the constants 1 and 0. Godot does not read the glass opacity, so set `KSK_Mat_Glass` to *Transparency: Alpha* with albedo alpha 0.5.
- **OBJ:** imports as a mesh resource, matte (roughness 1, metallic 0). Glass alpha comes from `d 0.5`. `map_Ke` is not read, so assign the emission image yourself for glowing signs.
- **Demo:** `KSK_Alley_Demo_v010.glb` is one scene with 344 placed objects that share 152 meshes.

### Blender

- *File → Import → glTF 2.0* opens a GLB with the palette material intact.
- FBX arrives with the importer's usual 90° rotation and 0.01 scale on the object; apply the transforms once.
- To edit an object, open its `.blend` from `blend/bpy_v2/` or append the object from it.

## 7. Limits to know about

- No unique lightmap UVs: the palette UVs overlap. If you bake lighting, let your engine generate lightmap UVs on import. Dynamic lighting needs nothing.
- No LODs, colliders, rigs or animation. Every object is a single static mesh, vehicles included.
- In the demo scene the power lines are meshes. A few palette colours exist only for the demo scene (the `demo` group in `KSK_palette.json`).

---

## 한국어 요약

- **폴더:** `fbx/`(바이너리 FBX 7.4), `glb/`(텍스처 내장), `obj/`(OBJ + MTL, 데모 씬 없음), `textures/`(팔레트 3장 + `KSK_palette.json`), `blend/`(`bpy_v2/` 물체별 원본, `demo/` 데모 씬). FBX·OBJ는 `../textures/`를 참조하므로 `textures/`를 옆에 두세요.
- **단위·축:** 1 unit = 1 m. FBX·GLB·OBJ는 Y-up이고 변환이 메시에 반영되어 있습니다. 정면은 Blender −Y, 내보낸 파일에서는 +Z입니다. 원점은 건물이 바닥 면적 중심, 소품·차량이 바닥 중심, 도로·보도 타일이 타일 바닥 중심이며, 모든 물체의 최저점은 높이 0입니다.
- **팔레트:** 256 × 256, 16 px 칸 16 × 16개. 면마다 자기 색 칸 가운데 1/3 크기의 정사각형에 매핑됩니다. `_MR`은 선형(빨강 255, 초록 거칠기, 파랑 금속성), `_E`는 발광 색(세기 4)입니다.
- **임포트 설정:** Nearest 필터, 밉맵 끔, 압축 없음. sRGB는 `KSK_Palette.png`·`KSK_Palette_E.png`만 켭니다.
- **머티리얼:** 모든 물체에 `KSK_Mat_Palette`, 유리·투명 비닐이 있는 물체(건물과 색 변형 전부, 차량, 창이나 비닐이 있는 소품)에만 `KSK_Mat_Glass`(알파 0.5 블렌드)가 하나 더 있습니다.
- **포맷 차이:** GLB는 베이스 컬러·금속-거칠기·발광을 모두 내장합니다. FBX·OBJ는 베이스 컬러와 발광 텍스처만 연결되고 거칠기·금속성은 상수입니다.
- **색 바꾸기:** `KSK_palette.json`에서 칸을 찾아 `KSK_Palette.png`의 그 칸을 칠합니다. GLB는 이미지가 파일마다 내장되어 있으므로 엔진 머티리얼에 고친 이미지를 지정하세요.
- **Unity 6.3에서 확인:** FBX를 권합니다. 기본 설정으로 URP/Lit 머티리얼(팔레트·발광 맵, 투명 유리)이 들어오니 팔레트 이미지만 Point·밉맵 끔·압축 없음으로 바꾸세요. glTFast로 넣은 GLB는 자체 glTF 셰이더를 쓰고 발광 세기와 Nearest 필터를 읽지 않습니다.
- **Unreal 5.8에서 확인:** GLB를 권합니다. 임포트할 때 *Build Nanite*를 끄세요. 켜 두면 유리가 있는 메시가 단순화된 대체 메시로 그려져 간판 글자가 깨집니다. 정면은 +Y이고, OBJ는 100분의 1 크기로 누운 채 들어오니 쓰지 마세요.
- **Godot 4.7.2에서 확인:** GLB는 머티리얼이 완성된 채로 들어옵니다. FBX는 유리가 불투명하게 들어오니 `KSK_Mat_Glass`를 Transparency Alpha·알파 0.5로 바꾸세요. OBJ는 무광으로 들어오지만 발광은 읽지 않으니 직접 지정하세요.
- 엔진별 자세한 순서는 위 6절과 `README_KO.md`의 "엔진별 안내"에 있습니다.
