# ------------------------------------------------------------------------------------------------------
# GO-2: narrow urban house (JP_ShopHouse_03)
# ------------------------------------------------------------------------------------------------------

def jp_build_narrow_upper(asset, z0=0.0, variant="balcony", tag="Upper"):
    """Narrow-front residential floor with two small balconies or a bay window."""
    W, D = _JP_SHOP_WIDTH, _JP_SHOP_DEPTH
    height = 3.0
    base = z0 + 0.16
    wall_material = ("NC_JP_plaster_gray" if variant == "balcony"
                     else "NC_JP_plaster_warm")

    slab = asset.part(tag + "_Slab")
    slab.box(-0.10, -0.10, z0, W + 0.10, D + 0.10, z0 + 0.16,
             "NC_JP_concrete_dark")
    slab.box(-0.12, -0.12, z0 + 0.12, W + 0.12, D + 0.12, z0 + 0.17,
             "NC_JP_concrete")

    if variant == "balcony":
        windows = [win(0.92, 1.08, 2.20, 0.28),
                   win(2.50, 0.82, 1.70, 0.78),
                   win(4.08, 1.08, 2.20, 0.28)]
    elif variant == "bay":
        windows = [win(0.52, 0.62, 1.55, 0.95),
                   win(2.50, 1.90, 1.55, 0.88),
                   win(4.48, 0.62, 1.55, 0.95)]
    else:
        raise ValueError("Unknown narrow upper variant: " + variant)

    wall_part = asset.part(tag + "_Front_Wall")
    rects = wall(wall_part, wall_material, (0.0, 0.0), (1, 0), (0, -1),
                 W, 0.20, base, height - 0.16, windows)
    glass = asset.part(tag + "_Front_Glass")
    frames = asset.part(tag + "_Front_Frames")
    trim = asset.part(tag + "_Front_Trim")
    door = asset.part(tag + "_Front_Door")
    opening_fill(glass, frames, trim, door, (0.0, 0.0), (1, 0), (0, -1),
                 0.20, base, rects, "NC_JP_aluminum", "NC_JP_glass",
                 "NC_JP_concrete_dark", "NC_JP_wood_mid")
    _jp_window_details(frames, (0.0, 0.0), (1, 0), (0, -1), rects,
                       "NC_JP_aluminum", "NC_JP_concrete_dark")

    seams = asset.part(tag + "_Panel_Seams")
    for x in (1.25, 2.50, 3.75):
        seams.box(x - 0.012, -0.012, base + 0.04, x + 0.012, 0.002,
                  base + height - 0.30, "NC_JP_concrete_dark")
    for y in (2.5, 5.0, 7.5):
        seams.box(-0.014, y - 0.012, base + 0.04, -0.002, y + 0.012,
                  base + height - 0.30, "NC_JP_concrete_dark")
        seams.box(W + 0.002, y - 0.012, base + 0.04, W + 0.014, y + 0.012,
                  base + height - 0.30, "NC_JP_concrete_dark")

    # Continuous edge fins give the tall front a deliberate vertical rhythm.
    fins = asset.part(tag + "_Edge_Fins")
    fins.box(-0.03, -0.15, base, 0.05, 0.02, base + height - 0.16,
             "NC_JP_concrete_dark")
    fins.box(W - 0.05, -0.15, base, W + 0.03, 0.02, base + height - 0.16,
             "NC_JP_concrete_dark")

    if variant == "balcony":
        for side, x0, x1 in (("Left", 0.16, 1.55), ("Right", 3.45, 4.84)):
            deck = asset.part(tag + "_" + side + "_Balcony_Deck")
            deck.box(x0, -0.66, z0 + 0.16, x1, 0.04, z0 + 0.30,
                     "NC_JP_concrete")
            deck.box(x0, -0.70, z0 + 0.16, x1, -0.64, z0 + 0.42,
                     "NC_JP_steel")
            _jp_glass_railing(asset, tag + "_" + side + "_Balcony_Rail",
                              x0, x1, front_y=0.04, depth=0.70,
                              z0=z0 + 0.30, height=0.92)
        _jp_balcony_laundry(asset, tag + "_Laundry", 3.55, 4.75, -0.52,
                            z0 + 1.95)
        jp_add_ac_unit(asset, tag + "_Balcony_AC", 0.28, -0.55, z0 + 0.31,
                       0.72, 0.30)
        _jp_planter(asset, tag + "_Balcony_Planter", 4.12, -0.55,
                    z0 + 0.31, 0.40, 0.38, 0.32)

    if variant == "bay":
        sill = asset.part(tag + "_Bay_Sill")
        sill.box(1.50, -0.50, base + 0.62, 3.50, 0.03, base + 0.72,
                 "NC_JP_concrete_dark")
        sill.box(1.56, -0.48, base + 0.70, 3.44, 0.02, base + 0.76,
                 "NC_JP_aluminum")
        canopy = asset.part(tag + "_Bay_Canopy")
        canopy.box(1.48, -0.54, base + 2.38, 3.52, 0.03, base + 2.48,
                   "NC_JP_steel")
        canopy.box(1.54, -0.52, base + 2.34, 3.46, 0.02, base + 2.40,
                   "NC_JP_aluminum")
        bay_glass = asset.part(tag + "_Bay_Glass")
        bay_glass.box(1.62, -0.49, base + 0.74, 3.38, -0.455,
                      base + 2.38, "NC_JP_glass")
        bay_glass.box(1.55, -0.47, base + 0.74, 1.59, 0.02,
                      base + 2.38, "NC_JP_glass")
        bay_glass.box(3.41, -0.47, base + 0.74, 3.45, 0.02,
                      base + 2.38, "NC_JP_glass")
        bay_frames = asset.part(tag + "_Bay_Frames")
        for x in (1.58, 2.46, 3.34):
            bay_frames.box(x, -0.52, base + 0.70, x + 0.08, -0.44,
                           base + 2.42, "NC_JP_aluminum")
        for z in (base + 0.72, base + 1.62, base + 2.30):
            bay_frames.box(1.54, -0.52, z, 3.46, -0.44, z + 0.07,
                           "NC_JP_aluminum")
        for x in (1.70, 3.22):
            bay_frames.box(x, -0.42, base + 0.30, x + 0.08, -0.08,
                           base + 0.66, "NC_JP_steel")
        jp_add_ac_unit(asset, tag + "_Side_AC", W + 0.05, 7.0, z0 + 0.56,
                       0.80, 0.30)

    for side, origin, u, n, length, wins in (
        ("Left", (0.0, D), (0, -1), (-1, 0), D,
         [win(2.8, 0.55, 1.25, 1.0), win(6.8, 0.55, 1.25, 1.0)]),
        ("Right", (W, 0.0), (0, 1), (1, 0), D,
         [win(2.0, 0.55, 1.25, 1.0), win(5.2, 0.55, 1.25, 1.0),
          win(8.2, 0.55, 1.25, 1.0)]),
        ("Back", (W, D), (-1, 0), (0, 1), W,
         [win(1.5, 0.60, 1.20, 1.0), win(3.5, 0.60, 1.20, 1.0)]),
    ):
        wall_side = asset.part("%s_%s_Wall" % (tag, side))
        glass_side = asset.part("%s_%s_Glass" % (tag, side))
        frame_side = asset.part("%s_%s_Frames" % (tag, side))
        trim_side = asset.part("%s_%s_Trim" % (tag, side))
        door_side = asset.part("%s_%s_Door" % (tag, side))
        side_rects = wall(wall_side, wall_material, origin, u, n, length,
                          0.18, base, height - 0.16, wins)
        opening_fill(glass_side, frame_side, trim_side, door_side, origin, u,
                     n, 0.18, base, side_rects, "NC_JP_aluminum",
                     "NC_JP_glass", "NC_JP_concrete_dark", "NC_JP_wood_mid")
        _jp_window_details(frame_side, origin, u, n, side_rects,
                           "NC_JP_aluminum", "NC_JP_concrete_dark")

    side_ac = asset.part(tag + "_Side_AC_Platform")
    side_ac.box(W + 0.02, 6.9, z0 + 0.45, W + 0.42, 7.85, z0 + 0.55,
                "NC_JP_steel")
    vent = asset.part(tag + "_Vents")
    vent.box(W + 0.01, 4.0, z0 + 1.9, W + 0.06, 4.4, z0 + 2.2,
             "NC_JP_concrete_dark")


def jp_build_crown_roof(asset, z0=0.0, tag="Roof"):
    """Open roof terrace, rear penthouse and a light canopy crown."""
    W, D = _JP_SHOP_WIDTH, _JP_SHOP_DEPTH
    slab = asset.part(tag + "_Slab")
    slab.box(-0.06, -0.06, z0, W + 0.06, D + 0.06, z0 + 0.18,
             "NC_JP_roof_gravel")

    parapet = asset.part(tag + "_Parapet")
    parapet.box(-0.10, -0.10, z0 + 0.18, 0.04, D + 0.10, z0 + 0.62,
                "NC_JP_concrete_dark")
    parapet.box(W - 0.04, -0.10, z0 + 0.18, W + 0.10, D + 0.10, z0 + 0.62,
                "NC_JP_concrete_dark")
    parapet.box(0.04, D - 0.04, z0 + 0.18, W - 0.04, D + 0.10, z0 + 0.62,
                "NC_JP_concrete_dark")
    _jp_glass_railing(asset, tag + "_Terrace_Rail", 0.10, W - 0.10,
                      front_y=0.10, depth=0.92, z0=z0 + 0.18, height=1.0)

    deck = asset.part(tag + "_Terrace_Deck")
    deck.box(0.15, 0.15, z0 + 0.18, W - 0.15, 4.45, z0 + 0.22,
             "NC_JP_wood_light")

    # Rear penthouse: separate wall parts so its glazing and door stay readable.
    front_wall = asset.part(tag + "_Penthouse_Front_Wall")
    rects = wall(front_wall, "NC_JP_plaster_warm", (0.55, 4.45), (1, 0),
                 (0, -1), 3.90, 0.18, z0 + 0.18, 2.37,
                 [win(0.85, 0.95, 2.05, 0.0, "door"),
                  win(2.75, 0.90, 1.20, 0.75)])
    glass = asset.part(tag + "_Penthouse_Glass")
    frames = asset.part(tag + "_Penthouse_Frames")
    trim = asset.part(tag + "_Penthouse_Trim")
    door = asset.part(tag + "_Penthouse_Door")
    opening_fill(glass, frames, trim, door, (0.55, 4.45), (1, 0), (0, -1),
                 0.18, z0 + 0.18, rects, "NC_JP_aluminum",
                 "NC_JP_glass_warm", "NC_JP_concrete_dark", "NC_JP_wood_mid")
    _jp_window_details(frames, (0.55, 4.45), (1, 0), (0, -1), rects,
                       "NC_JP_aluminum", "NC_JP_concrete_dark")

    shell = asset.part(tag + "_Penthouse_Shell")
    shell.box(0.55, 4.45, z0 + 0.18, 0.73, 9.55, z0 + 2.55,
              "NC_JP_plaster_warm")
    shell.box(4.27, 4.45, z0 + 0.18, 4.45, 9.55, z0 + 2.55,
              "NC_JP_plaster_warm")
    shell.box(0.73, 9.37, z0 + 0.18, 4.27, 9.55, z0 + 2.55,
              "NC_JP_plaster_warm")
    shell.box(0.45, 4.35, z0 + 2.55, 4.55, 9.65, z0 + 2.70,
              "NC_JP_concrete_dark")

    screens = asset.part(tag + "_Penthouse_Screens")
    for x0, x1 in ((0.66, 1.18), (3.02, 3.58)):
        screens.box(x0, 4.34, z0 + 0.22, x1, 4.40, z0 + 2.30,
                    "NC_JP_wood_dark")
        for index in range(5):
            x = x0 + (x1 - x0) * (index + 0.5) / 5.0
            screens.box(x - 0.018, 4.31, z0 + 0.22, x + 0.018, 4.35,
                        z0 + 2.30, "NC_JP_wood_mid")

    canopy = asset.part(tag + "_Crown_Canopy")
    _jp_sloped_slab(canopy, 0.35, W - 0.35, 0.35, 3.30,
                    z0 + 2.62, z0 + 2.38, 0.05, "NC_JP_glass")
    for x in (0.45, W - 0.45):
        canopy.rod((x, 3.22, z0 + 0.22), (x, 3.22, z0 + 2.38), 0.035,
                   "NC_JP_steel", 7)
    canopy.box(0.35, 0.32, z0 + 2.56, W - 0.35, 0.40, z0 + 2.64,
               "NC_JP_steel")
    for x in (0.40, W - 0.40):
        canopy.rod((x, 0.36, z0 + 2.60), (x, 3.24, z0 + 2.38), 0.030,
                   "NC_JP_steel", 7)

    sign = asset.part(tag + "_Crown_Sign")
    sign.box(1.15, 0.27, z0 + 2.08, 3.85, 0.33, z0 + 2.44,
             "NC_JP_sign_cream")
    sign.box(1.15, 0.255, z0 + 2.08, 3.85, 0.27, z0 + 2.18,
             "NC_JP_shop_red")
    for index in range(4):
        x = 1.42 + index * 0.56
        sign.box(x, 0.245, z0 + 2.22, x + 0.26, 0.27, z0 + 2.38,
                 "NC_JP_brand_ink")

    mast = asset.part(tag + "_Mast")
    mast.rod((W - 0.28, 0.32, z0 + 0.22), (W - 0.28, 0.32, z0 + 3.10),
             0.022, "NC_JP_steel", 6)
    mast.box(W - 0.36, 0.24, z0 + 2.96, W - 0.20, 0.40, z0 + 3.06,
             "NC_JP_light_emissive")

    _jp_planter(asset, tag + "_Terrace_Planter_L", 0.55, 1.45, z0 + 0.22,
                0.46, 0.46, 0.40)
    _jp_planter(asset, tag + "_Terrace_Planter_R", 3.95, 1.45, z0 + 0.22,
                0.46, 0.46, 0.40)
    bench = asset.part(tag + "_Terrace_Bench")
    bench.box(1.75, 3.55, z0 + 0.62, 3.25, 4.05, z0 + 0.70,
              "NC_JP_wood_light")
    for x in (1.82, 3.10):
        bench.box(x, 3.62, z0 + 0.22, x + 0.08, 3.98, z0 + 0.62,
                  "NC_JP_steel")

    equipment = asset.part(tag + "_Equipment")
    equipment.box(3.15, 6.10, z0 + 0.18, 4.05, 6.55, z0 + 0.90,
                  "NC_JP_steel")
    equipment.box(3.20, 6.02, z0 + 0.28, 4.00, 6.08, z0 + 0.78,
                  "NC_JP_concrete_dark")
    equipment.box(0.75, 7.85, z0 + 0.18, 1.15, 8.45, z0 + 0.58,
                  "NC_JP_concrete_dark")


# ------------------------------------------------------------------------------------------------------
# GO-2: corner commercial house (JP_ShopHouse_04)
# ------------------------------------------------------------------------------------------------------

def _jp_chamfer_panel(part, a, b, z0, z1, thickness, material):
    """Solid panel on the 45-degree front-left corner cut."""
    normal = 0.7071067811865476
    inward = (normal * thickness, normal * thickness)
    bot = [(a[0], a[1], z0), (b[0], b[1], z0),
           (b[0] + inward[0], b[1] + inward[1], z0),
           (a[0] + inward[0], a[1] + inward[1], z0)]
    top = [(p[0], p[1], z1) for p in bot]
    part.prism(bot, top, material)


def jp_build_corner_ground(asset, z0=0.0, tag="Ground"):
    """Wide corner shop with a chamfered glass entrance and two-sided signage."""
    W, D = 10.0, 10.0
    base = z0 + 0.24

    foundation = asset.part(tag + "_Foundation")
    foundation.box(-0.10, -0.14, z0, W + 0.10, D + 0.10, z0 + 0.24,
                   "NC_JP_concrete_dark")
    foundation.box(-0.12, -0.16, z0, W + 0.12, D + 0.12, z0 + 0.10,
                   "NC_JP_stone_base")

    # The corner cut runs from (0, 1.70) to (1.70, 0); glass wraps it fully.
    corner_a = (0.0, 1.70)
    corner_m = (0.85, 0.85)
    corner_b = (1.70, 0.0)
    chamfer_glass = asset.part(tag + "_Corner_Chamfer_Glass")
    _jp_chamfer_panel(chamfer_glass, corner_a, corner_m, base + 0.06, 3.0,
                      0.05, "NC_JP_glass_shop")
    _jp_chamfer_panel(chamfer_glass, corner_m, corner_b, base + 0.06, 3.0,
                      0.05, "NC_JP_glass_shop")

    chamfer_frames = asset.part(tag + "_Corner_Chamfer_Frames")
    for z in (base + 0.02, base + 0.78, base + 1.72, 3.0):
        chamfer_frames.rod((corner_a[0], corner_a[1], z),
                           (corner_b[0], corner_b[1], z), 0.040,
                           "NC_JP_aluminum", 7)
    for point in (corner_a, (0.25, 1.45), corner_m,
                  (1.45, 0.25), corner_b):
        chamfer_frames.rod((point[0], point[1], base),
                           (point[0], point[1], 3.02), 0.045,
                           "NC_JP_aluminum", 7)
    # Door handle on the chamfer, deliberately offset from the centre line.
    chamfer_frames.rod((0.72, 0.72, base + 1.00),
                       (0.72, 0.72, base + 1.52), 0.022,
                       "NC_JP_steel", 7)
    chamfer_frames.rod((0.72, 0.72, base + 1.48),
                       (0.80, 0.80, base + 1.48), 0.022,
                       "NC_JP_steel", 7)

    step = asset.part(tag + "_Corner_Steps")
    step.prism([(0.06, 0.06, z0), (1.05, 0.06, z0), (0.06, 1.05, z0)],
               [(0.06, 0.06, z0 + 0.08), (1.05, 0.06, z0 + 0.08),
                (0.06, 1.05, z0 + 0.08)], "NC_JP_stone_base")
    step.prism([(0.28, 0.28, z0), (0.88, 0.28, z0), (0.28, 0.88, z0)],
               [(0.28, 0.28, z0 + 0.14), (0.88, 0.28, z0 + 0.14),
                (0.28, 0.88, z0 + 0.14)], "NC_JP_stone_base")

    # Front shop wall starts where the chamfer ends.
    front_wall = asset.part(tag + "_Front_Wall")
    front_rects = wall(front_wall, "NC_JP_plaster_gray", (1.70, 0.0), (1, 0),
                       (0, -1), W - 1.70, 0.22, base, 2.96,
                       [win(1.55, 2.50, 2.15, 0.55, "shop"),
                        win(4.25, 1.00, 2.20, 0.0, "door"),
                        win(6.55, 1.55, 1.80, 0.55, "shop")])
    front_glass = asset.part(tag + "_Front_Glass")
    front_frames = asset.part(tag + "_Front_Frames")
    front_trim = asset.part(tag + "_Front_Trim")
    front_door = asset.part(tag + "_Front_Door")
    opening_fill(front_glass, front_frames, front_trim, front_door,
                 (1.70, 0.0), (1, 0), (0, -1), 0.22, base, front_rects,
                 "NC_JP_aluminum", "NC_JP_glass_shop",
                 "NC_JP_concrete_dark", "NC_JP_wood_mid")
    _jp_window_details(front_frames, (1.70, 0.0), (1, 0), (0, -1),
                       front_rects, "NC_JP_aluminum", "NC_JP_concrete_dark")
    front_mullions = asset.part(tag + "_Front_Mullions")
    for local_x in (0.92, 1.58, 2.24):
        x = 1.70 + local_x
        front_mullions.box(x - 0.032, -0.045, base + 0.58, x + 0.032,
                           0.02, 2.70, "NC_JP_aluminum")
    front_mullions.box(2.05, -0.04, 2.62, 4.75, 0.02, 2.70,
                       "NC_JP_aluminum")

    # Left display facade, also visible from the corner approach.
    side_wall = asset.part(tag + "_Side_Wall")
    side_rects = wall(side_wall, "NC_JP_plaster_gray", (0.0, D), (0, -1),
                      (-1, 0), D - 1.70, 0.22, base, 2.96,
                      [win(1.55, 2.40, 2.10, 0.55, "shop"),
                       win(4.25, 1.00, 2.20, 0.0, "door"),
                       win(6.55, 1.50, 1.80, 0.55, "shop")])
    side_glass = asset.part(tag + "_Side_Glass")
    side_frames = asset.part(tag + "_Side_Frames")
    side_trim = asset.part(tag + "_Side_Trim")
    side_door = asset.part(tag + "_Side_Door")
    opening_fill(side_glass, side_frames, side_trim, side_door, (0.0, D),
                 (0, -1), (-1, 0), 0.22, base, side_rects,
                 "NC_JP_aluminum", "NC_JP_glass_shop",
                 "NC_JP_concrete_dark", "NC_JP_wood_mid")
    _jp_window_details(side_frames, (0.0, D), (0, -1), (-1, 0), side_rects,
                       "NC_JP_aluminum", "NC_JP_concrete_dark")

    for side, origin, u, n, length, wins in (
        ("Right", (W, 0.0), (0, 1), (1, 0), D,
         [win(2.2, 0.70, 1.30, 1.10), win(5.2, 0.70, 1.30, 1.10),
          win(7.8, 1.00, 2.20, 0.0, "door")]),
        ("Back", (W, D), (-1, 0), (0, 1), W,
         [win(2.0, 0.70, 1.30, 1.10), win(5.0, 0.90, 2.20, 0.0, "door"),
          win(7.8, 0.70, 1.30, 1.10)]),
    ):
        wall_part = asset.part("%s_%s_Wall" % (tag, side))
        glass_part = asset.part("%s_%s_Glass" % (tag, side))
        frame_part = asset.part("%s_%s_Frames" % (tag, side))
        trim_part = asset.part("%s_%s_Trim" % (tag, side))
        door_part = asset.part("%s_%s_Door" % (tag, side))
        rects = wall(wall_part, "NC_JP_plaster_gray", origin, u, n, length,
                     0.20, base, 2.96, wins)
        opening_fill(glass_part, frame_part, trim_part, door_part, origin, u,
                     n, 0.20, base, rects, "NC_JP_aluminum", "NC_JP_glass",
                     "NC_JP_concrete_dark", "NC_JP_wood_mid")
        _jp_window_details(frame_part, origin, u, n, rects,
                           "NC_JP_aluminum", "NC_JP_concrete_dark")

    # Readable interior for the corner glazing.
    interior = asset.part(tag + "_Interior")
    interior.box(0.30, 0.30, base, W - 0.30, 6.30, base + 0.07,
                 "NC_JP_interior_floor")
    interior.box(0.30, 6.12, base + 0.07, W - 0.30, 6.30, 3.0,
                 "NC_JP_interior_warm")
    interior.box(0.30, 0.30, 2.94, W - 0.30, 6.30, 3.0,
                 "NC_JP_interior_warm")
    shelves = asset.part(tag + "_Shelving")
    shelves.box(1.05, 5.72, base + 0.10, 8.75, 6.10, base + 2.58,
                "NC_JP_shop_display")
    for z in (0.52, 0.98, 1.44, 1.90, 2.36):
        shelves.box(1.00, 5.66, base + z, 8.80, 6.14, base + z + 0.05,
                    "NC_JP_wood_light")
    products = asset.part(tag + "_Products")
    palette = ("NC_JP_product_orange", "NC_JP_product_green",
               "NC_JP_product_yellow", "NC_JP_shop_red", "NC_JP_sign_white")
    for row, z in enumerate((0.58, 1.04, 1.50, 1.96, 2.42)):
        for index in range(10):
            x = 1.12 + index * 0.75
            products.box(x, 5.60, base + z, x + 0.30, 5.92,
                         base + z + 0.28,
                         palette[(row + index) % len(palette)])
    counter = asset.part(tag + "_Counter")
    counter.box(2.10, 1.55, base, 4.45, 2.35, base + 0.98,
                "NC_JP_wood_mid")
    counter.box(2.02, 1.48, base + 0.98, 4.53, 2.42, base + 1.06,
                "NC_JP_wood_light")
    counter.box(2.20, 2.28, base + 0.10, 4.35, 2.34, base + 0.86,
                "NC_JP_shop_red")
    lights = asset.part(tag + "_Pendant_Lights")
    for x, y in ((2.40, 2.55), (4.30, 2.55), (6.20, 2.55)):
        lights.rod((x, y, 2.94), (x, y, 2.30), 0.015, "NC_JP_steel", 6)
        lights.box(x - 0.18, y - 0.18, 2.18, x + 0.18, y + 0.18, 2.28,
                   "NC_JP_light_panel")

    # Continuous fascia around front, side and the 45-degree corner.
    front_sign = asset.part(tag + "_Front_Signage")
    front_sign.box(1.70, -0.28, 3.20, W, 0.0, 4.05, "NC_JP_sign_white")
    front_sign.box(1.70, -0.30, 3.20, W, -0.26, 3.42, "NC_JP_shop_red")
    for index in range(5):
        x = 2.20 + index * 0.52
        front_sign.box(x, -0.315, 3.56, x + 0.24, -0.295, 3.86,
                       "NC_JP_brand_ink")
    front_sign.ellipsoid((6.90, -0.305, 3.71), (0.20, 0.035, 0.20),
                         "NC_JP_shop_red", 12, 6)
    front_sign.ellipsoid((6.90, -0.325, 3.71), (0.07, 0.02, 0.07),
                         "NC_JP_sign_white", 10, 5)

    side_sign = asset.part(tag + "_Side_Signage")
    side_sign.box(-0.28, 1.70, 3.20, 0.0, D, 4.05, "NC_JP_sign_white")
    side_sign.box(-0.30, 1.70, 3.20, -0.26, D, 3.42, "NC_JP_shop_red")
    for index in range(5):
        y = 2.25 + index * 0.52
        side_sign.box(-0.315, y, 3.56, -0.295, y + 0.24, 3.86,
                      "NC_JP_brand_ink")

    chamfer_sign = asset.part(tag + "_Corner_Signage")
    _jp_chamfer_panel(chamfer_sign, corner_a, corner_b, 3.20, 4.05, 0.16,
                      "NC_JP_sign_white")
    _jp_chamfer_panel(chamfer_sign, corner_a, corner_b, 3.20, 3.42, 0.18,
                      "NC_JP_shop_red")
    for z in (3.56, 3.76):
        chamfer_sign.rod((0.42, 1.28, z), (0.74, 0.96, z), 0.028,
                         "NC_JP_brand_ink", 6)
        chamfer_sign.rod((0.96, 0.74, z), (1.28, 0.42, z), 0.028,
                         "NC_JP_brand_ink", 6)

    # L-shaped canopy wraps the corner and ties the two shop fronts together.
    canopy = asset.part(tag + "_Corner_Canopy")
    canopy.prism([(-0.85, -0.85, 3.10), (1.70, -0.85, 3.10),
                  (1.70, 0.0, 3.10), (0.0, 1.70, 3.10),
                  (-0.85, 1.70, 3.10)],
                 [(-0.85, -0.85, 3.28), (1.70, -0.85, 3.28),
                  (1.70, 0.0, 3.28), (0.0, 1.70, 3.28),
                  (-0.85, 1.70, 3.28)], "NC_JP_awning_red")
    canopy.box(1.70, -0.92, 3.10, W, -0.85, 3.28, "NC_JP_awning_red")
    canopy.box(-0.92, 1.70, 3.10, -0.85, D, 3.28, "NC_JP_awning_red")
    canopy.box(1.70, -0.95, 3.08, W, -0.90, 3.14, "NC_JP_steel")
    canopy.box(-0.95, 1.70, 3.08, -0.90, D, 3.14, "NC_JP_steel")

    downlights = asset.part(tag + "_Sign_Downlights")
    for x in (2.20, 4.10, 6.00, 7.90, 9.40):
        downlights.box(x - 0.09, -0.19, 3.14, x + 0.09, -0.11, 3.20,
                       "NC_JP_shop_backlit")
    for y in (2.20, 4.10, 6.00, 7.90, 9.40):
        downlights.box(-0.19, y - 0.09, 3.14, -0.11, y + 0.09, 3.20,
                       "NC_JP_shop_backlit")

    _jp_modern_blade_sign(asset, "Projecting_Shop_Sign", 1.36, -0.10,
                          z0 + 2.35, z0 + 5.55, "NC_JP_shop_red")
    side_blade = asset.part(tag + "_Side_Blade_Sign")
    side_blade.box(-0.68, 7.05, z0 + 1.95, -0.28, 7.65, z0 + 3.02,
                   "NC_JP_shop_red")
    side_blade.box(-0.71, 7.10, z0 + 2.05, -0.68, 7.60, z0 + 2.95,
                   "NC_JP_sign_cream")
    for index in range(3):
        side_blade.box(-0.72, 7.18 + index * 0.15, z0 + 2.14,
                       -0.69, 7.44 + index * 0.15, z0 + 2.30,
                       "NC_JP_brand_ink")

    _jp_planter(asset, tag + "_Planter_Front", 2.00, -0.62, z0 + 0.02)
    _jp_planter(asset, tag + "_Planter_Side", -0.62, 2.00, z0 + 0.02)
    bench = asset.part(tag + "_Side_Bench")
    bench.box(-0.78, 4.15, z0 + 0.46, -0.38, 5.55, z0 + 0.54,
              "NC_JP_wood_light")
    for y in (4.28, 5.30):
        bench.box(-0.72, y, z0 + 0.02, -0.64, y + 0.08, z0 + 0.46,
                  "NC_JP_steel")

    service = asset.part(tag + "_Service")
    service.box(-0.48, 7.20, z0 + 2.05, -0.12, 8.05, z0 + 2.53,
                "NC_JP_steel")
    service.box(-0.50, 7.28, z0 + 2.12, -0.47, 7.97, z0 + 2.46,
                "NC_JP_concrete_dark")
    conduit = asset.part(tag + "_Conduit")
    conduit.box(W - 0.10, 4.80, base, W - 0.04, 4.92, 3.05,
                "NC_JP_steel")

    jp_add_downpipe(asset, tag + "_Downpipe_Front", W - 0.12, -0.10,
                    base, 3.20)
    jp_add_downpipe(asset, tag + "_Downpipe_Side", -0.10, D - 0.12,
                    base, 3.20)


def jp_build_corner_upper(asset, z0=0.0, tag="Upper"):
    """Corner residential floor with a wrap window and a side billboard."""
    W, D = _JP_SHOP_WIDTH, _JP_SHOP_DEPTH
    height = 3.0
    base = z0 + 0.16

    slab = asset.part(tag + "_Slab")
    slab.box(-0.10, -0.10, z0, W + 0.10, D + 0.10, z0 + 0.16,
             "NC_JP_concrete_dark")
    slab.box(-0.12, -0.12, z0 + 0.12, W + 0.12, D + 0.12, z0 + 0.17,
             "NC_JP_concrete")

    front_wall = asset.part(tag + "_Front_Wall")
    front_rects = wall(front_wall, "NC_JP_plaster_gray", (0.0, 0.0), (1, 0),
                       (0, -1), W, 0.20, base, height - 0.16,
                       [win(1.25, 1.85, 2.15, 0.30),
                        win(3.85, 1.30, 1.55, 0.80)])
    front_glass = asset.part(tag + "_Front_Glass")
    front_frames = asset.part(tag + "_Front_Frames")
    front_trim = asset.part(tag + "_Front_Trim")
    front_door = asset.part(tag + "_Front_Door")
    opening_fill(front_glass, front_frames, front_trim, front_door,
                 (0.0, 0.0), (1, 0), (0, -1), 0.20, base, front_rects,
                 "NC_JP_aluminum", "NC_JP_glass", "NC_JP_concrete_dark",
                 "NC_JP_wood_mid")
    _jp_window_details(front_frames, (0.0, 0.0), (1, 0), (0, -1),
                       front_rects, "NC_JP_aluminum", "NC_JP_concrete_dark")

    # The left side is the public face of the corner building.
    side_wall = asset.part(tag + "_Side_Wall")
    side_rects = wall(side_wall, "NC_JP_plaster_gray", (0.0, D), (0, -1),
                      (-1, 0), D, 0.20, base, height - 0.16,
                      [win(8.55, 2.05, 2.15, 0.30),
                       win(1.55, 0.65, 1.25, 1.00)])
    side_glass = asset.part(tag + "_Side_Glass")
    side_frames = asset.part(tag + "_Side_Frames")
    side_trim = asset.part(tag + "_Side_Trim")
    side_door = asset.part(tag + "_Side_Door")
    opening_fill(side_glass, side_frames, side_trim, side_door, (0.0, D),
                 (0, -1), (-1, 0), 0.20, base, side_rects,
                 "NC_JP_aluminum", "NC_JP_glass", "NC_JP_concrete_dark",
                 "NC_JP_wood_mid")
    _jp_window_details(side_frames, (0.0, D), (0, -1), (-1, 0), side_rects,
                       "NC_JP_aluminum", "NC_JP_concrete_dark")

    for side, origin, u, n, length, wins in (
        ("Right", (W, 0.0), (0, 1), (1, 0), D,
         [win(2.2, 0.62, 1.35, 0.90), win(5.6, 0.62, 1.35, 0.90),
          win(8.2, 0.62, 1.35, 0.90)]),
        ("Back", (W, D), (-1, 0), (0, 1), W,
         [win(1.35, 0.68, 1.35, 0.90), win(3.65, 0.68, 1.35, 0.90)]),
    ):
        wall_part = asset.part("%s_%s_Wall" % (tag, side))
        glass_part = asset.part("%s_%s_Glass" % (tag, side))
        frame_part = asset.part("%s_%s_Frames" % (tag, side))
        trim_part = asset.part("%s_%s_Trim" % (tag, side))
        door_part = asset.part("%s_%s_Door" % (tag, side))
        rects = wall(wall_part, "NC_JP_plaster_gray", origin, u, n, length,
                     0.18, base, height - 0.16, wins)
        opening_fill(glass_part, frame_part, trim_part, door_part, origin, u,
                     n, 0.18, base, rects, "NC_JP_aluminum", "NC_JP_glass",
                     "NC_JP_concrete_dark", "NC_JP_wood_mid")
        _jp_window_details(frame_part, origin, u, n, rects,
                           "NC_JP_aluminum", "NC_JP_concrete_dark")

    # Corner column and fin make the overhang above the chamfer legible.
    corner = asset.part(tag + "_Corner_Column")
    corner.box(0.0, 0.0, base, 0.22, 0.22, base + height - 0.16,
               "NC_JP_concrete_dark")
    corner.box(-0.04, -0.04, base, 0.04, 0.04, base + height - 0.16,
               "NC_JP_aluminum")

    juliet = asset.part(tag + "_Corner_Juliet")
    juliet.box(0.32, -0.16, base + 0.72, 2.18, -0.11, base + 0.80,
               "NC_JP_aluminum")
    for index in range(8):
        x = 0.38 + index * 0.22
        juliet.box(x, -0.15, base + 0.80, x + 0.025, -0.11,
                   base + 1.55, "NC_JP_aluminum")

    # Large side billboard: the main commercial accent on the corner facade.
    board = asset.part(tag + "_Side_Billboard")
    board.box(-0.16, 3.00, base + 0.40, -0.04, 7.30, base + 2.50,
              "NC_JP_sign_cream")
    board.box(-0.19, 3.00, base + 0.40, -0.16, 7.30, base + 0.52,
              "NC_JP_steel")
    board.box(-0.19, 3.00, base + 2.38, -0.16, 7.30, base + 2.50,
              "NC_JP_steel")
    board.box(-0.20, 3.18, base + 0.68, -0.16, 6.95, base + 0.94,
              "NC_JP_brand_ink")
    board.box(-0.20, 3.18, base + 1.08, -0.16, 6.10, base + 1.20,
              "NC_JP_shop_red")
    board.ellipsoid((-0.21, 5.05, base + 1.72), (0.03, 0.46, 0.46),
                    "NC_JP_shop_red", 14, 7)
    board.box(-0.22, 4.10, base + 1.72, -0.19, 4.35, base + 1.98,
              "NC_JP_sign_white")
    board.box(-0.22, 5.70, base + 1.72, -0.19, 5.95, base + 1.98,
              "NC_JP_sign_white")

    side_blade = asset.part(tag + "_Side_Blade_Sign")
    side_blade.box(-0.62, 8.05, base + 0.95, -0.16, 8.65, base + 2.62,
                   "NC_JP_shop_red")
    side_blade.box(-0.65, 8.10, base + 1.05, -0.62, 8.60, base + 2.52,
                   "NC_JP_sign_cream")
    for index in range(3):
        side_blade.box(-0.66, 8.18 + index * 0.15, base + 1.15,
                       -0.63, 8.44 + index * 0.15, base + 1.31,
                       "NC_JP_brand_ink")

    side_ac = asset.part(tag + "_Side_AC_Platform")
    side_ac.box(-0.42, 9.00, base + 0.40, -0.16, 9.70, base + 0.48,
                "NC_JP_steel")
    jp_add_ac_unit(asset, tag + "_Side_AC", -0.38, 9.05, base + 0.48,
                   0.70, 0.30)

    seams = asset.part(tag + "_Panel_Seams")
    for y in (2.5, 5.0, 7.5):
        seams.box(-0.014, y - 0.012, base + 0.04, -0.002, y + 0.012,
                  base + height - 0.30, "NC_JP_concrete_dark")
    for x in (1.25, 2.50, 3.75):
        seams.box(x - 0.012, -0.012, base + 0.04, x + 0.012, 0.002,
                  base + height - 0.30, "NC_JP_concrete_dark")


def jp_build_corner_roof(asset, z0=0.0, tag="Roof"):
    """Corner roof terrace with a sign tower and a sloping glass canopy."""
    W, D = 10.0, 10.0
    slab = asset.part(tag + "_Slab")
    slab.box(-0.06, -0.06, z0, W + 0.06, D + 0.06, z0 + 0.18,
             "NC_JP_roof_gravel")

    parapet = asset.part(tag + "_Parapet")
    parapet.box(-0.10, -0.10, z0 + 0.18, W + 0.10, 0.06, z0 + 0.66,
                "NC_JP_concrete_dark")
    parapet.box(-0.10, D - 0.06, z0 + 0.18, W + 0.10, D + 0.10, z0 + 0.66,
                "NC_JP_concrete_dark")
    parapet.box(-0.10, 0.06, z0 + 0.18, 0.06, D - 0.06, z0 + 0.66,
                "NC_JP_concrete_dark")
    parapet.box(W - 0.06, 0.06, z0 + 0.18, W + 0.10, D - 0.06, z0 + 0.66,
                "NC_JP_concrete_dark")
    coping = asset.part(tag + "_Coping")
    coping.box(-0.13, -0.13, z0 + 0.66, W + 0.13, 0.09, z0 + 0.71,
               "NC_JP_steel")
    coping.box(-0.13, D - 0.09, z0 + 0.66, W + 0.13, D + 0.13, z0 + 0.71,
               "NC_JP_steel")
    coping.box(-0.13, 0.09, z0 + 0.66, 0.09, D - 0.09, z0 + 0.71,
               "NC_JP_steel")
    coping.box(W - 0.09, 0.09, z0 + 0.66, W + 0.13, D - 0.09, z0 + 0.71,
               "NC_JP_steel")

    # Corner sign tower is the roof's main silhouette element.
    tower = asset.part(tag + "_Corner_Sign_Tower")
    tower.box(0.24, 0.24, z0 + 0.18, 1.56, 1.06, z0 + 2.42,
              "NC_JP_steel")
    tower.box(0.30, 0.18, z0 + 0.40, 1.50, 0.24, z0 + 2.28,
              "NC_JP_sign_cream")
    tower.box(0.18, 0.30, z0 + 0.40, 0.24, 1.00, z0 + 2.28,
              "NC_JP_sign_cream")
    tower.box(0.30, 0.18, z0 + 0.40, 1.50, 0.22, z0 + 0.58,
              "NC_JP_shop_red")
    tower.box(0.18, 0.30, z0 + 0.40, 0.22, 1.00, z0 + 0.58,
              "NC_JP_shop_red")
    for index in range(3):
        z = z0 + 0.78 + index * 0.42
        tower.box(0.42, 0.155, z, 1.38, 0.18, z + 0.20,
                  "NC_JP_brand_ink")
        tower.box(0.155, 0.42, z, 0.18, 1.38, z + 0.20,
                  "NC_JP_brand_ink")
    tower.box(0.16, 0.16, z0 + 2.42, 1.64, 1.14, z0 + 2.55,
              "NC_JP_steel")

    deck = asset.part(tag + "_Terrace_Deck")
    deck.box(1.95, 0.30, z0 + 0.18, W - 0.20, 4.55, z0 + 0.22,
             "NC_JP_wood_light")

    canopy = asset.part(tag + "_Roof_Canopy")
    _jp_sloped_slab(canopy, 2.05, W - 0.25, 0.38, 3.30,
                    z0 + 2.38, z0 + 2.06, 0.05, "NC_JP_glass")
    for x in (2.20, 5.55, W - 0.40):
        canopy.rod((x, 3.20, z0 + 0.22), (x, 3.20, z0 + 2.06), 0.035,
                   "NC_JP_steel", 7)
    canopy.box(2.05, 0.34, z0 + 2.34, W - 0.25, 0.42, z0 + 2.42,
               "NC_JP_steel")
    for x in (2.10, W - 0.30):
        canopy.rod((x, 0.38, z0 + 2.38), (x, 3.24, z0 + 2.06), 0.030,
                   "NC_JP_steel", 7)

    bulkhead = asset.part(tag + "_Stair_Bulkhead")
    bulkhead.box(6.10, 5.80, z0 + 0.18, 8.55, 8.75, z0 + 2.12,
                 "NC_JP_plaster_warm")
    bulkhead.box(6.00, 5.70, z0 + 2.12, 8.65, 8.85, z0 + 2.24,
                 "NC_JP_concrete_dark")
    bulkhead.box(6.55, 5.74, z0 + 0.22, 7.65, 5.80, z0 + 1.98,
                 "NC_JP_steel")
    bulkhead.box(7.10, 5.69, z0 + 0.95, 7.18, 5.76, z0 + 1.40,
                 "NC_JP_aluminum")

    tank = asset.part(tag + "_Water_Tank")
    for x in (2.55, 3.85):
        for y in (7.55, 8.75):
            tank.rod((x, y, z0 + 0.18), (x, y, z0 + 0.55), 0.05,
                     "NC_JP_steel", 7)
    tank.box(2.40, 7.40, z0 + 0.55, 4.00, 8.90, z0 + 1.70,
             "NC_JP_steel")
    tank.box(2.38, 7.38, z0 + 0.85, 4.02, 8.92, z0 + 0.98,
             "NC_JP_aluminum")
    tank.box(2.38, 7.38, z0 + 1.32, 4.02, 8.92, z0 + 1.44,
             "NC_JP_aluminum")

    _jp_roof_ac(asset, tag + "_AC_01", 4.55, 6.10, z0 + 0.18)
    _jp_roof_ac(asset, tag + "_AC_02", 8.80, 5.20, z0 + 0.18,
                0.78, 0.40, 0.62)
    _jp_planter(asset, tag + "_Terrace_Planter", 2.30, 1.15, z0 + 0.22,
                0.46, 0.46, 0.40)

    bench = asset.part(tag + "_Terrace_Bench")
    bench.box(5.15, 0.95, z0 + 0.58, 6.65, 1.45, z0 + 0.66,
              "NC_JP_wood_light")
    for x in (5.24, 6.48):
        bench.box(x, 1.02, z0 + 0.22, x + 0.08, 1.38, z0 + 0.58,
                  "NC_JP_steel")

    vents = asset.part(tag + "_Vents")
    for x, y, height in ((4.60, 3.85, 0.90), (8.95, 8.95, 1.10),
                         (1.95, 8.95, 0.85)):
        vents.frustum("z", (x, y), z0 + 0.18, z0 + 0.18 + height,
                      0.07, 0.09, 9, "NC_JP_steel")
        vents.box(x - 0.15, y - 0.15, z0 + 0.18 + height - 0.05,
                  x + 0.15, y + 0.15, z0 + 0.18 + height + 0.03,
                  "NC_JP_concrete_dark")


def _append_module_geometry_at(module, target, prefix, dx=0.0, dy=0.0,
                               dz=0.0):
    """Copy module geometry with an explicit bay offset."""
    for part in module.parts:
        if not part.faces:
            continue
        copied = target.part(prefix + part.name)
        copied.verts = [(v[0] + dx, v[1] + dy, v[2] + dz)
                        for v in part.verts]
        copied._vmap = {
            (round(v[0], 5), round(v[1], 5), round(v[2], 5)): index
            for index, v in enumerate(copied.verts)
        }
        copied.faces = [list(face) for face in part.faces]
        copied.fmat = list(part.fmat)
        copied.mats = list(part.mats)
        copied.uvs = [[tuple(uv) for uv in face_uvs]
                      for face_uvs in part.uvs]


def _compose_corner_shop_house(name, ground, floors, roof):
    """Compose a wide corner building from a wide ground/roof and 5 m bays."""
    building = Asset(name)
    building.asset_type = "building.shop_house"
    building.pivot_type = "front_left_lot_corner"
    building.lot_size = (10.0, 10.0)
    building.front_axis = "-Y"

    _append_module_geometry(ground, building, "Ground__", 0.0)
    stack_z = ground.module_spec["moduleHeightMeters"]
    for floor_index, bays in enumerate(floors):
        floor_height = None
        for bay_index, (module, dx, label) in enumerate(bays):
            _append_module_geometry_at(
                module, building,
                "Floor_%02d_%s__" % (floor_index + 1, label),
                dx=dx, dz=stack_z
            )
            if floor_height is None:
                floor_height = module.module_spec["moduleHeightMeters"]
        if floor_height is None:
            raise ValueError("Corner shop floor has no bays")
        stack_z += floor_height

    _append_module_geometry(roof, building, "Roof__", stack_z)
    total_height = stack_z + roof.module_spec["moduleHeightMeters"]

    jp_add_downpipe(building, "Front_Downpipe_L", 0.12, -0.13,
                    0.30, stack_z)
    jp_add_downpipe(building, "Front_Downpipe_R", 9.88, -0.13,
                    0.30, stack_z)
    # A slim aluminium corner fin emphasises the overhanging corner.
    fin = building.part("Corner_Fin")
    fin.box(-0.07, -0.07, 3.00, 0.05, 0.05, stack_z, "NC_JP_aluminum")
    building.collider = (-0.10, -0.16, 0.0, 10.10, 10.10, total_height)
    return building
