# ======================================================================================================
# GO-1: JAPANESE SHOP-HOUSE — independent modular architecture
# ======================================================================================================
# Two genuinely different typologies share one 5 x 10 m lot:
#   * JP_ShopHouse_01 — four-storey contemporary mixed-use building, flat roof.
#   * JP_ShopHouse_02 — two-storey timber shop-house, deep tiled gable roof.
# Facades, side walls, storefronts, window bays, balconies and roofs are built as
# separate named parts and exportable modules, not one fused procedural shell.

_JP_SHOP_WIDTH = 5.0
_JP_SHOP_DEPTH = 10.0


def _jp_ab(part, origin, u, n, a0, a1, b0, b1, za, zb, material):
    """Box in facade coordinates: a along u, b inward along -n."""
    d = (-n[0], -n[1])
    p0 = (origin[0] + a0 * u[0] + b0 * d[0], origin[1] + a0 * u[1] + b0 * d[1])
    p1 = (origin[0] + a1 * u[0] + b1 * d[0], origin[1] + a1 * u[1] + b1 * d[1])
    part.box(min(p0[0], p1[0]), min(p0[1], p1[1]), za,
             max(p0[0], p1[0]), max(p0[1], p1[1]), zb, material)


def _jp_window_details(part, origin, u, n, rects, frame_mat="NC_JP_aluminum",
                       trim_mat="NC_JP_concrete_dark", reveal_mat=None,
                       sill_depth=0.11, reveals=True):
    """Projecting sills, headers and mullions layered over a window opening."""
    reveal_mat = reveal_mat or frame_mat
    for a0, a1, zs, ze, kind in rects:
        if kind == "door":
            continue
        width = a1 - a0
        # Sill projects beyond the wall and reads as a real weathered ledge.
        _jp_ab(part, origin, u, n, a0 - 0.09, a1 + 0.09, -sill_depth, 0.035,
               zs - 0.075, zs, trim_mat)
        # Slim metal header shade above the glazing.
        _jp_ab(part, origin, u, n, a0 - 0.06, a1 + 0.06, -0.075, 0.02,
               ze, ze + 0.09, frame_mat)
        # Vertical mullions give the opening a believable glazing rhythm.
        divisions = 2 if width < 1.35 else 3
        for index in range(1, divisions):
            x = a0 + width * index / divisions
            _jp_ab(part, origin, u, n, x - 0.022, x + 0.022, -0.02, 0.02,
                   zs + 0.04, ze - 0.04, frame_mat)
        if reveals:
            # Thin inner reveal so the opening is not a paper-thin hole.
            _jp_ab(part, origin, u, n, a0, a0 + 0.035, 0.0, 0.09,
                   zs, ze, reveal_mat)
            _jp_ab(part, origin, u, n, a1 - 0.035, a1, 0.0, 0.09,
                   zs, ze, reveal_mat)


def _jp_sloped_slab(part, x0, x1, y0, y1, z_front_bottom, z_back_bottom,
                    thickness, material):
    """Thin sloped slab (pent roof, solar panel) with correct 8-corner volume."""
    bot = [(x0, y0, z_front_bottom), (x0, y1, z_back_bottom),
           (x0, y1, z_back_bottom + thickness), (x0, y0, z_front_bottom + thickness)]
    top = [(x1, y0, z_front_bottom), (x1, y1, z_back_bottom),
           (x1, y1, z_back_bottom + thickness), (x1, y0, z_front_bottom + thickness)]
    part.prism(bot, top, material)


def _jp_planter(asset, name, x, y, z, width=0.48, depth=0.48, height=0.42):
    pot = asset.part(name + "_Pot")
    pot.box(x, y, z, x + width, y + depth, z + height, "NC_JP_planter")
    pot.box(x + 0.05, y + 0.05, z + height - 0.04,
            x + width - 0.05, y + depth - 0.05, z + height + 0.02,
            "NC_JP_planter_soil")
    leaf = asset.part(name + "_Foliage")
    cx, cy = x + width * 0.5, y + depth * 0.5
    leaf.ellipsoid((cx, cy, z + height + 0.22), (0.24, 0.22, 0.26),
                   "NC_JP_plant_leaf", 10, 5)
    leaf.ellipsoid((cx - 0.12, cy + 0.08, z + height + 0.38), (0.16, 0.15, 0.18),
                   "NC_JP_leaf_light", 9, 5)
    leaf.ellipsoid((cx + 0.14, cy - 0.06, z + height + 0.33), (0.14, 0.13, 0.17),
                   "NC_JP_plant_leaf", 9, 5)


def _jp_glass_railing(asset, name, x0, x1, front_y, depth, z0, height,
                      panel_gap=0.035):
    rail_y = front_y - depth
    panels = max(2, int((x1 - x0) / 1.05))
    glass = asset.part(name + "_Glass")
    posts = asset.part(name + "_Posts")
    step = (x1 - x0) / panels
    for index in range(panels):
        left = x0 + index * step + panel_gap
        right = x0 + (index + 1) * step - panel_gap
        glass.box(left, rail_y - 0.018, z0, right, rail_y + 0.018,
                  z0 + height - 0.08, "NC_JP_glass")
    for index in range(panels + 1):
        x = x0 + index * step
        posts.box(x - 0.028, rail_y - 0.03, z0, x + 0.028, rail_y + 0.03,
                  z0 + height, "NC_JP_aluminum")
    posts.box(x0, rail_y - 0.045, z0 + height - 0.07, x1, rail_y + 0.045,
              z0 + height, "NC_JP_aluminum")
    # Side returns tie the railing back into the facade.
    posts.box(x0 - 0.028, rail_y, z0, x0 + 0.028, front_y, z0 + height,
              "NC_JP_aluminum")
    posts.box(x1 - 0.028, rail_y, z0, x1 + 0.028, front_y, z0 + height,
              "NC_JP_aluminum")


def _jp_wood_railing(asset, name, x0, x1, front_y, depth, z0, height,
                     spacing=0.18):
    rail_y = front_y - depth
    frame = asset.part(name + "_Frame")
    slats = asset.part(name + "_Slats")
    frame.box(x0, rail_y - 0.055, z0 + height - 0.09, x1, rail_y + 0.055,
              z0 + height, "NC_JP_wood_mid")
    frame.box(x0, rail_y - 0.045, z0 + 0.06, x1, rail_y + 0.045,
              z0 + 0.14, "NC_JP_wood_mid")
    frame.box(x0, rail_y - 0.05, z0, x0 + 0.07, rail_y + 0.05, z0 + height,
              "NC_JP_wood_mid")
    frame.box(x1 - 0.07, rail_y - 0.05, z0, x1, rail_y + 0.05, z0 + height,
              "NC_JP_wood_mid")
    count = max(2, int((x1 - x0) / spacing))
    for index in range(1, count):
        x = x0 + (x1 - x0) * index / count
        slats.box(x - 0.018, rail_y - 0.03, z0 + 0.10, x + 0.018, rail_y + 0.03,
                  z0 + height - 0.06, "NC_JP_wood")
    # Side returns.
    frame.box(x0, rail_y, z0, x0 + 0.07, front_y, z0 + height, "NC_JP_wood_mid")
    frame.box(x1 - 0.07, rail_y, z0, x1, front_y, z0 + height, "NC_JP_wood_mid")


def _jp_shoji_grid(asset, name, x0, x1, front_y, z0, z1, columns, rows,
                   material="NC_JP_wood_dark"):
    grid = asset.part(name)
    grid.box(x0, front_y - 0.035, z0, x1, front_y + 0.005, z0 + 0.045, material)
    grid.box(x0, front_y - 0.035, z1 - 0.045, x1, front_y + 0.005, z1, material)
    grid.box(x0, front_y - 0.035, z0, x0 + 0.045, front_y + 0.005, z1, material)
    grid.box(x1 - 0.045, front_y - 0.035, z0, x1, front_y + 0.005, z1, material)
    for index in range(1, columns):
        x = x0 + (x1 - x0) * index / columns
        grid.box(x - 0.016, front_y - 0.03, z0 + 0.045, x + 0.016,
                 front_y + 0.002, z1 - 0.045, material)
    for index in range(1, rows):
        z = z0 + (z1 - z0) * index / rows
        grid.box(x0 + 0.045, front_y - 0.03, z - 0.016, x1 - 0.045,
                 front_y + 0.002, z + 0.016, material)


def _jp_tile_ribs(part, ridge_x, y0, y1, x_left, x_right, z_eave, z_ridge,
                  spacing=0.34, material="NC_JP_tile_warm"):
    y = y0
    while y <= y1 + 1e-4:
        part.rod((x_left, y, z_eave), (ridge_x, y, z_ridge), 0.018, material, 5)
        part.rod((x_right, y, z_eave), (ridge_x, y, z_ridge), 0.018, material, 5)
        y += spacing


def _jp_balcony_laundry(asset, name, x0, x1, front_y, z_pole):
    parts = asset.part(name + "_Pole")
    parts.rod((x0, front_y, z_pole), (x1, front_y, z_pole), 0.022,
              "NC_JP_aluminum", 7)
    for x in (x0 + 0.06, x1 - 0.06):
        parts.box(x - 0.03, front_y - 0.09, z_pole - 0.045, x + 0.03,
                  front_y + 0.02, z_pole + 0.045, "NC_JP_aluminum")
    cloth = asset.part(name + "_Cloth")
    span = (x1 - x0) * 0.5
    cloth.box(x0 + span * 0.18, front_y - 0.035, z_pole - 0.62,
              x0 + span * 0.18 + 0.42, front_y + 0.035, z_pole - 0.04,
              "NC_JP_laundry_white")
    cloth.box(x0 + span * 0.74, front_y - 0.035, z_pole - 0.50,
              x0 + span * 0.74 + 0.32, front_y + 0.035, z_pole - 0.04,
              "NC_JP_laundry_blue")


def _jp_modern_blade_sign(asset, name, x, front_y, z0, z1, accent):
    sign = asset.part(name)
    sign.rod((x, front_y - 0.02, z0 + 0.30), (x, front_y - 0.70, z0 + 0.30),
             0.025, "NC_JP_aluminum", 7)
    sign.box(x - 0.10, front_y - 0.78, z0, x + 0.10, front_y - 0.14, z1,
             "NC_JP_steel")
    sign.box(x - 0.075, front_y - 0.80, z0 + 0.08, x + 0.075,
             front_y - 0.765, z1 - 0.08, accent)
    sign.box(x - 0.075, front_y - 0.155, z0 + 0.08, x + 0.075,
             front_y - 0.12, z1 - 0.08, accent)
    for index in range(4):
        z = z0 + 0.24 + index * (z1 - z0 - 0.38) / 4.0
        sign.box(x - 0.045, front_y - 0.805, z, x + 0.045, front_y - 0.795,
                 z + 0.10, "NC_JP_sign_white")


def _jp_roof_ac(asset, name, x, y, z, width=0.95, depth=0.42, height=0.72):
    body = asset.part(name + "_Body")
    body.box(x, y, z, x + width, y + depth, z + height, "NC_JP_steel")
    body.box(x + 0.06, y - 0.02, z + 0.08, x + width - 0.06, y + 0.02,
             z + height - 0.08, "NC_JP_concrete_dark")
    grille = asset.part(name + "_Grille")
    for index in range(6):
        xx = x + 0.12 + index * (width - 0.24) / 6.0
        grille.box(xx, y - 0.035, z + 0.12, xx + 0.025, y + 0.005,
                   z + height - 0.12, "NC_JP_metal")


# ------------------------------------------------------------------------------------------------------
# Contemporary four-storey shop-house (JP_ShopHouse_01)
# ------------------------------------------------------------------------------------------------------

def jp_build_modern_ground(asset, z0=0.0, style="green", tag="Ground"):
    W, D = _JP_SHOP_WIDTH, _JP_SHOP_DEPTH
    styles = {
        "green": {"accent": "NC_JP_awning_green", "glow": "NC_JP_shop_backlit"},
        "red": {"accent": "NC_JP_shop_red", "glow": "NC_JP_shop_backlit"},
        "blue": {"accent": "NC_JP_vending_blue", "glow": "NC_JP_light_panel"},
    }
    if style not in styles:
        raise ValueError("Unknown modern shop style: " + style)
    accent = styles[style]["accent"]
    glow = styles[style]["glow"]

    base = asset.part(tag + "_Foundation")
    base.box(-0.08, -0.12, z0, W + 0.08, D + 0.08, z0 + 0.24,
             "NC_JP_concrete_dark")
    base.box(-0.10, -0.14, z0, W + 0.10, D + 0.10, z0 + 0.10,
             "NC_JP_stone_base")

    front_wall = asset.part(tag + "_Front_Wall")
    rects = wall(front_wall, "NC_JP_plaster_gray", (0.0, 0.0), (1, 0), (0, -1),
                 W, 0.24, z0 + 0.24, 3.00,
                 [win(W * 0.5, W - 1.0, 2.45, 0.34, "shop")])
    glass = asset.part(tag + "_Front_Glass")
    frames = asset.part(tag + "_Front_Frames")
    trim = asset.part(tag + "_Front_Trim")
    door = asset.part(tag + "_Front_Door")
    opening_fill(glass, frames, trim, door, (0.0, 0.0), (1, 0), (0, -1),
                 0.24, z0 + 0.24, rects, "NC_JP_aluminum", "NC_JP_glass_shop",
                 "NC_JP_concrete_dark", "NC_JP_wood_mid")

    # Storefront glazing rhythm: heavier entrance bay + slim shop mullions.
    mullions = asset.part(tag + "_Mullions")
    for x in (1.32, 2.28, 3.14, 4.00):
        mullions.box(x - 0.035, -0.035, z0 + 0.58, x + 0.035, 0.02,
                     z0 + 3.03, "NC_JP_aluminum")
    mullions.box(0.50, -0.03, z0 + 2.62, 4.50, 0.02, z0 + 2.70,
                 "NC_JP_aluminum")
    mullions.box(0.58, -0.075, z0 + 0.58, 0.66, 0.03, z0 + 2.62,
                 "NC_JP_aluminum")
    handle = asset.part(tag + "_Door_Handle")
    handle.box(1.22, -0.11, z0 + 1.02, 1.27, -0.06, z0 + 1.58,
               "NC_JP_steel")

    # Real interior: floor, back wall, warm shelving and a lit ceiling.
    interior = asset.part(tag + "_Interior")
    interior.box(0.42, 0.14, z0 + 0.24, W - 0.42, 4.30, z0 + 0.31,
                 "NC_JP_interior_floor")
    interior.box(0.42, 3.96, z0 + 0.31, W - 0.42, 4.12, z0 + 3.02,
                 "NC_JP_interior_warm")
    interior.box(0.42, 0.14, z0 + 2.98, W - 0.42, 4.12, z0 + 3.05,
                 "NC_JP_interior_warm")
    lights = asset.part(tag + "_Interior_Lights")
    for x in (1.0, 2.5, 4.0):
        lights.box(x - 0.42, 0.45, z0 + 2.94, x + 0.42, 2.7, z0 + 2.98, glow)
    shelves = asset.part(tag + "_Shelving")
    shelves.box(0.55, 3.55, z0 + 0.36, W - 0.55, 3.92, z0 + 2.72,
                "NC_JP_shop_display")
    for z in (0.78, 1.24, 1.70, 2.16):
        shelves.box(0.50, 3.50, z0 + z, W - 0.50, 3.96, z0 + z + 0.05,
                    "NC_JP_wood_light")
    products = asset.part(tag + "_Products")
    palette = ("NC_JP_product_orange", "NC_JP_product_green",
               "NC_JP_product_yellow", "NC_JP_shop_red", "NC_JP_sign_white")
    for row, z in enumerate((0.84, 1.30, 1.76, 2.22)):
        for index in range(8):
            x = 0.62 + index * 0.49
            products.box(x, 3.44, z0 + z, x + 0.22, 3.78, z0 + z + 0.30,
                         palette[(row + index) % len(palette)])
    mid_shelf = asset.part(tag + "_Mid_Shelving")
    mid_shelf.box(0.55, 1.55, z0 + 0.34, 1.55, 2.45, z0 + 1.35,
                  "NC_JP_shop_display")
    mid_shelf.box(0.50, 1.50, z0 + 1.35, 1.60, 2.50, z0 + 1.40,
                  "NC_JP_wood_light")
    for index in range(4):
        x = 0.62 + index * 0.25
        products.box(x, 1.48, z0 + 0.72, x + 0.16, 1.82, z0 + 1.30,
                     palette[index % len(palette)])

    # Fascia, sign band and layered corporate crest.
    sign = asset.part(tag + "_Signage")
    sign.box(-0.05, -0.24, z0 + 3.24, W + 0.05, -0.02, z0 + 3.90,
             "NC_JP_sign_white")
    sign.box(-0.05, -0.275, z0 + 3.24, W + 0.05, -0.22, z0 + 3.44, accent)
    sign.box(0.32, -0.285, z0 + 3.49, 3.05, -0.22, z0 + 3.78,
             "NC_JP_sign_cream")
    for index in range(4):
        x = 0.48 + index * 0.36
        sign.box(x, -0.30, z0 + 3.56, x + 0.18, -0.285, z0 + 3.72,
                 "NC_JP_brand_ink")
    sign.ellipsoid((3.58, -0.295, z0 + 3.63), (0.19, 0.035, 0.19), accent, 12, 6)
    sign.ellipsoid((3.58, -0.315, z0 + 3.63), (0.07, 0.02, 0.07),
                   "NC_JP_sign_white", 10, 5)
    downlights = asset.part(tag + "_Sign_Downlights")
    for x in (0.75, 2.0, 3.25, 4.35):
        downlights.box(x - 0.09, -0.18, z0 + 3.18, x + 0.09, -0.10,
                       z0 + 3.24, glow)

    awning = asset.part(tag + "_Awning")
    awning.box(0.30, -0.98, z0 + 3.10, W - 0.30, -0.10, z0 + 3.17,
               "NC_JP_steel")
    awning.box(0.30, -1.00, z0 + 3.06, W - 0.30, -0.93, z0 + 3.17, accent)
    awning.rod((0.42, -0.92, z0 + 3.13), (0.42, -0.06, z0 + 3.52),
               0.018, "NC_JP_steel", 6)
    awning.rod((4.58, -0.92, z0 + 3.13), (4.58, -0.06, z0 + 3.52),
               0.018, "NC_JP_steel", 6)

    _jp_modern_blade_sign(asset, "Projecting_Shop_Sign", W - 0.28, -0.10,
                          z0 + 1.85, z0 + 4.55, accent)

    # Independent side and rear walls.
    for side, origin, u, n, length, wins in (
        ("Left", (0.0, D), (0, -1), (-1, 0), D,
         [win(2.8, 0.70, 1.10, 1.55), win(6.9, 0.70, 1.10, 1.55)]),
        ("Right", (W, 0.0), (0, 1), (1, 0), D,
         [win(2.2, 0.70, 1.10, 1.55), win(6.0, 0.95, 2.20, 0.0, "door")]),
        ("Back", (W, D), (-1, 0), (0, 1), W,
         [win(W * 0.5, 0.90, 2.15, 0.0, "door"), win(W * 0.5 + 1.4, 0.60, 0.95, 1.55)]),
    ):
        wall_part = asset.part("%s_%s_Wall" % (tag, side))
        glass_part = asset.part("%s_%s_Glass" % (tag, side))
        frame_part = asset.part("%s_%s_Frames" % (tag, side))
        trim_part = asset.part("%s_%s_Trim" % (tag, side))
        door_part = asset.part("%s_%s_Door" % (tag, side))
        side_rects = wall(wall_part, "NC_JP_plaster_gray", origin, u, n,
                          length, 0.20, z0 + 0.24, 3.00, wins)
        opening_fill(glass_part, frame_part, trim_part, door_part, origin, u, n,
                     0.20, z0 + 0.24, side_rects, "NC_JP_aluminum",
                     "NC_JP_glass", "NC_JP_concrete_dark", "NC_JP_wood_mid")
        _jp_window_details(frame_part, origin, u, n, side_rects,
                           "NC_JP_aluminum", "NC_JP_concrete_dark")

    service = asset.part(tag + "_Service")
    service.box(W + 0.02, 4.6, z0 + 1.35, W + 0.14, 5.35, z0 + 2.05,
                "NC_JP_steel")
    service.box(W + 0.03, 4.68, z0 + 1.42, W + 0.16, 5.27, z0 + 1.96,
                "NC_JP_concrete_dark")
    service.box(W + 0.02, 7.0, z0 + 0.55, W + 0.12, 7.7, z0 + 0.95,
                "NC_JP_concrete_dark")
    conduit = asset.part(tag + "_Conduit")
    conduit.box(0.02, 5.3, z0 + 0.25, 0.08, 5.42, z0 + 3.20,
                "NC_JP_steel")

    jp_add_downpipe(asset, tag + "_Downpipe_Left", 0.10, -0.10,
                    z0 + 0.25, z0 + 3.20)
    jp_add_downpipe(asset, tag + "_Downpipe_Right", W - 0.10, -0.10,
                    z0 + 0.25, z0 + 3.20)
    _jp_planter(asset, tag + "_Planter_Left", 0.16, -0.52, z0 + 0.02)
    _jp_planter(asset, tag + "_Planter_Right", W - 0.66, -0.52, z0 + 0.02)
    step = asset.part(tag + "_Entrance_Step")
    step.box(0.50, -0.32, z0, 1.48, 0.02, z0 + 0.14, "NC_JP_stone_base")


def jp_build_modern_upper(asset, z0=0.0, pattern="balcony", tag="Upper",
                          wall_material="NC_JP_plaster_gray"):
    W, D = _JP_SHOP_WIDTH, _JP_SHOP_DEPTH
    height = 3.0
    base = z0 + 0.16

    slab = asset.part(tag + "_Slab")
    slab.box(-0.10, -0.10, z0, W + 0.10, D + 0.10, z0 + 0.16,
             "NC_JP_concrete_dark")
    slab.box(-0.12, -0.12, z0 + 0.12, W + 0.12, D + 0.12, z0 + 0.17,
             "NC_JP_concrete")

    if pattern == "balcony":
        windows = [win(W * 0.5, 3.40, 2.20, 0.30, "win")]
    elif pattern == "ribbon":
        windows = [win(1.02, 0.78, 1.60, 0.82), win(2.50, 0.78, 1.60, 0.82),
                   win(3.98, 0.78, 1.60, 0.82)]
    elif pattern == "terrace":
        windows = [win(W * 0.5, 3.00, 2.15, 0.30, "win")]
    else:
        raise ValueError("Unknown modern upper pattern: " + pattern)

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

    # Shallow facade joints and corner trim; no texture needed to read the panels.
    seams = asset.part(tag + "_Panel_Seams")
    for x in (1.25, 2.50, 3.75):
        seams.box(x - 0.012, -0.012, base + 0.04, x + 0.012, 0.002,
                  base + height - 0.30, "NC_JP_concrete_dark")
    trim_part = asset.part(tag + "_Corner_Trim")
    trim_part.box(-0.04, -0.03, base, 0.04, 0.01, base + height - 0.16,
                  "NC_JP_concrete")
    trim_part.box(W - 0.04, -0.03, base, W + 0.04, 0.01, base + height - 0.16,
                  "NC_JP_concrete")

    if pattern in ("balcony", "terrace"):
        deck = asset.part(tag + "_Balcony_Deck")
        deck.box(0.15, -0.96, z0 + 0.16, W - 0.15, 0.04, z0 + 0.28,
                 "NC_JP_concrete")
        deck.box(0.15, -1.00, z0 + 0.16, W - 0.15, -0.90, z0 + 0.46,
                 "NC_JP_steel")
        _jp_glass_railing(asset, tag + "_Balcony_Rail", 0.15, W - 0.15,
                          front_y=0.04, depth=0.98, z0=z0 + 0.28,
                          height=0.92)
        screen = asset.part(tag + "_Balcony_Screen")
        for index in range(9):
            x = 3.55 + index * 0.10
            screen.box(x, -0.92, z0 + 0.28, x + 0.035, -0.02,
                       z0 + 2.30, "NC_JP_aluminum")
        _jp_balcony_laundry(asset, tag + "_Laundry", 0.55, 3.30, -0.62,
                            z0 + 1.95)
        jp_add_ac_unit(asset, tag + "_Balcony_AC", 0.28, -0.58, z0 + 0.30,
                       0.72, 0.30)
        _jp_planter(asset, tag + "_Balcony_Planter", 3.05, -0.80,
                    z0 + 0.28, 0.42, 0.40, 0.34)

    for side, origin, u, n, length, wins in (
        ("Left", (0.0, D), (0, -1), (-1, 0), D,
         [win(3.0, 0.62, 1.35, 0.90), win(6.9, 0.62, 1.35, 0.90)]),
        ("Right", (W, 0.0), (0, 1), (1, 0), D,
         [win(2.2, 0.62, 1.35, 0.90), win(5.6, 0.62, 1.35, 0.90),
          win(8.2, 0.62, 1.35, 0.90)]),
        ("Back", (W, D), (-1, 0), (0, 1), W,
         [win(1.35, 0.68, 1.35, 0.90), win(3.65, 0.68, 1.35, 0.90)]),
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

    if pattern == "ribbon":
        juliet = asset.part(tag + "_Juliet_Rail")
        juliet.box(2.10, -0.16, base + 0.74, 2.90, -0.12, base + 0.82,
                   "NC_JP_aluminum")
        for index in range(6):
            x = 2.14 + index * 0.13
            juliet.box(x, -0.15, base + 0.82, x + 0.022, -0.12,
                       base + 1.55, "NC_JP_aluminum")

    side_ac = asset.part(tag + "_Side_AC_Platform")
    side_ac.box(W + 0.02, 6.9, z0 + 0.45, W + 0.42, 7.85, z0 + 0.55,
                "NC_JP_steel")
    jp_add_ac_unit(asset, tag + "_Side_AC", W + 0.05, 7.0, z0 + 0.56,
                   0.80, 0.30)
    vent = asset.part(tag + "_Vents")
    vent.box(W + 0.01, 4.0, z0 + 1.9, W + 0.06, 4.4, z0 + 2.2,
             "NC_JP_concrete_dark")


def jp_build_modern_roof(asset, z0=0.0, tag="Roof"):
    W, D = _JP_SHOP_WIDTH, _JP_SHOP_DEPTH
    slab = asset.part(tag + "_Slab")
    slab.box(-0.06, -0.06, z0, W + 0.06, D + 0.06, z0 + 0.14,
             "NC_JP_roof_gravel")
    parapet = asset.part(tag + "_Parapet")
    parapet.box(-0.10, -0.10, z0 + 0.14, W + 0.10, 0.06, z0 + 0.66,
                "NC_JP_concrete_dark")
    parapet.box(-0.10, D - 0.06, z0 + 0.14, W + 0.10, D + 0.10, z0 + 0.66,
                "NC_JP_concrete_dark")
    parapet.box(-0.10, 0.06, z0 + 0.14, 0.06, D - 0.06, z0 + 0.66,
                "NC_JP_concrete_dark")
    parapet.box(W - 0.06, 0.06, z0 + 0.14, W + 0.10, D - 0.06, z0 + 0.66,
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

    stair = asset.part(tag + "_Stair_Bulkhead")
    stair.box(0.55, 5.10, z0 + 0.14, 2.30, 7.40, z0 + 2.05,
              "NC_JP_plaster_warm")
    stair.box(0.45, 5.00, z0 + 2.05, 2.40, 7.50, z0 + 2.15,
              "NC_JP_concrete_dark")
    stair.box(1.00, 5.04, z0 + 0.20, 1.82, 5.16, z0 + 1.92, "NC_JP_steel")
    stair.box(1.70, 4.99, z0 + 1.00, 1.78, 5.06, z0 + 1.42, "NC_JP_aluminum")

    tank = asset.part(tag + "_Water_Tank")
    for x in (2.85, 4.10):
        for y in (7.55, 8.75):
            tank.rod((x, y, z0 + 0.14), (x, y, z0 + 0.55), 0.05,
                     "NC_JP_steel", 7)
    tank.box(2.70, 7.40, z0 + 0.55, 4.25, 8.90, z0 + 1.75, "NC_JP_steel")
    tank.box(2.68, 7.38, z0 + 0.85, 4.27, 8.92, z0 + 0.98, "NC_JP_aluminum")
    tank.box(2.68, 7.38, z0 + 1.38, 4.27, 8.92, z0 + 1.50, "NC_JP_aluminum")
    tank.box(2.80, 7.50, z0 + 1.75, 4.15, 8.80, z0 + 1.84, "NC_JP_steel")

    _jp_roof_ac(asset, tag + "_AC_01", 2.55, 2.6, z0 + 0.14)
    _jp_roof_ac(asset, tag + "_AC_02", 3.65, 4.4, z0 + 0.14, 0.80, 0.40, 0.62)

    vents = asset.part(tag + "_Vents")
    for index, (x, y, height) in enumerate(((1.15, 2.0, 1.05),
                                            (4.30, 3.2, 0.90),
                                            (0.85, 8.9, 1.25))):
        vents.frustum("z", (x, y), z0 + 0.14, z0 + 0.14 + height,
                      0.07, 0.09, 9, "NC_JP_steel")
        vents.box(x - 0.15, y - 0.15, z0 + 0.14 + height - 0.05,
                  x + 0.15, y + 0.15, z0 + 0.14 + height + 0.03,
                  "NC_JP_concrete_dark")

    antenna = asset.part(tag + "_Antenna")
    antenna.rod((4.35, 4.6, z0 + 0.14), (4.35, 4.6, z0 + 3.05), 0.022,
                "NC_JP_steel", 6)
    for z, half in ((2.10, 0.42), (2.48, 0.34), (2.86, 0.26)):
        antenna.rod((4.35 - half, 4.6, z0 + z), (4.35 + half, 4.6, z0 + z),
                    0.014, "NC_JP_steel", 5)

    solar = asset.part(tag + "_Solar")
    for x in (2.95, 4.35):
        solar.rod((x, 1.05, z0 + 0.14), (x, 1.05, z0 + 0.62), 0.018,
                  "NC_JP_steel", 5)
        solar.rod((x, 2.55, z0 + 0.14), (x, 2.55, z0 + 0.94), 0.018,
                  "NC_JP_steel", 5)
    _jp_sloped_slab(solar, 2.80, 4.45, 1.10, 2.55, z0 + 0.60, z0 + 0.92,
                    0.055, "NC_JP_glass_dark")
    solar.box(2.80, 1.10, z0 + 0.55, 2.86, 2.55, z0 + 0.66, "NC_JP_steel")
    solar.box(4.39, 1.10, z0 + 0.55, 4.45, 2.55, z0 + 0.66, "NC_JP_steel")


# ------------------------------------------------------------------------------------------------------
# Traditional timber shop-house (JP_ShopHouse_02)
# ------------------------------------------------------------------------------------------------------

def jp_build_traditional_ground(asset, z0=0.0, style="green", tag="Ground"):
    W, D = _JP_SHOP_WIDTH, _JP_SHOP_DEPTH
    styles = {
        "green": {"noren": "NC_JP_noren_indigo", "accent": "NC_JP_shop_green",
                  "lantern": "NC_JP_lantern_red"},
        "red": {"noren": "NC_JP_noren_burgundy", "accent": "NC_JP_shop_red",
                "lantern": "NC_JP_lantern_red"},
    }
    if style not in styles:
        raise ValueError("Unknown Japanese shop style: " + style)
    palette = styles[style]

    base = asset.part(tag + "_Foundation")
    base.box(-0.08, -0.12, z0, W + 0.08, D + 0.08, z0 + 0.30,
             "NC_JP_concrete_dark")
    base.box(-0.10, -0.14, z0, W + 0.10, D + 0.10, z0 + 0.12,
             "NC_JP_stone_base")

    front_wall = asset.part(tag + "_Front_Wall")
    rects = wall(front_wall, "NC_JP_plaster_warm", (0.0, 0.0), (1, 0), (0, -1),
                 W, 0.20, z0 + 0.30, 2.66,
                 [win(1.02, 1.28, 1.72, 0.52, "shop"),
                  win(2.52, 1.02, 2.28, 0.0, "shop"),
                  win(4.00, 1.28, 1.72, 0.52, "shop")])
    glass = asset.part(tag + "_Front_Glass")
    frames = asset.part(tag + "_Front_Frames")
    trim = asset.part(tag + "_Front_Trim")
    door = asset.part(tag + "_Front_Door")
    opening_fill(glass, frames, trim, door, (0.0, 0.0), (1, 0), (0, -1),
                 0.20, z0 + 0.30, rects, "NC_JP_wood_dark", "NC_JP_glass_warm",
                 "NC_JP_wood_mid", "NC_JP_wood_mid")

    # Exposed post-and-beam frame: the defining traditional shopfront layer.
    timber = asset.part(tag + "_Timber_Frame")
    for x in (0.10, 1.78, 3.16, 4.90):
        timber.box(x - 0.08, -0.12, z0 + 0.30, x + 0.08, 0.04,
                   z0 + 2.96, "NC_JP_wood_dark")
    timber.box(-0.02, -0.13, z0 + 2.78, W + 0.02, 0.04, z0 + 2.98,
               "NC_JP_wood_dark")
    timber.box(-0.02, -0.13, z0 + 0.30, W + 0.02, 0.04, z0 + 0.46,
               "NC_JP_wood_dark")
    timber.box(-0.02, -0.11, z0 + 1.62, W + 0.02, 0.03, z0 + 1.70,
               "NC_JP_wood_mid")
    for x in (0.34, 4.58):
        timber.rod((x, -0.08, z0 + 0.52), (x + (0.28 if x < 2 else -0.28),
                   -0.08, z0 + 1.20), 0.035, "NC_JP_wood_mid", 6)
    for x in (1.10, 2.10, 3.10, 4.30):
        timber.box(x - 0.045, -0.06, z0 + 2.52, x + 0.045, 0.02,
                   z0 + 2.62, "NC_JP_brass")

    lattice = asset.part(tag + "_Storefront_Lattice")
    # Explicit bay lattice keeps the opening depth and slat rhythm readable.
    for bay in ((0.38, 1.66), (3.34, 4.62)):
        x = bay[0]
        while x <= bay[1] + 1e-4:
            lattice.box(x, -0.035, z0 + 0.52, x + 0.03, 0.02,
                        z0 + 2.24, "NC_JP_wood_dark")
            x += 0.085
        lattice.box(bay[0], -0.04, z0 + 0.52, bay[1], 0.02, z0 + 0.56,
                    "NC_JP_wood_dark")
        lattice.box(bay[0], -0.04, z0 + 2.20, bay[1], 0.02, z0 + 2.24,
                    "NC_JP_wood_dark")

    _jp_shoji_grid(asset, tag + "_Entrance_Grid", 2.02, 3.02, 0.0,
                   z0 + 0.34, z0 + 2.58, 3, 5, "NC_JP_wood_dark")

    # Interior display: warm, shallow and visible through the glazing.
    interior = asset.part(tag + "_Interior")
    interior.box(0.30, 0.12, z0 + 0.30, W - 0.30, 3.10, z0 + 0.36,
                 "NC_JP_interior_floor")
    interior.box(0.30, 2.95, z0 + 0.36, W - 0.30, 3.08, z0 + 2.60,
                 "NC_JP_interior_warm")
    interior.box(0.30, 0.12, z0 + 2.56, W - 0.30, 3.08, z0 + 2.62,
                 "NC_JP_interior_warm")
    glow = asset.part(tag + "_Interior_Lights")
    for x in (0.9, 2.0, 3.1, 4.2):
        glow.box(x - 0.32, 0.45, z0 + 2.50, x + 0.32, 2.25, z0 + 2.55,
                 "NC_JP_shop_backlit")
    jp_add_shop_display(asset, "Street_Display", 0.42, 1.62, 0.20)
    jp_add_shop_display(asset, tag + "_Side_Display", 3.38, 4.58, 0.20)

    # Deep tiled hisashi (pent roof) over the shopfront.
    hisashi = asset.part(tag + "_Hisashi")
    _jp_sloped_slab(hisashi, -0.32, W + 0.32, -1.08, 0.06,
                    z0 + 3.02, z0 + 3.42, 0.09, "NC_JP_tile_blue")
    hisashi.box(-0.32, -1.12, z0 + 2.90, W + 0.32, -1.02, z0 + 3.06,
                "NC_JP_wood_dark")
    hisashi.box(-0.32, -1.12, z0 + 2.90, -0.24, 0.06, z0 + 3.06,
                "NC_JP_wood_dark")
    hisashi.box(W + 0.24, -1.12, z0 + 2.90, W + 0.32, 0.06, z0 + 3.06,
                "NC_JP_wood_dark")
    x = -0.24
    while x <= W + 0.24:
        hisashi.rod((x, -1.02, z0 + 3.08), (x, 0.02, z0 + 3.40), 0.018,
                    "NC_JP_tile_ridge", 5)
        x += 0.24
    for x in (0.0, 1.25, 2.50, 3.75, 5.0):
        hisashi.rod((x, -1.02, z0 + 2.90), (x, 0.02, z0 + 3.32), 0.028,
                    "NC_JP_wood_mid", 6)

    # Signboard, noren, lanterns and a projecting blade sign.
    signboard = asset.part(tag + "_Signboard")
    signboard.box(1.55, -1.10, z0 + 2.56, 3.50, -0.98, z0 + 2.94,
                  "NC_JP_wood_dark")
    signboard.box(1.65, -1.13, z0 + 2.63, 3.40, -1.06, z0 + 2.87,
                  "NC_JP_sign_cream")
    for index in range(4):
        x = 1.82 + index * 0.34
        signboard.box(x, -1.145, z0 + 2.68, x + 0.16, -1.13, z0 + 2.82,
                      "NC_JP_brand_ink")
    jp_add_noren(asset, "Shop_Noren", 2.00, 3.04, -1.04, z0 + 2.86, 0.92,
                 palette["noren"], "NC_JP_sign_cream")
    jp_add_lantern(asset, "Shop_Lantern_Left", 1.78, -0.98, z0 + 2.02,
                   palette["lantern"])
    jp_add_lantern(asset, "Shop_Lantern_Right", 3.18, -0.98, z0 + 2.02,
                   palette["lantern"])
    jp_add_vertical_shop_sign(asset, "Projecting_Shop_Sign", W - 0.12, -0.08,
                              z0 + 1.80, palette["accent"])

    bench = asset.part(tag + "_Bench")
    bench.box(0.42, -0.58, z0 + 0.44, 1.62, -0.16, z0 + 0.52,
              "NC_JP_wood_mid")
    for x in (0.52, 1.48):
        bench.box(x - 0.04, -0.54, z0 + 0.30, x + 0.04, -0.44,
                  z0 + 0.44, "NC_JP_wood_dark")
    _jp_planter(asset, tag + "_Planter_Left", 0.12, -0.62, z0 + 0.02,
                0.44, 0.42, 0.36)
    _jp_planter(asset, tag + "_Planter_Right", W - 0.56, -0.62, z0 + 0.02,
                0.44, 0.42, 0.36)
    step = asset.part(tag + "_Entrance_Step")
    step.box(1.95, -0.30, z0, 3.10, 0.04, z0 + 0.18, "NC_JP_stone_base")
    step.box(1.90, -0.42, z0, 3.15, 0.02, z0 + 0.10, "NC_JP_stone_base")

    # Side and rear walls carry the same timber vocabulary.
    for side, origin, u, n, length, wins in (
        ("Left", (0.0, D), (0, -1), (-1, 0), D,
         [win(2.6, 0.72, 1.20, 1.25), win(7.0, 0.72, 1.20, 1.25)]),
        ("Right", (W, 0.0), (0, 1), (1, 0), D,
         [win(2.2, 0.72, 1.20, 1.25), win(6.4, 0.72, 1.20, 1.25)]),
        ("Back", (W, D), (-1, 0), (0, 1), W,
         [win(W * 0.5, 0.90, 2.10, 0.0, "door"), win(1.10, 0.62, 0.95, 1.35)]),
    ):
        wall_side = asset.part("%s_%s_Wall" % (tag, side))
        glass_side = asset.part("%s_%s_Glass" % (tag, side))
        frame_side = asset.part("%s_%s_Frames" % (tag, side))
        trim_side = asset.part("%s_%s_Trim" % (tag, side))
        door_side = asset.part("%s_%s_Door" % (tag, side))
        side_rects = wall(wall_side, "NC_JP_plaster_warm", origin, u, n,
                          length, 0.18, z0 + 0.30, 2.66, wins)
        opening_fill(glass_side, frame_side, trim_side, door_side, origin, u,
                     n, 0.18, z0 + 0.30, side_rects, "NC_JP_wood_dark",
                     "NC_JP_glass_warm", "NC_JP_wood_mid", "NC_JP_wood_mid")

    side_timber = asset.part(tag + "_Side_Timber")
    for x, y in ((0.02, 2.4), (0.02, 6.8), (W - 0.02, 2.0), (W - 0.02, 6.2)):
        side_timber.box(x - 0.06, y - 0.07, z0 + 0.30, x + 0.06, y + 0.07,
                        z0 + 2.96, "NC_JP_wood_dark")
    for y in (0.10, D - 0.10):
        side_timber.box(-0.04, y - 0.07, z0 + 2.78, W + 0.04, y + 0.07,
                        z0 + 2.98, "NC_JP_wood_dark")


def jp_build_traditional_upper(asset, z0=0.0, tag="Upper"):
    W, D = _JP_SHOP_WIDTH, _JP_SHOP_DEPTH
    height = 2.8
    base = z0 + 0.14

    slab = asset.part(tag + "_Slab")
    slab.box(-0.08, -0.08, z0, W + 0.08, D + 0.08, z0 + 0.14,
             "NC_JP_wood_dark")
    slab.box(-0.10, -0.10, z0 + 0.10, W + 0.10, D + 0.10, z0 + 0.15,
             "NC_JP_wood_mid")

    wall_part = asset.part(tag + "_Front_Wall")
    rects = wall(wall_part, "NC_JP_plaster_warm", (0.0, 0.0), (1, 0), (0, -1),
                 W, 0.18, base, height - 0.14,
                 [win(1.28, 1.18, 1.58, 0.52, "win"),
                  win(3.60, 1.18, 1.58, 0.52, "win")])
    glass = asset.part(tag + "_Front_Glass")
    frames = asset.part(tag + "_Front_Frames")
    trim = asset.part(tag + "_Front_Trim")
    door = asset.part(tag + "_Front_Door")
    opening_fill(glass, frames, trim, door, (0.0, 0.0), (1, 0), (0, -1),
                 0.18, base, rects, "NC_JP_wood_dark", "NC_JP_glass_warm",
                 "NC_JP_wood_mid", "NC_JP_wood_mid")

    for x0, x1 in ((0.69, 1.87), (3.01, 4.19)):
        _jp_shoji_grid(asset, tag + "_Shoji_%d" % int(x0 * 100), x0, x1, 0.0,
                       base + 0.56, base + 2.06, 4, 5, "NC_JP_wood_dark")

    timber = asset.part(tag + "_Timber_Frame")
    for x in (0.12, 1.90, 3.16, 4.88):
        timber.box(x - 0.075, -0.10, base, x + 0.075, 0.03,
                   z0 + height - 0.05, "NC_JP_wood_dark")
    timber.box(-0.02, -0.11, base + 2.44, W + 0.02, 0.03,
               z0 + height - 0.05, "NC_JP_wood_dark")
    timber.box(-0.02, -0.11, base, W + 0.02, 0.03, base + 0.12,
               "NC_JP_wood_dark")
    timber.box(-0.02, -0.10, base + 1.22, W + 0.02, 0.02, base + 1.30,
               "NC_JP_wood_mid")

    deck = asset.part(tag + "_Balcony_Deck")
    deck.box(0.30, -0.78, z0 + 0.02, W - 0.30, 0.04, z0 + 0.16,
             "NC_JP_wood_mid")
    deck.box(0.30, -0.80, z0 + 0.02, W - 0.30, -0.72, z0 + 0.22,
             "NC_JP_wood_dark")
    _jp_wood_railing(asset, tag + "_Balcony_Rail", 0.32, W - 0.32,
                     front_y=0.04, depth=0.84, z0=z0 + 0.16, height=0.86,
                     spacing=0.16)
    _jp_balcony_laundry(asset, tag + "_Laundry", 0.80, 4.20, -0.44,
                        z0 + 1.88)
    _jp_planter(asset, tag + "_Balcony_Planter", 3.95, -0.66, z0 + 0.16,
                0.38, 0.36, 0.30)

    # Side walls: plaster, exposed posts and small lattice windows.
    for side, origin, u, n, length, wins in (
        ("Left", (0.0, D), (0, -1), (-1, 0), D,
         [win(2.7, 0.66, 1.05, 1.20), win(7.0, 0.66, 1.05, 1.20)]),
        ("Right", (W, 0.0), (0, 1), (1, 0), D,
         [win(2.3, 0.66, 1.05, 1.20), win(6.5, 0.66, 1.05, 1.20)]),
        ("Back", (W, D), (-1, 0), (0, 1), W,
         [win(1.30, 0.66, 1.05, 1.20), win(3.70, 0.66, 1.05, 1.20)]),
    ):
        wall_side = asset.part("%s_%s_Wall" % (tag, side))
        glass_side = asset.part("%s_%s_Glass" % (tag, side))
        frame_side = asset.part("%s_%s_Frames" % (tag, side))
        trim_side = asset.part("%s_%s_Trim" % (tag, side))
        door_side = asset.part("%s_%s_Door" % (tag, side))
        side_rects = wall(wall_side, "NC_JP_plaster_warm", origin, u, n,
                          length, 0.16, base, height - 0.14, wins)
        opening_fill(glass_side, frame_side, trim_side, door_side, origin, u,
                     n, 0.16, base, side_rects, "NC_JP_wood_dark",
                     "NC_JP_glass_warm", "NC_JP_wood_mid", "NC_JP_wood_mid")

    side_timber = asset.part(tag + "_Side_Timber")
    for y in (0.12, D - 0.12):
        for x in (0.03, W - 0.03):
            side_timber.box(x - 0.05, y - 0.06, base, x + 0.05, y + 0.06,
                            base + 2.42, "NC_JP_wood_dark")


def jp_build_traditional_roof(asset, z0=0.0, tag="Roof"):
    W, D = _JP_SHOP_WIDTH, _JP_SHOP_DEPTH
    rise = 2.05
    eave = z0 + 0.12

    roof = asset.part(tag + "_Gable_Profile")
    roof.gable(-0.45, -0.65, W + 0.45, D + 0.65, eave, rise,
               "NC_JP_tile_blue", ridge="y", m_end="NC_JP_tile_warm")
    # Thick timber eave plate under the tile plane.
    roof.box(-0.48, -0.68, z0, W + 0.48, 0.08, z0 + 0.16, "NC_JP_wood_dark")
    roof.box(-0.48, D - 0.08, z0, W + 0.48, D + 0.68, z0 + 0.16,
             "NC_JP_wood_dark")

    ridge = asset.part(tag + "_Ridge")
    ridge.frustum("y", (W * 0.5, eave + rise + 0.04), -0.74, D + 0.74,
                  0.085, 0.085, 9, "NC_JP_tile_ridge")
    for y in (-0.76, D + 0.76):
        ridge.box(W * 0.5 - 0.20, y - 0.07, eave + rise - 0.10,
                  W * 0.5 + 0.20, y + 0.07, eave + rise + 0.26,
                  "NC_JP_tile_warm")

    tiles = asset.part(tag + "_Tile_Courses")
    _jp_tile_ribs(tiles, W * 0.5, -0.56, D + 0.56, -0.40, W + 0.40,
                  eave + 0.03, eave + rise - 0.02, 0.32, "NC_JP_tile_ridge")

    eaves = asset.part(tag + "_Eaves")
    for y in (-0.66, D + 0.66):
        eaves.rod((-0.44, y, eave), (W + 0.44, y, eave), 0.055,
                  "NC_JP_wood_dark", 7)
    for x in (-0.44, W + 0.44):
        eaves.box(x - 0.05, -0.70, z0 + 0.02, x + 0.05, 0.10, z0 + 0.34,
                  "NC_JP_wood_dark")
        eaves.box(x - 0.05, D - 0.10, z0 + 0.02, x + 0.05, D + 0.70,
                  z0 + 0.34, "NC_JP_wood_dark")

    # Bargeboards follow the gable pitch at front and rear.
    barge = asset.part(tag + "_Bargeboards")
    for y in (-0.68, D + 0.68):
        barge.rod((-0.42, y, eave + 0.02), (W * 0.5, y, eave + rise + 0.06),
                  0.065, "NC_JP_wood_dark", 7)
        barge.rod((W + 0.42, y, eave + 0.02), (W * 0.5, y, eave + rise + 0.06),
                  0.065, "NC_JP_wood_dark", 7)

    rafters = asset.part(tag + "_Rafters")
    for y in (0.10, D - 0.10):
        x = -0.34
        while x <= W + 0.34:
            rafters.rod((x, y, z0 + 0.16), (x, y - 0.30, eave + 0.10),
                        0.028, "NC_JP_wood_mid", 5)
            x += 0.46

    gable_window = asset.part(tag + "_Gable_Vent")
    gable_window.box(W * 0.5 - 0.38, -0.70, eave + 0.82,
                     W * 0.5 + 0.38, -0.64, eave + 1.42,
                     "NC_JP_wood_dark")
    gable_window.box(W * 0.5 - 0.32, -0.73, eave + 0.88,
                     W * 0.5 + 0.32, -0.69, eave + 1.36,
                     "NC_JP_paper")
    for index in range(4):
        z = eave + 0.94 + index * 0.10
        gable_window.box(W * 0.5 - 0.32, -0.75, z, W * 0.5 + 0.32,
                         -0.72, z + 0.025, "NC_JP_wood_dark")


# ------------------------------------------------------------------------------------------------------
# Module packaging and compositions
# ------------------------------------------------------------------------------------------------------

def _jp_shop_module_spec(role, variant, height, compatible_roles,
                         bottom_compatible_roles):
    return {
        "family": "jp_shop_house_5x10",
        "role": role,
        "variant": variant,
        "footprintMeters": [5.0, 10.0],
        "gridMeters": 1.0,
        "moduleHeightMeters": float(height),
        "frontAxis": "-Y",
        "pivotType": "lot_front_left_ground",
        "snapPoints": [
            {
                "name": "stack_bottom",
                "positionMeters": [0.0, 0.0, 0.0],
                "normal": [0.0, 0.0, -1.0],
                "accepts": list(bottom_compatible_roles),
            },
            {
                "name": "stack_top",
                "positionMeters": [0.0, 0.0, float(height)],
                "normal": [0.0, 0.0, 1.0],
                "accepts": list(compatible_roles),
            },
        ],
        "compatibleWith": list(compatible_roles),
    }


def _jp_shop_module(name, role, variant, height, builder, compatible_roles,
                    bottom_compatible_roles):
    module = Asset(name)
    module.asset_type = "building.module." + role
    module.pivot_type = "lot_front_left_ground"
    module.lot_size = (5.0, 10.0)
    module.front_axis = "-Y"
    builder(module)
    if not module.parts:
        raise ValueError("Shop-house module has no geometry: " + name)
    module.collider = (-0.10, -0.10, 0.0, 5.10, 10.10, height)
    module.module_spec = _jp_shop_module_spec(
        role, variant, height, compatible_roles, bottom_compatible_roles
    )
    module.module_spec["materialSet"] = sorted({
        material for part in module.parts for material in part.mats
    })
    return module


def _copy_part_into_asset(source_part, target_asset, name=None, z_offset=0.0):
    """Copy one mesh part without sharing mutable vertex/face buffers."""
    copied = target_asset.part(name or source_part.name, source_part.origin)
    copied.verts = [(v[0], v[1], v[2] + z_offset) for v in source_part.verts]
    copied._vmap = {
        (round(v[0], 5), round(v[1], 5), round(v[2], 5)): index
        for index, v in enumerate(copied.verts)
    }
    copied.faces = [list(face) for face in source_part.faces]
    copied.fmat = list(source_part.fmat)
    copied.mats = list(source_part.mats)
    copied.uvs = [[tuple(uv) for uv in face_uvs] for face_uvs in source_part.uvs]
    return copied


def _append_module_geometry(module, target, prefix, z_offset):
    for part in module.parts:
        if part.faces:
            _copy_part_into_asset(part, target, prefix + part.name, z_offset)


def _compose_shop_house_from_modules(name, ground, upper_modules, roof,
                                     asset_type="building.shop_house"):
    building = Asset(name)
    building.asset_type = asset_type
    building.pivot_type = "front_left_lot_corner"
    building.lot_size = (5.0, 10.0)
    building.front_axis = "-Y"

    _append_module_geometry(ground, building, "Ground__", 0.0)
    stack_z = ground.module_spec["moduleHeightMeters"]
    for index, upper in enumerate(upper_modules):
        _append_module_geometry(upper, building, "Upper_%02d__" % (index + 1),
                                stack_z)
        stack_z += upper.module_spec["moduleHeightMeters"]

    _append_module_geometry(roof, building, "Roof__", stack_z)
    total_height = stack_z + roof.module_spec["moduleHeightMeters"]

    jp_add_downpipe(building, "Front_Downpipe_L", 0.12, -0.13,
                    0.30, stack_z)
    jp_add_downpipe(building, "Front_Downpipe_R", 4.88, -0.13,
                    0.30, stack_z)
    building.collider = (-0.10, -0.16, 0.0, 5.10, 10.10, total_height)
    return building


def jp_shop_house_module_library(seed=0):
    """Independent, exportable shop-house modules and two composed buildings."""
    ground_modern = _jp_shop_module(
        "JP_ShopHouse_Module_Ground_Modern", "ground_floor.shop",
        "modern_storefront", 3.90,
        lambda asset: jp_build_modern_ground(asset, style="green"),
        ["upper_floor.residential"],
        ["lot.foundation"],
    )
    ground_traditional = _jp_shop_module(
        "JP_ShopHouse_Module_Ground_Traditional", "ground_floor.shop",
        "timber_storefront", 3.50,
        lambda asset: jp_build_traditional_ground(asset, style="red"),
        ["upper_floor.residential"],
        ["lot.foundation"],
    )
    upper_balcony = _jp_shop_module(
        "JP_ShopHouse_Module_Upper_Modern_Balcony", "upper_floor.residential",
        "modern_glass_balcony", 3.00,
        lambda asset: jp_build_modern_upper(asset, pattern="balcony"),
        ["upper_floor.residential", "roof.flat_urban"],
        ["ground_floor.shop", "upper_floor.residential"],
    )
    upper_ribbon = _jp_shop_module(
        "JP_ShopHouse_Module_Upper_Modern_Ribbon", "upper_floor.residential",
        "modern_ribbon_windows", 3.00,
        lambda asset: jp_build_modern_upper(asset, pattern="ribbon",
                                            wall_material="NC_JP_plaster_warm"),
        ["upper_floor.residential", "roof.flat_urban"],
        ["upper_floor.residential"],
    )
    upper_terrace = _jp_shop_module(
        "JP_ShopHouse_Module_Upper_Modern_Terrace", "upper_floor.residential",
        "modern_screened_terrace", 3.00,
        lambda asset: jp_build_modern_upper(asset, pattern="terrace"),
        ["roof.flat_urban"],
        ["upper_floor.residential"],
    )
    upper_traditional = _jp_shop_module(
        "JP_ShopHouse_Module_Upper_Traditional", "upper_floor.residential",
        "timber_engawa", 2.80,
        lambda asset: jp_build_traditional_upper(asset),
        ["roof.gable_urban"],
        ["ground_floor.shop"],
    )
    roof_flat = _jp_shop_module(
        "JP_ShopHouse_Module_Roof_Flat", "roof", "flat_urban_equipment", 2.20,
        lambda asset: jp_build_modern_roof(asset),
        [],
        ["upper_floor.residential"],
    )
    roof_gable = _jp_shop_module(
        "JP_ShopHouse_Module_Roof_Gable", "roof", "deep_tiled_gable", 2.45,
        lambda asset: jp_build_traditional_roof(asset),
        [],
        ["upper_floor.residential"],
    )

    modules = [ground_modern, ground_traditional, upper_balcony, upper_ribbon,
               upper_terrace, upper_traditional, roof_flat, roof_gable]
    buildings = [
        _compose_shop_house_from_modules(
            "JP_ShopHouse_01", ground_modern,
            [upper_balcony, upper_ribbon, upper_terrace], roof_flat
        ),
        _compose_shop_house_from_modules(
            "JP_ShopHouse_02", ground_traditional, [upper_traditional],
            roof_gable
        ),
    ]
    return {"modules": modules, "buildings": buildings}


def jp_shop_house_modern(name="JP_ShopHouse_01", seed=0, style="green"):
    """Four-storey contemporary mixed-use building, flat roof."""
    A = Asset(name)
    A.asset_type = "building.shop_house"
    A.pivot_type = "front_left_lot_corner"
    A.lot_size = (5.0, 10.0)
    A.front_axis = "-Y"
    jp_build_modern_ground(A, style=style)
    z = 3.90
    patterns = ("balcony", "ribbon", "terrace")
    for index, pattern in enumerate(patterns):
        jp_build_modern_upper(A, z0=z, pattern=pattern,
                              tag="Floor_%d" % (index + 2))
        z += 3.00
    jp_build_modern_roof(A, z0=z)
    jp_add_downpipe(A, "Front_Downpipe_L", 0.12, -0.13, 0.30, z)
    jp_add_downpipe(A, "Front_Downpipe_R", 4.88, -0.13, 0.30, z)
    A.collider = (-0.10, -0.16, 0.0, 5.10, 10.10, z + 2.20)
    return A


def jp_shop_house(name="JP_ShopHouse_01", seed=0, width=5.0, depth=10.0,
                  upper_floors=2, shop_style="green"):
    """Traditional timber shop-house: deep tiled gable roof and engawa balcony."""
    A = Asset(name)
    A.asset_type = "building.shop_house"
    A.pivot_type = "front_left_lot_corner"
    A.lot_size = (5.0, 10.0)
    A.front_axis = "-Y"
    jp_build_traditional_ground(A, style=shop_style)
    z = 3.50
    for index in range(max(1, upper_floors)):
        jp_build_traditional_upper(A, z0=z, tag="Floor_%d" % (index + 2))
        z += 2.80
    jp_build_traditional_roof(A, z0=z)
    jp_add_downpipe(A, "Front_Downpipe_L", 0.12, -0.13, 0.30, z)
    jp_add_downpipe(A, "Front_Downpipe_R", 4.88, -0.13, 0.30, z)
    A.collider = (-0.10, -0.16, 0.0, 5.10, 10.10, z + 2.45)
    return A
