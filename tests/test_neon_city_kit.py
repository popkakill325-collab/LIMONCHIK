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


if __name__ == "__main__":
    unittest.main()
