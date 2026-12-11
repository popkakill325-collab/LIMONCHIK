using System;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace NeonCity.Editor
{
    /// <summary>
    /// Binds the curated source-art models to WorldConfig after Unity imports FBX/GLB.
    /// Source packs remain untouched in ASSET_LIBRARY; only the selected runtime models
    /// are mirrored under Assets/NeonCity/Art/Models.
    /// </summary>
    [InitializeOnLoad]
    public static class NeonCitySourceAssetSetup
    {
        const string ConfigPath = "Assets/NeonCity/Config/DefaultWorldConfig.asset";
        const string ModelRoot = "Assets/NeonCity/Art/Models/";

        static NeonCitySourceAssetSetup()
        {
            EditorApplication.delayCall += Configure;
        }

        [MenuItem("Neon City/Configure Source Art")]
        static void Configure()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += Configure;
                return;
            }

            WorldConfig config = AssetDatabase.LoadAssetAtPath<WorldConfig>(ConfigPath);
            if (config == null)
                return;

            GameObject[] houses =
            {
                Load("SuburbStreet/Suburb_House_Cottage_A.fbx"),
                Load("SuburbStreet/Suburb_House_Ranch_B.fbx")
            };
            GameObject[] buildings =
            {
                Load("JapaneseTown/JP_HouseModern_2F.glb"),
                Load("JapaneseTown/JP_HouseTile_2F.glb"),
                Load("JapaneseTown/JP_WoodenApartment_2F.glb"),
                Load("JapaneseTown/JP_ShopHouse_3F.glb"),
                Load("JapaneseTown/JP_KanbanShop_2F.glb"),
                Load("JapaneseTown/JP_Mansion_5F.glb"),
                Load("JapaneseTown/JP_Mansion_10F.glb"),
                Load("JapaneseTown/JP_TowerMansion_24F.glb"),
                Load("JapaneseTown/JP_Danchi_4F.glb"),
                Load("JapaneseTown/JP_Danchi_5F.glb"),
                Load("JapaneseTown/JP_Office_8F.glb"),
                Load("JapaneseTown/JP_Tenant_7F.glb"),
                Load("JapaneseTown/JP_Pencil_6F.glb"),
                Load("JapaneseTown/JP_WarehouseWorkshop.glb"),
                Load("JapaneseTown/JP_ParkingGarage_3F.glb")
            };
            GameObject[] trees =
            {
                Load("SuburbStreet/Suburb_Tree_Birch.fbx"),
                Load("SuburbStreet/Suburb_Tree_Pine.fbx"),
                Load("CityStreetProps/City_Prop_TreeRound.fbx"),
                Load("CityStreetProps/City_Prop_TreeRound.fbx")
            };
            GameObject[] parkedVehicles =
            {
                Load("Vehicles/Vehicle_Hatchback.fbx"),
                Load("Vehicles/Vehicle_Sedan.fbx"),
                Load("Vehicles/Vehicle_SUV.fbx"),
                Load("Vehicles/Vehicle_Van.fbx"),
                Load("SuburbStreet/Suburb_Car_Hatch_Mint.fbx")
            };
            GameObject[] props =
            {
                Load("CityStreetProps/City_Prop_StreetLamp.fbx"),   // Lamp
                Load("CityStreetProps/City_Prop_Hydrant.fbx"),      // Hydrant
                Load("CityStreetProps/City_Prop_Mailbox.fbx"),      // Mailbox
                null,                               // PhoneBox: no source model in the library
                Load("CityStreetProps/City_Prop_Bench.fbx"),        // Bench
                Load("CityStreetProps/City_Prop_TrashCan.fbx"),     // Bin
                Load("CityStreetProps/City_Prop_BusStopSign.fbx"),  // BusStop
                Load("Vehicles/Vehicle_Sedan.fbx"),          // ParkedCar
                Load("Construction/Construction_Container.fbx"), // Container
                Load("CityStreetProps/City_Prop_Planter.fbx"),      // Planter
                null,                               // Fountain: no source model in the library
                null                                // TrafficLight: no source model in the library
            };

            GameObject[] suburbanProps = (GameObject[])props.Clone();
            suburbanProps[(int)PropKind.Lamp] = Load("SuburbStreet/Suburb_Street_Lamp.fbx");
            suburbanProps[(int)PropKind.Mailbox] = Load("SuburbStreet/Suburb_Mailbox_White.fbx");
            suburbanProps[(int)PropKind.Bin] = Load("SuburbStreet/Suburb_Bin_Green.fbx");
            suburbanProps[(int)PropKind.ParkedCar] = null;

            GameObject[] industrialProps = (GameObject[])props.Clone();
            industrialProps[(int)PropKind.Container] = Load("CityStreetProps/City_Prop_Dumpster.fbx");
            industrialProps[(int)PropKind.ParkedCar] = null;

            DistrictAssetSet[] districtSets =
            {
                new DistrictAssetSet
                {
                    district = DistrictType.Suburban,
                    propPrefabs = suburbanProps,
                    treePrefabs = new[] { trees[0], trees[1] }
                },
                new DistrictAssetSet
                {
                    district = DistrictType.Industrial,
                    propPrefabs = industrialProps
                }
            };
            GameObject[] storefronts =
            {
                Load("JapaneseTown/JP_ShopHouse_3F.glb"),
                Load("JapaneseTown/JP_KanbanShop_2F.glb")
            };

            if (!AllAssigned(houses) || !AllAssigned(buildings) ||
                !AllAssigned(trees) || !AllAssigned(storefronts) ||
                !AllAssigned(parkedVehicles) ||
                suburbanProps[(int)PropKind.Lamp] == null ||
                suburbanProps[(int)PropKind.Mailbox] == null ||
                suburbanProps[(int)PropKind.Bin] == null ||
                industrialProps[(int)PropKind.Container] == null)
            {
                Debug.LogError(
                    "[NeonCity] Source art is not fully imported. Check glTFast installation and " +
                    "Assets/NeonCity/Art/Models. WorldConfig was not partially overwritten.");
                return;
            }

            if (Same(config.housePrefabs, houses) &&
                Same(config.buildingPrefabs, buildings) &&
                Same(config.treePrefabs, trees) &&
                Same(config.propPrefabs, props) &&
                Same(config.parkedVehiclePrefabs, parkedVehicles) &&
                Same(config.storefrontPrefabs, storefronts) &&
                SameDistrictSets(config.districtAssetSets, districtSets))
                return;

            Undo.RecordObject(config, "Configure Neon City Source Art");
            config.housePrefabs = houses;
            config.buildingPrefabs = buildings;
            config.treePrefabs = trees;
            config.propPrefabs = props;
            config.parkedVehiclePrefabs = parkedVehicles;
            config.storefrontPrefabs = storefronts;
            config.districtAssetSets = districtSets;
            config.modularLow = Array.Empty<ModularBuilding>();
            config.modularTall = Array.Empty<ModularBuilding>();
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            ReimportPaletteModels();

            Debug.Log(
                "[NeonCity] Source art configured: " + buildings.Length +
                " Japanese building models, " + houses.Length +
                " houses, " + trees.Length + " tree models and " +
                (props.Length - 3) + " mapped street props.");
        }

        [MenuItem("Neon City/Reimport Source Models and Palette Materials")]
        static void ReimportPaletteModels()
        {
            string[] folders =
            {
                ModelRoot + "CityStreetProps",
                ModelRoot + "SuburbStreet"
            };

            string japanesePalettePath = ModelRoot + "palette/palette32_tone.png";
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(japanesePalettePath) == null)
            {
                Debug.LogError("[NeonCity] Japanese Town palette is not imported: " + japanesePalettePath);
                return;
            }

            string[] japaneseBuildings =
            {
                "JP_HouseModern_2F.glb",
                "JP_HouseTile_2F.glb",
                "JP_WoodenApartment_2F.glb",
                "JP_ShopHouse_3F.glb",
                "JP_KanbanShop_2F.glb",
                "JP_Mansion_5F.glb",
                "JP_Mansion_10F.glb",
                "JP_TowerMansion_24F.glb",
                "JP_Danchi_4F.glb",
                "JP_Danchi_5F.glb",
                "JP_Office_8F.glb",
                "JP_Tenant_7F.glb",
                "JP_Pencil_6F.glb",
                "JP_WarehouseWorkshop.glb",
                "JP_ParkingGarage_3F.glb"
            };

            int imported = 0;
            for (int modelIndex = 0; modelIndex < japaneseBuildings.Length; modelIndex++)
            {
                string path = ModelRoot + "JapaneseTown/" + japaneseBuildings[modelIndex];
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                imported++;
            }

            for (int folderIndex = 0; folderIndex < folders.Length; folderIndex++)
            {
                string[] modelGuids = AssetDatabase.FindAssets("t:Model", new[] { folders[folderIndex] });
                for (int modelIndex = 0; modelIndex < modelGuids.Length; modelIndex++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(modelGuids[modelIndex]);
                    if (!path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                        continue;

                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    imported++;
                }
            }

            Debug.Log("[NeonCity] Reimported " + imported +
                      " FBX source models with their palette materials.");
        }

        [MenuItem("Neon City/Validate Source Art")]
        static void ValidateSourceArt()
        {
            string[] required =
            {
                "JapaneseTown/JP_HouseModern_2F.glb",
                "JapaneseTown/JP_HouseTile_2F.glb",
                "JapaneseTown/JP_WoodenApartment_2F.glb",
                "JapaneseTown/JP_ShopHouse_3F.glb",
                "JapaneseTown/JP_KanbanShop_2F.glb",
                "JapaneseTown/JP_Mansion_5F.glb",
                "JapaneseTown/JP_Mansion_10F.glb",
                "JapaneseTown/JP_TowerMansion_24F.glb",
                "JapaneseTown/JP_Danchi_4F.glb",
                "JapaneseTown/JP_Danchi_5F.glb",
                "JapaneseTown/JP_Office_8F.glb",
                "JapaneseTown/JP_Tenant_7F.glb",
                "JapaneseTown/JP_Pencil_6F.glb",
                "JapaneseTown/JP_WarehouseWorkshop.glb",
                "JapaneseTown/JP_ParkingGarage_3F.glb",
                "SuburbStreet/Suburb_House_Cottage_A.fbx",
                "SuburbStreet/Suburb_House_Ranch_B.fbx",
                "SuburbStreet/Suburb_Tree_Birch.fbx",
                "SuburbStreet/Suburb_Tree_Pine.fbx",
                "CityStreetProps/City_Prop_TreeRound.fbx",
                "CityStreetProps/City_Prop_StreetLamp.fbx",
                "CityStreetProps/City_Prop_Hydrant.fbx",
                "CityStreetProps/City_Prop_Mailbox.fbx",
                "CityStreetProps/City_Prop_Bench.fbx",
                "CityStreetProps/City_Prop_TrashCan.fbx",
                "CityStreetProps/City_Prop_BusStopSign.fbx",
                "CityStreetProps/City_Prop_Planter.fbx",
                "Vehicles/Vehicle_Hatchback.fbx",
                "Vehicles/Vehicle_Sedan.fbx",
                "Vehicles/Vehicle_SUV.fbx",
                "Vehicles/Vehicle_Van.fbx",
                "SuburbStreet/Suburb_Car_Hatch_Mint.fbx",
                "SuburbStreet/Suburb_Street_Lamp.fbx",
                "SuburbStreet/Suburb_Mailbox_White.fbx",
                "SuburbStreet/Suburb_Bin_Green.fbx",
                "CityStreetProps/City_Prop_Dumpster.fbx",
                "Construction/Construction_Container.fbx"
            };

            string[] requiredPalettes =
            {
                "palette/palette32_tone.png",
                "palette/poster_paper_blank.png",
                "palette/shadow_blob.png",
                "CityStreetProps/T_DS_Palette.png",
                "CityStreetProps/T_DS_Palette_E.png",
                "SuburbStreet/T_DS_Palette.png",
                "SuburbStreet/T_DS_Palette_E.png"
            };

            for (int i = 0; i < requiredPalettes.Length; i++)
            {
                if (AssetDatabase.LoadAssetAtPath<Texture2D>(ModelRoot + requiredPalettes[i]) == null)
                {
                    Debug.LogError("[NeonCity] Missing imported palette texture: " +
                                   ModelRoot + requiredPalettes[i]);
                }
            }

            int missing = 0;
            for (int i = 0; i < required.Length; i++)
            {
                if (Load(required[i]) == null)
                {
                    Debug.LogError("[NeonCity] Missing imported model: " + ModelRoot + required[i]);
                    missing++;
                }
            }

            if (missing == 0)
                Debug.Log("[NeonCity] Source art validation passed (" + required.Length + " models).");
        }

        static GameObject Load(string fileName)
        {
            return AssetDatabase.LoadAssetAtPath<GameObject>(ModelRoot + fileName);
        }

        static bool AllAssigned(GameObject[] items)
        {
            for (int i = 0; i < items.Length; i++)
                if (items[i] == null) return false;
            return true;
        }

        static bool SameDistrictSets(DistrictAssetSet[] left, DistrictAssetSet[] right)
        {
            if (left == null || right == null || left.Length != right.Length)
                return false;

            for (int i = 0; i < left.Length; i++)
            {
                DistrictAssetSet a = left[i];
                DistrictAssetSet b = right[i];
                if (a == null || b == null || a.district != b.district ||
                    !Same(a.propPrefabs, b.propPrefabs) ||
                    !Same(a.treePrefabs, b.treePrefabs))
                    return false;
            }

            return true;
        }

        static bool Same(GameObject[] left, GameObject[] right)
        {
            if (left == null || right == null)
                return left == right;
            if (left.Length != right.Length)
                return false;

            for (int i = 0; i < left.Length; i++)
                if (left[i] != right[i])
                    return false;

            return true;
        }
    }

    /// <summary>Applies the source pack palette textures and URP Lit shader to FBX materials.</summary>
    sealed class NeonCitySourceModelPostprocessor : AssetPostprocessor
    {
        void OnPostprocessMaterial(Material material)
        {
            ApplySourcePalette(assetImporter.assetPath, material);
        }

        void OnPreprocessMaterialDescription(
            MaterialDescription description,
            Material material,
            AnimationClip[] materialAnimation)
        {
            ApplySourcePalette(assetImporter.assetPath, material);
        }

        static void ApplySourcePalette(string importedModelPath, Material material)
        {
            if (material == null)
                return;

            string sourcePath = importedModelPath.Replace('\\', '/');
            string palettePath;
            string emissionPath;

            if (sourcePath.Contains("/CityStreetProps/"))
            {
                palettePath = "Assets/NeonCity/Art/Models/CityStreetProps/T_DS_Palette.png";
                emissionPath = "Assets/NeonCity/Art/Models/CityStreetProps/T_DS_Palette_E.png";
            }
            else if (sourcePath.Contains("/SuburbStreet/"))
            {
                palettePath = "Assets/NeonCity/Art/Models/SuburbStreet/T_DS_Palette.png";
                emissionPath = "Assets/NeonCity/Art/Models/SuburbStreet/T_DS_Palette_E.png";
            }
            else
            {
                return;
            }

            Texture2D palette = AssetDatabase.LoadAssetAtPath<Texture2D>(palettePath);
            if (palette == null)
                return;

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit != null)
                material.shader = urpLit;

            if (material.HasProperty("_BaseMap"))
                material.SetTexture("_BaseMap", palette);
            if (material.HasProperty("_MainTex"))
                material.SetTexture("_MainTex", palette);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", Color.white);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", Color.white);

            Texture2D emission = AssetDatabase.LoadAssetAtPath<Texture2D>(emissionPath);
            if (emission != null && material.HasProperty("_EmissionMap"))
            {
                material.SetTexture("_EmissionMap", emission);
                if (material.HasProperty("_EmissionColor"))
                    material.SetColor("_EmissionColor", Color.white);
                material.EnableKeyword("_EMISSION");
            }

            material.enableInstancing = true;
        }
    }

}
