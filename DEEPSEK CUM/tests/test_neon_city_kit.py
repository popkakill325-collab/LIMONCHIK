import json
import math
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

import neon_city_kit as kit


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

    def test_y_axis_frustum_uses_x_y_z_coordinate_order(self):
        part = kit.Part("Axis_Test")
        part.frustum("y", (1.5, 2.5), -2.0, 2.0, 0.2, 0.2, 12, "NC_JP_metal")
        xs = [vertex[0] for vertex in part.verts]
        ys = [vertex[1] for vertex in part.verts]
        zs = [vertex[2] for vertex in part.verts]
        self.assertAlmostEqual(min(xs), 1.3, places=5)
        self.assertAlmostEqual(max(xs), 1.7, places=5)
        self.assertAlmostEqual(min(ys), -2.0, places=5)
        self.assertAlmostEqual(max(ys), 2.0, places=5)
        self.assertAlmostEqual(min(zs), 2.3, places=5)
        self.assertAlmostEqual(max(zs), 2.7, places=5)

    def test_wheel_nodes_match_unity_traffic_lookup_contract(self):
        for vehicle in (kit.car("sedan"), kit.pickup(), kit.bus()):
            names = [part.name.lower() for part in vehicle.parts]
            for corner in ("fl", "fr", "rl", "rr"):
                self.assertIn("wheel mesh " + corner, names)


    def test_shop_house_modules_are_independent_assets_with_snap_contracts(self):
        library = kit.jp_shop_house_module_library(seed=17)
        modules = {module.name: module for module in library["modules"]}
        expected = {
            "JP_ShopHouse_Module_Ground_Modern",
            "JP_ShopHouse_Module_Ground_Traditional",
            "JP_ShopHouse_Module_Upper_Modern_Balcony",
            "JP_ShopHouse_Module_Upper_Modern_Ribbon",
            "JP_ShopHouse_Module_Upper_Modern_Terrace",
            "JP_ShopHouse_Module_Upper_Traditional",
            "JP_ShopHouse_Module_Roof_Flat",
            "JP_ShopHouse_Module_Roof_Gable",
            "JP_ShopHouse_Module_Upper_Narrow_Balcony",
            "JP_ShopHouse_Module_Upper_Narrow_Bay",
            "JP_ShopHouse_Module_Roof_Crown",
            "JP_ShopHouse_Module_Ground_Corner",
            "JP_ShopHouse_Module_Upper_Corner_Loft",
            "JP_ShopHouse_Module_Roof_Corner",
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
                expected_footprint = (
                    [10.0, 10.0]
                    if contract["family"] == "jp_corner_shop_10x10"
                    else [5.0, 10.0]
                )
                self.assertIn(contract["family"], (
                    "jp_shop_house_5x10", "jp_corner_shop_10x10"
                ))
                self.assertEqual(contract["footprintMeters"], expected_footprint)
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
            modules["JP_ShopHouse_Module_Ground_Modern"].module_spec["role"]
        )
        self.assertEqual(
            modules["JP_ShopHouse_Module_Ground_Modern"].module_spec["compatibleWith"],
            ["upper_floor.residential"]
        )
        self.assertEqual(
            modules["JP_ShopHouse_Module_Roof_Gable"].module_spec["compatibleWith"],
            []
        )
        self.assertEqual(
            modules["JP_ShopHouse_Module_Upper_Traditional"].module_spec["compatibleWith"],
            ["roof.gable_urban"]
        )
        self.assertEqual(
            modules["JP_ShopHouse_Module_Ground_Corner"].module_spec["footprintMeters"],
            [10.0, 10.0]
        )
        self.assertEqual(
            modules["JP_ShopHouse_Module_Roof_Corner"].module_spec["footprintMeters"],
            [10.0, 10.0]
        )

    def test_shop_house_compositions_use_different_roof_architectures(self):
        library = kit.jp_shop_house_module_library(seed=23)
        buildings = {building.name: building for building in library["buildings"]}
        self.assertEqual(set(buildings), {
            "JP_ShopHouse_01", "JP_ShopHouse_02",
            "JP_ShopHouse_03", "JP_ShopHouse_04",
        })

        flat_parts = {part.name for part in buildings["JP_ShopHouse_01"].parts}
        gable_parts = {part.name for part in buildings["JP_ShopHouse_02"].parts}
        self.assertIn("Upper_01__Upper_Slab", flat_parts)
        self.assertIn("Upper_02__Upper_Slab", flat_parts)
        self.assertIn("Roof__Roof_Parapet", flat_parts)
        self.assertIn("Roof__Roof_Gable_Profile", gable_parts)
        self.assertIn("Roof__Roof_Tile_Courses", gable_parts)
        self.assertIn("Ground__Street_Display_Shelving", gable_parts)
        self.assertIn("Ground__Street_Display_Counter", gable_parts)
        self.assertIn("Ground__Shop_Noren_Panels", gable_parts)
        self.assertIn("Ground__Shop_Lantern_Left", gable_parts)

        for building in buildings.values():
            with self.subTest(building=building.name):
                manifest = kit.asset_manifest(building)
                self.assertEqual(manifest["assetType"], "building.shop_house")
                expected_lot = (
                    [10.0, 10.0] if building.name == "JP_ShopHouse_04"
                    else [5.0, 10.0]
                )
                self.assertEqual(manifest["lotSizeMeters"], expected_lot)
                self.assertGreater(manifest["bounds"]["size"][2], 7.0)
                self.assertTrue(any("Front_Downpipe" in part["sourceName"]
                                    for part in manifest["parts"]))

    def test_go2_shop_houses_expand_the_silhouette_range(self):
        library = kit.jp_shop_house_module_library(seed=29)
        buildings = {building.name: building for building in library["buildings"]}
        narrow = buildings["JP_ShopHouse_03"]
        corner = buildings["JP_ShopHouse_04"]

        narrow_bounds = narrow.bounds()
        corner_bounds = corner.bounds()
        narrow_width = narrow_bounds[3] - narrow_bounds[0]
        narrow_height = narrow_bounds[5] - narrow_bounds[2]
        corner_width = corner_bounds[3] - corner_bounds[0]
        corner_height = corner_bounds[5] - corner_bounds[2]

        self.assertLess(narrow_width, 6.0)
        self.assertGreater(narrow_height, 18.0)
        self.assertGreater(corner_width, 10.0)
        self.assertGreater(corner_height, 11.5)
        self.assertLess(corner_height, 14.0)
        self.assertGreater(corner_width, narrow_width + 4.0)

        narrow_parts = {part.name for part in narrow.parts}
        corner_parts = {part.name for part in corner.parts}
        self.assertIn("Roof__Roof_Crown_Canopy", narrow_parts)
        self.assertIn("Roof__Roof_Crown_Sign", narrow_parts)
        self.assertIn("Upper_Continuous_Fins", narrow_parts)
        self.assertIn("Upper_Blade_Sign", narrow_parts)

        self.assertIn("Ground__Ground_Corner_Chamfer_Glass", corner_parts)
        self.assertIn("Ground__Ground_Corner_Signage", corner_parts)
        self.assertIn("Ground__Ground_Side_Signage", corner_parts)
        self.assertIn("Roof__Roof_Corner_Sign_Tower", corner_parts)
        self.assertIn("Roof__Roof_Roof_Canopy", corner_parts)
        self.assertIn("Floor_01_L__Upper_Side_Billboard", corner_parts)
        self.assertIn("Floor_01_R__Upper_Slab", corner_parts)
        self.assertIn("Floor_02_L__Upper_Slab", corner_parts)
        self.assertIn("Floor_02_R__Upper_Balcony_Deck", corner_parts)
        self.assertIn("Corner_Fin", corner_parts)

        self.assertEqual(len(corner_parts), len(corner.parts))
        narrow_materials = {m for part in narrow.parts for m in part.mats}
        corner_materials = {m for part in corner.parts for m in part.mats}
        self.assertIn("NC_JP_glass_shop", corner_materials)
        self.assertIn("NC_JP_awning_red", corner_materials)
        self.assertIn("NC_JP_sign_cream", corner_materials)
        self.assertIn("NC_JP_glass", narrow_materials)
        self.assertIn("NC_JP_wood_dark", narrow_materials)


if __name__ == "__main__":
    unittest.main()
