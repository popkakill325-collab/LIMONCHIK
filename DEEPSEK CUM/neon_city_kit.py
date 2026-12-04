"""
NEON CITY KIT — процедурные low-poly модели для Blender (3.6 – 5.x)
Сегментированные дома (Нью-Йорк + пригород), машины и уличная мебель.

Каждая модель = пустышка-корень + много отдельных объектов-сегментов (этаж, окна, дверь, капот, колесо...),
чтобы их можно было ломать и разбрасывать в игре. Единицы — метры. Начало координат — центр основания.
Фасад и перед машины смотрят в -Y Blender (при экспорте glTF это +Z).

Запуск без интерфейса:
    blender -b --python neon_city_kit.py -- --out ./NeonCityKit
Из Blender: Scripting -> Open -> Run Script (сложит витрину из всех моделей и экспортирует .glb в папку рядом с .blend).

Параметры после "--":
    --out DIR        куда писать .glb (по умолчанию ./NeonCityKit)
    --only TEXT      строить только модели, в имени которых есть TEXT (например: Brownstone, Car_, Suburb)
    --no-export      только собрать сцену
    --no-collider    не добавлять объект Collider в модели
    --seed N         случайное зерно вариаций

Соглашения для Unity (совместимы с TrafficSystem из NeonCityUnity):
    Wheel_FL/FR/RL/RR  — центр колеса в начале координат объекта, ось вращения X
    Door_*, Hood, Trunk, Tailgate, Bumper_* — отрываются при аварии
    Floor_N_Wall / Floor_N_Glass / Floor_N_Frames / Floor_N_Trim — этаж N по частям
    Collider — простая коробка для коллайдера (в Unity: Add Component -> Mesh Collider, или замените на Box Collider)
"""
import json
import math
import os
import random
import sys

try:
    import bpy
except ImportError:  # возможен запуск геометрии вне Blender (тесты)
    bpy = None

# ======================================================================================================
# 1. МАТЕРИАЛЫ (имя -> (цвет RGB, шероховатость, металл, свечение))
# ======================================================================================================
MATERIALS = {
    "NC_brick_red": ((0.55, 0.20, 0.14), 0.9, 0, 0),
    "NC_brick_brown": ((0.36, 0.20, 0.14), 0.9, 0, 0),
    "NC_brick_tan": ((0.62, 0.48, 0.34), 0.9, 0, 0),
    "NC_brick_gray": ((0.42, 0.42, 0.45), 0.9, 0, 0),
    "NC_brownstone": ((0.40, 0.24, 0.18), 0.95, 0, 0),
    "NC_stone": ((0.68, 0.66, 0.60), 0.9, 0, 0),
    "NC_concrete": ((0.55, 0.55, 0.57), 0.95, 0, 0),
    "NC_concrete_dark": ((0.30, 0.31, 0.34), 0.95, 0, 0),
    "NC_glass": ((0.35, 0.55, 0.70), 0.1, 0, 0),
    "NC_glass_dark": ((0.12, 0.18, 0.26), 0.1, 0, 0),
    "NC_frame_white": ((0.90, 0.90, 0.88), 0.6, 0, 0),
    "NC_frame_dark": ((0.12, 0.12, 0.14), 0.6, 0, 0),
    "NC_wood": ((0.40, 0.26, 0.14), 0.8, 0, 0),
    "NC_door_red": ((0.50, 0.10, 0.10), 0.7, 0, 0),
    "NC_door_green": ((0.10, 0.32, 0.18), 0.7, 0, 0),
    "NC_metal_dark": ((0.10, 0.11, 0.12), 0.5, 0.6, 0),
    "NC_metal_green": ((0.05, 0.28, 0.18), 0.5, 0.5, 0),
    "NC_roof_dark": ((0.16, 0.16, 0.18), 0.95, 0, 0),
    "NC_roof_brown": ((0.28, 0.16, 0.12), 0.95, 0, 0),
    "NC_roof_gray": ((0.30, 0.31, 0.34), 0.95, 0, 0),
    "NC_copper": ((0.30, 0.55, 0.45), 0.6, 0.4, 0),
    "NC_siding_white": ((0.88, 0.88, 0.84), 0.8, 0, 0),
    "NC_siding_beige": ((0.80, 0.72, 0.56), 0.8, 0, 0),
    "NC_siding_blue": ((0.40, 0.55, 0.70), 0.8, 0, 0),
    "NC_siding_gray": ((0.55, 0.58, 0.60), 0.8, 0, 0),
    "NC_siding_green": ((0.45, 0.58, 0.45), 0.8, 0, 0),
    "NC_siding_yellow": ((0.85, 0.74, 0.40), 0.8, 0, 0),
    "NC_shutter": ((0.14, 0.22, 0.34), 0.8, 0, 0),
    "NC_awning_green": ((0.06, 0.34, 0.20), 0.9, 0, 0),
    "NC_awning_red": ((0.60, 0.10, 0.10), 0.9, 0, 0),
    "NC_awning_blue": ((0.10, 0.20, 0.50), 0.9, 0, 0),
    "NC_sign": ((0.95, 0.85, 0.20), 0.6, 0, 0.3),
    "NC_hydrant": ((0.75, 0.10, 0.08), 0.5, 0.2, 0),
    "NC_mailbox": ((0.10, 0.24, 0.55), 0.5, 0.2, 0),
    "NC_water_wood": ((0.34, 0.22, 0.13), 0.9, 0, 0),
    "NC_lamp": ((1.00, 0.92, 0.65), 0.4, 0, 1.2),
    # машины
    "NC_car_red": ((0.60, 0.06, 0.06), 0.35, 0.3, 0),
    "NC_car_blue": ((0.08, 0.18, 0.50), 0.35, 0.3, 0),
    "NC_car_white": ((0.88, 0.88, 0.90), 0.35, 0.3, 0),
    "NC_car_black": ((0.05, 0.05, 0.06), 0.3, 0.3, 0),
    "NC_car_silver": ((0.55, 0.57, 0.60), 0.3, 0.5, 0),
    "NC_car_green": ((0.08, 0.35, 0.22), 0.35, 0.3, 0),
    "NC_car_taxi": ((0.95, 0.70, 0.05), 0.35, 0.3, 0),
    "NC_car_orange": ((0.85, 0.40, 0.08), 0.35, 0.3, 0),
    "NC_bus_blue": ((0.06, 0.22, 0.55), 0.4, 0.2, 0),
    "NC_car_glass": ((0.10, 0.16, 0.20), 0.05, 0.1, 0),
    "NC_tire": ((0.04, 0.04, 0.05), 0.9, 0, 0),
    "NC_rim": ((0.70, 0.72, 0.75), 0.3, 0.8, 0),
    "NC_plastic": ((0.10, 0.10, 0.11), 0.7, 0, 0),
    "NC_light_head": ((1.00, 0.95, 0.80), 0.2, 0, 2.0),
    "NC_light_tail": ((0.90, 0.05, 0.05), 0.2, 0, 1.5),
    "NC_light_amber": ((1.00, 0.60, 0.05), 0.2, 0, 1.0),
    # Original Japanese district palette: restrained bases, deliberate shop accents.
    "NC_JP_plaster_cream": ((0.58, 0.49, 0.37), 0.94, 0, 0),
    "NC_JP_plaster_sand": ((0.43, 0.32, 0.23), 0.94, 0, 0),
    "NC_JP_concrete": ((0.34, 0.36, 0.34), 0.98, 0, 0),
    "NC_JP_concrete_dark": ((0.15, 0.18, 0.19), 0.92, 0, 0),
    "NC_JP_concrete_warm": ((0.43, 0.36, 0.28), 0.97, 0, 0),
    "NC_JP_concrete_cool": ((0.27, 0.33, 0.36), 0.97, 0, 0),
    "NC_JP_wood": ((0.31, 0.19, 0.11), 0.88, 0, 0),
    "NC_JP_wood_dark": ((0.16, 0.10, 0.07), 0.88, 0, 0),
    "NC_JP_wood_light": ((0.52, 0.35, 0.21), 0.88, 0, 0),
    "NC_JP_tile": ((0.15, 0.20, 0.27), 0.92, 0, 0),
    "NC_JP_tile_warm": ((0.33, 0.21, 0.16), 0.92, 0, 0),
    "NC_JP_lattice": ((0.13, 0.12, 0.11), 0.82, 0, 0),
    "NC_JP_metal": ((0.13, 0.16, 0.17), 0.55, 0.55, 0),
    "NC_JP_glass": ((0.22, 0.34, 0.39), 0.12, 0.1, 0),
    "NC_JP_glass_lit": ((0.49, 0.56, 0.48), 0.18, 0, 0.15),
    "NC_JP_shop_green": ((0.13, 0.32, 0.25), 0.8, 0, 0),
    "NC_JP_shop_red": ((0.57, 0.13, 0.10), 0.8, 0, 0),
    "NC_JP_shop_cream": ((0.87, 0.78, 0.56), 0.82, 0, 0),
    "NC_JP_sign_cream": ((0.91, 0.82, 0.62), 0.72, 0, 0.08),
    "NC_JP_sign_red": ((0.58, 0.12, 0.09), 0.72, 0, 0.08),
    "NC_JP_vending_blue": ((0.15, 0.30, 0.47), 0.52, 0.12, 0),
    "NC_JP_vending_white": ((0.84, 0.84, 0.78), 0.52, 0.08, 0),
    "NC_JP_vending_red": ((0.60, 0.13, 0.12), 0.52, 0.08, 0),
    "NC_JP_product_orange": ((0.86, 0.37, 0.10), 0.58, 0, 0),
    "NC_JP_product_green": ((0.20, 0.42, 0.27), 0.58, 0, 0),
    "NC_JP_product_yellow": ((0.88, 0.68, 0.16), 0.58, 0, 0),
    "NC_JP_leaf_dark": ((0.10, 0.22, 0.15), 0.95, 0, 0),
    "NC_JP_leaf": ((0.20, 0.37, 0.22), 0.95, 0, 0),
    "NC_JP_leaf_light": ((0.34, 0.48, 0.25), 0.95, 0, 0),
    "NC_JP_tactile_yellow": ((0.95, 0.69, 0.18), 0.9, 0, 0),
    "NC_JP_ground": ((0.28, 0.34, 0.29), 1.0, 0, 0),
    "NC_JP_bike_frame": ((0.13, 0.20, 0.22), 0.48, 0.55, 0),
    "NC_JP_bike_rubber": ((0.035, 0.045, 0.048), 0.95, 0, 0),
    "NC_JP_bike_seat": ((0.10, 0.09, 0.08), 0.85, 0, 0),
    "NC_JP_light_housing": ((0.12, 0.16, 0.17), 0.58, 0.2, 0),
    "NC_JP_light_emissive": ((1.0, 0.78, 0.38), 0.2, 0, 1.7),
    "NC_JP_wire": ((0.075, 0.09, 0.095), 0.8, 0.15, 0),
    "NC_JP_signal_red": ((0.72, 0.035, 0.025), 0.25, 0, 0.8),
    "NC_JP_signal_amber": ((0.95, 0.45, 0.035), 0.25, 0, 0.8),
    "NC_JP_signal_green": ((0.12, 0.58, 0.22), 0.25, 0, 0.8),
    "NC_JP_noren_indigo": ((0.075, 0.13, 0.22), 0.94, 0, 0),
    "NC_JP_noren_burgundy": ((0.34, 0.075, 0.09), 0.94, 0, 0),
    "NC_JP_lantern_red": ((0.60, 0.10, 0.075), 0.62, 0, 0.12),
    "NC_JP_lantern_warm": ((0.95, 0.62, 0.30), 0.45, 0, 0.85),
    "NC_JP_brass": ((0.60, 0.40, 0.16), 0.48, 0.62, 0),
    "NC_JP_brand_ink": ((0.07, 0.10, 0.12), 0.9, 0, 0),
    "NC_JP_shop_backlit": ((0.95, 0.75, 0.43), 0.38, 0, 0.22),
    "NC_JP_shop_display": ((0.31, 0.36, 0.34), 0.78, 0, 0),
    # GO-1 shop-house palette: warmer plaster, deeper timber, tiled roofs and shop interiors.
    "NC_JP_plaster_warm": ((0.68, 0.58, 0.45), 0.94, 0, 0),
    "NC_JP_plaster_gray": ((0.50, 0.51, 0.48), 0.96, 0, 0),
    "NC_JP_wood_mid": ((0.36, 0.22, 0.12), 0.88, 0, 0),
    "NC_JP_wood_red": ((0.30, 0.13, 0.09), 0.88, 0, 0),
    "NC_JP_tile_dark": ((0.10, 0.12, 0.15), 0.92, 0, 0),
    "NC_JP_tile_blue": ((0.16, 0.22, 0.29), 0.90, 0, 0),
    "NC_JP_awning_cream": ((0.81, 0.73, 0.54), 0.90, 0, 0),
    "NC_JP_awning_green": ((0.09, 0.30, 0.21), 0.90, 0, 0),
    "NC_JP_awning_red": ((0.55, 0.12, 0.10), 0.90, 0, 0),
    "NC_JP_sign_white": ((0.92, 0.89, 0.80), 0.70, 0, 0.06),
    "NC_JP_interior_warm": ((0.55, 0.42, 0.28), 0.92, 0, 0),
    "NC_JP_interior_floor": ((0.29, 0.23, 0.17), 0.88, 0, 0),
    "NC_JP_plant_leaf": ((0.18, 0.36, 0.20), 0.95, 0, 0),
    "NC_JP_planter": ((0.22, 0.20, 0.17), 0.92, 0, 0),
    "NC_JP_glass_shop": ((0.24, 0.36, 0.40), 0.08, 0.05, 0),
    "NC_JP_glass_warm": ((0.55, 0.46, 0.30), 0.15, 0, 0.12),
    "NC_JP_steel": ((0.25, 0.27, 0.28), 0.42, 0.70, 0),
    "NC_JP_roof_gravel": ((0.26, 0.27, 0.26), 1.0, 0, 0),
    "NC_JP_light_panel": ((1.00, 0.86, 0.55), 0.30, 0, 1.40),
    "NC_JP_paper": ((0.90, 0.84, 0.68), 0.85, 0, 0),
    # GO-1 secondary palette: lived-in details that read at street distance.
    "NC_JP_stone_base": ((0.33, 0.32, 0.29), 0.96, 0, 0),
    "NC_JP_planter_soil": ((0.15, 0.11, 0.075), 1.0, 0, 0),
    "NC_JP_laundry_blue": ((0.42, 0.55, 0.66), 0.92, 0, 0),
    "NC_JP_laundry_white": ((0.80, 0.79, 0.73), 0.92, 0, 0),
    "NC_JP_aluminum": ((0.44, 0.46, 0.47), 0.38, 0.72, 0),
    "NC_JP_tile_ridge": ((0.12, 0.15, 0.19), 0.88, 0, 0),
}

# Shop glazing is genuinely transparent; upper residential glazing stays opaque.
MATERIAL_ALPHA = {
    "NC_JP_glass_shop": 0.34,
    "NC_JP_glass_warm": 0.42,
}

# ======================================================================================================
# 2. ГЕОМЕТРИЯ (чистый Python — ничего не требует от Blender)
# ======================================================================================================


class Part:
    """Один сегмент модели: вершины, грани (в т.ч. n-угольники), материал на грань, UV по граням."""

    def __init__(self, name, origin=(0.0, 0.0, 0.0)):
        self.name = name
        self.origin = origin
        self.verts = []
        self._vmap = {}
        self.faces = []
        self.fmat = []
        self.mats = []
        self.uvs = []   # для каждой грани — список (u, v) по углам

    def _mi(self, m):
        if m not in self.mats:
            self.mats.append(m)
        return self.mats.index(m)

    def _v(self, p):
        k = (round(p[0], 5), round(p[1], 5), round(p[2], 5))
        i = self._vmap.get(k)
        if i is None:
            i = len(self.verts)
            self._vmap[k] = i
            self.verts.append(k)
        return i

    def face(self, pts, m):
        """Грань по точкам (против часовой стрелки снаружи). UV — по доминирующей оси нормали (1 м = 1 единица)."""
        ax, ay, az = pts[0]
        bx, by, bz = pts[1]
        cx, cy, cz = pts[2]
        ux, uy, uz = bx - ax, by - ay, bz - az
        vx, vy, vz = cx - ax, cy - ay, cz - az
        nx, ny, nz = uy * vz - uz * vy, uz * vx - ux * vz, ux * vy - uy * vx
        if abs(nz) >= abs(nx) and abs(nz) >= abs(ny):
            uv = [(p[0], p[1]) for p in pts]
        elif abs(ny) >= abs(nx):
            uv = [(p[0], p[2]) for p in pts]
        else:
            uv = [(p[1], p[2]) for p in pts]
        self.faces.append([self._v(p) for p in pts])
        self.fmat.append(self._mi(m))
        self.uvs.append(uv)

    def ellipsoid(self, center, radii, material, segments=12, latitude_rings=6):
        """Faceted UV ellipsoid; used for foliage clusters, not as a placeholder primitive."""
        cx, cy, cz = center
        rx, ry, rz = radii
        if min(rx, ry, rz) <= 0 or segments < 6 or latitude_rings < 3:
            raise ValueError("Invalid ellipsoid dimensions or tessellation")
        rings = []
        for ring_index in range(1, latitude_rings):
            latitude = -math.pi * 0.5 + math.pi * ring_index / latitude_rings
            radial = math.cos(latitude)
            z = cz + rz * math.sin(latitude)
            ring = [
                (cx + rx * radial * math.cos(2.0 * math.pi * i / segments),
                 cy + ry * radial * math.sin(2.0 * math.pi * i / segments),
                 z)
                for i in range(segments)
            ]
            rings.append(ring)
        bottom = (cx, cy, cz - rz)
        top = (cx, cy, cz + rz)
        for i in range(segments):
            j = (i + 1) % segments
            self.face([bottom, rings[0][j], rings[0][i]], material)
            self.face([top, rings[-1][i], rings[-1][j]], material)
        for lower, upper in zip(rings, rings[1:]):
            for i in range(segments):
                j = (i + 1) % segments
                self.face([lower[i], lower[j], upper[j], upper[i]], material)

    def rod(self, start, end, radius, material, segments=8):
        """Low-poly cylindrical strut between arbitrary 3D points."""
        if radius <= 0 or segments < 6:
            raise ValueError("Invalid rod radius or segment count")
        dx, dy, dz = (end[i] - start[i] for i in range(3))
        length = math.sqrt(dx * dx + dy * dy + dz * dz)
        if length <= 1e-8:
            raise ValueError("Rod endpoints must be distinct")
        direction = (dx / length, dy / length, dz / length)
        reference = (0.0, 0.0, 1.0) if abs(direction[2]) < 0.9 else (0.0, 1.0, 0.0)
        side = (
            direction[1] * reference[2] - direction[2] * reference[1],
            direction[2] * reference[0] - direction[0] * reference[2],
            direction[0] * reference[1] - direction[1] * reference[0],
        )
        side_len = math.sqrt(sum(v * v for v in side))
        side = tuple(v / side_len * radius for v in side)
        up = (
            direction[1] * side[2] - direction[2] * side[1],
            direction[2] * side[0] - direction[0] * side[2],
            direction[0] * side[1] - direction[1] * side[0],
        )
        lower, upper = [], []
        for i in range(segments):
            angle = 2.0 * math.pi * i / segments
            radial = tuple(side[k] * math.cos(angle) + up[k] * math.sin(angle) for k in range(3))
            lower.append(tuple(start[k] + radial[k] for k in range(3)))
            upper.append(tuple(end[k] + radial[k] for k in range(3)))
        for i in range(segments):
            j = (i + 1) % segments
            self.face([lower[i], lower[j], upper[j], upper[i]], material)
        self.face(list(reversed(lower)), material)
        self.face(upper, material)

    def torus_x(self, center, major_radius, minor_radius, material,
                major_segments=16, minor_segments=6):
        """Faceted torus whose axle is local X; useful for bicycle and machinery wheels."""
        if major_radius <= minor_radius or minor_radius <= 0:
            raise ValueError("Torus requires major_radius > minor_radius > 0")
        if major_segments < 8 or minor_segments < 4:
            raise ValueError("Torus tessellation is too low")
        cx, cy, cz = center
        rings = []
        for i in range(major_segments):
            theta = 2.0 * math.pi * i / major_segments
            row = []
            for j in range(minor_segments):
                phi = 2.0 * math.pi * j / minor_segments
                radial = major_radius + minor_radius * math.cos(phi)
                row.append((
                    cx + minor_radius * math.sin(phi),
                    cy + radial * math.cos(theta),
                    cz + radial * math.sin(theta),
                ))
            rings.append(row)
        for i in range(major_segments):
            ni = (i + 1) % major_segments
            for j in range(minor_segments):
                nj = (j + 1) % minor_segments
                self.face([rings[i][j], rings[ni][j], rings[ni][nj], rings[i][nj]], material)

    # ---- примитивы -----------------------------------------------------------------------------
    def box(self, x0, y0, z0, x1, y1, z1, m, skip=""):
        """Параллелепипед. skip: буквы граней, которые не строить: f(-Y) k(+Y) w(-X) e(+X) t(+Z) b(-Z)."""
        if x1 < x0:
            x0, x1 = x1, x0
        if y1 < y0:
            y0, y1 = y1, y0
        if z1 < z0:
            z0, z1 = z1, z0
        if "f" not in skip:
            self.face([(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)], m)
        if "k" not in skip:
            self.face([(x1, y1, z0), (x0, y1, z0), (x0, y1, z1), (x1, y1, z1)], m)
        if "w" not in skip:
            self.face([(x0, y1, z0), (x0, y0, z0), (x0, y0, z1), (x0, y1, z1)], m)
        if "e" not in skip:
            self.face([(x1, y0, z0), (x1, y1, z0), (x1, y1, z1), (x1, y0, z1)], m)
        if "t" not in skip:
            self.face([(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)], m)
        if "b" not in skip:
            self.face([(x0, y1, z0), (x1, y1, z0), (x1, y0, z0), (x0, y0, z0)], m)

    def prism(self, bot, top, m):
        """Призма из двух четырёхугольников (одинаковый обход, против часовой при взгляде сверху)."""
        n = len(bot)
        self.face(list(top), m)
        self.face(list(reversed(bot)), m)
        for i in range(n):
            j = (i + 1) % n
            self.face([bot[i], bot[j], top[j], top[i]], m)

    def frustum(self, axis, c, a0, a1, r0, r1, n, m, caps=True):
        """Цилиндр/конус вдоль оси axis ('x','y','z') от a0 до a1, центр кольца c=(u,v) в двух других осях."""
        def P(u, v, w):
            if axis == "z":
                return (u, v, w)
            if axis == "x":
                return (w, u, v)
            return (u, w, v)   # 'y': c=(x,z), w=y
        cu, cv = c
        ang = [2 * math.pi * i / n for i in range(n)]
        b = [P(cu + r0 * math.cos(a), cv + r0 * math.sin(a), a0) for a in ang]
        t = [P(cu + r1 * math.cos(a), cv + r1 * math.sin(a), a1) for a in ang]
        for i in range(n):
            j = (i + 1) % n
            if r1 > 1e-6:
                self.face([b[i], b[j], t[j], t[i]], m)
            else:
                self.face([b[i], b[j], t[i]], m)
        if caps:
            if r1 > 1e-6:
                self.face(t, m)
            self.face(list(reversed(b)), m)

    def gable(self, x0, y0, x1, y1, z0, h, m, ridge="x", m_end=None):
        """Двускатная крыша; ridge — направление конька ('x' или 'y')."""
        m_end = m_end or m

        def P(x, y, z):
            return (x, y, z) if ridge == "x" else (y, x, z)
        ym = (y0 + y1) / 2.0
        z1 = z0 + h
        faces = [
            ([P(x0, y0, z0), P(x1, y0, z0), P(x1, ym, z1), P(x0, ym, z1)], m),
            ([P(x1, y1, z0), P(x0, y1, z0), P(x0, ym, z1), P(x1, ym, z1)], m),
            ([P(x0, y1, z0), P(x0, y0, z0), P(x0, ym, z1)], m_end),
            ([P(x1, y0, z0), P(x1, y1, z0), P(x1, ym, z1)], m_end),
            ([P(x0, y1, z0), P(x1, y1, z0), P(x1, y0, z0), P(x0, y0, z0)], m),
        ]
        for pts, mm in faces:
            self.face(pts if ridge == "x" else list(reversed(pts)), mm)

    # ---- «автомобильные» координаты: x вбок, f вперёд (перед = -Y Blender), z вверх ----------
    def box_f(self, x0, x1, f0, f1, z0, z1, m, skip=""):
        self.box(x0, -f1, z0, x1, -f0, z1, m, skip=skip.translate(str.maketrans("fk", "kf")))

    def prism_f(self, bot, top, m):
        """bot/top — точки (x, f, z) против часовой при взгляде сверху в системе (x вправо, f вперёд)."""
        bb = [(p[0], -p[1], p[2]) for p in bot]
        tt = [(p[0], -p[1], p[2]) for p in top]
        self.prism(list(reversed(bb)), list(reversed(tt)), m)

    def signed_volume(self):
        v = 0.0
        for f in self.faces:
            p0 = self.verts[f[0]]
            for i in range(1, len(f) - 1):
                p1, p2 = self.verts[f[i]], self.verts[f[i + 1]]
                v += (p0[0] * (p1[1] * p2[2] - p1[2] * p2[1]) - p0[1] * (p1[0] * p2[2] - p1[2] * p2[0])
                      + p0[2] * (p1[0] * p2[1] - p1[1] * p2[0])) / 6.0
        return v


class Asset:
    def __init__(self, name):
        self.name = name
        self.parts = []
        self.collider = None    # box bounds in local meters, or mesh part names
        self.collider_type = "box"
        self.collider_parts = []
        self.asset_type = "unclassified"
        self.pivot_type = "base_center"
        self.lot_size = None
        self.front_axis = "-Y"
        self.module_spec = None

    def part(self, name, origin=(0.0, 0.0, 0.0)):
        p = Part(name, origin)
        self.parts.append(p)
        return p

    def bounds(self):
        xs, ys, zs = [], [], []
        for p in self.parts:
            for v in p.verts:
                xs.append(v[0] + p.origin[0]); ys.append(v[1] + p.origin[1]); zs.append(v[2] + p.origin[2])
        return (min(xs), min(ys), min(zs), max(xs), max(ys), max(zs))

    def stats(self):
        return len(self.parts), sum(len(p.faces) for p in self.parts)


# ======================================================================================================
# 3. СТЕНЫ С ОКНАМИ
# ======================================================================================================
# Окно: dict(uc=центр от левого края фасада (если смотреть снаружи), w, h, sill, kind='win'|'door'|'shop')

def win(uc, w=1.0, h=1.7, sill=0.9, kind="win"):
    return {"uc": uc, "w": w, "h": h, "sill": sill, "kind": kind}


def even(length, n, w=1.0, h=1.7, sill=0.9, margin=0.0, kind="win"):
    span = (length - 2 * margin) / n
    return [win(margin + span * (i + 0.5), w, h, sill, kind) for i in range(n)]


def wall(part, mat, origin, u, n, length, thick, z0, h, wins):
    """Стена вдоль u (единичный вектор в XY), наружная нормаль n, с проёмами. Возвращает прямоугольники проёмов."""
    d = (-n[0], -n[1])
    rects = []

    def B(a0, a1, b0, b1, za, zb):
        if a1 - a0 < 1e-4 or zb - za < 1e-4:
            return
        p0 = (origin[0] + a0 * u[0] + b0 * d[0], origin[1] + a0 * u[1] + b0 * d[1])
        p1 = (origin[0] + a1 * u[0] + b1 * d[0], origin[1] + a1 * u[1] + b1 * d[1])
        part.box(min(p0[0], p1[0]), min(p0[1], p1[1]), za, max(p0[0], p1[0]), max(p0[1], p1[1]), zb, mat)

    cur = 0.0
    for w_ in sorted(wins, key=lambda q: q["uc"]):
        a0, a1 = w_["uc"] - w_["w"] / 2, w_["uc"] + w_["w"] / 2
        B(cur, a0, 0, thick, z0, z0 + h)                       # простенок
        zs, ze = z0 + w_["sill"], z0 + w_["sill"] + w_["h"]
        if w_["sill"] > 1e-4:
            B(a0, a1, 0, thick, z0, zs)                          # подоконная часть
        B(a0, a1, 0, thick, ze, z0 + h)                          # перемычка
        rects.append((a0, a1, zs, ze, w_["kind"]))
        cur = a1
    B(cur, length, 0, thick, z0, z0 + h)
    return rects


def opening_fill(glass, frames, trim, door, origin, u, n, thick, z0, rects, frame_m, glass_m, trim_m=None, door_m="NC_wood", shutters=None):
    """Стекло, рамы, наличники и двери в проёмах стены."""
    d = (-n[0], -n[1])

    def box_ab(part, a0, a1, b0, b1, za, zb, m):
        p0 = (origin[0] + a0 * u[0] + b0 * d[0], origin[1] + a0 * u[1] + b0 * d[1])
        p1 = (origin[0] + a1 * u[0] + b1 * d[0], origin[1] + a1 * u[1] + b1 * d[1])
        part.box(min(p0[0], p1[0]), min(p0[1], p1[1]), za, max(p0[0], p1[0]), max(p0[1], p1[1]), zb, m)

    for a0, a1, zs, ze, kind in rects:
        fw = 0.07
        if kind == "door":
            box_ab(door, a0 + 0.04, a1 - 0.04, thick * 0.35, thick * 0.6, z0 + 0.02, ze - 0.05, door_m)
            box_ab(frames, a0, a0 + fw, 0.0, thick * 0.7, z0, ze, frame_m)
            box_ab(frames, a1 - fw, a1, 0.0, thick * 0.7, z0, ze, frame_m)
            box_ab(frames, a0, a1, 0.0, thick * 0.7, ze - fw, ze, frame_m)
            continue
        box_ab(glass, a0 + fw, a1 - fw, thick * 0.4, thick * 0.55, zs + fw, ze - fw, glass_m)
        box_ab(frames, a0, a1, 0.0, thick * 0.7, zs, zs + fw, frame_m)
        box_ab(frames, a0, a1, 0.0, thick * 0.7, ze - fw, ze, frame_m)
        box_ab(frames, a0, a0 + fw, 0.0, thick * 0.7, zs, ze, frame_m)
        box_ab(frames, a1 - fw, a1, 0.0, thick * 0.7, zs, ze, frame_m)
        if kind == "win" and (a1 - a0) > 0.7:                    # средник
            box_ab(frames, (a0 + a1) / 2 - 0.025, (a0 + a1) / 2 + 0.025, thick * 0.3, thick * 0.65, zs, ze, frame_m)
        if trim is not None and kind != "shop":                  # каменные подоконник и перемычка
            box_ab(trim, a0 - 0.12, a1 + 0.12, -0.12, thick * 0.3, zs - 0.1, zs, trim_m or "NC_stone")
            box_ab(trim, a0 - 0.12, a1 + 0.12, -0.10, thick * 0.3, ze, ze + 0.16, trim_m or "NC_stone")
        if shutters is not None and kind == "win":
            box_ab(shutters, a0 - 0.45, a0 - 0.04, -0.06, 0.02, zs, ze, "NC_shutter")
            box_ab(shutters, a1 + 0.04, a1 + 0.45, -0.06, 0.02, zs, ze, "NC_shutter")


def floor_ring(asset, k, mat, z0, h, W, D, thick, fronts, backs, lefts, rights,
               frame_m="NC_frame_white", glass_m="NC_glass", trim=True, trim_m="NC_stone", door_m="NC_wood", shutters=False):
    """Этаж: 4 стены с окнами как отдельные сегменты Floor_k_Wall / _Glass / _Frames / _Trim (+ _Door)."""
    wallp = asset.part("Floor_%d_Wall" % k)
    glass = asset.part("Floor_%d_Glass" % k)
    frames = asset.part("Floor_%d_Frames" % k)
    tr = asset.part("Floor_%d_Trim" % k) if trim else None
    dr = asset.part("Floor_%d_Door" % k) if any(w_["kind"] == "door" for w_ in fronts + backs) else frames
    sh = asset.part("Floor_%d_Shutters" % k) if shutters else None
    sides = [
        ((-W / 2, -D / 2), (1, 0), (0, -1), W, fronts),
        ((W / 2, D / 2), (-1, 0), (0, 1), W, backs),
        ((-W / 2, D / 2), (0, -1), (-1, 0), D, lefts),
        ((W / 2, -D / 2), (0, 1), (1, 0), D, rights),
    ]
    for origin, u, n, length, wins in sides:
        rects = wall(wallp, mat, origin, u, n, length, thick, z0, h, wins)
        opening_fill(glass, frames, tr, dr, origin, u, n, thick, z0, rects, frame_m, glass_m, trim_m, door_m, sh)
    # перекрытие этажа (пол), чтобы здание не было полым сверху
    wallp.box(-W / 2 + thick, -D / 2 + thick, z0, W / 2 - thick, D / 2 - thick, z0 + 0.15, mat, skip="b")


# ======================================================================================================
# 4. ЗДАНИЯ: НЬЮ-ЙОРК
# ======================================================================================================

def fire_escape(asset, x0, x1, y_face, z_floors, depth=1.0, name="FireEscape", mat="NC_metal_dark"):
    """Пожарная лестница по фасаду: площадка с перилами на каждом этаже + стремянки между ними."""
    p = asset.part(name)
    zs = z_floors
    for i, z in enumerate(zs):
        p.box(x0, y_face - depth, z, x1, y_face, z + 0.06, mat)
        p.box(x0, y_face - depth, z + 0.06, x1, y_face - depth + 0.03, z + 0.95, mat)       # перила спереди
        p.box(x0, y_face - depth, z + 0.06, x0 + 0.03, y_face, z + 0.95, mat)
        p.box(x1 - 0.03, y_face - depth, z + 0.06, x1, y_face, z + 0.95, mat)
        for xx in (x0 + 0.02, (x0 + x1) / 2, x1 - 0.05):
            p.box(xx, y_face - depth, z + 0.06, xx + 0.03, y_face - depth + 0.03, z + 1.0, mat)
        if i + 1 < len(zs):                                                                  # стремянка на этаж выше
            lx = x1 - 0.55 if i % 2 == 0 else x0 + 0.25
            p.box(lx, y_face - depth + 0.1, z + 0.06, lx + 0.04, y_face - depth + 0.14, zs[i + 1], mat)
            p.box(lx + 0.35, y_face - depth + 0.1, z + 0.06, lx + 0.39, y_face - depth + 0.14, zs[i + 1], mat)
            for r in range(1, 7):
                zr = z + 0.06 + (zs[i + 1] - z - 0.06) * r / 7.0
                p.box(lx, y_face - depth + 0.1, zr, lx + 0.39, y_face - depth + 0.14, zr + 0.03, mat)
    return p


def cornice(asset, W, D, z, mat="NC_stone", depth=0.6, bracket=True):
    p = asset.part("Cornice")
    p.box(-W / 2 - 0.1, -D / 2 - depth, z, W / 2 + 0.1, -D / 2 + 0.2, z + 0.35, mat)                 # карниз спереди
    p.box(-W / 2 - 0.1, -D / 2 - depth * 0.7, z - 0.25, W / 2 + 0.1, -D / 2 + 0.1, z, mat)
    if bracket:
        n = max(3, int(W / 0.9))
        for i in range(n):
            x = -W / 2 + (i + 0.5) * W / n
            p.box(x - 0.12, -D / 2 - depth * 0.7, z - 0.55, x + 0.12, -D / 2, z - 0.25, mat)
    return p


def roof_flat(asset, W, D, z, parapet=0.6, mat="NC_roof_dark", wall_m="NC_stone"):
    r = asset.part("Roof")
    r.box(-W / 2, -D / 2, z, W / 2, D / 2, z + 0.2, mat)
    pp = asset.part("Parapet")
    t = 0.25
    pp.box(-W / 2, -D / 2, z + 0.2, W / 2, -D / 2 + t, z + 0.2 + parapet, wall_m)
    pp.box(-W / 2, D / 2 - t, z + 0.2, W / 2, D / 2, z + 0.2 + parapet, wall_m)
    pp.box(-W / 2, -D / 2 + t, z + 0.2, -W / 2 + t, D / 2 - t, z + 0.2 + parapet, wall_m)
    pp.box(W / 2 - t, -D / 2 + t, z + 0.2, W / 2, D / 2 - t, z + 0.2 + parapet, wall_m)
    return r


def water_tower(asset, x, y, z, mat_wood="NC_water_wood", name="WaterTower"):
    p = asset.part(name)
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.box(x + sx * 1.0 - 0.07, y + sy * 1.0 - 0.07, z, x + sx * 1.0 + 0.07, y + sy * 1.0 + 0.07, z + 2.2, "NC_metal_dark")
    p.box(x - 1.15, y - 1.15, z + 2.2, x + 1.15, y + 1.15, z + 2.3, "NC_metal_dark")
    p.frustum("z", (x, y), z + 2.3, z + 4.4, 1.35, 1.35, 12, mat_wood)
    p.frustum("z", (x, y), z + 4.4, z + 5.4, 1.45, 0.0, 12, "NC_roof_dark", caps=False)
    return p


def stoop(asset, W, D, base_h, door_x):
    """Крыльцо брауни-стоуна: ступени, боковые парапеты, перила."""
    p = asset.part("Stoop")
    r = asset.part("Stoop_Rail")
    steps = 7
    run = 0.32
    w = 1.5
    x0, x1 = door_x - w / 2, door_x + w / 2
    for i in range(steps):
        top = base_h * (steps - i) / steps
        p.box(x0, -D / 2 - run * (i + 1), 0, x1, -D / 2 - run * i, top, "NC_stone")
    for xx in (x0 - 0.2, x1):
        p.box(xx, -D / 2 - run * steps, 0, xx + 0.2, -D / 2, base_h + 0.15, "NC_stone")
        # балясины и поручень вдоль лестницы
        for i in range(steps + 1):
            yy = -D / 2 - run * i
            zz = base_h * (steps - i) / steps + 0.15
            r.box(xx + 0.08, yy - 0.03, zz, xx + 0.12, yy + 0.03, zz + 0.8, "NC_metal_dark")
        r.box(xx + 0.06, -D / 2 - run * steps, base_h + 0.95, xx + 0.14, -D / 2, base_h + 1.0, "NC_metal_dark")


def brownstone(floors=4, W=6.4, D=14.0, brick="NC_brownstone", name="NYC_Brownstone", seed=0, fire=True, windows_per_floor=2):
    rnd = random.Random(seed)
    A = Asset(name)
    FH, base = 3.3, 1.5
    H = base + floors * FH
    th = 0.4
    fnd = A.part("Foundation")
    fnd.box(-W / 2, -D / 2, 0, W / 2, D / 2, base, "NC_stone")
    door_u = rnd.choice([1.1, W - 1.1])
    stoop(A, W, D, base, -W / 2 + door_u)
    for k in range(floors):
        z0 = base + k * FH
        if k == 0:
            other = W - door_u
            fr = [win(door_u, 1.1, 2.4, 0.0, "door"), win(other, 1.1, 2.0, 0.9)]
        else:
            fr = even(W, windows_per_floor, 1.1, 2.1, 0.7, margin=0.4)
        bk = even(W, windows_per_floor, 1.1, 2.0, 0.8, margin=0.4)
        floor_ring(A, k + 1, brick, z0, FH, W, D, th, fr, bk, [], [], door_m=rnd.choice(["NC_wood", "NC_door_red", "NC_door_green"]))
    cornice(A, W, D, H)
    roof_flat(A, W, D, H + 0.1, 0.5)
    if fire:
        fire_escape(A, -W / 2 + 0.5, W / 2 - 0.5, -D / 2, [base + k * FH + 0.4 for k in range(1, floors)], 1.0)
    bulk = A.part("Roof_Bulkhead")
    bulk.box(W / 2 - 2.2, D / 2 - 3.0, H + 0.3, W / 2 - 0.4, D / 2 - 0.5, H + 2.5, "NC_brick_gray")
    A.collider = (-W / 2 - 0.2, -D / 2 - 2.6, 0, W / 2 + 0.2, D / 2, H + 0.7)
    return A


def midrise(floors=7, W=12.0, D=18.0, brick="NC_brick_red", name="NYC_Apartment", seed=0, awning="NC_awning_green"):
    rnd = random.Random(seed)
    A = Asset(name)
    FH, th = 3.2, 0.45
    H = 4.4 + (floors - 1) * FH
    # первый этаж — магазины с большими витринами и тентом
    shop = [win(1.8, 2.4, 3.0, 0.55, "shop"), win(4.6, 2.4, 3.0, 0.55, "shop"), win(7.4, 1.2, 2.5, 0.0, "door"), win(10.2, 2.4, 3.0, 0.55, "shop")]
    floor_ring(A, 1, "NC_concrete", 0, 4.4, W, D, th, shop, even(W, 3, 1.4, 2.4, 0.7), [], [], frame_m="NC_frame_dark", trim=False, door_m="NC_door_green")
    aw = A.part("Awning")
    aw.prism([(-W / 2, -D / 2 - 1.6, 3.55), (W / 2, -D / 2 - 1.6, 3.55), (W / 2, -D / 2, 4.05), (-W / 2, -D / 2, 4.05)],
             [(-W / 2, -D / 2 - 1.6, 3.7), (W / 2, -D / 2 - 1.6, 3.7), (W / 2, -D / 2, 4.2), (-W / 2, -D / 2, 4.2)], awning)
    sign = A.part("Signboard")
    sign.box(-W / 2 + 0.6, -D / 2 - 0.2, 4.4 - 0.9, W / 2 - 0.6, -D / 2, 4.4 - 0.15, "NC_sign")
    for k in range(1, floors):
        z0 = 4.4 + (k - 1) * FH
        fr = even(W, 4, 1.2, 1.9, 0.8, margin=0.3)
        bk = even(W, 4, 1.2, 1.9, 0.8, margin=0.3)
        side = even(D, 5, 1.2, 1.9, 0.8, margin=1.2) if k >= 2 else []
        floor_ring(A, k + 1, brick, z0, FH, W, D, th, fr, bk, side, side)
    cornice(A, W, D, H, "NC_stone", 0.9)
    roof_flat(A, W, D, H + 0.1, 0.7)
    water_tower(A, -W / 4, 0, H + 0.3)
    fire_escape(A, -W / 2 + 1.2, -W / 2 + 4.2, -D / 2, [4.8 + i * FH for i in range(floors - 2)], 1.1)
    A.collider = (-W / 2 - 0.2, -D / 2 - 1.8, 0, W / 2 + 0.2, D / 2, H + 6)
    return A


def bodega(name="NYC_CornerStore", brick="NC_brick_brown", seed=0, floors=3, W=8.0, D=12.0, awning="NC_awning_red"):
    A = Asset(name)
    FH, th = 3.2, 0.4
    shop = [win(2.2, 3.4, 2.6, 0.5, "shop"), win(5.8, 1.2, 2.4, 0.0, "door")]
    side = [win(3.0, 2.8, 2.4, 0.5, "shop"), win(8.0, 2.8, 2.4, 0.5, "shop")]
    floor_ring(A, 1, "NC_concrete", 0, 4.0, W, D, th, shop, even(W, 2, 1.2, 1.6, 1.0), side, [], frame_m="NC_frame_dark", trim=False, door_m="NC_frame_dark")
    aw = A.part("Awning")
    aw.prism([(-W / 2, -D / 2 - 1.5, 3.2), (W / 2, -D / 2 - 1.5, 3.2), (W / 2, -D / 2, 3.7), (-W / 2, -D / 2, 3.7)],
             [(-W / 2, -D / 2 - 1.5, 3.35), (W / 2, -D / 2 - 1.5, 3.35), (W / 2, -D / 2, 3.85), (-W / 2, -D / 2, 3.85)], awning)
    sign = A.part("Signboard")
    sign.box(-W / 2 + 0.3, -D / 2 - 0.25, 3.5, W / 2 - 0.3, -D / 2 - 0.05, 4.0, "NC_sign")
    for k in range(1, floors):
        z0 = 4.0 + (k - 1) * FH
        floor_ring(A, k + 1, brick, z0, FH, W, D, th, even(W, 3, 1.1, 1.9, 0.8, margin=0.4), even(W, 3, 1.1, 1.9, 0.8, margin=0.4),
                   even(D, 3, 1.1, 1.9, 0.8, margin=1.0), [])
    H = 4.0 + (floors - 1) * FH
    cornice(A, W, D, H)
    roof_flat(A, W, D, H + 0.1, 0.5)
    A.collider = (-W / 2 - 0.2, -D / 2 - 1.6, 0, W / 2 + 0.2, D / 2, H + 0.8)
    return A


def tower(name="NYC_Tower", floors=(10, 8, 6), tiers=((16, 16), (12, 12), (8, 8)), glass="NC_glass", frame="NC_concrete_dark", FH=3.4, crown=True):
    """Ар-деко башня уступами: этаж = стена (бетон) + стеклянная лента, на каждом уступе карниз; шпиль наверху."""
    A = Asset(name)
    z = 0.0
    k = 0
    for ti, (nf, (W, D)) in enumerate(zip(floors, tiers)):
        for _ in range(nf):
            k += 1
            wp = A.part("Floor_%d_Wall" % k)
            wp.box(-W / 2, -D / 2, z, W / 2, D / 2, z + FH, frame)
            gp = A.part("Floor_%d_Glass" % k)
            gz0, gz1 = z + 0.9, z + FH - 0.35
            for s in ("f", "k"):
                y = -D / 2 - 0.05 if s == "f" else D / 2
                gp.box(-W / 2 + 0.5, y, gz0, W / 2 - 0.5, y + 0.05, gz1, glass, skip="b")
            for s in ("w", "e"):
                x = -W / 2 - 0.05 if s == "w" else W / 2
                gp.box(x, -D / 2 + 0.5, gz0, x + 0.05, D / 2 - 0.5, gz1, glass, skip="b")
            z += FH
        cp = A.part("Setback_%d" % (ti + 1))
        cp.box(-W / 2 - 0.3, -D / 2 - 0.3, z, W / 2 + 0.3, D / 2 + 0.3, z + 0.5, "NC_stone")
        z += 0.5
    if crown:
        W, D = tiers[-1]
        c = A.part("Crown")
        c.box(-W / 4, -D / 4, z, W / 4, D / 4, z + 3.5, "NC_stone")
        c.frustum("z", (0, 0), z + 3.5, z + 11.0, 1.6, 0.0, 8, "NC_copper", caps=False)
        z += 11.0
    W0, D0 = tiers[0]
    A.collider = (-W0 / 2 - 0.3, -D0 / 2 - 0.3, 0, W0 / 2 + 0.3, D0 / 2 + 0.3, z)
    return A


# ======================================================================================================
# 5. ЗДАНИЯ: ПРИГОРОД
# ======================================================================================================

def suburb_house(name="Suburb_House", siding="NC_siding_beige", roof="NC_roof_brown", seed=0, W=9.0, D=8.0, garage=True, two_story=True, shutters=True):
    rnd = random.Random(seed)
    A = Asset(name)
    FH, th = 2.8, 0.25
    base = A.part("Foundation")
    base.box(-W / 2 - 0.05, -D / 2 - 0.05, 0, W / 2 + 0.05, D / 2 + 0.05, 0.5, "NC_concrete")
    floors = 2 if two_story else 1
    door_u = rnd.choice([W * 0.3, W * 0.7])
    for k in range(floors):
        z0 = 0.5 + k * FH
        if k == 0:
            fr = [win(door_u, 1.0, 2.2, 0.0, "door"), win(W - door_u, 1.6, 1.3, 0.8)]
        else:
            fr = even(W, 3, 1.1, 1.3, 0.8, margin=0.5)
        bk = even(W, 3, 1.1, 1.3, 0.8, margin=0.5)
        sd = even(D, 1, 1.0, 1.3, 0.8)
        floor_ring(A, k + 1, siding, z0, FH, W, D, th, fr, bk, sd, sd, trim=False, shutters=shutters and k >= 0,
                   door_m=rnd.choice(["NC_door_red", "NC_door_green", "NC_wood"]))
    H = 0.5 + floors * FH
    r = A.part("Roof")
    r.gable(-W / 2 - 0.5, -D / 2 - 0.5, W / 2 + 0.5, D / 2 + 0.5, H, D * 0.38, roof, ridge="x", m_end=siding)
    ch = A.part("Chimney")
    ch.box(W / 4, 0.4, H + 0.5, W / 4 + 0.9, 1.3, H + 3.0, "NC_brick_red")
    # крыльцо с навесом
    po = A.part("Porch")
    po.box(door_u - 1.6 - W / 2, -D / 2 - 1.7, 0, door_u + 1.6 - W / 2, -D / 2, 0.45, "NC_concrete")
    for sx in (-1.5, 1.5):
        po.box(door_u - W / 2 + sx - 0.08, -D / 2 - 1.65, 0.45, door_u - W / 2 + sx + 0.08, -D / 2 - 1.5, 2.7, "NC_frame_white")
    po.box(door_u - W / 2 - 1.8, -D / 2 - 1.9, 2.7, door_u - W / 2 + 1.8, -D / 2 + 0.1, 2.9, roof)
    if garage:
        gw, gd = 4.2, D - 1.0
        gx = -W / 2 - gw / 2 + 0.01 if door_u > W / 2 else W / 2 + gw / 2 - 0.01
        ga = A.part("Garage")
        ga.box(gx - gw / 2, -gd / 2 - 0.5, 0, gx + gw / 2, gd / 2 - 0.5, 3.0, siding, skip="")
        gd_ = A.part("Garage_Door")
        gd_.box(gx - gw / 2 + 0.4, -gd / 2 - 0.5 - 0.06, 0.05, gx + gw / 2 - 0.4, -gd / 2 - 0.5, 2.5, "NC_frame_white")
        for i in range(4):
            gd_.box(gx - gw / 2 + 0.4, -gd / 2 - 0.5 - 0.09, 0.05 + 0.62 * i, gx + gw / 2 - 0.4, -gd / 2 - 0.5 - 0.06, 0.05 + 0.62 * i + 0.04, "NC_concrete")
        gr = A.part("Garage_Roof")
        gr.gable(gx - gw / 2 - 0.4, -gd / 2 - 0.9, gx + gw / 2 + 0.4, gd / 2 - 0.1, 3.0, 1.2, roof, ridge="y", m_end=siding)
    xs = [-W / 2 - (4.4 if garage and door_u > W / 2 else 0.5), W / 2 + (4.4 if garage and door_u <= W / 2 else 0.5)]
    A.collider = (xs[0], -D / 2 - 1.9, 0, xs[1], D / 2, H + D * 0.38)
    return A


def ranch_house(name="Suburb_Ranch", siding="NC_siding_green", roof="NC_roof_gray", seed=0, W=14.0, D=8.0):
    rnd = random.Random(seed)
    A = Asset(name)
    base = A.part("Foundation")
    base.box(-W / 2 - 0.05, -D / 2 - 0.05, 0, W / 2 + 0.05, D / 2 + 0.05, 0.4, "NC_concrete")
    fr = [win(2.0, 1.8, 1.3, 0.8), win(5.0, 1.0, 2.2, 0.0, "door"), win(8.0, 1.8, 1.3, 0.8)]
    floor_ring(A, 1, siding, 0.4, 2.8, W, D, 0.25, fr, even(W, 4, 1.4, 1.3, 0.8, margin=0.5), even(D, 1, 1.0, 1.3, 0.8), even(D, 1, 1.0, 1.3, 0.8), trim=False, shutters=True,
               door_m=rnd.choice(["NC_door_red", "NC_wood"]))
    r = A.part("Roof")
    r.gable(-W / 2 - 0.6, -D / 2 - 0.6, W / 2 + 0.6, D / 2 + 0.6, 3.2, D * 0.28, roof, ridge="x", m_end=siding)
    gd = A.part("Garage_Door")
    gd.box(W / 2 - 4.2, -D / 2 - 0.06, 0.45, W / 2 - 0.6, -D / 2, 2.6, "NC_frame_white")
    ch = A.part("Chimney")
    ch.box(-W / 4, 0, 3.2, -W / 4 + 0.9, 0.9, 5.4, "NC_brick_red")
    A.collider = (-W / 2 - 0.6, -D / 2 - 0.6, 0, W / 2 + 0.6, D / 2 + 0.6, 3.2 + D * 0.28)
    return A


# ======================================================================================================
# 6. УЛИЧНАЯ МЕБЕЛЬ
# ======================================================================================================

def prop_hydrant():
    A = Asset("Prop_Hydrant")
    p = A.part("Body")
    p.frustum("z", (0, 0), 0, 0.12, 0.2, 0.2, 10, "NC_metal_dark")
    p.frustum("z", (0, 0), 0.12, 0.75, 0.15, 0.13, 10, "NC_hydrant")
    p.frustum("z", (0, 0), 0.75, 0.9, 0.2, 0.2, 10, "NC_hydrant")
    p.frustum("z", (0, 0), 0.9, 1.0, 0.13, 0.0, 10, "NC_hydrant", caps=False)
    p.frustum("x", (0.5, 0), -0.28, 0.28, 0.07, 0.07, 8, "NC_hydrant")
    A.collider = (-0.3, -0.3, 0, 0.3, 0.3, 1.0)
    return A


def prop_lamp():
    A = Asset("Prop_StreetLamp")
    p = A.part("Pole")
    p.frustum("z", (0, 0), 0, 0.2, 0.18, 0.18, 8, "NC_metal_dark")
    p.frustum("z", (0, 0), 0.2, 7.0, 0.1, 0.07, 8, "NC_metal_dark")
    arm = A.part("Arm")
    arm.box(-0.05, -2.0, 6.7, 0.05, 0.0, 6.85, "NC_metal_dark")
    head = A.part("Head")
    head.box(-0.25, -2.5, 6.6, 0.25, -1.7, 6.8, "NC_metal_dark")
    head.box(-0.2, -2.4, 6.55, 0.2, -1.8, 6.6, "NC_lamp")
    A.collider = (-0.3, -2.6, 0, 0.3, 0.3, 7.0)
    return A


def prop_bench():
    A = Asset("Prop_Bench")
    p = A.part("Seat")
    p.box(-0.9, -0.25, 0.42, 0.9, 0.25, 0.47, "NC_wood")
    p.box(-0.9, 0.22, 0.47, 0.9, 0.27, 0.95, "NC_wood")
    f = A.part("Frame")
    for x in (-0.8, 0.8):
        f.box(x - 0.03, -0.25, 0, x + 0.03, 0.25, 0.45, "NC_metal_dark")
    A.collider = (-0.95, -0.3, 0, 0.95, 0.3, 0.95)
    return A


def prop_bin():
    A = Asset("Prop_TrashBin")
    p = A.part("Bin")
    p.frustum("z", (0, 0), 0, 0.85, 0.3, 0.35, 10, "NC_metal_green")
    p.frustum("z", (0, 0), 0.85, 0.92, 0.37, 0.37, 10, "NC_metal_dark")
    A.collider = (-0.4, -0.4, 0, 0.4, 0.4, 0.92)
    return A


def prop_mailbox():
    A = Asset("Prop_Mailbox")
    p = A.part("Box")
    p.box(-0.3, -0.25, 0.0, 0.3, 0.25, 0.1, "NC_metal_dark")
    p.box(-0.3, -0.25, 0.1, 0.3, 0.25, 1.1, "NC_mailbox")
    p.frustum("y", (0.0, 1.1), -0.25, 0.25, 0.3, 0.3, 10, "NC_mailbox")
    A.collider = (-0.35, -0.3, 0, 0.35, 0.3, 1.4)
    return A


def prop_subway():
    """Вход в метро: лестница вниз под зелёными перилами и шарами-фонарями."""
    A = Asset("Prop_SubwayEntrance")
    r = A.part("Rails")
    for sx in (-1.0, 1.0):
        r.box(sx - 0.05, -1.8, 0.0, sx + 0.05, 1.8, 0.08, "NC_metal_green")
        for yy in (-1.8, -0.6, 0.6, 1.8):
            r.box(sx - 0.05, yy - 0.04, 0.0, sx + 0.05, yy + 0.04, 1.1, "NC_metal_green")
        r.box(sx - 0.06, -1.8, 1.0, sx + 0.06, 1.8, 1.1, "NC_metal_green")
    for yy in (-1.8, 1.8):
        for sx in (-1.0, 1.0):
            g = A.part("Globe")
            g.frustum("z", (sx, yy), 1.1, 1.5, 0.15, 0.15, 8, "NC_lamp")
    s = A.part("Stairs")
    for i in range(8):
        s.box(-0.95, -1.7 + i * 0.4, -0.2 * (i + 1), 0.95, -1.3 + i * 0.4, 0.0, "NC_concrete_dark", skip="b")
    A.collider = (-1.1, -1.9, 0, 1.1, 1.9, 1.5)
    return A


def prop_fence(length=3.0):
    A = Asset("Prop_Fence")
    p = A.part("Fence")
    n = int(length / 0.15)
    for i in range(n + 1):
        x = -length / 2 + i * length / n
        p.box(x - 0.04, -0.02, 0, x + 0.04, 0.02, 1.0, "NC_frame_white")
    p.box(-length / 2, -0.03, 0.2, length / 2, 0.03, 0.28, "NC_frame_white")
    p.box(-length / 2, -0.03, 0.7, length / 2, 0.03, 0.78, "NC_frame_white")
    A.collider = (-length / 2, -0.1, 0, length / 2, 0.1, 1.0)
    return A


def prop_busstop():
    A = Asset("Prop_BusStop")
    p = A.part("Frame")
    for x in (-1.6, 1.6):
        p.box(x - 0.04, -0.8, 0, x + 0.04, -0.7, 2.5, "NC_metal_dark")
        p.box(x - 0.04, 0.7, 0, x + 0.04, 0.8, 2.5, "NC_metal_dark")
    r = A.part("Roof")
    r.box(-1.9, -1.0, 2.5, 1.9, 1.0, 2.62, "NC_bus_blue")
    g = A.part("Glass")
    g.box(-1.6, 0.72, 0.3, 1.6, 0.78, 2.4, "NC_glass", skip="b")
    b = A.part("Bench")
    b.box(-1.2, 0.3, 0.42, 1.2, 0.7, 0.48, "NC_wood")
    A.collider = (-1.9, -1.0, 0, 1.9, 1.0, 2.62)
    return A


# ======================================================================================================
# 7. JAPANESE DISTRICT — оригинальные модульные типологии и street props
# ======================================================================================================

def jp_floor_ring(asset, floor_index, width, depth, z0, height, wall_mat,
                  front_windows, back_windows=None, left_windows=None, right_windows=None,
                  thickness=0.20, frame_mat="NC_JP_wood_dark", glass_mat="NC_JP_glass",
                  trim_mat="NC_JP_concrete", door_mat="NC_JP_wood", shutters=False):
    """Метрический этаж прямоугольного японского участка; фасад расположен по локальной линии Y=0."""
    wall_part = asset.part("Floor_%d_Wall" % floor_index)
    glass = asset.part("Floor_%d_Glass" % floor_index)
    frames = asset.part("Floor_%d_Frames" % floor_index)
    trim = asset.part("Floor_%d_Trim" % floor_index)
    doors = asset.part("Floor_%d_Door" % floor_index)
    shutter_part = asset.part("Floor_%d_Shutters" % floor_index) if shutters else None

    sides = [
        ((0.0, 0.0), (1, 0), (0, -1), width, front_windows or []),
        ((width, depth), (-1, 0), (0, 1), width, back_windows or []),
        ((0.0, depth), (0, -1), (-1, 0), depth, left_windows or []),
        ((width, 0.0), (0, 1), (1, 0), depth, right_windows or []),
    ]
    for origin, u, normal, length, windows in sides:
        openings = wall(wall_part, wall_mat, origin, u, normal, length, thickness, z0, height, windows)
        opening_fill(glass, frames, trim, doors, origin, u, normal, thickness, z0, openings,
                     frame_mat, glass_mat, trim_mat, door_mat, shutter_part)
    # Continuous interior slab. Its thickness is real geometry, not an export-time scale.
    wall_part.box(thickness, thickness, z0, width - thickness, depth - thickness, z0 + 0.12,
                  wall_mat, skip="b")


def jp_add_lattice(part, x0, x1, front_y, z0, z1, material="NC_JP_lattice", spacing=0.14):
    """Наружная деревянная решётка с настоящей толщиной реек."""
    x = x0
    while x <= x1 + 1e-4:
        part.box(x, front_y - 0.035, z0, x + 0.035, front_y + 0.015, z1, material)
        x += spacing
    part.box(x0, front_y - 0.04, z0, x1, front_y + 0.02, z0 + 0.035, material)
    part.box(x0, front_y - 0.04, z1 - 0.035, x1, front_y + 0.02, z1, material)


def jp_add_balcony(asset, name, x0, x1, front_y, deck_z, depth=0.72):
    deck = asset.part(name + "_Deck")
    rail = asset.part(name + "_Rail")
    deck.box(x0, front_y - depth, deck_z, x1, front_y + 0.08, deck_z + 0.10, "NC_JP_concrete")
    rail.box(x0, front_y - depth, deck_z + 0.88, x1, front_y - depth + 0.045, deck_z + 0.94, "NC_JP_metal")
    rail.box(x0, front_y + 0.035, deck_z + 0.88, x1, front_y + 0.08, deck_z + 0.94, "NC_JP_metal")
    rail.box(x0, front_y - depth, deck_z + 0.10, x0 + 0.045, front_y + 0.08, deck_z + 0.94, "NC_JP_metal")
    rail.box(x1 - 0.045, front_y - depth, deck_z + 0.10, x1, front_y + 0.08, deck_z + 0.94, "NC_JP_metal")
    count = max(2, int((x1 - x0) / 0.32))
    for i in range(1, count):
        x = x0 + (x1 - x0) * i / count
        rail.box(x - 0.018, front_y - depth, deck_z + 0.10, x + 0.018, front_y - depth + 0.045, deck_z + 0.88, "NC_JP_metal")
    return deck, rail


def jp_add_ac_unit(asset, name, x, y, z, width=0.82, depth=0.34):
    body = asset.part(name + "_Body")
    body.box(x, y, z, x + width, y + depth, z + 0.48, "NC_JP_concrete")
    body.box(x + 0.08, y - 0.035, z + 0.10, x + width - 0.08, y + 0.015, z + 0.37, "NC_JP_metal")
    grille = asset.part(name + "_Grille")
    for i in range(7):
        xx = x + 0.16 + i * (width - 0.32) / 6
        grille.box(xx, y - 0.055, z + 0.14, xx + 0.025, y - 0.02, z + 0.33, "NC_JP_concrete_dark")


def jp_add_downpipe(asset, name, x, y, z0, z1):
    pipe = asset.part(name)
    pipe.frustum("z", (x, y), z0, z1, 0.035, 0.035, 8, "NC_JP_metal")
    for z in (z0 + 0.35, (z0 + z1) * 0.5, z1 - 0.35):
        pipe.box(x - 0.07, y - 0.035, z, x + 0.07, y + 0.035, z + 0.045, "NC_JP_metal")


def jp_add_noren(asset, name, x0, x1, front_y, top_z, height, fabric, accent):
    """Layered split shop curtain with weighted hems, seams and a real hanging rail."""
    rail = asset.part(name + "_Rail")
    rail.frustum("x", (front_y - 0.045, top_z + 0.04), x0 - 0.10, x1 + 0.10,
                 0.035, 0.035, 8, "NC_JP_wood_dark")
    rail.box(x0 - 0.12, front_y - 0.08, top_z + 0.01,
             x1 + 0.12, front_y - 0.01, top_z + 0.09, "NC_JP_wood_dark")
    cloth = asset.part(name + "_Panels")
    panel_count = 4
    gap = 0.055
    panel_width = (x1 - x0 - gap * (panel_count - 1)) / panel_count
    for index in range(panel_count):
        left = x0 + index * (panel_width + gap)
        right = left + panel_width
        drop = height + (0.10 if index % 2 else 0.0)
        cloth.box(left, front_y - 0.075, top_z - drop,
                  right, front_y - 0.015, top_z, fabric)
        # A restrained vertical woven stripe and weighted lower hem make the cloth readable.
        stripe_x = left + panel_width * 0.5
        cloth.box(stripe_x - 0.035, front_y - 0.086, top_z - drop + 0.10,
                  stripe_x + 0.035, front_y - 0.078, top_z - 0.10, accent)
        cloth.box(left, front_y - 0.09, top_z - drop,
                  right, front_y - 0.01, top_z - drop + 0.045, "NC_JP_wood_dark")


def jp_add_lantern(asset, name, x, front_y, z, body_material="NC_JP_lantern_red"):
    """Traditional compact shop lantern with frame, warm translucent core and hanging bracket."""
    part = asset.part(name)
    part.rod((x, front_y + 0.02, z + 0.66), (x, front_y - 0.28, z + 0.66),
             0.025, "NC_JP_metal", 8)
    part.box(x - 0.19, front_y - 0.34, z + 0.57,
             x + 0.19, front_y - 0.08, z + 0.65, "NC_JP_wood_dark")
    part.ellipsoid((x, front_y - 0.21, z + 0.34),
                   (0.145, 0.125, 0.27), body_material, 12, 6)
    part.ellipsoid((x, front_y - 0.34, z + 0.34),
                   (0.075, 0.035, 0.20), "NC_JP_lantern_warm", 10, 5)
    part.box(x - 0.19, front_y - 0.35, z + 0.04,
             x + 0.19, front_y - 0.07, z + 0.12, "NC_JP_wood_dark")
    part.frustum("z", (x, front_y - 0.21), z + 0.58, z + 0.70,
                 0.15, 0.08, 8, "NC_JP_wood_dark")


def jp_add_shop_display(asset, name, x0, x1, front_window_y=0.48):
    """Shallow interior display visible through the shop glazing, not a flat dark window."""
    rack = asset.part(name + "_Shelving")
    rack.box(x0, front_window_y, 0.52, x1, front_window_y + 0.10, 2.25,
             "NC_JP_shop_display")
    for z in (0.82, 1.35, 1.90):
        rack.box(x0 - 0.04, front_window_y - 0.08, z,
                 x1 + 0.04, front_window_y + 0.22, z + 0.06,
                 "NC_JP_wood_light")
    for index in range(10):
        x = x0 + 0.12 + index * (x1 - x0 - 0.24) / 10.0
        material = ("NC_JP_product_orange", "NC_JP_product_green", "NC_JP_product_yellow")[index % 3]
        rack.box(x, front_window_y - 0.015, 0.88,
                 x + 0.16, front_window_y + 0.12, 1.28, material)
        rack.box(x + 0.03, front_window_y - 0.015, 1.43,
                 x + 0.19, front_window_y + 0.12, 1.82, material)
    counter = asset.part(name + "_Counter")
    counter.box(x1 - 0.76, front_window_y - 0.03, 0.52,
                x1 + 0.20, front_window_y + 0.56, 1.28, "NC_JP_wood")
    counter.box(x1 - 0.70, front_window_y - 0.08, 1.28,
                x1 + 0.14, front_window_y + 0.62, 1.36, "NC_JP_shop_green")


def jp_add_vertical_shop_sign(asset, name, x, front_y, z0, accent):
    """Projecting double-sided vertical blade sign with a restrained graphic crest."""
    sign = asset.part(name)
    sign.box(x - 0.10, front_y - 0.64, z0,
             x + 0.10, front_y - 0.08, z0 + 1.42, "NC_JP_wood_dark")
    sign.box(x - 0.065, front_y - 0.69, z0 + 0.07,
             x + 0.065, front_y - 0.66, z0 + 1.35, accent)
    sign.ellipsoid((x, front_y - 0.72, z0 + 0.72),
                   (0.055, 0.025, 0.20), "NC_JP_sign_cream", 10, 5)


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
        part.rod((x_left, y, z_eave), (ridge_x, y, z_ridge), 0.018, material, 6)
        part.rod((x_right, y, z_eave), (ridge_x, y, z_ridge), 0.018, material, 6)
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
    # Side wall sign and meter cluster break up the blank party wall.
    service.box(W + 0.02, 1.95, z0 + 2.18, W + 0.07, 3.35, z0 + 2.82,
                "NC_JP_sign_cream")
    service.box(W + 0.07, 2.08, z0 + 2.28, W + 0.10, 2.34, z0 + 2.72,
                "NC_JP_brand_ink")
    service.box(W + 0.07, 2.48, z0 + 2.28, W + 0.10, 3.12, z0 + 2.46,
                "NC_JP_brand_ink")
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
    for y in (2.5, 5.0, 7.5):
        seams.box(-0.014, y - 0.012, base + 0.04, -0.002, y + 0.012,
                  base + height - 0.30, "NC_JP_concrete_dark")
        seams.box(W + 0.002, y - 0.012, base + 0.04, W + 0.014, y + 0.012,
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
                    0.014, "NC_JP_steel", 6)

    solar = asset.part(tag + "_Solar")
    for x in (2.95, 4.35):
        solar.rod((x, 1.05, z0 + 0.14), (x, 1.05, z0 + 0.62), 0.018,
                  "NC_JP_steel", 6)
        solar.rod((x, 2.55, z0 + 0.14), (x, 2.55, z0 + 0.94), 0.018,
                  "NC_JP_steel", 6)
    _jp_sloped_slab(solar, 2.80, 4.45, 1.10, 2.55, z0 + 0.60, z0 + 0.92,
                    0.055, "NC_glass_dark")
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
                    "NC_JP_tile_ridge", 6)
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
    for x in (0.0, W):
        side_timber.box(x - 0.035, 0.10, z0 + 0.30, x + 0.035, D - 0.10,
                        z0 + 0.44, "NC_JP_wood_dark")
        side_timber.box(x - 0.035, 0.10, z0 + 2.62, x + 0.035, D - 0.10,
                        z0 + 2.78, "NC_JP_wood_dark")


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
    for x in (0.0, W):
        side_timber.box(x - 0.03, 0.10, base, x + 0.03, D - 0.10,
                        base + 0.12, "NC_JP_wood_dark")
        side_timber.box(x - 0.03, 0.10, base + 2.32, x + 0.03, D - 0.10,
                        base + 2.44, "NC_JP_wood_dark")


def jp_build_traditional_roof(asset, z0=0.0, tag="Roof"):
    W, D = _JP_SHOP_WIDTH, _JP_SHOP_DEPTH
    rise = 2.05
    eave = z0 + 0.12

    roof = asset.part(tag + "_Gable_Profile")
    # gable(ridge="y") transposes its arguments, so pass depth as X and
    # footprint as Y to keep the ridge running front-to-back.
    roof.gable(-0.65, -0.45, D + 0.65, W + 0.45, eave, rise,
               "NC_JP_tile_blue", ridge="y", m_end="NC_JP_plaster_warm")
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
                        0.028, "NC_JP_wood_mid", 6)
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

def _jp_chamfer_panel(part, a, b, z0, z1, thickness, material, offset=0.0):
    """Solid panel on the 45-degree front-left corner cut.

    ``offset`` pushes the panel outward along the corner normal so a fascia
    panel can sit flush with the perpendicular shop-front signs.
    """
    normal = 0.7071067811865476
    shift = offset * normal
    a = (a[0] - shift, a[1] - shift)
    b = (b[0] - shift, b[1] - shift)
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
    _jp_chamfer_panel(chamfer_glass, corner_a, corner_m, base + 0.06, 3.10,
                      0.05, "NC_JP_glass_shop")
    _jp_chamfer_panel(chamfer_glass, corner_m, corner_b, base + 0.06, 3.10,
                      0.05, "NC_JP_glass_shop")

    chamfer_frames = asset.part(tag + "_Corner_Chamfer_Frames")
    for z in (base + 0.02, base + 0.78, base + 1.72, 3.10):
        chamfer_frames.rod((corner_a[0], corner_a[1], z),
                           (corner_b[0], corner_b[1], z), 0.040,
                           "NC_JP_aluminum", 7)
    for point in (corner_a, (0.25, 1.45), corner_m,
                  (1.45, 0.25), corner_b):
        chamfer_frames.rod((point[0], point[1], base),
                           (point[0], point[1], 3.12), 0.045,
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
    front_sign.box(1.58, -0.28, 3.20, W, 0.0, 4.05, "NC_JP_sign_white")
    front_sign.box(1.58, -0.30, 3.20, W, -0.26, 3.42, "NC_JP_shop_red")
    for index in range(5):
        x = 2.20 + index * 0.52
        front_sign.box(x, -0.315, 3.56, x + 0.24, -0.295, 3.86,
                       "NC_JP_brand_ink")
    front_sign.ellipsoid((6.90, -0.305, 3.71), (0.20, 0.035, 0.20),
                         "NC_JP_shop_red", 12, 6)
    front_sign.ellipsoid((6.90, -0.325, 3.71), (0.07, 0.02, 0.07),
                         "NC_JP_sign_white", 10, 5)

    side_sign = asset.part(tag + "_Side_Signage")
    side_sign.box(-0.28, 1.58, 3.20, 0.0, D, 4.05, "NC_JP_sign_white")
    side_sign.box(-0.30, 1.58, 3.20, -0.26, D, 3.42, "NC_JP_shop_red")
    for index in range(5):
        y = 2.25 + index * 0.52
        side_sign.box(-0.315, y, 3.56, -0.295, y + 0.24, 3.86,
                      "NC_JP_brand_ink")

    # The chamfer fascia is pushed out to the same plane as the front/side
    # signs, so the band wraps the corner without a recessed notch.
    chamfer_sign = asset.part(tag + "_Corner_Signage")
    _jp_chamfer_panel(chamfer_sign, corner_a, corner_b, 3.20, 4.05, 0.28,
                      "NC_JP_sign_white", offset=0.28)
    _jp_chamfer_panel(chamfer_sign, corner_a, corner_b, 3.20, 3.42, 0.02,
                      "NC_JP_shop_red", offset=0.30)
    for z in (3.56, 3.76):
        chamfer_sign.rod((0.208, 1.068, z), (0.528, 0.748, z), 0.028,
                         "NC_JP_brand_ink", 6)
        chamfer_sign.rod((0.748, 0.528, z), (1.068, 0.208, z), 0.028,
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


# ------------------------------------------------------------------------------------------------------
# Module packaging and compositions
# ------------------------------------------------------------------------------------------------------

def _jp_shop_module_spec(role, variant, height, compatible_roles,
                         bottom_compatible_roles, width=5.0, depth=10.0,
                         family="jp_shop_house_5x10"):
    return {
        "family": family,
        "role": role,
        "variant": variant,
        "footprintMeters": [float(width), float(depth)],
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
                    bottom_compatible_roles, width=5.0, depth=10.0,
                    family="jp_shop_house_5x10"):
    module = Asset(name)
    module.asset_type = "building.module." + role
    module.pivot_type = "lot_front_left_ground"
    module.lot_size = (float(width), float(depth))
    module.front_axis = "-Y"
    builder(module)
    # Builders may allocate placeholder slots for optional detail; drop the
    # ones that ended up empty so a module never exports shapeless nodes.
    module.parts = [part for part in module.parts if part.faces]
    if not module.parts:
        raise ValueError("Shop-house module has no geometry: " + name)
    module.collider = (-0.10, -0.10, 0.0, width + 0.10, depth + 0.10, height)
    module.module_spec = _jp_shop_module_spec(
        role, variant, height, compatible_roles, bottom_compatible_roles,
        width, depth, family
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


def _compose_narrow_shop_house(name, ground, upper_modules, roof):
    """Tall narrow composition with continuous edge fins and an upper blade sign."""
    building = _compose_shop_house_from_modules(
        name, ground, upper_modules, roof
    )
    base = ground.module_spec["moduleHeightMeters"]
    top = base + sum(module.module_spec["moduleHeightMeters"]
                     for module in upper_modules)
    fins = building.part("Upper_Continuous_Fins")
    fins.box(-0.04, -0.16, base, 0.06, 0.02, top, "NC_JP_concrete_dark")
    fins.box(4.94, -0.16, base, 5.04, 0.02, top, "NC_JP_concrete_dark")
    _jp_modern_blade_sign(building, "Upper_Blade_Sign", 4.88, -0.10,
                          top - 5.6, top - 0.5, "NC_JP_shop_red")
    return building


def jp_shop_house_module_library(seed=0):
    """Independent, exportable shop-house modules and four composed buildings."""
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
    upper_narrow_balcony = _jp_shop_module(
        "JP_ShopHouse_Module_Upper_Narrow_Balcony", "upper_floor.residential",
        "narrow_twin_balconies", 3.00,
        lambda asset: jp_build_narrow_upper(asset, variant="balcony"),
        ["upper_floor.residential", "roof.crown_terrace"],
        ["ground_floor.shop", "upper_floor.residential"],
    )
    upper_narrow_bay = _jp_shop_module(
        "JP_ShopHouse_Module_Upper_Narrow_Bay", "upper_floor.residential",
        "narrow_bay_window", 3.00,
        lambda asset: jp_build_narrow_upper(asset, variant="bay"),
        ["upper_floor.residential", "roof.crown_terrace"],
        ["ground_floor.shop", "upper_floor.residential"],
    )
    roof_crown = _jp_shop_module(
        "JP_ShopHouse_Module_Roof_Crown", "roof", "crown_terrace_penthouse",
        3.20,
        lambda asset: jp_build_crown_roof(asset),
        [],
        ["upper_floor.residential"],
    )
    ground_corner = _jp_shop_module(
        "JP_ShopHouse_Module_Ground_Corner", "ground_floor.shop",
        "chamfered_corner_storefront", 4.20,
        lambda asset: jp_build_corner_ground(asset),
        ["upper_floor.residential"],
        ["lot.foundation"],
        width=10.0, depth=10.0, family="jp_corner_shop_10x10",
    )
    upper_corner = _jp_shop_module(
        "JP_ShopHouse_Module_Upper_Corner_Loft", "upper_floor.residential",
        "corner_loft_billboard", 3.00,
        lambda asset: jp_build_corner_upper(asset),
        ["upper_floor.residential", "roof.corner_canopy"],
        ["ground_floor.shop", "upper_floor.residential"],
    )
    roof_corner = _jp_shop_module(
        "JP_ShopHouse_Module_Roof_Corner", "roof", "corner_sign_canopy", 2.60,
        lambda asset: jp_build_corner_roof(asset),
        [],
        ["upper_floor.residential"],
        width=10.0, depth=10.0, family="jp_corner_shop_10x10",
    )

    modules = [ground_modern, ground_traditional, upper_balcony, upper_ribbon,
               upper_terrace, upper_traditional, roof_flat, roof_gable,
               upper_narrow_balcony, upper_narrow_bay, roof_crown,
               ground_corner, upper_corner, roof_corner]
    buildings = [
        _compose_shop_house_from_modules(
            "JP_ShopHouse_01", ground_modern,
            [upper_balcony, upper_ribbon, upper_terrace], roof_flat
        ),
        _compose_shop_house_from_modules(
            "JP_ShopHouse_02", ground_traditional, [upper_traditional],
            roof_gable
        ),
        _compose_narrow_shop_house(
            "JP_ShopHouse_03", ground_modern,
            [upper_narrow_balcony, upper_narrow_bay, upper_ribbon,
             upper_narrow_balcony], roof_crown
        ),
        _compose_corner_shop_house(
            "JP_ShopHouse_04", ground_corner,
            [
                [(upper_corner, 0.0, "L"), (upper_ribbon, 5.0, "R")],
                [(upper_ribbon, 0.0, "L"), (upper_balcony, 5.0, "R")],
            ],
            roof_corner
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


def jp_machiya(name="JP_Machiya_01", seed=0):
    """Двухэтажный деревянный городской дом с глубокой черепичной крышей и решётчатыми окнами."""
    A = Asset(name)
    A.asset_type = "building.machiya"
    A.pivot_type = "front_left_lot_corner"
    A.lot_size = (7.0, 10.0)
    A.front_axis = "-Y"
    W, D = 7.0, 9.0
    foundation = A.part("Stone_Foundation")
    foundation.box(-0.12, -0.18, 0, W + 0.12, D + 0.08, 0.38, "NC_JP_concrete_dark")
    front_ground = [win(1.12, 1.05, 2.12, 0.0, "door"), win(4.55, 2.25, 1.65, 0.85, "win")]
    side_wins = even(D, 3, 0.82, 1.2, 0.9, margin=1.1)
    jp_floor_ring(A, 1, W, D, 0.38, 2.95, "NC_JP_wood",
                  front_ground, even(W, 3, 0.95, 1.1, 1.1, margin=0.7),
                  side_wins, side_wins, thickness=0.22,
                  frame_mat="NC_JP_lattice", glass_mat="NC_JP_glass",
                  trim_mat="NC_JP_wood_light", door_mat="NC_JP_wood_dark")
    upper_front = even(W, 3, 1.15, 1.28, 1.05, margin=0.65)
    jp_floor_ring(A, 2, W, D, 3.33, 2.72, "NC_JP_plaster_sand",
                  upper_front, even(W, 3, 1.0, 1.15, 1.0, margin=0.65),
                  side_wins, side_wins, thickness=0.20,
                  frame_mat="NC_JP_lattice", glass_mat="NC_JP_glass",
                  trim_mat="NC_JP_wood_dark", door_mat="NC_JP_wood")
    lattice = A.part("Facade_Lattice")
    for c in (1.60, 3.50, 5.40):
        jp_add_lattice(lattice, c - 0.54, c + 0.54, -0.13, 4.28, 5.72, spacing=0.13)
    eaves = A.part("Deep_Eaves")
    eaves.box(-0.55, -0.68, 6.00, W + 0.55, D + 0.50, 6.18, "NC_JP_wood_dark")
    roof = A.part("Tiled_Gable_Roof")
    roof.gable(-0.62, -0.72, W + 0.62, D + 0.55, 6.05, 2.45, "NC_JP_tile", ridge="x", m_end="NC_JP_tile_warm")
    ridge = A.part("Ridge_Cap")
    ridge.frustum("x", ((D - 0.17) / 2.0, 8.50), -0.72, W + 0.62, 0.11, 0.11, 8, "NC_JP_tile_warm")
    for x in (0.3, W - 0.3):
        roof.frustum("z", (x, -0.12), 6.05, 6.85, 0.055, 0.055, 8, "NC_JP_wood_dark")
    engawa = A.part("Engawa")
    engawa.box(0.25, -0.62, 0.38, W - 0.25, -0.15, 0.62, "NC_JP_wood_light")
    for x in (0.5, W / 2, W - 0.5):
        engawa.box(x - 0.045, -0.57, 0.0, x + 0.045, -0.49, 0.38, "NC_JP_wood_dark")
    jp_add_downpipe(A, "Rain_Pipe_Left", 0.10, -0.14, 0.35, 6.1)
    jp_add_downpipe(A, "Rain_Pipe_Right", W - 0.10, -0.14, 0.35, 6.1)
    jp_add_ac_unit(A, "Side_AC_01", W + 0.05, 2.0, 3.9, 0.72, 0.52)
    A.collider = (-0.12, -0.18, 0, W + 0.12, D + 0.08, 8.65)
    return A


def jp_pencil_office(name="JP_PencilOffice_01", seed=0):
    """Узкий современный mixed-use корпус с вертикальными ламелями и настоящими балконами."""
    A = Asset(name)
    A.asset_type = "building.pencil_office"
    A.pivot_type = "front_left_lot_corner"
    A.lot_size = (6.0, 12.0)
    A.front_axis = "-Y"
    W, D, floor_h = 5.6, 11.5, 2.86
    base = A.part("Foundation")
    base.box(-0.08, -0.10, 0, W + 0.08, D + 0.08, 0.26, "NC_JP_concrete_dark")
    front_shop = [win(0.9, 1.0, 2.35, 0.0, "door"), win(3.45, 3.35, 2.28, 0.48, "shop")]
    jp_floor_ring(A, 1, W, D, 0.26, 3.45, "NC_JP_concrete",
                  front_shop, even(W, 2, 0.9, 1.35, 0.95, margin=0.7),
                  even(D, 4, 0.75, 1.35, 0.85, margin=0.9),
                  even(D, 4, 0.75, 1.35, 0.85, margin=0.9),
                  frame_mat="NC_JP_metal", glass_mat="NC_JP_glass",
                  trim_mat="NC_JP_concrete_dark", door_mat="NC_JP_wood")
    for k in range(3):
        z0 = 3.71 + k * floor_h
        wins = even(W, 3, 0.94, 1.68, 0.80, margin=0.45)
        sides = even(D, 4, 0.78, 1.35, 0.85, margin=0.85)
        wall_mat = ("NC_JP_concrete_warm", "NC_JP_concrete", "NC_JP_concrete_cool")[k]
        jp_floor_ring(A, k + 2, W, D, z0, floor_h, wall_mat,
                      wins, wins, sides, sides, frame_mat="NC_JP_metal",
                      glass_mat="NC_JP_glass", trim_mat="NC_JP_concrete_dark")

        # Balconies alternate sides instead of repeating one continuous horizontal stripe.
        balcony_x0, balcony_x1 = ((0.52, 3.20) if k % 2 == 0 else (2.40, W - 0.52))
        jp_add_balcony(A, "Balcony_%02d" % (k + 1), balcony_x0, balcony_x1,
                       0.0, z0 + 0.03, 0.72)

        facade = A.part("Floor_%02d_Facade_Details" % (k + 2))
        # Recessed-looking vertical fins divide window bays and create a changing shadow rhythm.
        for x in (0.32, 1.48, 2.12, 3.34, 3.92, 5.12):
            facade.box(x, -0.18, z0 + 0.22, x + 0.055, -0.035,
                       z0 + floor_h - 0.20, "NC_JP_concrete_dark")
        # A projecting sill/brow ties each floor together without forming a featureless slab.
        facade.box(0.10, -0.22, z0 + floor_h - 0.16,
                   W - 0.10, 0.02, z0 + floor_h - 0.04, "NC_JP_concrete_dark")
        # A warm metal privacy screen appears only on alternating floors.
        if k != 1:
            for x in (balcony_x0 + 0.12, balcony_x0 + 0.28, balcony_x0 + 0.44):
                facade.box(x, -0.76, z0 + 0.20, x + 0.045, -0.69,
                           z0 + 1.62, "NC_JP_wood_dark")
        if k == 0:
            jp_add_ac_unit(A, "Facade_AC_Lower", W - 1.12, -0.62, z0 + 0.42, 0.76, 0.34)
        elif k == 2:
            jp_add_ac_unit(A, "Facade_AC_Upper", 0.62, -0.62, z0 + 0.42, 0.76, 0.34)

    top = 3.71 + 3 * floor_h
    facade = A.part("Vertical_Facade_Fins")
    for x in (0.22, 0.48, W - 0.48, W - 0.22):
        facade.box(x, -0.16, 3.55, x + 0.095, 0.02, top + 0.1, "NC_JP_concrete_dark")
    parapet = A.part("Roof_Parapet")
    parapet.box(-0.12, -0.12, top, W + 0.12, D + 0.12, top + 0.42, "NC_JP_concrete_dark")
    jp_add_ac_unit(A, "Roof_AC_01", 0.7, 1.0, top + 0.42, 0.9, 0.5)
    jp_add_ac_unit(A, "Roof_AC_02", 2.0, 1.0, top + 0.42, 0.9, 0.5)
    jp_add_downpipe(A, "Front_Downpipe", W - 0.12, -0.13, 0.25, top)
    A.collider = (-0.08, -0.82, 0, W + 0.08, D + 0.08, top + 0.95)
    return A


def jp_convenience_store(name="JP_ConvenienceStore_01"):
    """Магазин с прозрачной витриной и геометрически собранным интерьером."""
    A = Asset(name)
    A.asset_type = "building.convenience_store"
    A.pivot_type = "front_left_lot_corner"
    A.lot_size = (10.0, 12.0)
    A.front_axis = "-Y"
    W, D = 10.0, 11.0
    base = A.part("Foundation")
    base.box(-0.1, -0.12, 0, W + 0.1, D + 0.1, 0.24, "NC_JP_concrete")
    front = [win(2.2, 3.6, 2.55, 0.52, "shop"),
             win(5.15, 1.05, 2.65, 0.0, "door"),
             win(8.0, 3.4, 2.55, 0.52, "shop")]
    side = [win(3.0, 2.2, 2.0, 0.72, "shop"), win(7.5, 2.2, 2.0, 0.72, "shop")]
    jp_floor_ring(A, 1, W, D, 0.24, 3.58, "NC_JP_shop_cream",
                  front, [], side, side, thickness=0.18,
                  frame_mat="NC_JP_metal", glass_mat="NC_JP_glass_lit",
                  trim_mat="NC_JP_concrete", door_mat="NC_JP_metal")
    # Interior depth is intentionally visible from the street-facing glass.
    floor = A.part("Interior_Floor")
    floor.box(0.2, 0.2, 0.25, W - 0.2, D - 0.2, 0.31, "NC_JP_concrete")
    shelves = A.part("Interior_Aisles")
    for y in (2.3, 4.1, 5.9):
        shelves.box(1.1, y, 0.32, 8.7, y + 0.30, 1.62, "NC_JP_wood")
        shelves.box(1.0, y - 0.04, 0.70, 8.8, y + 0.34, 0.78, "NC_JP_shop_cream")
        shelves.box(1.0, y - 0.04, 1.10, 8.8, y + 0.34, 1.18, "NC_JP_shop_cream")
        for i in range(15):
            x = 1.18 + i * 0.50
            material = ("NC_JP_product_orange", "NC_JP_product_green", "NC_JP_product_yellow")[i % 3]
            shelves.box(x, y - 0.02, 0.80, x + 0.19, y + 0.10, 1.04, material)
            shelves.box(x + 0.13, y - 0.02, 1.20, x + 0.32, y + 0.10, 1.43, material)
    refrigeration = A.part("Interior_Refrigerators")
    for x in (1.0, 2.35, 3.70):
        refrigeration.box(x, 8.9, 0.32, x + 1.15, 9.32, 3.05, "NC_JP_concrete_dark")
        refrigeration.box(x + 0.08, 8.84, 0.45, x + 1.07, 8.90, 2.90, "NC_JP_glass")
        for shelf_z in (1.0, 1.65, 2.3):
            refrigeration.box(x + 0.13, 8.80, shelf_z, x + 1.02, 8.86, shelf_z + 0.035, "NC_JP_metal")
    counter = A.part("Checkout_Counter")
    counter.box(7.25, 1.5, 0.32, 9.4, 2.3, 1.05, "NC_JP_wood")
    counter.box(7.5, 1.45, 1.05, 9.1, 2.25, 1.12, "NC_JP_shop_green")
    sign = A.part("Store_Signage")
    sign.box(-0.15, -0.42, 3.12, W + 0.15, -0.08, 3.62, "NC_JP_shop_green")
    sign.box(0.25, -0.46, 3.18, W - 0.25, -0.43, 3.55, "NC_JP_sign_cream")
    # Original geometric identity: three color bars and a round crest, no borrowed retail logo or pseudo-text.
    sign.box(1.05, -0.50, 3.25, 1.22, -0.47, 3.48, "NC_JP_shop_red")
    sign.box(1.29, -0.50, 3.25, 1.46, -0.47, 3.48, "NC_JP_shop_green")
    sign.box(1.53, -0.50, 3.25, 1.70, -0.47, 3.48, "NC_JP_sign_red")
    sign.ellipsoid((8.30, -0.50, 3.36), (0.18, 0.045, 0.16),
                   "NC_JP_shop_backlit", 12, 6)
    sign.ellipsoid((8.30, -0.55, 3.36), (0.07, 0.025, 0.07),
                   "NC_JP_shop_red", 10, 5)
    canopy = A.part("Entry_Canopy")
    canopy.box(-0.25, -1.0, 2.92, W + 0.25, -0.12, 3.04, "NC_JP_shop_green")
    for x in (0.0, 1.35, 2.70, 4.05, 5.40, 6.75, 8.10, 9.45):
        canopy.box(x, -1.04, 2.78, x + 0.62, -0.98, 2.94,
                   "NC_JP_shop_cream" if int(x * 10) % 2 == 0 else "NC_JP_shop_red")
    # Street-facing produce and seasonal display sits behind the glazing, not on the sidewalk.
    front_display = A.part("Front_Window_Display")
    for x in (1.35, 2.05, 7.25, 8.05):
        front_display.box(x, 0.58, 0.35, x + 0.50, 1.22, 0.92, "NC_JP_wood")
        front_display.box(x - 0.04, 0.54, 0.92, x + 0.54, 1.26, 1.00, "NC_JP_wood_light")
        for item in range(3):
            material = ("NC_JP_product_orange", "NC_JP_product_green", "NC_JP_product_yellow")[item]
            front_display.box(x + 0.07 + item * 0.13, 0.70, 1.00,
                              x + 0.17 + item * 0.13, 1.02, 1.28, material)
    entrance = A.part("Entrance_Details")
    entrance.box(4.72, -0.25, 0.32, 4.86, 0.0, 2.78, "NC_JP_metal")
    entrance.box(5.43, -0.25, 0.32, 5.57, 0.0, 2.78, "NC_JP_metal")
    entrance.box(4.82, -0.31, 2.72, 5.48, 0.04, 2.84, "NC_JP_concrete_dark")
    bollards = A.part("Entry_Bollards")
    for x in (4.38, 6.08):
        bollards.frustum("z", (x, -0.45), 0.0, 0.78, 0.075, 0.055, 10, "NC_JP_metal")
        bollards.frustum("z", (x, -0.45), 0.72, 0.82, 0.065, 0.065, 10, "NC_JP_sign_cream")
    jp_add_ac_unit(A, "Service_AC_01", W + 0.04, 4.6, 2.05, 0.82, 0.52)
    roof = A.part("Roof")
    roof.box(-0.12, -0.10, 3.82, W + 0.12, D + 0.12, 4.08, "NC_JP_concrete_dark")
    for x in (0.8, W - 0.8):
        jp_add_downpipe(A, "Downpipe_%d" % int(x * 10), x, -0.14, 0.25, 3.82)
    A.collider = (-0.12, -0.12, 0, W + 0.12, D + 0.12, 4.15)
    return A


def jp_vending_machine(name="JP_VendingMachine_01", body_mat="NC_JP_vending_white"):
    A = Asset(name)
    A.asset_type = "prop.vending_machine"
    A.pivot_type = "ground_contact"
    A.lot_size = (1.0, 1.0)
    body = A.part("Body")
    body.box(0.0, 0.0, 0.0, 0.78, 0.46, 1.88, body_mat)
    body.box(0.08, -0.025, 0.25, 0.70, 0.015, 1.52, "NC_JP_glass")
    products = A.part("Display_Products")
    mats = ("NC_JP_product_orange", "NC_JP_product_green", "NC_JP_product_yellow", "NC_JP_shop_red")
    for row in range(3):
        for col in range(4):
            x = 0.15 + col * 0.145
            z = 0.42 + row * 0.32
            products.frustum("z", (x, 0.08), z, z + 0.21, 0.045, 0.038, 8, mats[(row + col) % len(mats)])
    controls = A.part("Controls")
    controls.box(0.55, -0.055, 0.34, 0.70, -0.018, 0.55, "NC_JP_shop_green")
    controls.box(0.57, -0.065, 0.16, 0.68, -0.018, 0.27, "NC_JP_metal")
    A.collider = (0.0, 0.0, 0.0, 0.78, 0.46, 1.88)
    return A


def jp_utility_pole(name="JP_UtilityPole_01"):
    A = Asset(name)
    A.asset_type = "prop.utility_pole"
    A.pivot_type = "ground_contact"
    A.lot_size = (1.0, 1.0)
    pole = A.part("Pole")
    pole.frustum("z", (0.35, 0.35), 0.0, 8.6, 0.18, 0.12, 10, "NC_JP_wood")
    cross = A.part("CrossArms")
    cross.box(-0.55, 0.16, 7.35, 1.25, 0.54, 7.52, "NC_JP_wood_dark")
    cross.box(-0.38, 0.18, 7.95, 1.08, 0.50, 8.10, "NC_JP_wood_dark")
    insulators = A.part("Insulators")
    for x in (-0.34, 0.0, 0.36, 0.72, 1.04):
        insulators.frustum("z", (x, 0.35), 7.48, 7.73, 0.065, 0.065, 8, "NC_JP_sign_cream")
        insulators.frustum("z", (x, 0.35), 8.08, 8.31, 0.052, 0.052, 8, "NC_JP_sign_cream")
    A.collider = (-0.55, 0.12, 0.0, 1.25, 0.54, 8.6)
    return A


def jp_bus_stop(name="JP_BusStop_01"):
    """Компактная остановка: открытый навес, лавка и читаемая информационная панель."""
    A = Asset(name)
    A.asset_type = "prop.bus_stop"
    A.pivot_type = "ground_contact"
    A.lot_size = (3.0, 2.0)
    frame = A.part("Frame")
    for x in (-1.42, 1.42):
        frame.box(x - 0.045, -0.10, 0.12, x + 0.045, 1.62, 2.56, "NC_JP_metal")
    frame.box(-1.48, 1.52, 2.45, 1.48, 1.62, 2.58, "NC_JP_metal")
    roof = A.part("Roof")
    roof.box(-1.62, -0.32, 2.55, 1.62, 1.78, 2.72, "NC_JP_concrete_dark")
    roof.box(-1.52, -0.20, 2.72, 1.52, 1.66, 2.78, "NC_JP_shop_green")
    glass = A.part("WindScreen")
    glass.box(-1.32, 1.48, 0.48, 1.32, 1.54, 2.34, "NC_JP_glass")
    bench = A.part("Bench")
    for i in range(5):
        y = 0.50 + i * 0.16
        bench.box(-1.05, y, 0.48, 1.05, y + 0.105, 0.56, "NC_JP_wood_light")
    for x in (-0.92, 0.92):
        bench.box(x - 0.055, 0.50, 0.12, x + 0.055, 1.18, 0.50, "NC_JP_metal")
    info = A.part("Route_Information")
    info.box(-1.18, -0.20, 1.28, -0.28, -0.06, 2.36, "NC_JP_shop_green")
    info.box(-1.10, -0.245, 1.44, -0.36, -0.205, 2.20, "NC_JP_sign_cream")
    info.box(-1.05, -0.275, 1.84, -0.42, -0.24, 1.90, "NC_JP_sign_red")
    A.collider = (-1.62, -0.32, 0.0, 1.62, 1.78, 2.78)
    return A


def jp_bench(name="JP_Bench_01"):
    """Уличная лавка со slatted seat/back и металлическими боковыми рамами."""
    A = Asset(name)
    A.asset_type = "prop.bench"
    A.pivot_type = "ground_contact"
    A.lot_size = (2.0, 1.0)
    wood = A.part("Wood_Slats")
    for i in range(6):
        x = -0.82 + i * 0.32
        wood.box(x, -0.26, 0.46, x + 0.22, 0.26, 0.52, "NC_JP_wood_light")
        wood.box(x, 0.19, 0.52, x + 0.22, 0.26, 1.08, "NC_JP_wood")
    frame = A.part("Metal_Frame")
    for x in (-0.82, 0.82):
        frame.box(x - 0.055, -0.30, 0.08, x + 0.055, 0.30, 0.46, "NC_JP_metal")
        frame.box(x - 0.055, 0.18, 0.42, x + 0.055, 0.29, 1.12, "NC_JP_metal")
        frame.box(x - 0.16, -0.32, 0.07, x + 0.16, 0.32, 0.13, "NC_JP_metal")
    A.collider = (-1.0, -0.34, 0.0, 1.0, 0.34, 1.15)
    return A


def jp_street_segment(name="JP_StreetSegment_10x20"):
    """Повторяемый модуль тихой городской улицы: асфальт, два тротуара, бордюры и переход."""
    A = Asset(name)
    A.asset_type = "environment.street_segment"
    A.pivot_type = "front_left_lot_corner"
    A.lot_size = (10.0, 20.0)
    A.front_axis = "+Y"
    road = A.part("Asphalt")
    road.box(2.0, 0.0, 0.10, 8.0, 20.0, 0.22, "NC_JP_concrete_dark")
    sidewalks = A.part("Sidewalks")
    sidewalks.box(0.0, 0.0, 0.10, 1.92, 20.0, 0.34, "NC_JP_concrete")
    sidewalks.box(8.08, 0.0, 0.10, 10.0, 20.0, 0.34, "NC_JP_concrete")
    curbs = A.part("Curbs")
    curbs.box(1.82, 0.0, 0.12, 2.04, 20.0, 0.34, "NC_JP_sign_cream")
    curbs.box(7.96, 0.0, 0.12, 8.18, 20.0, 0.34, "NC_JP_sign_cream")
    markings = A.part("Road_Markings")
    for y in (2.70, 3.30, 3.90, 4.50):
        markings.box(2.28, y, 0.222, 7.72, y + 0.22, 0.235, "NC_JP_sign_cream")
    for y in (7.0, 9.5, 12.0, 14.5, 17.0, 19.0):
        markings.box(4.965, y, 0.222, 5.035, y + 1.1, 0.232, "NC_JP_sign_cream")
    tactile = A.part("Tactile_Paving")
    for side in (0.50, 8.55):
        tactile.box(side, 2.50, 0.342, side + 0.90, 4.90, 0.365, "NC_JP_tactile_yellow")
        for y in (2.68, 3.08, 3.48, 3.88, 4.28, 4.68):
            for x in (side + 0.12, side + 0.42, side + 0.72):
                tactile.frustum("z", (x, y), 0.365, 0.395, 0.045, 0.045, 8, "NC_JP_sign_cream")
    drains = A.part("Storm_Drains")
    for y in (1.0, 6.0, 11.0, 16.0):
        drains.box(1.48, y, 0.342, 1.78, y + 0.72, 0.35, "NC_JP_metal")
        drains.box(8.22, y, 0.342, 8.52, y + 0.72, 0.35, "NC_JP_metal")
    # A thin box collider would create an invisible solid slab across the entire street.
    # Unity should build MeshCollider(s) from the actual walkable/driveable surface parts.
    A.collider_type = "mesh"
    A.collider_parts = ["Asphalt", "Sidewalks", "Curbs"]
    A.collider = True
    return A


def jp_street_tree(name="JP_ZelkovaTree_01"):
    """Stylized Japanese street zelkova: tapered trunk, branching limbs and layered faceted canopy."""
    A = Asset(name)
    A.asset_type = "prop.street_tree"
    A.pivot_type = "ground_contact"
    A.lot_size = (3.0, 3.0)

    planter = A.part("Planter")
    planter.frustum("z", (0.0, 0.0), 0.08, 0.48, 0.78, 0.86, 12, "NC_JP_concrete")
    planter.frustum("z", (0.0, 0.0), 0.46, 0.54, 0.86, 0.86, 12, "NC_JP_concrete_dark")

    trunk = A.part("Trunk")
    trunk.frustum("z", (0.0, 0.0), 0.48, 4.45, 0.24, 0.13, 10, "NC_JP_wood")
    trunk.frustum("x", (0.0, 3.25), -1.02, 0.48, 0.105, 0.065, 8, "NC_JP_wood")
    trunk.frustum("x", (0.0, 3.05), -0.38, 1.24, 0.10, 0.055, 8, "NC_JP_wood")
    trunk.frustum("y", (0.0, 3.45), -0.82, 0.74, 0.095, 0.05, 8, "NC_JP_wood")

    foliage = A.part("Canopy")
    foliage.ellipsoid((0.0, 0.0, 4.55), (1.38, 1.22, 0.92), "NC_JP_leaf_dark", 12, 6)
    foliage.ellipsoid((-0.72, 0.08, 4.88), (0.86, 0.90, 0.78), "NC_JP_leaf", 12, 6)
    foliage.ellipsoid((0.72, -0.04, 4.96), (0.84, 0.91, 0.80), "NC_JP_leaf", 12, 6)
    foliage.ellipsoid((0.02, 0.02, 5.52), (0.92, 0.88, 0.92), "NC_JP_leaf_light", 12, 6)
    A.collider = (-1.55, -1.45, 0.0, 1.55, 1.45, 6.48)
    return A


def jp_city_bicycle(name="JP_CityBicycle_01"):
    """Japanese mamachari city bicycle with basket, chain guard, rack and detailed wheel sets."""
    A = Asset(name)
    A.asset_type = "prop.bicycle"
    A.pivot_type = "ground_contact"
    A.lot_size = (1.0, 2.0)
    x = 0.16
    front_y, rear_y, wheel_z = -0.70, 0.70, 0.36
    wheels = A.part("Wheels")
    for y in (front_y, rear_y):
        wheels.torus_x((x, y, wheel_z), 0.335, 0.038, "NC_JP_bike_rubber", 20, 6)
        wheels.frustum("x", (y, wheel_z), 0.02, 0.30, 0.055, 0.055, 10, "NC_JP_metal")
        for spoke in range(8):
            angle = 2.0 * math.pi * spoke / 8.0
            end = (x, y + 0.30 * math.cos(angle), wheel_z + 0.30 * math.sin(angle))
            wheels.rod((x, y, wheel_z), end, 0.008, "NC_JP_metal", 6)

    frame = A.part("Frame")
    rear_hub = (x, rear_y, wheel_z)
    front_hub = (x, front_y, wheel_z)
    crank = (x, 0.02, 0.39)
    seat_joint = (x, 0.42, 0.86)
    head_top = (x, -0.48, 0.86)
    head_bottom = (x, -0.42, 0.50)
    for start, end in (
        (rear_hub, crank), (crank, seat_joint), (seat_joint, head_top),
        (head_top, crank), (head_top, head_bottom), (head_bottom, front_hub),
        (rear_hub, seat_joint)
    ):
        frame.rod(start, end, 0.028, "NC_JP_bike_frame", 8)
    frame.frustum("x", (0.02, 0.39), 0.02, 0.30, 0.075, 0.075, 10, "NC_JP_metal")
    frame.rod((x, 0.42, 0.86), (x, 0.50, 1.03), 0.035, "NC_JP_metal", 8)
    frame.rod((x - 0.23, 0.50, 1.03), (x + 0.23, 0.50, 1.03), 0.03, "NC_JP_metal", 8)
    frame.rod((x - 0.19, 0.43, 0.92), (x + 0.19, 0.43, 0.92), 0.045, "NC_JP_bike_seat", 8)
    frame.rod((x - 0.18, 0.02, 0.58), (x + 0.18, 0.02, 0.58), 0.025, "NC_JP_metal", 8)
    drivetrain = A.part("Drivetrain")
    drivetrain.frustum("x", (0.02, 0.39), 0.0, 0.32, 0.17, 0.17, 16, "NC_JP_metal")
    drivetrain.rod((x, 0.02, 0.39), (x, 0.02, 0.66), 0.022, "NC_JP_metal", 8)
    drivetrain.rod((x, 0.02, 0.39), (x, 0.02, 0.12), 0.022, "NC_JP_metal", 8)
    basket = A.part("Front_Basket")
    basket.rod((-0.18, -0.92, 0.92), (0.50, -0.92, 0.92), 0.025, "NC_JP_metal", 6)
    basket.rod((-0.18, -0.46, 0.92), (0.50, -0.46, 0.92), 0.025, "NC_JP_metal", 6)
    for bx in (-0.18, 0.50):
        basket.rod((bx, -0.92, 0.92), (bx, -0.46, 0.92), 0.025, "NC_JP_metal", 6)
        basket.rod((bx, -0.92, 1.28), (bx, -0.46, 1.28), 0.025, "NC_JP_metal", 6)
        basket.rod((bx, -0.92, 0.92), (bx, -0.92, 1.28), 0.025, "NC_JP_metal", 6)
        basket.rod((bx, -0.46, 0.92), (bx, -0.46, 1.28), 0.025, "NC_JP_metal", 6)
    basket.rod((-0.18, -0.92, 1.28), (0.50, -0.92, 1.28), 0.025, "NC_JP_metal", 6)
    basket.rod((-0.18, -0.46, 1.28), (0.50, -0.46, 1.28), 0.025, "NC_JP_metal", 6)
    for bx in (-0.12, 0.0, 0.12, 0.24, 0.36, 0.46):
        basket.rod((bx, -0.90, 0.94), (bx, -0.90, 1.24), 0.010, "NC_JP_metal", 6)
    rack = A.part("Rear_Rack")
    rack.box(-0.16, 0.56, 0.86, 0.48, 1.02, 0.92, "NC_JP_metal")
    rack.box(-0.12, 0.62, 0.92, 0.44, 0.96, 0.96, "NC_JP_metal")
    fenders = A.part("Mudguards")
    for y in (front_y, rear_y):
        arc_points = []
        for index in range(13):
            angle = math.pi * index / 12.0
            arc_points.append((
                x,
                y + 0.405 * math.cos(angle),
                wheel_z + 0.405 * math.sin(angle)
            ))
        for start, end in zip(arc_points, arc_points[1:]):
            fenders.rod(start, end, 0.025, "NC_JP_metal", 6)
    light = A.part("Front_Light")
    light.box(x - 0.10, -0.53, 0.73, x + 0.10, -0.45, 0.88, "NC_JP_light_emissive")
    A.collider = (-0.40, -1.08, 0.0, 0.74, 1.10, 1.35)
    return A


def jp_street_lamp(name="JP_StreetLamp_01"):
    """Narrow Japanese pedestrian/street lamp with curved arm, shielded fixture and emissive diffuser."""
    A = Asset(name)
    A.asset_type = "prop.street_lamp"
    A.pivot_type = "ground_contact"
    A.lot_size = (1.0, 1.0)
    pole = A.part("Pole")
    pole.frustum("z", (0.28, 0.28), 0.0, 5.6, 0.12, 0.07, 10, "NC_JP_light_housing")
    pole.rod((0.28, 0.28, 5.3), (0.28, -0.35, 5.85), 0.055, "NC_JP_light_housing", 8)
    fixture = A.part("Fixture")
    fixture.box(-0.05, -0.58, 5.70, 0.61, -0.20, 5.88, "NC_JP_light_housing")
    fixture.box(0.03, -0.50, 5.62, 0.53, -0.27, 5.70, "NC_JP_light_emissive")
    fixture.box(-0.10, -0.62, 5.86, 0.66, -0.16, 5.94, "NC_JP_concrete_dark")
    A.collider = (0.12, 0.12, 0.0, 0.44, 0.44, 5.95)
    return A


def jp_traffic_signal(name="JP_TrafficSignal_01"):
    """Compact vertical traffic signal with three separately emissive lenses."""
    A = Asset(name)
    A.asset_type = "prop.traffic_signal"
    A.pivot_type = "ground_contact"
    A.lot_size = (1.0, 1.0)
    pole = A.part("Pole")
    pole.frustum("z", (0.32, 0.32), 0.0, 4.6, 0.085, 0.06, 10, "NC_JP_metal")
    pole.rod((0.32, 0.32, 4.3), (1.35, 0.32, 4.3), 0.045, "NC_JP_metal", 8)
    box = A.part("Signal_Housing")
    box.box(0.88, 0.10, 2.88, 1.48, 0.55, 4.18, "NC_JP_light_housing")
    lenses = A.part("Signal_Lenses")
    for z, material in ((3.12, "NC_JP_signal_red"),
                        (3.53, "NC_JP_signal_amber"),
                        (3.94, "NC_JP_signal_green")):
        lenses.ellipsoid((1.18, 0.065, z), (0.19, 0.055, 0.17), material, 10, 4)
    A.collider = (0.20, 0.20, 0.0, 1.50, 0.60, 4.65)
    return A


def jp_overhead_wires(name="JP_OverheadWires_01"):
    """Sagged, segmented city power/telecom lines between pole heads."""
    A = Asset(name)
    A.asset_type = "prop.overhead_wires"
    A.pivot_type = "front_left_lot_corner"
    A.lot_size = (10.0, 22.0)
    lines = A.part("CableRuns")
    def span(start, end, sag, radius=0.016):
        delta = [end[i] - start[i] for i in range(3)]
        previous = start
        segments = 12
        for index in range(1, segments + 1):
            t = index / segments
            point = (
                start[0] + delta[0] * t,
                start[1] + delta[1] * t,
                start[2] + delta[2] * t - sag * 4.0 * t * (1.0 - t),
            )
            lines.rod(previous, point, radius, "NC_JP_wire", 6)
            previous = point
    for x in (0.72, 9.18):
        span((x, 0.0, 8.08), (x, 20.5, 8.08), 0.62)
    span((0.72, 0.0, 8.05), (9.18, 0.0, 8.05), 0.38)
    span((0.72, 20.5, 8.05), (9.18, 20.5, 8.05), 0.38)
    A.collider = (0.0, 0.0, 7.3, 10.0, 21.0, 8.2)
    return A


def japan_catalog(seed=0):
    """Оригинальные типологии плюс автономная модульная библиотека shop-house."""
    modular = jp_shop_house_module_library(seed=seed)
    return (
        modular["buildings"]
        + modular["modules"]
        + [
            jp_machiya(),
            jp_pencil_office(),
            jp_convenience_store(),
            jp_vending_machine(),
            jp_vending_machine("JP_VendingMachine_Blue_01", "NC_JP_vending_blue"),
            jp_utility_pole(),
            jp_street_tree(),
            jp_bus_stop(),
            jp_bench(),
            jp_city_bicycle(),
            jp_street_lamp(),
            jp_traffic_signal(),
            jp_overhead_wires(),
            jp_street_segment()
        ]
    )


# ======================================================================================================
# 7. МАШИНЫ (сегментированные)
# ======================================================================================================
# kind: (L, W, Hbelt, Hroof, hood, trunk, doors, roof_front_inset, roof_rear_inset, clearance, wheel_r)
CAR_KINDS = {
    "sedan": (4.6, 1.82, 0.98, 1.45, 1.15, 0.95, 4, 0.60, 0.50, 0.16, 0.33),
    "hatch": (3.9, 1.74, 0.96, 1.45, 0.95, 0.25, 2, 0.55, 0.15, 0.17, 0.31),
    "suv":   (4.7, 1.90, 1.12, 1.78, 1.10, 0.20, 4, 0.55, 0.12, 0.24, 0.37),
    "taxi":  (4.7, 1.84, 0.98, 1.46, 1.15, 0.95, 4, 0.60, 0.50, 0.16, 0.33),
    "police": (4.8, 1.86, 0.98, 1.45, 1.20, 0.95, 4, 0.60, 0.50, 0.16, 0.34),
}


def _wheel(A, name, x, f, r, width=0.22):
    # TrafficSystem locates wheel visuals by the semantic token "wheel mesh".
    # Keep a stable human-readable node name across all vehicle variants.
    suffix = name.rsplit("_", 1)[-1]
    w = A.part("Wheel Mesh " + suffix, origin=(x, -f, r))
    w.frustum("x", (0, 0), -width / 2, width / 2, r, r, 12, "NC_tire")
    side = 1 if x > 0 else -1
    w.frustum("x", (0, 0), side * (width / 2 - 0.01), side * (width / 2 + 0.015), r * 0.62, r * 0.62, 10, "NC_rim")
    return w


def car(kind="sedan", color="NC_car_blue", name=None):
    L, W, Hb, Hr, hood, trunk, doors, rfi, rri, cl, wr = CAR_KINDS[kind]
    A = Asset(name or "Car_%s_%s" % (kind.capitalize(), color.replace("NC_car_", "")))
    hw = W / 2
    f_front, f_rear = L / 2, -L / 2
    cab_f1 = f_front - hood              # передний край кабины (основание лобового)
    cab_f0 = f_rear + trunk              # задний край кабины
    roof_f1, roof_f0 = cab_f1 - rfi, cab_f0 + rri
    body_m = color
    ch = A.part("Chassis")
    ch.box_f(-hw + 0.14, hw - 0.14, f_rear + 0.15, f_front - 0.15, cl, cl + 0.26, "NC_plastic")
    b = A.part("Body")
    b.box_f(-hw + 0.06, hw - 0.06, f_rear + 0.1, f_front - 0.1, cl + 0.26, Hb - 0.1, body_m)
    h = A.part("Hood")
    h.prism_f([(-hw + 0.06, cab_f1, Hb - 0.1), (hw - 0.06, cab_f1, Hb - 0.1), (hw - 0.06, f_front - 0.05, Hb - 0.1), (-hw + 0.06, f_front - 0.05, Hb - 0.1)],
              [(-hw + 0.1, cab_f1, Hb + 0.06), (hw - 0.1, cab_f1, Hb + 0.06), (hw - 0.1, f_front - 0.05, Hb - 0.04), (-hw + 0.1, f_front - 0.05, Hb - 0.04)], body_m)
    if trunk > 0.3:
        t = A.part("Trunk")
        t.prism_f([(-hw + 0.06, f_rear + 0.05, Hb - 0.1), (hw - 0.06, f_rear + 0.05, Hb - 0.1), (hw - 0.06, cab_f0, Hb - 0.1), (-hw + 0.06, cab_f0, Hb - 0.1)],
                  [(-hw + 0.1, f_rear + 0.05, Hb - 0.02), (hw - 0.1, f_rear + 0.05, Hb - 0.02), (hw - 0.1, cab_f0, Hb + 0.06), (-hw + 0.1, cab_f0, Hb + 0.06)], body_m)
    else:
        t = A.part("Tailgate")
        t.box_f(-hw + 0.1, hw - 0.1, f_rear + 0.04, f_rear + 0.14, Hb - 0.1, Hr - 0.25, body_m)
    # двери
    mid = (cab_f0 + cab_f1) / 2
    door_defs = [("FL", 1, mid + 0.02, cab_f1 - 0.05), ("FR", -1, mid + 0.02, cab_f1 - 0.05)]
    if doors == 4:
        door_defs += [("RL", 1, cab_f0 + 0.05, mid - 0.02), ("RR", -1, cab_f0 + 0.05, mid - 0.02)]
    else:
        door_defs = [("FL", 1, cab_f0 + 0.4, cab_f1 - 0.05), ("FR", -1, cab_f0 + 0.4, cab_f1 - 0.05)]
    for nm, s, f0, f1 in door_defs:
        d = A.part("Door_" + nm)
        x0, x1 = (hw - 0.1, hw) if s > 0 else (-hw, -hw + 0.1)
        d.box_f(x0, x1, f0, f1, cl + 0.3, Hb + 0.02, body_m)
        d.box_f(x0 - 0.02 if s > 0 else x1, x1 if s > 0 else x1 + 0.02, f0 + 0.1, f0 + 0.3, Hb - 0.15, Hb - 0.1, "NC_plastic")
    # кабина: стекло + крыша
    g = A.part("Glass")
    g.prism_f([(-hw + 0.12, cab_f0, Hb - 0.1), (hw - 0.12, cab_f0, Hb - 0.1), (hw - 0.12, cab_f1, Hb - 0.1), (-hw + 0.12, cab_f1, Hb - 0.1)],
              [(-hw + 0.32, roof_f0, Hr - 0.06), (hw - 0.32, roof_f0, Hr - 0.06), (hw - 0.32, roof_f1, Hr - 0.06), (-hw + 0.32, roof_f1, Hr - 0.06)], "NC_car_glass")
    r = A.part("Roof")
    r.box_f(-hw + 0.30, hw - 0.30, roof_f0, roof_f1, Hr - 0.07, Hr, body_m if kind != "police" else "NC_car_white")
    # бамперы, фары
    bf = A.part("Bumper_F")
    bf.box_f(-hw + 0.04, hw - 0.04, f_front - 0.12, f_front + 0.08, cl + 0.05, cl + 0.40, "NC_plastic")
    br = A.part("Bumper_B")
    br.box_f(-hw + 0.04, hw - 0.04, f_rear - 0.08, f_rear + 0.12, cl + 0.05, cl + 0.40, "NC_plastic")
    lf = A.part("Lights_F")
    for s in (-1, 1):
        lf.box_f(s * (hw - 0.55) - 0.28, s * (hw - 0.55) + 0.28, f_front - 0.08, f_front + 0.02, cl + 0.45, cl + 0.62, "NC_light_head")
    lb = A.part("Lights_B")
    for s in (-1, 1):
        lb.box_f(s * (hw - 0.4) - 0.3, s * (hw - 0.4) + 0.3, f_rear - 0.02, f_rear + 0.08, cl + 0.5, cl + 0.66, "NC_light_tail")
    for s, nm in ((1, "Mirror_L"), (-1, "Mirror_R")):
        m = A.part(nm)
        m.box_f(s * (hw + 0.02) - 0.08 if s > 0 else s * (hw + 0.12), s * (hw + 0.12) if s > 0 else s * (hw + 0.02) + 0.08, cab_f1 - 0.35, cab_f1 - 0.15, Hb + 0.0, Hb + 0.16, body_m)
    # колёса
    axle_f = f_front - 0.95 if kind != "hatch" else f_front - 0.8
    axle_r = f_rear + 0.95 if kind != "hatch" else f_rear + 0.8
    for nm, sx, ff in (("Wheel_FL", 1, axle_f), ("Wheel_FR", -1, axle_f), ("Wheel_RL", 1, axle_r), ("Wheel_RR", -1, axle_r)):
        _wheel(A, nm, sx * (hw - 0.1), ff, wr)
    if kind == "taxi":
        rs = A.part("RoofSign")
        rs.box_f(-0.35, 0.35, mid - 0.2, mid + 0.2, Hr, Hr + 0.16, "NC_sign")
    if kind == "police":
        lb2 = A.part("Lightbar")
        lb2.box_f(-0.5, 0.0, mid - 0.15, mid + 0.15, Hr, Hr + 0.14, "NC_mailbox")
        lb3 = A.part("Lightbar_R")
        lb3.box_f(0.0, 0.5, mid - 0.15, mid + 0.15, Hr, Hr + 0.14, "NC_light_tail")
    A.parts = [p for p in A.parts if p.faces]
    A.collider = (-hw, -f_front - 0.1, cl, hw, -f_rear + 0.1, Hr)
    return A


def pickup(color="NC_car_red", name=None):
    L, W, Hb, Hr, cl, wr = 5.4, 1.98, 1.1, 1.85, 0.25, 0.38
    A = Asset(name or "Car_Pickup_%s" % color.replace("NC_car_", "").capitalize())
    hw = W / 2
    f_front, f_rear = L / 2, -L / 2
    cab_f1, cab_f0 = f_front - 1.35, f_front - 3.05
    ch = A.part("Chassis")
    ch.box_f(-hw + 0.15, hw - 0.15, f_rear + 0.15, f_front - 0.15, cl, cl + 0.3, "NC_plastic")
    b = A.part("Body")
    b.box_f(-hw + 0.06, hw - 0.06, cab_f0, f_front - 0.1, cl + 0.3, Hb - 0.1, color)
    h = A.part("Hood")
    h.box_f(-hw + 0.08, hw - 0.08, cab_f1, f_front - 0.05, Hb - 0.1, Hb + 0.1, color)
    mid = (cab_f0 + cab_f1) / 2
    for nm, s in (("Door_FL", 1), ("Door_FR", -1)):
        d = A.part(nm)
        x0, x1 = (hw - 0.1, hw) if s > 0 else (-hw, -hw + 0.1)
        d.box_f(x0, x1, cab_f0 + 0.1, cab_f1 - 0.05, cl + 0.35, Hb + 0.05, color)
    g = A.part("Glass")
    g.prism_f([(-hw + 0.12, cab_f0, Hb - 0.1), (hw - 0.12, cab_f0, Hb - 0.1), (hw - 0.12, cab_f1, Hb - 0.1), (-hw + 0.12, cab_f1, Hb - 0.1)],
              [(-hw + 0.3, cab_f0 + 0.1, Hr - 0.07), (hw - 0.3, cab_f0 + 0.1, Hr - 0.07), (hw - 0.3, cab_f1 - 0.6, Hr - 0.07), (-hw + 0.3, cab_f1 - 0.6, Hr - 0.07)], "NC_car_glass")
    r = A.part("Roof")
    r.box_f(-hw + 0.28, hw - 0.28, cab_f0 + 0.1, cab_f1 - 0.6, Hr - 0.08, Hr, color)
    bed = A.part("Bed")
    bed.box_f(-hw + 0.06, hw - 0.06, f_rear + 0.05, cab_f0 - 0.05, cl + 0.3, Hb - 0.25, color)
    for nm, s in (("Bed_L", 1), ("Bed_R", -1)):
        w = A.part(nm)
        x0, x1 = (hw - 0.12, hw) if s > 0 else (-hw, -hw + 0.12)
        w.box_f(x0, x1, f_rear + 0.05, cab_f0 - 0.05, Hb - 0.25, Hb + 0.2, color)
    tg = A.part("Tailgate")
    tg.box_f(-hw + 0.12, hw - 0.12, f_rear + 0.02, f_rear + 0.12, Hb - 0.25, Hb + 0.2, color)
    bf = A.part("Bumper_F")
    bf.box_f(-hw + 0.04, hw - 0.04, f_front - 0.12, f_front + 0.1, cl + 0.05, cl + 0.45, "NC_rim")
    br = A.part("Bumper_B")
    br.box_f(-hw + 0.04, hw - 0.04, f_rear - 0.1, f_rear + 0.1, cl + 0.05, cl + 0.40, "NC_rim")
    lf = A.part("Lights_F")
    for s in (-1, 1):
        lf.box_f(s * (hw - 0.5) - 0.3, s * (hw - 0.5) + 0.3, f_front - 0.08, f_front + 0.02, cl + 0.55, cl + 0.75, "NC_light_head")
    lb = A.part("Lights_B")
    for s in (-1, 1):
        lb.box_f(s * (hw - 0.3) - 0.2, s * (hw - 0.3) + 0.2, f_rear - 0.02, f_rear + 0.06, cl + 0.6, cl + 0.9, "NC_light_tail")
    for nm, sx, ff in (("Wheel_FL", 1, f_front - 1.0), ("Wheel_FR", -1, f_front - 1.0), ("Wheel_RL", 1, f_rear + 1.0), ("Wheel_RR", -1, f_rear + 1.0)):
        _wheel(A, nm, sx * (hw - 0.1), ff, wr, 0.26)
    A.collider = (-hw, -f_front - 0.1, cl, hw, -f_rear + 0.1, Hr)
    return A


def bus(name="Car_Bus_City", color="NC_bus_blue"):
    L, W, H, cl, wr = 11.5, 2.55, 3.2, 0.35, 0.5
    A = Asset(name)
    hw = W / 2
    ff, fr = L / 2, -L / 2
    ch = A.part("Chassis")
    ch.box_f(-hw + 0.1, hw - 0.1, fr + 0.2, ff - 0.2, cl, cl + 0.3, "NC_plastic")
    b = A.part("Body")
    b.box_f(-hw, hw, fr, ff, cl + 0.3, 1.25, color)
    g = A.part("Glass")
    for s in (-1, 1):
        x = s * hw
        g.box_f(x - 0.02 if s > 0 else x, x if s > 0 else x + 0.02, fr + 0.6, ff - 1.0, 1.25, 2.55, "NC_car_glass")
    g.box_f(-hw + 0.1, hw - 0.1, ff - 0.02, ff + 0.01, 1.35, 2.7, "NC_car_glass")
    g.box_f(-hw + 0.2, hw - 0.2, fr - 0.01, fr + 0.02, 1.5, 2.5, "NC_car_glass")
    r = A.part("Roof")
    r.box_f(-hw, hw, fr, ff, 2.55, H, "NC_car_white")
    ac = A.part("RoofAC")
    ac.box_f(-0.8, 0.8, fr + 1.5, fr + 4.0, H, H + 0.35, "NC_concrete")
    pil = A.part("Pillars")
    for f in (fr + 0.6, ff - 1.0, (fr + ff) / 2 - 1.0, (fr + ff) / 2 + 1.0, fr + 3.2, ff - 3.2):
        for s in (-1, 1):
            pil.box_f(s * hw - 0.03 if s > 0 else s * hw - 0.0, s * hw + 0.0 if s > 0 else s * hw + 0.03, f - 0.04, f + 0.04, 1.25, 2.55, color)
    for nm, f0 in (("Door_Front", ff - 2.4), ("Door_Mid", -0.4)):
        d = A.part(nm)
        d.box_f(hw - 0.06, hw + 0.03, f0, f0 + 1.2, cl + 0.3, 2.45, "NC_car_glass")
    sign = A.part("DestinationSign")
    sign.box_f(-hw + 0.3, hw - 0.3, ff - 0.03, ff + 0.01, 2.75, 3.0, "NC_light_amber")
    bf = A.part("Bumper_F")
    bf.box_f(-hw + 0.05, hw - 0.05, ff - 0.1, ff + 0.12, cl + 0.05, cl + 0.5, "NC_plastic")
    br = A.part("Bumper_B")
    br.box_f(-hw + 0.05, hw - 0.05, fr - 0.12, fr + 0.1, cl + 0.05, cl + 0.5, "NC_plastic")
    lf = A.part("Lights_F")
    for s in (-1, 1):
        lf.box_f(s * (hw - 0.4) - 0.25, s * (hw - 0.4) + 0.25, ff - 0.02, ff + 0.04, cl + 0.6, cl + 0.85, "NC_light_head")
    lb = A.part("Lights_B")
    for s in (-1, 1):
        lb.box_f(s * (hw - 0.3) - 0.2, s * (hw - 0.3) + 0.2, fr - 0.04, fr + 0.02, cl + 0.7, cl + 1.1, "NC_light_tail")
    for nm, sx, f in (("Wheel_FL", 1, ff - 2.2), ("Wheel_FR", -1, ff - 2.2), ("Wheel_RL", 1, fr + 2.2), ("Wheel_RR", -1, fr + 2.2)):
        _wheel(A, nm, sx * (hw - 0.15), f, wr, 0.32)
    A.collider = (-hw, -ff, cl, hw, -fr, H)
    return A


# ======================================================================================================
# 8. КАТАЛОГ
# ======================================================================================================

def legacy_catalog(seed=0):
    rnd = random.Random(seed)
    items = []
    bricks = ["NC_brownstone", "NC_brick_red", "NC_brick_tan", "NC_brick_gray"]
    for i, b in enumerate(bricks):
        items.append(brownstone(floors=4 + (i % 2), W=6.0 + 0.4 * i, D=14.0, brick=b, name="NYC_Brownstone_%d" % (i + 1), seed=seed + i))
    items.append(midrise(7, brick="NC_brick_red", name="NYC_Apartment_1", seed=seed, awning="NC_awning_green"))
    items.append(midrise(9, W=13.0, brick="NC_brick_tan", name="NYC_Apartment_2", seed=seed + 1, awning="NC_awning_blue"))
    items.append(bodega("NYC_CornerStore_1", "NC_brick_brown", awning="NC_awning_red"))
    items.append(bodega("NYC_CornerStore_2", "NC_brick_red", floors=4, awning="NC_awning_green"))
    items.append(tower("NYC_Tower_1"))
    items.append(tower("NYC_Tower_2", floors=(14, 10, 6, 4), tiers=((18, 14), (14, 12), (10, 9), (6, 6)), glass="NC_glass_dark"))
    sidings = ["NC_siding_beige", "NC_siding_white", "NC_siding_blue", "NC_siding_gray", "NC_siding_green", "NC_siding_yellow"]
    for i, s in enumerate(sidings):
        items.append(suburb_house("Suburb_House_%d" % (i + 1), siding=s, roof=rnd.choice(["NC_roof_brown", "NC_roof_gray", "NC_roof_dark"]), seed=seed + i, garage=(i % 3 != 2)))
    items.append(ranch_house("Suburb_Ranch_1", "NC_siding_green", "NC_roof_gray", seed))
    items.append(ranch_house("Suburb_Ranch_2", "NC_siding_beige", "NC_roof_brown", seed + 1))
    for nm, fn in (("hydrant", prop_hydrant), ("lamp", prop_lamp), ("bench", prop_bench), ("bin", prop_bin), ("mailbox", prop_mailbox),
                   ("subway", prop_subway), ("fence", prop_fence), ("busstop", prop_busstop)):
        items.append(fn())
    for kind, color in (("sedan", "NC_car_blue"), ("sedan", "NC_car_red"), ("sedan", "NC_car_silver"), ("hatch", "NC_car_green"), ("hatch", "NC_car_orange"),
                        ("suv", "NC_car_black"), ("suv", "NC_car_white"), ("taxi", "NC_car_taxi"), ("police", "NC_car_black")):
        items.append(car(kind, color, name=("Car_Taxi" if kind == "taxi" else "Car_Police" if kind == "police" else "Car_%s_%s" % (kind.capitalize(), color.replace("NC_car_", "").capitalize()))))
    items.append(pickup("NC_car_red"))
    items.append(pickup("NC_car_silver", "Car_Pickup_Silver"))
    items.append(bus())
    return items


def catalog(seed=0, theme="japan"):
    """Public catalog entry point. Japan is the production default; legacy remains explicit."""
    normalized = (theme or "japan").strip().lower()
    if normalized in ("japan", "jp", "neoncity"):
        return japan_catalog(seed)
    if normalized in ("legacy", "nyc", "classic"):
        return legacy_catalog(seed)
    raise ValueError("Unknown asset theme: %s (choose japan or legacy)" % theme)


# ======================================================================================================
# 9. BLENDER: СБОРКА СЦЕНЫ И ЭКСПОРТ
# ======================================================================================================
_mat_cache = {}


def get_material(name):
    if name in _mat_cache:
        return _mat_cache[name]
    col, rough, metal, emit = MATERIALS.get(name, ((0.7, 0.7, 0.7), 0.8, 0, 0))
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    if bsdf is not None:
        bsdf.inputs["Base Color"].default_value = (col[0], col[1], col[2], 1.0)
        bsdf.inputs["Roughness"].default_value = rough
        bsdf.inputs["Metallic"].default_value = metal
        if emit > 0:
            for key in ("Emission Color", "Emission"):
                if key in bsdf.inputs:
                    bsdf.inputs[key].default_value = (col[0], col[1], col[2], 1.0)
                    break
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = emit
    alpha = MATERIAL_ALPHA.get(name)
    if alpha is not None:
        if "Alpha" in bsdf.inputs:
            bsdf.inputs["Alpha"].default_value = alpha
        m.diffuse_color = (col[0], col[1], col[2], alpha)
        for attribute, value in (("blend_method", "BLEND"),
                                 ("shadow_method", "HASHED"),
                                 ("surface_render_method", "DITHERED")):
            if hasattr(m, attribute):
                try:
                    setattr(m, attribute, value)
                except (TypeError, ValueError):
                    pass
        if hasattr(m, "show_transparent_back"):
            m.show_transparent_back = False
        if hasattr(m, "use_transparency_overlap"):
            m.use_transparency_overlap = False
    else:
        m.diffuse_color = (col[0], col[1], col[2], 1.0)
    _mat_cache[name] = m
    return m


def build_object(part, parent, collection, object_prefix=""):
    node_name = object_prefix + part.name
    me = bpy.data.meshes.new(node_name)
    me.from_pydata([tuple(v) for v in part.verts], [], part.faces)
    me.update()
    for m in part.mats:
        me.materials.append(get_material(m))
    uv_layer = me.uv_layers.new(name="UVMap")
    for poly, mi, uvs in zip(me.polygons, part.fmat, part.uvs):
        poly.material_index = mi
        for li, uv in zip(poly.loop_indices, uvs):
            uv_layer.data[li].uv = uv
    ob = bpy.data.objects.new(node_name, me)
    ob.location = part.origin
    ob.parent = parent
    collection.objects.link(ob)
    return ob


def build_asset(asset, collection, offset=(0, 0, 0), collider=True):
    """Build only visible geometry. Collider data is written to a sidecar manifest."""
    root = bpy.data.objects.new(asset.name, None)
    root.empty_display_type = "PLAIN_AXES"
    root.location = offset
    collection.objects.link(root)
    objs = [root]
    for p in asset.parts:
        if p.faces:
            objs.append(build_object(p, root, collection, object_prefix=asset.name + "__"))
    # Do not create a wireframe mesh named Collider here. GLTF exporters can
    # export it as visible geometry; Unity collider data belongs in metadata.
    return root, objs


def asset_manifest(asset, include_collider=True):
    """Machine-readable, meter-based contract accompanying each exported GLB."""
    b = asset.bounds()
    bounds_min = [float(b[0]), float(b[1]), float(b[2])]
    bounds_max = [float(b[3]), float(b[4]), float(b[5])]
    result = {
        "schemaVersion": 1,
        "assetName": asset.name,
        "assetType": asset.asset_type,
        "units": "meters",
        "unityUnitsPerMeter": 1.0,
        "frontAxis": asset.front_axis,
        "pivot": {
            "type": asset.pivot_type,
            "localPosition": [0.0, 0.0, 0.0]
        },
        "bounds": {
            "min": bounds_min,
            "max": bounds_max,
            "size": [bounds_max[i] - bounds_min[i] for i in range(3)]
        },
        "parts": [
            {"sourceName": part.name, "nodeName": asset.name + "__" + part.name}
            for part in asset.parts if part.faces
        ]
    }
    if asset.lot_size is not None:
        result["lotSizeMeters"] = [float(asset.lot_size[0]), float(asset.lot_size[1])]
    if asset.module_spec is not None:
        result["module"] = asset.module_spec
    if include_collider and asset.collider is not None:
        if asset.collider_type == "box":
            c = asset.collider
            result["collider"] = {
                "type": "box",
                "center": [(c[i] + c[i + 3]) * 0.5 for i in range(3)],
                "size": [c[i + 3] - c[i] for i in range(3)]
            }
        elif asset.collider_type == "mesh":
            result["collider"] = {
                "type": "mesh",
                "parts": [asset.name + "__" + name for name in asset.collider_parts]
            }
        else:
            raise ValueError("Unsupported collider type: " + asset.collider_type)
    return result


def export_asset(asset, root, objs, out_dir, include_collider=True):
    os.makedirs(out_dir, exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = root
    saved = tuple(root.location)
    root.location = (0, 0, 0)
    glb_path = os.path.join(out_dir, root.name + ".glb")
    try:
        result = bpy.ops.export_scene.gltf(filepath=glb_path, export_format="GLB", use_selection=True,
                                           export_apply=True, export_yup=True, export_materials="EXPORT",
                                           export_cameras=False, export_lights=False,
                                           export_draco_mesh_compression_enable=False)
        if "FINISHED" not in result or not os.path.isfile(glb_path):
            raise RuntimeError("GLB export did not finish successfully: " + root.name)
    finally:
        root.location = saved
    manifest_path = os.path.join(out_dir, root.name + ".neoncity.json")
    with open(manifest_path, "w", encoding="utf-8") as manifest_file:
        json.dump(asset_manifest(asset, include_collider), manifest_file, ensure_ascii=False, indent=2)
        manifest_file.write("\n")
    return glb_path, manifest_path


def reset_generated_collection(scene, name="NeonCityKit_Generated"):
    """Replace only the collection owned by this generator; preserve the user's scene."""
    old = bpy.data.collections.get(name)
    if old is not None:
        for obj in list(old.objects):
            bpy.data.objects.remove(obj, do_unlink=True)
        bpy.data.collections.remove(old, do_unlink=True)
    collection = bpy.data.collections.new(name)
    scene.collection.children.link(collection)
    return collection


def japanese_showcase_transforms():
    """Canonical scene placements. Buildings face the street, not the camera."""
    return {
        "JP_StreetSegment_10x20": ((0.0, 0.0, 0.0), 0.0),
        "JP_ShopHouse_01": ((0.0, 0.0, 0.0), 90.0),
        "JP_PencilOffice_01": ((0.0, 5.0, 0.0), 90.0),
        "JP_Machiya_01": ((0.0, 10.6, 0.0), 90.0),
        "JP_ShopHouse_02": ((0.0, 17.6, 0.0), 90.0),
        "JP_ConvenienceStore_01": ((10.0, 11.0, 0.0), -90.0),
        "JP_VendingMachine_01": ((9.0, 8.0, 0.0), -90.0),
        "JP_VendingMachine_Blue_01": ((9.0, 28.0, 0.0), -90.0),
        "JP_UtilityPole_01": ((1.0, 8.5, 0.0), 0.0),
        "JP_ZelkovaTree_01": ((8.9, 35.0, 0.0), 0.0),
        "JP_BusStop_01": ((8.5, 21.5, 0.0), 0.0),
        "JP_Bench_01": ((8.9, 24.0, 0.0), -90.0),
        "JP_CityBicycle_01": ((8.55, 13.4, 0.0), 0.0),
        "JP_StreetLamp_01": ((1.48, 17.0, 0.0), 0.0),
        "JP_TrafficSignal_01": ((1.55, 1.0, 0.0), 0.0),
        "JP_OverheadWires_01": ((0.0, 8.5, 0.0), 0.0),
    }


def add_showcase_instance(asset, collection, location, yaw_degrees=0.0):
    root, objects = build_asset(asset, collection, (0.0, 0.0, 0.0), collider=True)
    root.location = location
    root.rotation_euler[2] = math.radians(yaw_degrees)
    return root, objects


def build_japanese_street_showcase(items, collection, roots_by_name):
    """Assemble a coherent two-segment Japanese street around individually exported assets."""
    placements = japanese_showcase_transforms()
    for name, (location, yaw) in placements.items():
        root = roots_by_name.get(name)
        if root is None:
            continue
        root.location = location
        root.rotation_euler[2] = math.radians(yaw)

    # Repeated street module and building variants are separate scene instances, not duplicate exports.
    add_showcase_instance(jp_street_segment("JP_StreetSegment_Display_02"),
                          collection, (0.0, 20.0, 0.0))
    add_showcase_instance(jp_shop_house("JP_ShopHouse_Display_West", seed=11, upper_floors=2),
                          collection, (0.0, 22.6, 0.0), 90.0)
    add_showcase_instance(jp_pencil_office("JP_PencilOffice_Display_East"),
                          collection, (10.0, 27.6, 0.0), -90.0)
    add_showcase_instance(jp_machiya("JP_Machiya_Display_East"),
                          collection, (10.0, 34.6, 0.0), -90.0)
    add_showcase_instance(jp_shop_house("JP_ShopHouse_Display_East", seed=23, upper_floors=2),
                          collection, (10.0, 40.0, 0.0), -90.0)
    add_showcase_instance(jp_utility_pole("JP_UtilityPole_Display_02"),
                          collection, (1.0, 29.0, 0.0))
    add_showcase_instance(jp_utility_pole("JP_UtilityPole_Display_Right_01"),
                          collection, (8.65, 8.5, 0.0), 180.0)
    add_showcase_instance(jp_utility_pole("JP_UtilityPole_Display_Right_02"),
                          collection, (8.65, 29.0, 0.0), 180.0)
    add_showcase_instance(jp_street_lamp("JP_StreetLamp_Display_02"),
                          collection, (8.85, 32.0, 0.0), 180.0)
    add_showcase_instance(jp_city_bicycle("JP_CityBicycle_Display_02"),
                          collection, (8.35, 18.0, 0.0), 0.0)
    add_showcase_instance(jp_street_tree("JP_ZelkovaTree_Display_02"),
                          collection, (8.9, 16.0, 0.0))
    add_showcase_instance(jp_street_tree("JP_ZelkovaTree_Display_03"),
                          collection, (8.9, 37.0, 0.0))
    add_showcase_instance(jp_vending_machine("JP_VendingMachine_Display_Red", "NC_JP_vending_red"),
                          collection, (9.0, 30.0, 0.0), -90.0)

    ground_asset = Asset("JP_ReferenceStreet_Ground")
    ground = ground_asset.part("Ground")
    ground.box(-14.0, -4.0, -0.24, 23.0, 44.0, -0.02, "NC_JP_ground")
    add_showcase_instance(ground_asset, collection, (0.0, 0.0, 0.0))


def render_japanese_street_preview(scene, collection, output_path):
    """Render a review frame from a stable, elevated street-level three-quarter camera."""
    from mathutils import Vector

    camera_data = bpy.data.cameras.new("JP_Reference_Camera")
    camera_data.type = "PERSP"
    camera_data.lens = 38.0
    camera = bpy.data.objects.new("JP_Reference_Camera", camera_data)
    collection.objects.link(camera)
    # Street-eye view: both opposing shopfronts are visible from the actual pedestrian corridor.
    camera.location = (5.0, -7.5, 4.8)
    target = Vector((5.0, 20.0, 4.2))
    camera.rotation_euler = (target - Vector(camera.location)).to_track_quat("-Z", "Y").to_euler()
    camera_data.clip_start = 0.1
    camera_data.clip_end = 250.0
    scene.camera = camera

    sun_data = bpy.data.lights.new("JP_Reference_Sun", type="SUN")
    sun_data.energy = 2.2
    sun_data.angle = math.radians(18.0)
    sun = bpy.data.objects.new("JP_Reference_Sun", sun_data)
    collection.objects.link(sun)
    sun.rotation_euler = (math.radians(28.0), math.radians(-18.0), math.radians(24.0))

    area_data = bpy.data.lights.new("JP_Reference_Fill", type="AREA")
    area_data.energy = 4200.0
    area_data.shape = "DISK"
    area_data.size = 18.0
    area = bpy.data.objects.new("JP_Reference_Fill", area_data)
    collection.objects.link(area)
    area.location = (-10.0, 5.0, 27.0)
    area.rotation_euler = (Vector((2.0, 20.0, 0.0)) - Vector(area.location)).to_track_quat("-Z", "Y").to_euler()

    # The Eevee identifier changed between Blender releases (BLENDER_EEVEE_NEXT
    # in 4.2-5.0, BLENDER_EEVEE again in 5.3). Pick whatever this build exposes.
    available_engines = {
        item.identifier
        for item in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items
    }
    for candidate in ("BLENDER_EEVEE_NEXT", "BLENDER_EEVEE", "CYCLES"):
        if candidate in available_engines:
            scene.render.engine = candidate
            break
    if hasattr(scene, "eevee") and hasattr(scene.eevee, "taa_render_samples"):
        scene.eevee.taa_render_samples = 64
    scene.render.resolution_x = 1600
    scene.render.resolution_y = 1000
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.film_transparent = False
    scene.render.filepath = output_path
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "Medium High Contrast"
    scene.view_settings.exposure = 0.0
    scene.view_settings.gamma = 1.0
    if scene.world is not None and scene.world.use_nodes:
        background = scene.world.node_tree.nodes.get("Background")
        if background is not None:
            background.inputs["Color"].default_value = (0.48, 0.62, 0.78, 1.0)
            background.inputs["Strength"].default_value = 0.65
    os.makedirs(os.path.dirname(os.path.abspath(output_path)), exist_ok=True)
    bpy.ops.render.render(write_still=True)

    # Second view isolates the west-side shop-house frontage. This prevents a long,
    # centered road perspective from hiding whether the actual facade has enough craft.
    camera.location = (8.6, -1.5, 5.2)
    shop_target = Vector((0.55, 2.45, 5.15))
    camera.rotation_euler = (shop_target - Vector(camera.location)).to_track_quat("-Z", "Y").to_euler()
    camera_data.lens = 48.0
    detail_path = os.path.join(
        os.path.dirname(os.path.abspath(output_path)),
        "neoncity_jp_shopfront_detail.png"
    )
    scene.render.filepath = detail_path
    bpy.ops.render.render(write_still=True)
    return output_path, detail_path


def parse_args(argv):
    args = {
        "out": os.path.join(os.path.dirname(bpy.data.filepath) if bpy and bpy.data.filepath else os.getcwd(),
                            "NeonCityKit"),
        "only": None,
        "export": True,
        "collider": True,
        "seed": 0,
        "theme": "japan",
        "layout": "street",
        "render_preview": False,
    }
    if "--" in argv:
        a = argv[argv.index("--") + 1:]
        i = 0
        while i < len(a):
            if a[i] == "--out":
                args["out"] = a[i + 1]; i += 1
            elif a[i] == "--only":
                args["only"] = a[i + 1]; i += 1
            elif a[i] == "--seed":
                args["seed"] = int(a[i + 1]); i += 1
            elif a[i] == "--theme":
                args["theme"] = a[i + 1]; i += 1
            elif a[i] == "--layout":
                args["layout"] = a[i + 1]; i += 1
            elif a[i] == "--no-export":
                args["export"] = False
            elif a[i] == "--no-collider":
                args["collider"] = False
            elif a[i] == "--render-preview":
                args["render_preview"] = True
            i += 1
    if args["layout"] not in ("street", "catalog"):
        raise ValueError("Unknown layout: %s (choose street or catalog)" % args["layout"])
    if args["render_preview"] and (args["theme"] not in ("japan", "jp", "neoncity") or
                                   args["layout"] != "street"):
        raise ValueError("Rendered preview requires the Japanese street layout")
    if args["only"] and args["layout"] == "street":
        raise ValueError("--only is a catalog filter; use --layout catalog with --only")
    return args


def main():
    args = parse_args(sys.argv)
    items = catalog(args["seed"], args["theme"])
    if args["only"]:
        items = [asset for asset in items if args["only"].lower() in asset.name.lower()]
    if not items:
        raise ValueError("No assets match the selected catalog/filter")

    is_japanese = args["theme"].strip().lower() in ("japan", "jp", "neoncity")
    street_layout = is_japanese and args["layout"] == "street"
    collection = reset_generated_collection(bpy.context.scene)
    roots_by_name = {}
    catalog_x = 0.0
    car_x = 0.0
    report = []

    for asset in items:
        bounds = asset.bounds()
        width = bounds[3] - bounds[0]
        is_car = asset.name.startswith("Car_")
        if street_layout and asset.asset_type.startswith("building.module."):
            # Export modules as standalone GLBs, but keep their preview instances outside the street camera.
            offset = (catalog_x, -1000.0, 0.0)
            catalog_x += width + 2.0
        elif street_layout:
            offset = (0.0, 0.0, 0.0)
        elif is_car:
            offset = (car_x, -30.0, 0.0)
            car_x += width + 2.0
        else:
            offset = (catalog_x, 0.0, 0.0)
            catalog_x += width + 3.0

        root, objects = build_asset(asset, collection, offset, args["collider"])
        roots_by_name[asset.name] = root
        part_count, face_count = asset.stats()
        report.append("%-28s сегментов %3d, граней %5d" % (asset.name, part_count, face_count))

        # Export canonical, unrotated, meter-based asset nodes before applying showcase transforms.
        if args["export"]:
            export_asset(asset, root, objects, args["out"], include_collider=args["collider"])

    if street_layout:
        build_japanese_street_showcase(items, collection, roots_by_name)

    if args["render_preview"]:
        preview_path = os.path.join(args["out"], "neoncity_jp_reference_street.png")
        street_preview, shopfront_preview = render_japanese_street_preview(
            bpy.context.scene, collection, preview_path)
        print("Превью улицы:", os.path.abspath(street_preview))
        print("Крупный план фасада:", os.path.abspath(shopfront_preview))

    print("\n".join(report))
    if args["export"]:
        print("Экспортировано в:", os.path.abspath(args["out"]))




if __name__ == "__main__" and bpy is not None:
    main()
