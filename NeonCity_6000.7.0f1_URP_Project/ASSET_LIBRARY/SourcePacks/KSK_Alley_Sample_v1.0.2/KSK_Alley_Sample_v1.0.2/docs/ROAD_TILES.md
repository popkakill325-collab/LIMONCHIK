# K-Street Kit: Alley — Road and sidewalk tiles

The pack has 15 tiles for building the street itself: 8 road tiles (`KSK_Road_*`) and 7 sidewalk tiles (`KSK_Walk_*`). They share one cross-section, so they snap together edge to edge. This guide lists their sizes, which edges meet which, the surface heights and how to turn them. All sizes are in metres. The exact bounding-box size and triangle count of every tile are in the generated "Road & sidewalk modules" table in `README.md` and in `spec_table.md`.

## 1. Directions used in this guide

Each tile is described in its default orientation, as it comes out of the file, seen in a front view:

- **Front:** the edge nearest you. Blender −Y, +Z in the exported Y-up files.
- **Back:** the far edge. Blender +Y, −Z in the exported files.
- **Left / right:** as you see them in that front view. Blender −X / +X.

Engines with a left-handed coordinate system (Unity, Unreal) name the horizontal axes differently after import, so go by what you see in the front view rather than by the axis names.

**Turning:** tiles turn in quarter turns around the vertical axis. A quarter turn counter-clockwise, seen from above, moves an edge from front → right → back → left. Blender, Godot and glTF viewers count positive angles counter-clockwise seen from above; Unity and Unreal count them clockwise, so there +90° is the "quarter turn clockwise" column in section 5.

## 2. Cross-section and heights

**Road:** 7.6 m across: a 0.5 m concrete gutter, 6.6 m of asphalt and another 0.5 m gutter. White edge lines (0.15 m) run along both edges of the asphalt, and a double yellow centre line (two 0.12 m lines, 0.10 m apart) runs down the middle. Each stop line covers only the lane approaching the crossing, for right-hand traffic as in Korea.

**Sidewalk:** 3.0 m deep: a 0.15 m curb on the road side and 2.85 m of paving in 0.4 × 0.2 m blocks laid in a running bond.

| Surface | Height above the tile's base |
|---|---:|
| Tile base (the origin) | 0 |
| Asphalt | 0.050 |
| Gutter | 0.051 |
| Road paint | 0.053 (zebra stripes 0.054) |
| Lowered curb on the ramp tile | 0.075 |
| Top of the speed hump | 0.13 |
| Sidewalk paving | 0.17 |
| Tactile paving strip | 0.174 |
| Top of the curb | 0.18 |

Road and sidewalk tiles all have their base at 0, so they line up when they sit on the same plane. The curb then stands 0.129 m above the gutter.

**Matching the rest of the pack:** buildings, props and vehicles have their lowest point at 0. If you want the road surface at exactly 0, place every tile 0.05 lower, as the demo street does; the sidewalk top is then at 0.12. The back edge of a sidewalk is at sidewalk height, so if your lots behind the sidewalk are level with it, raise the buildings (or your lot ground) to the same height.

## 3. Edge types

| Code | Edge | Meets |
|---|---|---|
| **R** | Road end: gutter 0.5, asphalt 6.6, gutter 0.5, with the lines in the same places | Any other R edge |
| **C** | Curb line: a road edge with no opening (the long sides, and the closed sides of junctions and the dead end), or the curb side of a sidewalk tile | The other kind: road meets sidewalk |
| **W** | Sidewalk end: curb 0.15 + paving 2.85 | Any other W edge, with the curbs on the same side |
| **L** | Lot side: the back edge of a sidewalk, at sidewalk height | Your ground or lot |

## 4. The tiles

Sizes are left–right × front–back in the default orientation.

### Road tiles

| File | Size | What it is | Left | Right | Front | Back |
|---|---|---|---|---|---|---|
| `KSK_Road_Straight_01` | 4.0 × 7.6 | Straight road: asphalt, gutters, edge lines, centre line | R | R | C | C |
| `KSK_Road_Drain_01` | 4.0 × 7.6 | Straight road with a drain grate in each gutter | R | R | C | C |
| `KSK_Road_Hump_01` | 4.0 × 7.6 | Speed hump 3.6 m long (1.2 m up, 1.2 m flat, 1.2 m down), 0.08 m high, yellow and white stripes; no centre line | R | R | C | C |
| `KSK_Road_Crosswalk_01` | 8.0 × 7.6 | Zebra crossing 2.6 m wide in the middle, a stop line before it in each direction; the centre line stops 2 m before the crossing | R | R | C | C |
| `KSK_Road_Corner_01` | 7.6 × 7.6 | 90° bend from the right edge to the back edge | C | R | C | R |
| `KSK_Road_Tee_01` | 7.6 × 7.6 | T-junction: through road from left to right, branch to the back; the centre line does not run through the junction | R | R | C | R |
| `KSK_Road_Cross_01` | 7.6 × 7.6 | Crossroads; no markings inside the junction | R | R | R | R |
| `KSK_Road_End_01` | 4.0 × 7.6 | Dead end: the road comes in from the left and stops at the right; the gutter turns around the end and the lines stop 0.3 m before it | R | C | C | C |

Where a road tile has a C edge at a junction or a dead end, close it with a `KSK_Walk_Long_01` (7.6 m) turned so its curb faces the road. The corners around junction tiles take sidewalk corner pieces:

- `KSK_Road_Corner_01`: a `KSK_Walk_CornerOut_01` beyond the back-right corner (inside the bend), a `KSK_Walk_CornerIn_01` beyond the front-left corner (outside the bend).
- `KSK_Road_Tee_01`: a `KSK_Walk_CornerOut_01` beyond the back-left and back-right corners.
- `KSK_Road_Cross_01`: a `KSK_Walk_CornerOut_01` beyond each of the four corners.

### Sidewalk tiles

| File | Size | What it is | Left | Right | Front | Back |
|---|---|---|---|---|---|---|
| `KSK_Walk_Straight_01` | 4.0 × 3.0 | Curb along the front, paving behind it | W | W | C | L |
| `KSK_Walk_Half_01` | 2.0 × 3.0 | The same, 2 m long (beside the 8 m crosswalk and on short branches) | W | W | C | L |
| `KSK_Walk_Short_01` | 3.0 × 3.0 | The same, 3 m long (evens out the length next to corner pieces) | W | W | C | L |
| `KSK_Walk_Long_01` | 7.6 × 3.0 | The same, 7.6 m long (closes the side of a junction or a dead end) | W | W | C | L |
| `KSK_Walk_Ramp_01` | 4.0 × 3.0 | Lowered curb along the whole 4 m, paving sloping down to it over 0.75 m, a yellow tactile strip | W | W | C | L |
| `KSK_Walk_CornerOut_01` | 3.0 × 3.0 | Convex corner: curb along the front and left edges | C | W | C | W |
| `KSK_Walk_CornerIn_01` | 3.0 × 3.0 | Concave corner fill: paving with a small curb stone in the back-right corner and a thin border along the back edge | L | W | L | W |

The ramp's lowered curb is 0.105 m below the curb of the tiles next to it. That step is intended and matches a real curb cut.

## 5. Turning

The edge or corner named in the first column moves as shown when you turn the tile.

| Tile | Default | Quarter turn counter-clockwise | Half turn | Quarter turn clockwise |
|---|---|---|---|---|
| Straight sidewalks (`Straight`, `Half`, `Short`, `Long`, `Ramp`): curb | Front | Right | Back | Left |
| `Walk_CornerOut`: the two curb edges | Front + left | Right + front | Back + right | Left + back |
| `Walk_CornerIn`: the curb stone corner | Back-right | Back-left | Front-left | Front-right |
| `Road_Corner`: the two open arms | Right + back | Back + left | Left + front | Front + right |
| `Road_Tee`: the closed side | Front | Right | Back | Left |
| `Road_End`: the dead end | Right | Back | Left | Front |

Straight road tiles have open ends left and right; a quarter turn makes the road run front to back.

## 6. Fitting the lengths together

- Road straights are 4 m long, junction tiles 7.6 m, the crosswalk 8 m (two straights). The distance between the centres of two junction tiles is therefore 7.6 m plus a multiple of 4 m.
- **Inside a block** (between two junctions) a `Walk_CornerOut` (3 m) sits at each end. Put a `Walk_Short` (3 m) next to each one and fill the rest with 4 m pieces: `CornerOut | Short | 4 m … | Short | CornerOut`.
- **On the outside of a bend or along the closed side of a junction**, a `Walk_Long` (7.6 m) next to the junction tile brings the following pieces back in line with the road straights: `CornerIn | Long | 4 m … | Long | CornerIn`.
- **Next to the 8 m crosswalk** use `Half | Ramp | Half` where the sidewalk follows the road's 4 m steps, or `Short | Ramp` where it is offset by 3 m.
- **T-junction:** two `Walk_CornerOut` at the branch corners and one `Walk_Long` on the closed side. **Crossroads:** four `Walk_CornerOut`. **Dead end:** `Road_End`, one `Walk_Long` across the end and two `Walk_CornerIn`.
- **A short branch** made of one straight and a dead end (8 m) needs 5 m of sidewalk behind each `Walk_CornerOut`: `Short + Half`.

## 7. What you will see where tiles meet

- The steps between tiles are the ones a real street has: the curb between road and sidewalk, the lowered curb of a ramp next to its neighbours, and 3 mm where road paint ends at the entrance of a junction.
- The paving blocks are 0.4 m long, so the `Short` tile and the `CornerOut` corner end in a half block, and the pattern turns 90° on corner pieces. Real sidewalks look the same.
- The road and sidewalk surfaces are flat colours from the shared palette, like the rest of the pack.

---

## 한국어 요약

- 도로 타일 8종(`KSK_Road_*`)과 보도 타일 7종(`KSK_Walk_*`)이 같은 단면을 공유해 변끼리 맞물립니다. 방향은 정면에서 본 기준이며, 정면은 Blender −Y, 내보낸 Y-up 파일에서는 +Z입니다.
- 도로 폭은 7.6 m(배수 홈 0.5 + 아스팔트 6.6 + 배수 홈 0.5), 보도 깊이는 3.0 m(연석 0.15 + 포장 2.85)입니다. 정지선은 우측통행 기준으로 횡단보도에 들어오는 차로에만 있습니다.
- 크기: 도로 직선·배수구·방지턱·막다른 끝 4.0 × 7.6, 굽이·T자·사거리 7.6 × 7.6, 횡단보도 8.0 × 7.6, 보도 직선 4.0 × 3.0(반 길이 2.0, 짧은 것 3.0, 긴 것 7.6), 보도 모서리 3.0 × 3.0.
- 높이(타일 바닥 기준): 아스팔트 0.05, 보도 0.17, 연석 윗면 0.18, 방지턱 꼭대기 0.13, 낮춘 연석 0.075. 도로면을 높이 0에 맞추려면 타일을 0.05 내리세요(보도는 0.12가 됩니다. 데모 거리도 이렇게 놓았습니다). 건물·소품·차량은 최저점이 0이므로 보도 높이에 맞춘 대지에 놓을 때는 그만큼 올리세요.
- 변 종류: R(도로 끝, 어느 R끼리나 맞물림), C(연석선, 도로의 막힌 변과 보도 연석 변), W(보도 끝), L(대지 쪽 뒷변).
- 회전은 위에서 볼 때 반시계 90°마다 정면 → 오른쪽 → 뒤 → 왼쪽으로 돌아갑니다. Unity·Unreal은 양의 각도가 시계 방향입니다. 타일별 회전표는 5절에 있습니다.
- 길이 맞추기: 블록 안쪽은 `CornerOut | Short | 4 m … | Short | CornerOut`, 굽이 바깥·교차로 닫힌 변은 `CornerIn | Long | 4 m … | Long | CornerIn`, 8 m 횡단보도 옆은 `Half | Ramp | Half` 또는 `Short | Ramp`입니다.
