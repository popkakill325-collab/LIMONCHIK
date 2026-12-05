import json
import math
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

import neon_city_kit as kit


def cross3(a, b):
    return (
        a[1] * b[2] - a[2] * b[1],
        a[2] * b[0] - a[0] * b[2],
        a[0] * b[1] - a[1] * b[0],
    )


def triangle_area_twice(a, b, c):
    ab = (b[0] - a[0], b[1] - a[1], b[2] - a[2])
    ac = (c[0] - a[0], c[1] - a[1], c[2] - a[2])
    cross = (
        ab[1] * ac[2] - ab[2] * ac[1],
        ab[2] * ac[0] - ab[0] * ac[2],
        ab[0] * ac[1] - ab[1] * ac[0],
    )
    return math.sqrt(sum(component * component for component in cross))


class JapaneseCatalogTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.assets = kit.japan_catalog(seed=17)

    def test_default_catalog_is_japanese_and_legacy_is_preserved(self):
        default_names = {asset.name for asset in kit.catalog(seed=17)}
        self.assertIn("JP_ShopHouse_01", default_names)
        self.assertIn("JP_StreetSegment_10x20", default_names)
        self.assertNotIn("NYC_Brownstone_1", default_names)

        legacy_names = {asset.name for asset in kit.catalog(seed=17, theme="legacy")}
        self.assertIn("NYC_Brownstone_1", legacy_names)

    def test_expected_japanese_typologies_exist(self):
        names = {asset.name for asset in self.assets}
        expected = {
            "JP_ShopHouse_01",
            "JP_ShopHouse_02",
            "JP_Machiya_01",
            "JP_PencilOffice_01",
            "JP_ConvenienceStore_01",
            "JP_VendingMachine_01",
            "JP_UtilityPole_01",
            "JP_ZelkovaTree_01",
            "JP_BusStop_01",
            "JP_Bench_01",
            "JP_CityBicycle_01",
            "JP_StreetLamp_01",
            "JP_TrafficSignal_01",
            "JP_OverheadWires_01",
            "JP_StreetSegment_10x20",
        }
        self.assertTrue(expected.issubset(names))

    def test_bicycle_geometry_has_no_duplicate_faces(self):
        bicycle = kit.jp_city_bicycle()
        for part_name in ("Wheels", "Drivetrain"):
            with self.subTest(part=part_name):
                part = next(part for part in bicycle.parts if part.name == part_name)
                canonical_faces = [tuple(sorted(face)) for face in part.faces]
                self.assertEqual(
                    len(canonical_faces),
                    len(set(canonical_faces)),
                    part_name + " contains coincident faces that Blender would discard",
                )

    def test_shopfronts_have_japanese_architectural_details_and_distinct_styles(self):
        green = kit.jp_shop_house("Test_Green_Shop", shop_style="green")
        red = kit.jp_shop_house("Test_Red_Shop", shop_style="red", upper_floors=1)
        green_names = {part.name for part in green.parts}
        red_names = {part.name for part in red.parts}

        required = {
            "Shop_Noren_Panels",
            "Projecting_Shop_Sign",
            "Shop_Lantern_Left",
            "Shop_Lantern_Right",
            "Street_Display_Shelving",
            "Street_Display_Counter",
        }
        self.assertTrue(required.issubset(green_names))
        self.assertTrue(required.issubset(red_names))

        green_manifest = kit.asset_manifest(green)
        red_manifest = kit.asset_manifest(red)
        self.assertEqual(green_manifest["collider"]["type"], "box")
        self.assertEqual(red_manifest["collider"]["type"], "box")

        green_materials = {m for part in green.parts for m in part.mats}
        red_materials = {m for part in red.parts for m in part.mats}
        self.assertIn("NC_JP_noren_indigo", green_materials)
        self.assertIn("NC_JP_noren_burgundy", red_materials)
        self.assertIn("NC_JP_lantern_warm", green_materials)

    def test_invalid_shopfront_style_fails_explicitly(self):
        with self.assertRaisesRegex(ValueError, "Unknown Japanese shop style"):
            kit.jp_shop_house(shop_style="random")

    def test_all_renderable_geometry_is_finite_and_non_degenerate(self):
        for asset in self.assets:
            with self.subTest(asset=asset.name):
                renderable_parts = [part for part in asset.parts if part.faces]
                self.assertTrue(renderable_parts, "asset has no renderable geometry")

                for part in renderable_parts:
                    self.assertEqual(len(part.faces), len(part.fmat))
                    self.assertEqual(len(part.faces), len(part.uvs))
                    for material in part.mats:
                        self.assertIn(material, kit.MATERIALS, "undefined material: " + material)

                    for vertex in part.verts:
                        self.assertEqual(len(vertex), 3)
                        self.assertTrue(all(math.isfinite(value) for value in vertex))

                    for face_index, face in enumerate(part.faces):
                        self.assertGreaterEqual(len(face), 3)
                        self.assertTrue(all(0 <= index < len(part.verts) for index in face))
                        self.assertTrue(0 <= part.fmat[face_index] < len(part.mats))
                        self.assertEqual(len(face), len(part.uvs[face_index]))
                        self.assertTrue(
                            all(math.isfinite(value) for uv in part.uvs[face_index] for value in uv)
                        )
                        anchor = part.verts[face[0]]
                        for i in range(1, len(face) - 1):
                            area2 = triangle_area_twice(
                                anchor, part.verts[face[i]], part.verts[face[i + 1]]
                            )
                            self.assertGreater(area2, 1e-9, "degenerate polygon in " + part.name)

                    canonical_faces = [tuple(sorted(face)) for face in part.faces]
                    self.assertEqual(
                        len(canonical_faces),
                        len(set(canonical_faces)),
                        "duplicate faces in " + asset.name + "/" + part.name,
                    )

    def test_every_japanese_asset_has_meter_metadata(self):
        for asset in self.assets:
            with self.subTest(asset=asset.name):
                manifest = kit.asset_manifest(asset)
                self.assertEqual(manifest["units"], "meters")
                self.assertEqual(manifest["unityUnitsPerMeter"], 1.0)
                self.assertEqual(manifest["schemaVersion"], 1)
                self.assertEqual(manifest["pivot"]["localPosition"], [0.0, 0.0, 0.0])
                self.assertGreater(len(manifest["parts"]), 0)
                json.dumps(manifest, ensure_ascii=False)

                if asset.lot_size is not None:
                    self.assertEqual(manifest["lotSizeMeters"], list(asset.lot_size))
                    self.assertGreater(asset.lot_size[0], 0)
                    self.assertGreater(asset.lot_size[1], 0)

                bounds = asset.bounds()
                self.assertTrue(all(math.isfinite(value) for value in bounds))
                self.assertGreater(bounds[3] - bounds[0], 0)
                self.assertGreater(bounds[4] - bounds[1], 0)
                self.assertGreater(bounds[5] - bounds[2], 0)

                self.assertIsNotNone(asset.collider)
                collider = manifest["collider"]
                if asset.collider_type == "box":
                    self.assertEqual(collider["type"], "box")
                    for axis in range(3):
                        self.assertLess(asset.collider[axis], asset.collider[axis + 3])
                    self.assertTrue(all(value > 0 for value in collider["size"]))
                elif asset.collider_type == "mesh":
                    self.assertEqual(collider["type"], "mesh")
                    self.assertTrue(collider["parts"])
                    part_nodes = {part["nodeName"] for part in manifest["parts"]}
                    self.assertTrue(set(collider["parts"]).issubset(part_nodes))
                else:
                    self.fail("unsupported collider type: " + asset.collider_type)

    def test_street_uses_surface_mesh_colliders_not_a_solid_slab(self):
        street = next(asset for asset in self.assets if asset.name == "JP_StreetSegment_10x20")
        manifest = kit.asset_manifest(street)
        self.assertEqual(manifest["collider"]["type"], "mesh")
        self.assertEqual(
            manifest["collider"]["parts"],
            [
                "JP_StreetSegment_10x20__Asphalt",
                "JP_StreetSegment_10x20__Sidewalks",
                "JP_StreetSegment_10x20__Curbs",
            ],
        )

    def test_generator_never_clears_the_user_scene(self):
        import inspect

        main_source = inspect.getsource(kit.main)
        reset_source = inspect.getsource(kit.reset_generated_collection)
        self.assertIn("reset_generated_collection(bpy.context.scene)", main_source)
        self.assertIn("NeonCityKit_Generated", reset_source)
        self.assertNotIn("for o in list(bpy.data.objects)", main_source)

    def test_y_axis_frustum_uses_right_handed_outward_winding(self):
        for endpoints in ((-2.0, 2.0), (2.0, -2.0)):
            part = kit.Part("Axis_Test")
            part.frustum("y", (1.5, 2.5), endpoints[0], endpoints[1], 0.2, 0.2, 12, "NC_JP_metal")
            xs = [vertex[0] for vertex in part.verts]
            ys = [vertex[1] for vertex in part.verts]
            zs = [vertex[2] for vertex in part.verts]
            self.assertAlmostEqual(min(xs), 1.3, places=5)
            self.assertAlmostEqual(max(xs), 1.7, places=5)
            self.assertAlmostEqual(min(ys), -2.0, places=5)
            self.assertAlmostEqual(max(ys), 2.0, places=5)
            self.assertAlmostEqual(min(zs), 2.3, places=5)
            self.assertAlmostEqual(max(zs), 2.7, places=5)

            face = part.faces[0]
            a, b, c = (part.verts[index] for index in face[:3])
            ab = tuple(b[i] - a[i] for i in range(3))
            ac = tuple(c[i] - a[i] for i in range(3))
            normal = (
                ab[1] * ac[2] - ab[2] * ac[1],
                ab[2] * ac[0] - ab[0] * ac[2],
                ab[0] * ac[1] - ab[1] * ac[0],
            )
            center_x = sum(part.verts[index][0] for index in face[:3]) / 3.0
            center_z = sum(part.verts[index][2] for index in face[:3]) / 3.0
            radial = (center_x - 1.5, center_z - 2.5)
            self.assertGreater(normal[0] * radial[0] + normal[2] * radial[1], 0.0)

    def test_box_faces_have_outward_winding(self):
        part = kit.Part("Box_Winding")
        part.box(-1.0, -2.0, 0.5, 2.0, 3.0, 4.5, "NC_JP_metal")
        center = (0.5, 0.5, 2.5)
        self.assertEqual(len(part.faces), 6)

        for face in part.faces:
            a, b, c = (part.verts[index] for index in face[:3])
            ab = tuple(b[i] - a[i] for i in range(3))
            ac = tuple(c[i] - a[i] for i in range(3))
            normal = (
                ab[1] * ac[2] - ab[2] * ac[1],
                ab[2] * ac[0] - ab[0] * ac[2],
                ab[0] * ac[1] - ab[1] * ac[0],
            )
            centroid = tuple(sum(part.verts[index][axis] for index in face) / len(face)
                              for axis in range(3))
            outward = tuple(centroid[i] - center[i] for i in range(3))
            self.assertGreater(sum(normal[i] * outward[i] for i in range(3)), 0.0)

    def test_rod_winding_is_outward_for_vertical_and_arbitrary_directions(self):
        directions = (
            (0.0, 0.0, 1.0), (0.0, 0.0, -1.0),
            (0.0, 1.0, 0.0), (0.0, -1.0, 0.0),
            (1.0, 0.0, 0.0), (-1.0, 0.0, 0.0),
            (0.1, 0.2, 0.9), (0.1, 0.2, -0.9),
            (0.1, 0.2, 0.7), (0.1, 0.2, -0.7),
        )
        segments = 8
        start = (0.3, -0.2, 0.4)

        for direction in directions:
            end = tuple(start[i] + direction[i] for i in range(3))
            part = kit.Part("Rod_Winding")
            part.rod(start, end, 0.05, "NC_JP_metal", segments)
            unit = tuple(v / math.sqrt(sum(x * x for x in direction)) for v in direction)
            self.assertEqual(len(part.faces), segments + 2)

            for face in part.faces[:segments]:
                a, b, c = (part.verts[index] for index in face[:3])
                ab = tuple(b[i] - a[i] for i in range(3))
                ac = tuple(c[i] - a[i] for i in range(3))
                normal = cross3(ab, ac)
                centroid = tuple(sum(part.verts[index][i] for index in face) / len(face)
                                  for i in range(3))
                along = sum((centroid[i] - start[i]) * unit[i] for i in range(3))
                closest = tuple(start[i] + along * unit[i] for i in range(3))
                radial = tuple(centroid[i] - closest[i] for i in range(3))
                self.assertGreater(sum(normal[i] * radial[i] for i in range(3)), 0.0)

            bottom = [part.verts[index] for index in part.faces[segments]]
            top = [part.verts[index] for index in part.faces[segments + 1]]
            bottom_normal = cross3(
                tuple(bottom[1][i] - bottom[0][i] for i in range(3)),
                tuple(bottom[2][i] - bottom[0][i] for i in range(3)),
            )
            top_normal = cross3(
                tuple(top[1][i] - top[0][i] for i in range(3)),
                tuple(top[2][i] - top[0][i] for i in range(3)),
            )
            self.assertLess(sum(bottom_normal[i] * unit[i] for i in range(3)), 0.0)
            self.assertGreater(sum(top_normal[i] * unit[i] for i in range(3)), 0.0)

    def test_torus_x_winding_is_outward_for_positive_and_negative_centers(self):
        for center_y in (-0.70, 0.70):
            part = kit.Part("Torus_Winding")
            center = (0.16, center_y, 0.36)
            major_radius, minor_radius = 0.335, 0.038
            part.torus_x(center, major_radius, minor_radius, "NC_JP_metal", 20, 6)
            self.assertEqual(len(part.faces), 20 * 6)

            for face in part.faces:
                a, b, c = (part.verts[index] for index in face[:3])
                ab = tuple(b[i] - a[i] for i in range(3))
                ac = tuple(c[i] - a[i] for i in range(3))
                normal = (
                    ab[1] * ac[2] - ab[2] * ac[1],
                    ab[2] * ac[0] - ab[0] * ac[2],
                    ab[0] * ac[1] - ab[1] * ac[0],
                )
                centroid = tuple(sum(part.verts[index][axis] for index in face) / len(face)
                                  for axis in range(3))
                theta = math.atan2(centroid[2] - center[2], centroid[1] - center[1])
                tube_center = (
                    center[0],
                    center[1] + major_radius * math.cos(theta),
                    center[2] + major_radius * math.sin(theta),
                )
                outward = tuple(centroid[axis] - tube_center[axis] for axis in range(3))
                self.assertGreater(sum(normal[i] * outward[i] for i in range(3)), 0.0)

    def test_frustum_rejects_invalid_axis_and_degenerate_dimensions(self):
        part = kit.Part("Invalid_Frustum")
        with self.assertRaisesRegex(ValueError, "axis"):
            part.frustum("invalid", (0.0, 0.0), 0.0, 1.0, 0.2, 0.2, 8, "NC_JP_metal")
        with self.assertRaisesRegex(ValueError, "distinct endpoints"):
            part.frustum("z", (0.0, 0.0), 1.0, 1.0, 0.2, 0.2, 8, "NC_JP_metal")
        with self.assertRaisesRegex(ValueError, "integer radial segments"):
            part.frustum("z", (0.0, 0.0), 0.0, 1.0, 0.2, 0.2, 3.5, "NC_JP_metal")
        with self.assertRaisesRegex(ValueError, "at least one positive radius"):
            part.frustum("z", (0.0, 0.0), 0.0, 1.0, 0.0, 0.0, 8, "NC_JP_metal")
        with self.assertRaisesRegex(ValueError, "center must be finite"):
            part.frustum("z", (float("nan"), 0.0), 0.0, 1.0, 0.2, 0.2, 8, "NC_JP_metal")

    def test_frustum_side_and_cap_winding_is_outward_for_all_axes(self):
        for axis in ("x", "y", "z"):
            part = kit.Part("Cylinder_Winding")
            center = (0.1, 0.2)
            part.frustum(axis, center, -1.0, 1.0, 0.4, 0.4, 8, "NC_JP_metal")
            self.assertEqual(len(part.faces), 10)

            for face in part.faces[:8]:
                a, b, c = (part.verts[index] for index in face[:3])
                ab = tuple(b[i] - a[i] for i in range(3))
                ac = tuple(c[i] - a[i] for i in range(3))
                normal = (
                    ab[1] * ac[2] - ab[2] * ac[1],
                    ab[2] * ac[0] - ab[0] * ac[2],
                    ab[0] * ac[1] - ab[1] * ac[0],
                )
                centroid = tuple(sum(part.verts[index][i] for index in face) / len(face)
                                  for i in range(3))
                if axis == "x":
                    radial = (0.0, centroid[1] - center[0], centroid[2] - center[1])
                elif axis == "y":
                    radial = (centroid[0] - center[0], 0.0, centroid[2] - center[1])
                else:
                    radial = (centroid[0] - center[0], centroid[1] - center[1], 0.0)
                self.assertGreater(sum(normal[i] * radial[i] for i in range(3)), 0.0)

            top = [part.verts[index] for index in part.faces[8]]
            bottom = [part.verts[index] for index in part.faces[9]]
            top_normal = cross3(
                tuple(top[1][i] - top[0][i] for i in range(3)),
                tuple(top[2][i] - top[0][i] for i in range(3)),
            )
            bottom_normal = cross3(
                tuple(bottom[1][i] - bottom[0][i] for i in range(3)),
                tuple(bottom[2][i] - bottom[0][i] for i in range(3)),
            )
            axis_index = {"x": 0, "y": 1, "z": 2}[axis]
            self.assertGreater(top_normal[axis_index], 0.0)
            self.assertLess(bottom_normal[axis_index], 0.0)

    def test_frustum_supports_apex_at_either_endpoint_without_degenerate_caps(self):
        cases = (
            ((0.0, 2.0), (0.0, 0.4)),
            ((2.0, 0.0), (0.4, 0.0)),
            ((0.0, 2.0), (0.4, 0.0)),
            ((2.0, 0.0), (0.0, 0.4)),
        )
        for axis in ("x", "y", "z"):
            for endpoints, radii in cases:
                part = kit.Part("Cone_Apex")
                part.frustum(axis, (1.0, 1.5), endpoints[0], endpoints[1],
                             radii[0], radii[1], 12, "NC_JP_metal")
                self.assertEqual(len(part.faces), 13)  # 12 side triangles + one non-degenerate cap
                self.assertTrue(all(len(face) == 3 for face in part.faces[:12]))
                self.assertEqual(len(part.faces[12]), 12)
                self.assertTrue(all(
                    triangle_area_twice(*(part.verts[index] for index in face[:3])) > 1e-9
                    for face in part.faces
                ))
                for face in part.faces[:12]:
                    a, b, c = (part.verts[index] for index in face)
                    ab = tuple(b[i] - a[i] for i in range(3))
                    ac = tuple(c[i] - a[i] for i in range(3))
                    normal = (
                        ab[1] * ac[2] - ab[2] * ac[1],
                        ab[2] * ac[0] - ab[0] * ac[2],
                        ab[0] * ac[1] - ab[1] * ac[0],
                    )
                    if axis == "x":
                        radial = ((a[1] + b[1] + c[1]) / 3.0 - 1.0,
                                  (a[2] + b[2] + c[2]) / 3.0 - 1.5)
                        dot = normal[1] * radial[0] + normal[2] * radial[1]
                    elif axis == "y":
                        radial = ((a[0] + b[0] + c[0]) / 3.0 - 1.0,
                                  (a[2] + b[2] + c[2]) / 3.0 - 1.5)
                        dot = normal[0] * radial[0] + normal[2] * radial[1]
                    else:
                        radial = ((a[0] + b[0] + c[0]) / 3.0 - 1.0,
                                  (a[1] + b[1] + c[1]) / 3.0 - 1.5)
                        dot = normal[0] * radial[0] + normal[1] * radial[1]
                    self.assertGreater(dot, 0.0)

    def test_wheel_nodes_match_unity_traffic_lookup_contract(self):
        for vehicle in (kit.car("sedan"), kit.pickup(), kit.bus()):
            names = [part.name.lower() for part in vehicle.parts]
            for corner in ("fl", "fr", "rl", "rr"):
                self.assertIn("wheel mesh " + corner, names)


    def test_shop_house_modules_are_independent_assets_with_snap_contracts(self):
        library = kit.jp_shop_house_module_library(seed=17)
        modules = {module.name: module for module in library["modules"]}
        expected = {
            "JP_ShopHouse_Module_Ground_Green",
            "JP_ShopHouse_Module_Ground_Red",
            "JP_ShopHouse_Module_Upper_Balcony",
            "JP_ShopHouse_Module_Upper_Plain",
            "JP_ShopHouse_Module_Roof_Flat",
            "JP_ShopHouse_Module_Roof_Gable",
        }
        self.assertEqual(set(modules), expected)

        expected_roles = {
            "ground_floor.shop", "upper_floor.residential", "roof"
        }
        self.assertEqual(
            {module.module_spec["role"] for module in modules.values()},
            expected_roles
        )

        for module in modules.values():
            with self.subTest(module=module.name):
                manifest = kit.asset_manifest(module)
                contract = manifest["module"]
                self.assertEqual(contract["family"], "jp_shop_house_5x10")
                self.assertEqual(contract["footprintMeters"], [5.0, 10.0])
                self.assertEqual(contract["gridMeters"], 1.0)
                self.assertEqual(contract["frontAxis"], "-Y")
                self.assertEqual(contract["pivotType"], "lot_front_left_ground")
                self.assertTrue(contract["materialSet"])
                self.assertEqual(len(contract["snapPoints"]), 2)

                bottom, top = contract["snapPoints"]
                self.assertEqual(bottom["name"], "stack_bottom")
                self.assertEqual(top["name"], "stack_top")
                self.assertEqual(bottom["positionMeters"], [0.0, 0.0, 0.0])
                self.assertEqual(top["positionMeters"], [0.0, 0.0, contract["moduleHeightMeters"]])
                self.assertEqual(bottom["normal"], [0.0, 0.0, -1.0])
                self.assertEqual(top["normal"], [0.0, 0.0, 1.0])

                self.assertTrue(module.parts)
                self.assertTrue(all(part.faces for part in module.parts))
                self.assertIsNotNone(module.collider)
                self.assertEqual(manifest["collider"]["type"], "box")

        self.assertIn(
            "ground_floor.shop",
            modules["JP_ShopHouse_Module_Ground_Green"].module_spec["role"]
        )
        self.assertEqual(
            modules["JP_ShopHouse_Module_Ground_Green"].module_spec["compatibleWith"],
            ["upper_floor.residential"]
        )
        self.assertEqual(
            modules["JP_ShopHouse_Module_Upper_Balcony"].module_spec["compatibleWith"],
            ["upper_floor.residential", "roof.flat_urban", "roof.gable_urban"]
        )

    def test_shop_house_compositions_use_different_roof_architectures(self):
        library = kit.jp_shop_house_module_library(seed=23)
        buildings = {building.name: building for building in library["buildings"]}
        self.assertEqual(set(buildings), {"JP_ShopHouse_01", "JP_ShopHouse_02"})

        flat_parts = {part.name for part in buildings["JP_ShopHouse_01"].parts}
        gable_parts = {part.name for part in buildings["JP_ShopHouse_02"].parts}
        self.assertIn("Upper_01__Floor_2_Wall", flat_parts)
        self.assertIn("Upper_02__Floor_3_Wall", flat_parts)
        self.assertIn("Roof__Roof_Parapet", flat_parts)
        self.assertIn("Roof__Roof_Gable_Profile", gable_parts)
        self.assertIn("Ground__Street_Display_Shelving", flat_parts)
        self.assertIn("Ground__Street_Display_Counter", flat_parts)

        for building in buildings.values():
            with self.subTest(building=building.name):
                manifest = kit.asset_manifest(building)
                self.assertEqual(manifest["assetType"], "building.shop_house")
                self.assertEqual(manifest["lotSizeMeters"], [5.0, 10.0])
                self.assertGreater(manifest["bounds"]["size"][2], 7.0)
                self.assertTrue(any("Front_Downpipe" in part["sourceName"]
                                    for part in manifest["parts"]))


if __name__ == "__main__":
    unittest.main()
