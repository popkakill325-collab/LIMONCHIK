using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace NeonCity.Editor
{
    /// <summary>
    /// Imports a curated, broad source-art catalog from ASSET_LIBRARY and binds
    /// deterministic model pools to WorldConfig. The source packs remain untouched.
    /// </summary>
    [InitializeOnLoad]
    public static class NeonCitySourceAssetSetup
    {
        const string ConfigPath = "Assets/NeonCity/Config/DefaultWorldConfig.asset";
        const string ModelRoot = "Assets/NeonCity/Art/Models/";
        const string CatalogMarker = "Library/NeonCitySourceArtCatalog.version";
        const int CatalogVersion = 5;

        static bool configuring;

        static NeonCitySourceAssetSetup()
        {
            EditorApplication.delayCall += Configure;
        }

        static string ProjectRoot => Directory.GetParent(Application.dataPath).FullName;
        static string AbsoluteModelRoot => Path.Combine(ProjectRoot, ModelRoot.Replace('/', Path.DirectorySeparatorChar));

        static void Configure()
        {
            if (configuring)
                return;

            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += Configure;
                return;
            }

            configuring = true;
            try
            {
                bool copied = EnsureCatalog();
                if (copied)
                {
                    AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                    // Palette textures are now imported. Reimport FBX once more so
                    // the material postprocessor can resolve palette references reliably.
                    ReimportFbxSourceModels();
                }

                WorldConfig config = AssetDatabase.LoadAssetAtPath<WorldConfig>(ConfigPath);
                if (config == null)
                {
                    EditorApplication.delayCall += Configure;
                    return;
                }

                ConfigureWorldConfig(config);
            }
            catch (Exception exception)
            {
                Debug.LogError("[Neon City] Source-art catalog setup failed. The previous WorldConfig was left intact.");
                Debug.LogException(exception);
            }
            finally
            {
                configuring = false;
            }
        }

        static bool EnsureCatalog()
        {
            string markerPath = Path.Combine(ProjectRoot, CatalogMarker.Replace('/', Path.DirectorySeparatorChar));
            string requiredModel = Path.Combine(AbsoluteModelRoot, "JapaneseTown/tb_house_modern_2f_01.glb");

            bool current = File.Exists(markerPath) &&
                           File.ReadAllText(markerPath).Trim() == CatalogVersion.ToString() &&
                           File.Exists(requiredModel) &&
                           File.Exists(Path.Combine(AbsoluteModelRoot, "Vehicles/Sedan.fbx")) &&
                           File.Exists(Path.Combine(AbsoluteModelRoot, "Vegetation/_bush_1.fbx")) &&
                           File.Exists(Path.Combine(AbsoluteModelRoot, "StoreSimulator/SSK_Wall_2m.fbx")) &&
                           File.Exists(Path.Combine(AbsoluteModelRoot, "RealisticCars/NormalCar1.fbx")) &&
                           File.Exists(Path.Combine(AbsoluteModelRoot, "EverythingLibrary/EverythingLibrary_Furnishings_001.fbx")) &&
                           File.Exists(Path.Combine(AbsoluteModelRoot, "Construction/Bolts.fbx"));

            if (current)
                return false;

            string sourceRoot = Path.Combine(ProjectRoot, "ASSET_LIBRARY", "SourcePacks");
            if (!Directory.Exists(sourceRoot))
                throw new DirectoryNotFoundException("ASSET_LIBRARY/SourcePacks was not found: " + sourceRoot);

            // Replace the previous hand-picked 37-model import with a clean catalog.
            if (Directory.Exists(AbsoluteModelRoot))
                Directory.Delete(AbsoluteModelRoot, true);
            Directory.CreateDirectory(AbsoluteModelRoot);

            string japaneseRoot = Path.Combine(sourceRoot,
                "LowPolyJapaneseTownBuildings_GLB_v1.2.1 (1)/LowPolyJapaneseTownBuildings");
            CopyFlat(Path.Combine(japaneseRoot, "models"), "JapaneseTown",
                file => file.EndsWith(".glb", StringComparison.OrdinalIgnoreCase));
            CopyFlat(Path.Combine(japaneseRoot, "palette"), "JapaneseTown/Textures",
                file => file.EndsWith(".png", StringComparison.OrdinalIgnoreCase));

            string cityRoot = Path.Combine(sourceRoot,
                "City_Street_Props_FREE_v2/City_Street_Props_FREE_v2");
            CopyFlat(Path.Combine(cityRoot, "FBX"), "CityStreetProps",
                file => file.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase));
            CopyFlat(Path.Combine(cityRoot, "Textures"), "CityStreetProps/Textures",
                file => file.EndsWith(".png", StringComparison.OrdinalIgnoreCase));

            string suburbRoot = Path.Combine(sourceRoot,
                "Suburb_Street_Starter_FREE_v2/Suburb_Street_Starter_FREE_v2");
            CopyFlat(Path.Combine(suburbRoot, "FBX"), "SuburbStreet",
                file => file.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase));
            CopyFlat(Path.Combine(suburbRoot, "Textures"), "SuburbStreet/Textures",
                file => file.EndsWith(".png", StringComparison.OrdinalIgnoreCase));

            string vegetationRoot = Path.Combine(sourceRoot,
                "Free Shrubs Flowers and Mushrooms 3D Low Poly Pack");
            CopyFlat(Path.Combine(vegetationRoot, "fbx"), "Vegetation",
                file => file.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase));
            CopyFlat(Path.Combine(vegetationRoot, "texture"), "Vegetation/Textures",
                file => file.EndsWith(".png", StringComparison.OrdinalIgnoreCase));

            string vehiclesRoot = Path.Combine(sourceRoot,
                "Free Low Poly Vehicles Pack by Rgsdev/Free Low Poly Vehicles Pack by Rgsdev");
            CopyFlat(vehiclesRoot, "Vehicles", file =>
                file.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(Path.GetFileName(file), "All vehicles.fbx", StringComparison.OrdinalIgnoreCase));

            string alleyRoot = Path.Combine(sourceRoot,
                "KSK_Alley_Sample_v1.0.2/KSK_Alley_Sample_v1.0.2");
            CopyFlat(Path.Combine(alleyRoot, "fbx"), "KSKAlley", file =>
                file.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) &&
                (Path.GetFileName(file).StartsWith("KSK_Bld_", StringComparison.OrdinalIgnoreCase) ||
                 Path.GetFileName(file).StartsWith("KSK_Prop_", StringComparison.OrdinalIgnoreCase)));
            CopyFlat(Path.Combine(alleyRoot, "textures"), "KSKAlley/Textures", file =>
                Path.GetFileName(file).StartsWith("KSK_Palette", StringComparison.OrdinalIgnoreCase) &&
                file.EndsWith(".png", StringComparison.OrdinalIgnoreCase), allowEmpty: true);

            // Import the complete construction catalogue, not a hand-picked subset.
            // Source filenames are unique within this pack; keep the original filenames.
            string constructionRoot = Path.Combine(sourceRoot, "Low Poly Construction/Low Poly Construction");
            CopyFlat(constructionRoot, "Construction",
                file => file.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase));

            // Complete the source library: retail interiors/props, the realistic vehicle
            // set and the furniture source were present in ASSET_LIBRARY but never imported.
            string storeSimulatorRoot = Path.Combine(sourceRoot,
                "Store-Simulator-Lite-44-Models-All-Formats-v1.0.1");
            CopyFlat(Path.Combine(storeSimulatorRoot, "FBX"), "StoreSimulator",
                file => file.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase));
            CopyFlat(storeSimulatorRoot, "StoreSimulator/Textures",
                file => string.Equals(Path.GetFileName(file), "SSK_Atlas.png", StringComparison.OrdinalIgnoreCase));

            string realisticCarsRoot = Path.Combine(sourceRoot,
                "Realistic Car Pack - Nov 2018/Realistic Car Pack - Nov 2018/FBX");
            CopyFlat(realisticCarsRoot, "RealisticCars",
                file => file.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase));

            string furnishingsRoot = Path.Combine(sourceRoot, "EverythingLibrary_Furnishings_001");
            CopyFlat(furnishingsRoot, "EverythingLibrary",
                file => file.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase));

            Directory.CreateDirectory(Path.GetDirectoryName(markerPath));
            File.WriteAllText(markerPath, CatalogVersion.ToString());
            Debug.Log("[Neon City] Rebuilt source-art catalog from ASSET_LIBRARY. Unity will now import the models and texture palettes.");
            return true;
        }

        static void CopyFlat(
            string sourceFolder,
            string destinationFolder,
            Predicate<string> include,
            bool allowEmpty = false)
        {
            if (!Directory.Exists(sourceFolder))
                throw new DirectoryNotFoundException("Required source-art folder was not found: " + sourceFolder);

            string[] files = Directory.GetFiles(sourceFolder, "*", SearchOption.AllDirectories);
            int copied = 0;
            for (int i = 0; i < files.Length; i++)
            {
                string source = files[i];
                if (!include(source))
                    continue;

                CopyFile(source, destinationFolder + "/" + Path.GetFileName(source));
                copied++;
            }

            if (copied == 0)
            {
                if (allowEmpty)
                {
                    Debug.LogWarning(
                        "[Neon City] Optional source-art files were not found; imported model materials will be preserved: " +
                        sourceFolder);
                    return;
                }

                throw new InvalidOperationException("No source-art files matched the catalog filter: " + sourceFolder);
            }
        }

        static void CopyFile(string sourcePath, string destinationRelative)
        {
            if (!File.Exists(sourcePath))
                throw new FileNotFoundException("Required source-art file was not found.", sourcePath);

            string destination = Path.Combine(
                AbsoluteModelRoot,
                destinationRelative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            File.Copy(sourcePath, destination, true);
        }

        static GameObject Load(string relativePath)
        {
            return AssetDatabase.LoadAssetAtPath<GameObject>(ModelRoot + relativePath);
        }

        static GameObject[] LoadMany(params string[] relativePaths)
        {
            GameObject[] result = new GameObject[relativePaths.Length];
            for (int i = 0; i < relativePaths.Length; i++)
                result[i] = Load(relativePaths[i]);
            return result;
        }

        static GameObject[] Japanese(params string[] names)
        {
            string[] paths = new string[names.Length];
            for (int i = 0; i < names.Length; i++)
                paths[i] = "JapaneseTown/" + names[i] + ".glb";
            return LoadMany(paths);
        }

        static GameObject[] CityProps(params string[] names)
        {
            string[] paths = new string[names.Length];
            for (int i = 0; i < names.Length; i++)
                paths[i] = "CityStreetProps/" + names[i] + ".fbx";
            return LoadMany(paths);
        }

        static GameObject[] SuburbProps(params string[] names)
        {
            string[] paths = new string[names.Length];
            for (int i = 0; i < names.Length; i++)
                paths[i] = "SuburbStreet/" + names[i] + ".fbx";
            return LoadMany(paths);
        }

        static GameObject[] ConstructionProps(params string[] names)
        {
            string[] paths = new string[names.Length];
            for (int i = 0; i < names.Length; i++)
                paths[i] = "Construction/" + names[i] + ".fbx";
            return LoadMany(paths);
        }

        static TreePrefabVariants TreePool(int species, params GameObject[] prefabs)
        {
            return new TreePrefabVariants { species = species, prefabs = prefabs };
        }

        static PropPrefabVariants PropPool(PropKind kind, params GameObject[] prefabs)
        {
            return new PropPrefabVariants { kind = kind, prefabs = prefabs };
        }

        const string SurfaceAssetRoot = "Assets/NeonCity/Art/Materials/Surfaces/";

        static float SurfaceHash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0x00ffffffu) / 16777215f;
            }
        }

        static float SurfaceNoise(float u, float v, int cells, int seed)
        {
            float px = u * cells;
            float py = v * cells;
            int x0 = Mathf.FloorToInt(px);
            int y0 = Mathf.FloorToInt(py);
            int x1 = (x0 + 1) % cells;
            int y1 = (y0 + 1) % cells;
            x0 = (x0 % cells + cells) % cells;
            y0 = (y0 % cells + cells) % cells;
            float tx = px - Mathf.Floor(px);
            float ty = py - Mathf.Floor(py);
            tx = tx * tx * (3f - 2f * tx);
            ty = ty * ty * (3f - 2f * ty);
            float a = Mathf.Lerp(SurfaceHash(x0, y0, seed), SurfaceHash(x1, y0, seed), tx);
            float b = Mathf.Lerp(SurfaceHash(x0, y1, seed), SurfaceHash(x1, y1, seed), tx);
            return Mathf.Lerp(a, b, ty);
        }

        static Texture2D EnsureSurfaceTexture(string name, Color baseColor, int seed, bool asphalt, bool grass)
        {
            string path = SurfaceAssetRoot + name + ".asset";
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture != null)
                return texture;

            const int size = 256;
            texture = new Texture2D(size, size, TextureFormat.RGBA32, true, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 2
            };

            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;
                    float broad = SurfaceNoise(u, v, 4, seed);
                    float medium = SurfaceNoise(u, v, 17, seed + 31);
                    float fine = SurfaceHash(x, y, seed + 79);
                    float variation = (broad - 0.5f) * 0.16f +
                                      (medium - 0.5f) * 0.12f +
                                      (fine - 0.5f) * (asphalt ? 0.12f : 0.07f);

                    Color color = baseColor * (1f + variation);
                    if (asphalt && fine > 0.965f)
                        color *= 0.78f + SurfaceHash(x + 13, y + 7, seed + 101) * 0.18f;
                    if (grass && fine > 0.985f)
                    {
                        Color blade = new Color(0.72f, 1.08f, 0.68f, 1f);
                        color = Color.Lerp(color, color * blade, 0.42f);
                    }
                    pixels[y * size + x] = color;
                }
            }

            texture.SetPixels(pixels);
            texture.Apply(true, false);
            Directory.CreateDirectory(Path.Combine(ProjectRoot, SurfaceAssetRoot.Replace('/', Path.DirectorySeparatorChar)));
            AssetDatabase.CreateAsset(texture, path);
            return texture;
        }

        static Material EnsureSurfaceMaterial(string name, Color tint, Texture2D texture, float smoothness)
        {
            string path = SurfaceAssetRoot + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                shader = Shader.Find("Standard");

            if (material == null)
            {
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }

            if (texture != null && material.HasProperty("_BaseMap"))
                material.SetTexture("_BaseMap", texture);
            if (material.HasProperty("_MainTex") && texture != null)
                material.SetTexture("_MainTex", texture);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", tint);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", tint);
            if (material.HasProperty("_Smoothness"))
                material.SetFloat("_Smoothness", smoothness);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        static Material[] EnsureSurfaceMaterials()
        {
            Directory.CreateDirectory(Path.Combine(ProjectRoot, SurfaceAssetRoot.Replace('/', Path.DirectorySeparatorChar)));

            Texture2D asphaltTexture = EnsureSurfaceTexture(
                "NC_Asphalt_Tile", new Color(0.19f, 0.205f, 0.22f, 1f), 101, true, false);
            Texture2D grassTexture = EnsureSurfaceTexture(
                "NC_Grass_Tile", new Color(0.22f, 0.34f, 0.19f, 1f), 211, false, true);
            Texture2D concreteTexture = EnsureSurfaceTexture(
                "NC_Concrete_Tile", new Color(0.48f, 0.49f, 0.47f, 1f), 307, false, false);
            Texture2D paverTexture = EnsureSurfaceTexture(
                "NC_Paver_Tile", new Color(0.42f, 0.43f, 0.41f, 1f), 401, false, false);

            Material asphalt = EnsureSurfaceMaterial("NC_Asphalt", Color.white, asphaltTexture, 0.12f);
            Material grass = EnsureSurfaceMaterial("NC_Grass", Color.white, grassTexture, 0.18f);
            Material forest = EnsureSurfaceMaterial("NC_Forest", new Color(0.88f, 0.98f, 0.86f, 1f), grassTexture, 0.16f);
            Material concrete = EnsureSurfaceMaterial("NC_Concrete", Color.white, concreteTexture, 0.2f);
            Material pavers = EnsureSurfaceMaterial("NC_Pavers", Color.white, paverTexture, 0.22f);
            Material industrial = EnsureSurfaceMaterial("NC_IndustrialConcrete", new Color(0.86f, 0.86f, 0.84f, 1f), concreteTexture, 0.16f);
            Material yellow = EnsureSurfaceMaterial("NC_MarkingYellow", new Color(0.95f, 0.68f, 0.12f, 1f), null, 0.1f);
            Material white = EnsureSurfaceMaterial("NC_MarkingWhite", new Color(0.88f, 0.9f, 0.91f, 1f), null, 0.1f);

            return new[]
            {
                grass, asphalt, concrete, grass, grass, grass, forest,
                pavers, asphalt, industrial, concrete, yellow, white
            };
        }

        static void ConfigureWorldConfig(WorldConfig config)
        {
            Material[] surfaceMaterials = EnsureSurfaceMaterials();
            GameObject[] houses = Japanese(
                "tb_house_modern_2f_01", "tb_house_modern_2f_01_b", "tb_house_modern_2f_01_c",
                "tb_house_tile_2f_01", "tb_house_tile_2f_01_b", "tb_house_tile_2f_01_c");
            GameObject[] suburbHouses = SuburbProps("House_Cottage_A", "House_Ranch_B");
            houses = Combine(houses, suburbHouses);

            GameObject[] downtownTall = Japanese(
                "tb_tower_mansion_24f_01",
                "tb_mansion_10f_01", "tb_mansion_10f_01_b", "tb_mansion_10f_01_c",
                "tb_office_building_8f_01", "tb_office_building_8f_01_b", "tb_office_building_8f_01_c",
                "tb_tenant_building_7f_01", "tb_tenant_building_7f_01_b", "tb_tenant_building_7f_01_c",
                "tb_pencil_building_6f_01", "tb_pencil_building_6f_01_b", "tb_pencil_building_6f_01_c");

            GameObject[] downtownLow = Japanese(
                "tb_danchi_4f_01",
                "tb_pencil_building_6f_01", "tb_pencil_building_6f_01_b", "tb_pencil_building_6f_01_c",
                "tb_mansion_5f_01", "tb_mansion_5f_01_b", "tb_mansion_5f_01_c",
                "tb_wooden_apartment_2f_01", "tb_wooden_apartment_2f_01_b", "tb_wooden_apartment_2f_01_c");

            GameObject[] residentialTall = Japanese(
                "tb_mansion_10f_01", "tb_mansion_10f_01_b", "tb_mansion_10f_01_c",
                "tb_office_building_8f_01", "tb_office_building_8f_01_b", "tb_office_building_8f_01_c",
                "tb_tenant_building_7f_01", "tb_tenant_building_7f_01_b", "tb_tenant_building_7f_01_c",
                "tb_pencil_building_6f_01", "tb_pencil_building_6f_01_b", "tb_pencil_building_6f_01_c");

            GameObject[] residentialLow = Japanese(
                "tb_danchi_4f_01",
                "tb_danchi_5f_01", "tb_danchi_5f_01_b", "tb_danchi_5f_01_c",
                "tb_mansion_5f_01", "tb_mansion_5f_01_b", "tb_mansion_5f_01_c",
                "tb_wooden_apartment_2f_01", "tb_wooden_apartment_2f_01_b", "tb_wooden_apartment_2f_01_c");

            GameObject[] commercialTall = Japanese(
                "tb_mansion_10f_01", "tb_mansion_10f_01_b", "tb_mansion_10f_01_c",
                "tb_office_building_8f_01", "tb_office_building_8f_01_b", "tb_office_building_8f_01_c",
                "tb_tenant_building_7f_01", "tb_tenant_building_7f_01_b", "tb_tenant_building_7f_01_c",
                "tb_pencil_building_6f_01", "tb_pencil_building_6f_01_b", "tb_pencil_building_6f_01_c");

            GameObject[] commercialLow = Japanese(
                "tb_shop_house_3f_01", "tb_shop_house_3f_01_b", "tb_shop_house_3f_01_c",
                "tb_kanban_shop_2f_01", "tb_kanban_shop_2f_01_b", "tb_kanban_shop_2f_01_c");

            GameObject[] industrialTall = Japanese(
                "tb_warehouse_workshop_01",
                "tb_office_building_8f_01", "tb_office_building_8f_01_b", "tb_office_building_8f_01_c");

            GameObject[] industrialLow = Japanese(
                "tb_warehouse_workshop_01");

            GameObject[] greenTall = Japanese(
                "tb_mansion_5f_01", "tb_mansion_5f_01_b", "tb_danchi_4f_01");
            GameObject[] greenLow = Japanese(
                "tb_house_modern_2f_01", "tb_house_modern_2f_01_b", "tb_house_tile_2f_01",
                "tb_wooden_apartment_2f_01", "tb_wooden_apartment_2f_01_b");

            GameObject[] suburbanTall = Japanese(
                "tb_danchi_4f_01", "tb_mansion_5f_01", "tb_mansion_5f_01_b");
            GameObject[] suburbanLow = Combine(
                Japanese(
                    "tb_house_modern_2f_01", "tb_house_modern_2f_01_b", "tb_house_modern_2f_01_c",
                    "tb_house_tile_2f_01", "tb_house_tile_2f_01_b", "tb_house_tile_2f_01_c",
                    "tb_wooden_apartment_2f_01", "tb_wooden_apartment_2f_01_b", "tb_wooden_apartment_2f_01_c"),
                suburbHouses);

            GameObject[] storefronts = Combine(
                Japanese(
                    "tb_shop_house_3f_01", "tb_shop_house_3f_01_b", "tb_shop_house_3f_01_c",
                    "tb_kanban_shop_2f_01", "tb_kanban_shop_2f_01_b", "tb_kanban_shop_2f_01_c"),
                LoadMany("KSKAlley/KSK_Bld_Bunsik_01.fbx"));

            // The source pack includes a 3-floor parking garage. It was present in the
            // imported catalogue but omitted from every district's building candidates.
            GameObject[] parkingGarage = Japanese("tb_parking_garage_3f_01");
            downtownLow = Combine(downtownLow, parkingGarage);
            commercialLow = Combine(commercialLow, parkingGarage);
            industrialLow = Combine(industrialLow, parkingGarage);

            GameObject[] vehicles = LoadMany(
                "Vehicles/Ambulance.fbx", "Vehicles/Bus.fbx", "Vehicles/Firetruck.fbx",
                "Vehicles/Hatchback.fbx", "Vehicles/Limousine.fbx", "Vehicles/Monster Truck.fbx",
                "Vehicles/Muscle 2.fbx", "Vehicles/Muscle.fbx", "Vehicles/Pickup.fbx",
                "Vehicles/Police Muscle.fbx", "Vehicles/Police SUV.fbx", "Vehicles/Police Sedan.fbx",
                "Vehicles/Police Sports.fbx", "Vehicles/Roadster.fbx", "Vehicles/SUV.fbx",
                "Vehicles/Sedan.fbx", "Vehicles/Sports.fbx", "Vehicles/Taxi.fbx",
                "Vehicles/Truck with trailer.fbx", "Vehicles/Truck.fbx", "Vehicles/Van.fbx");
            GameObject[] trafficVehicles = LoadMany(
                "Vehicles/Hatchback.fbx", "Vehicles/Limousine.fbx",
                "Vehicles/Muscle 2.fbx", "Vehicles/Muscle.fbx",
                "Vehicles/Pickup.fbx", "Vehicles/Roadster.fbx",
                "Vehicles/SUV.fbx", "Vehicles/Sedan.fbx",
                "Vehicles/Sports.fbx", "Vehicles/Taxi.fbx", "Vehicles/Van.fbx");
            NeonCityGameplayConfig gameplayConfig =
                AssetDatabase.LoadAssetAtPath<NeonCityGameplayConfig>(
                    "Assets/NeonCity/Resources/NeonCityGameplayConfig.asset");
            if (gameplayConfig == null)
            {
                Debug.LogError("[Neon City] NeonCityGameplayConfig.asset is missing. WorldConfig was not partially overwritten.");
                return;
            }

            GameObject[] trees0 = LoadMany("SuburbStreet/Tree_Birch.fbx", "CityStreetProps/Prop_Tree_Round.fbx");
            GameObject[] trees1 = LoadMany("SuburbStreet/Tree_Pine.fbx");
            GameObject[] trees2 = LoadMany(
                "CityStreetProps/Prop_Tree_Round.fbx",
                "SuburbStreet/Tree_Birch.fbx",
                "SuburbStreet/Tree_Pine.fbx");
            GameObject[] trees3 = LoadMany(
                "SuburbStreet/Hedge_2m.fbx",
                "Vegetation/_bush_1.fbx", "Vegetation/_bush_2.fbx",
                "Vegetation/_bush_3.fbx", "Vegetation/_bush_4.fbx", "Vegetation/_bush_5.fbx");
            TreePrefabVariants[] treePools =
            {
                TreePool(0, trees0),
                TreePool(1, trees1),
                TreePool(2, trees2),
                TreePool(3, trees3)
            };

            GameObject[] groundCover = LoadMany(
                "Vegetation/_bush_1.fbx", "Vegetation/_bush_2.fbx", "Vegetation/_bush_3.fbx",
                "Vegetation/_bush_4.fbx", "Vegetation/_bush_5.fbx",
                "Vegetation/_flower_1.fbx", "Vegetation/_flower_2.fbx", "Vegetation/_flower_3.fbx",
                "Vegetation/_flower_4.fbx", "Vegetation/_flower_5.fbx", "Vegetation/_flower_6.fbx",
                "Vegetation/_grass_1.fbx", "Vegetation/_grass_2.fbx",
                "Vegetation/_mashroom_1.fbx", "Vegetation/_mashroom_2.fbx",
                "Vegetation/_mashroom_3.fbx", "Vegetation/_mashroom_4.fbx",
                "Vegetation/_stone_2.fbx", "Vegetation/_stone_3.fbx", "Vegetation/_stones_1.fbx");

            GameObject[] construction = ConstructionProps(
                "Barrel A", "Barrel B", "Barrier A", "Barrier B", "Barrier C", "Barrier D",
                "Bin", "Box A", "Box B", "Box C", "Cement Mixer", "Cone A", "Cone B",
                "Container", "Crane", "Fence A", "Fence B", "Fence Gate ", "Fuel Tank",
                "Gas Tank A", "Gas Tanks B", "Ladder A", "Ladder B", "Ladder C", "Pallet",
                "Pipe A", "Pipe B", "Scaffolding A", "Scaffolding B", "Skip",
                "Spool A", "Spool B", "Wheelbarrow", "Work Light A", "Work Light B");

            PropPrefabVariants[] sharedProps =
            {
                PropPool(PropKind.Lamp,
                    Load("CityStreetProps/Prop_StreetLamp.fbx"),
                    Load("CityStreetProps/Prop_LampClassic.fbx"),
                    Load("SuburbStreet/Street_Lamp.fbx"),
                    Load("KSKAlley/KSK_Prop_UtilityPole_01.fbx")),
                PropPool(PropKind.Hydrant, Load("CityStreetProps/Prop_Hydrant.fbx")),
                PropPool(PropKind.Mailbox,
                    Load("CityStreetProps/Prop_Mailbox.fbx"),
                    Load("SuburbStreet/Mailbox_White.fbx"),
                    Load("KSKAlley/KSK_Prop_Mailbox_01.fbx")),
                PropPool(PropKind.Bench,
                    Load("CityStreetProps/Prop_Bench.fbx"),
                    Load("KSKAlley/KSK_Prop_PlasticStool_01.fbx")),
                PropPool(PropKind.Bin,
                    Load("CityStreetProps/Prop_TrashCan.fbx"),
                    Load("SuburbStreet/Bin_Green.fbx"),
                    Load("Construction/Bin.fbx"),
                    Load("CityStreetProps/Prop_Dumpster.fbx"),
                    Load("KSKAlley/KSK_Prop_TrashBags_01.fbx")),
                PropPool(PropKind.BusStop,
                    Load("CityStreetProps/Prop_BusStopSign.fbx"),
                    Japanese("tb_bicycle_shelter_01")[0]),
                PropPool(PropKind.Container,
                    Load("Construction/Container.fbx"),
                    Load("CityStreetProps/Prop_Dumpster.fbx"),
                    Load("JapaneseTown/tb_garbage_station_01.glb")),
                PropPool(PropKind.Planter, Load("CityStreetProps/Prop_Planter.fbx")),
                PropPool(PropKind.GroundCover, groundCover),
                PropPool(PropKind.Worksite,
                    Combine(construction,
                        CityProps("Prop_Barrier", "Prop_Cone", "Prop_Bollard")))
            };

            PropPrefabVariants[] suburbanProps =
            {
                PropPool(PropKind.Lamp, Load("SuburbStreet/Street_Lamp.fbx")),
                PropPool(PropKind.Mailbox, Load("SuburbStreet/Mailbox_White.fbx")),
                PropPool(PropKind.Bin, Load("SuburbStreet/Bin_Green.fbx"))
            };

            PropPrefabVariants[] industrialProps =
            {
                PropPool(PropKind.Container,
                    Load("Construction/Container.fbx"),
                    Load("CityStreetProps/Prop_Dumpster.fbx")),
                PropPool(PropKind.Worksite,
                    Combine(construction,
                        CityProps("Prop_Barrier", "Prop_Cone", "Prop_Bollard")))
            };

            DistrictAssetSet[] districtSets =
            {
                new DistrictAssetSet
                {
                    district = DistrictType.Downtown,
                    tallBuildingPrefabs = downtownTall,
                    lowBuildingPrefabs = downtownLow,
                    storefrontPrefabs = storefronts
                },
                new DistrictAssetSet
                {
                    district = DistrictType.Residential,
                    tallBuildingPrefabs = residentialTall,
                    lowBuildingPrefabs = residentialLow,
                    housePrefabs = houses
                },
                new DistrictAssetSet
                {
                    district = DistrictType.Commercial,
                    tallBuildingPrefabs = commercialTall,
                    lowBuildingPrefabs = commercialLow,
                    storefrontPrefabs = storefronts
                },
                new DistrictAssetSet
                {
                    district = DistrictType.Industrial,
                    tallBuildingPrefabs = industrialTall,
                    lowBuildingPrefabs = industrialLow,
                    propVariants = industrialProps
                },
                new DistrictAssetSet
                {
                    district = DistrictType.GreenBelt,
                    tallBuildingPrefabs = greenTall,
                    lowBuildingPrefabs = greenLow,
                    housePrefabs = houses
                },
                new DistrictAssetSet
                {
                    district = DistrictType.Suburban,
                    tallBuildingPrefabs = suburbanTall,
                    lowBuildingPrefabs = suburbanLow,
                    housePrefabs = houses,
                    propVariants = suburbanProps
                }
            };

            GameObject[] sharedTall = Combine(
                downtownTall, residentialTall, commercialTall, industrialTall, greenTall, suburbanTall);
            GameObject[] sharedLow = Combine(
                downtownLow, residentialLow, commercialLow, industrialLow, greenLow, suburbanLow);

            GameObject[] modulesMansion =
            {
                Load("JapaneseTown/tb_mansion_module_ground_01.glb"),
                Load("JapaneseTown/tb_mansion_module_floor_01.glb"),
                Load("JapaneseTown/tb_mansion_module_roof_01.glb")
            };
            GameObject[] modulesDanchi =
            {
                Load("JapaneseTown/tb_danchi_module_ground_01.glb"),
                Load("JapaneseTown/tb_danchi_module_floor_01.glb"),
                Load("JapaneseTown/tb_danchi_module_roof_01.glb")
            };

            if (!AllAssigned(houses) || !AllAssigned(downtownTall) || !AllAssigned(downtownLow) ||
                !AllAssigned(residentialTall) || !AllAssigned(residentialLow) ||
                !AllAssigned(commercialTall) || !AllAssigned(commercialLow) ||
                !AllAssigned(industrialTall) || !AllAssigned(industrialLow) ||
                !AllAssigned(greenTall) || !AllAssigned(greenLow) ||
                !AllAssigned(suburbanTall) || !AllAssigned(suburbanLow) ||
                !AllAssigned(storefronts) || !AllAssigned(parkingGarage) ||
                !AllAssigned(vehicles) || !AllAssigned(trafficVehicles) ||
                !AllAssigned(trees0) || !AllAssigned(trees1) || !AllAssigned(trees2) || !AllAssigned(trees3) ||
                !AllAssigned(groundCover) || !AllAssigned(construction) ||
                !AllAssigned(modulesMansion) || !AllAssigned(modulesDanchi) ||
                !AllAssigned(treePools) || !AllAssigned(sharedProps) ||
                !AllAssigned(suburbanProps) || !AllAssigned(industrialProps))
            {
                Debug.LogError(
                    "[Neon City] Source-art catalog is incomplete. Check imported GLB/FBX files and texture palettes. " +
                    "WorldConfig was not partially overwritten.");
                return;
            }

            if (Same(config.surfaces, surfaceMaterials) &&
                Same(config.tallBuildingPrefabs, sharedTall) &&
                Same(config.lowBuildingPrefabs, sharedLow) &&
                Same(config.housePrefabs, houses) &&
                Same(config.storefrontPrefabs, storefronts) &&
                Same(config.parkedVehiclePrefabs, vehicles) &&
                SameTreePools(config.treeVariants, treePools) &&
                Same(gameplayConfig.trafficPrefabs, trafficVehicles) &&
                SamePropPools(config.propVariants, sharedProps) &&
                SameDistrictSets(config.districtAssetSets, districtSets) &&
                SameModule(config.modularLow, modulesMansion) &&
                SameModule(config.modularTall, modulesDanchi))
                return;

            Undo.RecordObject(config, "Rebuild Neon City Source Art Catalog");
            config.surfaces = surfaceMaterials;
            config.tallBuildingPrefabs = sharedTall;
            config.lowBuildingPrefabs = sharedLow;
            config.housePrefabs = houses;
            config.storefrontPrefabs = storefronts;
            config.parkedVehiclePrefabs = vehicles;
            if (gameplayConfig != null && !Same(gameplayConfig.trafficPrefabs, trafficVehicles))
            {
                Undo.RecordObject(gameplayConfig, "Configure Neon City Traffic Vehicles");
                gameplayConfig.trafficPrefabs = trafficVehicles;
                EditorUtility.SetDirty(gameplayConfig);
            }
            config.treeVariants = treePools;
            config.propVariants = sharedProps;
            config.districtAssetSets = districtSets;
            config.modularLow = new[]
            {
                new ModularBuilding { ground = modulesMansion[0], middle = modulesMansion[1], roof = modulesMansion[2] }
            };
            config.modularTall = new[]
            {
                new ModularBuilding { ground = modulesDanchi[0], middle = modulesDanchi[1], roof = modulesDanchi[2] }
            };
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();

            Debug.Log(
                "[Neon City] Source art configured: " +
                sharedTall.Length + " tall building choices, " +
                sharedLow.Length + " low building choices, " +
                parkingGarage.Length + " parking-garage model choices, " +
                houses.Length + " houses, " +
                vehicles.Length + " parked vehicle models, " +
                trafficVehicles.Length + " road traffic models, " +
                groundCover.Length + " ground-cover models, " +
                construction.Length + " construction-yard models.");
        }

        static GameObject[] Combine(params GameObject[][] groups)
        {
            var result = new List<GameObject>();
            for (int groupIndex = 0; groupIndex < groups.Length; groupIndex++)
            {
                GameObject[] group = groups[groupIndex];
                if (group == null) continue;
                for (int i = 0; i < group.Length; i++)
                {
                    GameObject item = group[i];
                    if (item != null && !result.Contains(item))
                        result.Add(item);
                }
            }
            return result.ToArray();
        }

        static bool AllAssigned(GameObject[] items)
        {
            if (items == null || items.Length == 0) return false;
            for (int i = 0; i < items.Length; i++)
                if (items[i] == null) return false;
            return true;
        }

        static bool AllAssigned(TreePrefabVariants[] pools)
        {
            if (pools == null || pools.Length == 0) return false;
            for (int i = 0; i < pools.Length; i++)
                if (pools[i] == null || !AllAssigned(pools[i].prefabs)) return false;
            return true;
        }

        static bool AllAssigned(PropPrefabVariants[] pools)
        {
            if (pools == null || pools.Length == 0) return false;
            for (int i = 0; i < pools.Length; i++)
                if (pools[i] == null || !AllAssigned(pools[i].prefabs)) return false;
            return true;
        }

        static bool Same(Material[] left, Material[] right)
        {
            if (left == null || right == null || left.Length != right.Length)
                return left == right;
            for (int i = 0; i < left.Length; i++)
                if (left[i] != right[i]) return false;
            return true;
        }

        static bool Same(GameObject[] left, GameObject[] right)
        {
            if (left == null || right == null || left.Length != right.Length)
                return left == right;
            for (int i = 0; i < left.Length; i++)
                if (left[i] != right[i]) return false;
            return true;
        }

        static bool SameTreePools(TreePrefabVariants[] left, TreePrefabVariants[] right)
        {
            if (left == null || right == null || left.Length != right.Length)
                return left == right;
            for (int i = 0; i < left.Length; i++)
                if (left[i] == null || right[i] == null ||
                    left[i].species != right[i].species ||
                    !Same(left[i].prefabs, right[i].prefabs))
                    return false;
            return true;
        }

        static bool SamePropPools(PropPrefabVariants[] left, PropPrefabVariants[] right)
        {
            if (left == null || right == null || left.Length != right.Length)
                return left == right;
            for (int i = 0; i < left.Length; i++)
                if (left[i] == null || right[i] == null ||
                    left[i].kind != right[i].kind ||
                    !Same(left[i].prefabs, right[i].prefabs))
                    return false;
            return true;
        }

        static bool SameDistrictSets(DistrictAssetSet[] left, DistrictAssetSet[] right)
        {
            if (left == null || right == null || left.Length != right.Length)
                return left == right;
            for (int i = 0; i < left.Length; i++)
            {
                DistrictAssetSet a = left[i];
                DistrictAssetSet b = right[i];
                if (a == null || b == null || a.district != b.district ||
                    !Same(a.tallBuildingPrefabs, b.tallBuildingPrefabs) ||
                    !Same(a.lowBuildingPrefabs, b.lowBuildingPrefabs) ||
                    !Same(a.housePrefabs, b.housePrefabs) ||
                    !Same(a.storefrontPrefabs, b.storefrontPrefabs) ||
                    !SameTreePools(a.treeVariants, b.treeVariants) ||
                    !SamePropPools(a.propVariants, b.propVariants))
                    return false;
            }
            return true;
        }

        static bool SameModule(ModularBuilding[] current, GameObject[] expected)
        {
            if (current == null || current.Length != 1 || current[0] == null)
                return false;
            return current[0].ground == expected[0] &&
                   current[0].middle == expected[1] &&
                   current[0].roof == expected[2];
        }

        [MenuItem("Neon City/Настроить исходные ассеты")]
        static void ConfigureMenu()
        {
            Configure();
        }

        [MenuItem("Neon City/Пересобрать каталог ассетов")]
        static void RebuildCatalogMenu()
        {
            string markerPath = Path.Combine(ProjectRoot, CatalogMarker.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(markerPath))
                File.Delete(markerPath);
            Configure();
        }

        [MenuItem("Neon City/Переимпортировать модели и материалы")]
        static void ReimportSourceModels()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += ReimportSourceModels;
                return;
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ReimportFbxSourceModels();
            WorldConfig config = AssetDatabase.LoadAssetAtPath<WorldConfig>(ConfigPath);
            if (config != null)
                ConfigureWorldConfig(config);
        }

        static void ReimportFbxSourceModels()
        {
            string[] modelGuids = AssetDatabase.FindAssets("t:Model", new[] { ModelRoot.TrimEnd('/') });
            for (int i = 0; i < modelGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(modelGuids[i]);
                if (path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
        }

        [MenuItem("Neon City/Проверить исходные ассеты")]
        static void ValidateSourceArt()
        {
            WorldConfig config = AssetDatabase.LoadAssetAtPath<WorldConfig>(ConfigPath);
            if (config == null)
            {
                Debug.LogError("[Neon City] DefaultWorldConfig.asset is missing.");
                return;
            }

            bool passed = true;
            passed &= ValidateImportedModelCatalog();
            passed &= ValidatePool("tall buildings", config.tallBuildingPrefabs, 10);
            passed &= ValidatePool("low buildings", config.lowBuildingPrefabs, 10);
            passed &= ValidatePool("houses", config.housePrefabs, 8);
            passed &= ValidatePool("storefronts", config.storefrontPrefabs, 7);
            passed &= ValidatePool("parked vehicles", config.parkedVehiclePrefabs, 20);
            NeonCityGameplayConfig gameplayConfig =
                AssetDatabase.LoadAssetAtPath<NeonCityGameplayConfig>(
                    "Assets/NeonCity/Resources/NeonCityGameplayConfig.asset");
            if (gameplayConfig == null)
            {
                Debug.LogError("[Neon City] NeonCityGameplayConfig.asset is missing.");
                passed = false;
            }
            else
            {
                passed &= ValidatePool("road traffic", gameplayConfig.trafficPrefabs, 8);
                if (gameplayConfig.trafficPrefabs != null)
                {
                    for (int i = 0; i < gameplayConfig.trafficPrefabs.Length; i++)
                    {
                        GameObject vehicle = gameplayConfig.trafficPrefabs[i];
                        if (vehicle != null && !HasWheelVisual(vehicle))
                        {
                            Debug.LogError("[Neon City] Traffic vehicle has no wheel-named transform: " +
                                           vehicle.name);
                            passed = false;
                        }
                    }
                }
            }

            if (!AllAssigned(config.treeVariants) || config.treeVariants.Length != 4)
            {
                Debug.LogError("[Neon City] Tree catalog must contain all four species pools.");
                passed = false;
            }

            PropKind[] requiredKinds =
            {
                PropKind.Lamp, PropKind.Hydrant, PropKind.Mailbox, PropKind.Bench,
                PropKind.Bin, PropKind.BusStop, PropKind.Container, PropKind.Planter,
                PropKind.GroundCover, PropKind.Worksite
            };
            for (int i = 0; i < requiredKinds.Length; i++)
            {
                if (FindPropPool(config.propVariants, requiredKinds[i]) == null)
                {
                    Debug.LogError("[Neon City] Missing shared model pool for " + requiredKinds[i] + ".");
                    passed = false;
                }
            }

            string glb = ModelRoot + "JapaneseTown/tb_house_modern_2f_01.glb";
            GameObject glbPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(glb);
            if (!ValidatePrefabMaterials(glbPrefab, glb, true))
                passed = false;

            string cityTree = ModelRoot + "CityStreetProps/Prop_Tree_Round.fbx";
            GameObject treePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(cityTree);
            if (!ValidatePrefabMaterials(treePrefab, cityTree, false))
                passed = false;

            if (passed)
                Debug.Log("[Neon City] Source-art validation passed: model pools are populated and imported prefabs have renderer materials.");
            else
                Debug.LogError("[Neon City] Source-art validation failed. See missing models/materials above.");
        }

        [MenuItem("Neon City/Сформировать ведомость моделей")]
        static void ExportModelAuditMenu()
        {
            ValidateImportedModelCatalog();
        }

        static bool ValidateImportedModelCatalog()
        {
            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { ModelRoot.TrimEnd('/') });
            var csv = new StringBuilder(guids.Length * 180);
            csv.AppendLine("asset_path,model,width_m,height_m,depth_m,root_scale_x,root_scale_y,root_scale_z,renderers,materials,textured_materials,missing_materials,material_names");

            int imported = 0;
            int missingPrefabs = 0;
            int missingRenderers = 0;
            int missingMaterials = 0;
            int texturedMaterials = 0;

            for (int i = 0; i < guids.Length; i++)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (!assetPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) &&
                    !assetPath.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
                    continue;

                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                if (prefab == null)
                {
                    missingPrefabs++;
                    csv.Append(Csv(assetPath)).Append(",,,,,,,,0,0,0,0,IMPORT_FAILED").AppendLine();
                    continue;
                }

                imported++;
                Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
                Vector3 rootScale = prefab.transform.localScale;
                Bounds bounds = new Bounds(Vector3.zero, Vector3.zero);
                bool hasBounds = false;
                int materialCount = 0;
                int texturedCount = 0;
                int missingCount = 0;
                var materialNames = new List<string>();

                Matrix4x4 worldToRoot = prefab.transform.worldToLocalMatrix;
                for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
                {
                    Renderer renderer = renderers[rendererIndex];
                    Bounds rendererBounds = renderer.bounds;
                    for (int corner = 0; corner < 8; corner++)
                    {
                        Vector3 worldCorner = new Vector3(
                            (corner & 1) == 0 ? rendererBounds.min.x : rendererBounds.max.x,
                            (corner & 2) == 0 ? rendererBounds.min.y : rendererBounds.max.y,
                            (corner & 4) == 0 ? rendererBounds.min.z : rendererBounds.max.z);
                        Vector3 localCorner = worldToRoot.MultiplyPoint3x4(worldCorner);
                        if (hasBounds) bounds.Encapsulate(localCorner);
                        else { bounds = new Bounds(localCorner, Vector3.zero); hasBounds = true; }
                    }

                    Material[] materials = renderer.sharedMaterials;
                    if (materials == null) continue;
                    for (int materialIndex = 0; materialIndex < materials.Length; materialIndex++)
                    {
                        Material material = materials[materialIndex];
                        materialCount++;
                        if (material == null || material.shader == null)
                        {
                            missingCount++;
                            continue;
                        }

                        if (!materialNames.Contains(material.name))
                            materialNames.Add(material.name);
                        bool hasTexture = false;
                        string[] properties = material.GetTexturePropertyNames();
                        for (int propertyIndex = 0; propertyIndex < properties.Length; propertyIndex++)
                        {
                            if (material.GetTexture(properties[propertyIndex]) != null)
                            {
                                hasTexture = true;
                                break;
                            }
                        }
                        if (hasTexture) texturedCount++;
                    }
                }

                if (renderers.Length == 0) missingRenderers++;
                if (missingCount > 0) missingMaterials += missingCount;

                float width = bounds.size.x * Mathf.Abs(rootScale.x);
                float height = bounds.size.y * Mathf.Abs(rootScale.y);
                float depth = bounds.size.z * Mathf.Abs(rootScale.z);
                csv.Append(Csv(assetPath)).Append(',')
                    .Append(Csv(prefab.name)).Append(',')
                    .Append(width.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
                    .Append(height.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
                    .Append(depth.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
                    .Append(rootScale.x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
                    .Append(rootScale.y.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
                    .Append(rootScale.z.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
                    .Append(renderers.Length).Append(',')
                    .Append(materialCount).Append(',')
                    .Append(texturedCount).Append(',')
                    .Append(missingCount).Append(',')
                    .Append(Csv(string.Join(";", materialNames))).AppendLine();
                texturedMaterials += texturedCount;
            }

            string reportDirectory = Path.Combine(ProjectRoot, "Assets/NeonCity/Reports");
            Directory.CreateDirectory(reportDirectory);
            string reportPath = Path.Combine(reportDirectory, "SourceModelAudit.csv");
            File.WriteAllText(reportPath, csv.ToString(), new UTF8Encoding(true));

            bool passed = imported >= 300 && missingPrefabs == 0 &&
                          missingRenderers == 0 && missingMaterials == 0;
            Debug.Log(
                "[Neon City] Model audit: " + imported + " imported / " + guids.Length +
                " Model assets; " + missingPrefabs + " import failures; " +
                missingRenderers + " without renderers; " + missingMaterials +
                " missing materials; " + texturedMaterials +
                " textured material slots. Report: Assets/NeonCity/Reports/SourceModelAudit.csv");

            if (!passed)
                Debug.LogError("[Neon City] Model audit failed. Expected at least 300 imported models and valid renderers/materials.");
            return passed;
        }

        static string Csv(string value)
        {
            if (value == null) return string.Empty;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        static bool ValidatePool(string label, GameObject[] pool, int minimum)
        {
            if (pool == null || pool.Length < minimum)
            {
                Debug.LogError("[Neon City] " + label + " pool is smaller than expected. Found " +
                               (pool == null ? 0 : pool.Length) + ", expected at least " + minimum + ".");
                return false;
            }

            for (int i = 0; i < pool.Length; i++)
            {
                if (pool[i] == null)
                {
                    Debug.LogError("[Neon City] " + label + " contains a missing prefab at index " + i + ".");
                    return false;
                }
            }
            return true;
        }

        static bool ValidatePrefabMaterials(GameObject prefab, string path, bool requireTexture)
        {
            if (prefab == null)
            {
                Debug.LogError("[Neon City] Imported model is missing: " + path);
                return false;
            }

            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                Debug.LogError("[Neon City] Model has no renderers: " + path);
                return false;
            }

            bool hasTexture = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] materials = renderers[i].sharedMaterials;
                if (materials == null || materials.Length == 0)
                {
                    Debug.LogError("[Neon City] Renderer has no materials: " + path);
                    return false;
                }

                for (int materialIndex = 0; materialIndex < materials.Length; materialIndex++)
                {
                    Material material = materials[materialIndex];
                    if (material == null || material.shader == null)
                    {
                        Debug.LogError("[Neon City] Missing material or shader in " + path);
                        return false;
                    }

                    string[] textureProperties = material.GetTexturePropertyNames();
                    for (int propertyIndex = 0; propertyIndex < textureProperties.Length; propertyIndex++)
                    {
                        if (material.GetTexture(textureProperties[propertyIndex]) != null)
                            hasTexture = true;
                    }
                }
            }

            if (requireTexture && !hasTexture)
            {
                Debug.LogError("[Neon City] GLB model has no imported texture reference. Check glTFast import settings: " + path);
                return false;
            }
            return true;
        }

        static bool HasWheelVisual(GameObject prefab)
        {
            if (prefab == null) return false;
            Transform[] transforms = prefab.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                string name = transforms[i].name.ToLowerInvariant()
                    .Replace(" ", string.Empty)
                    .Replace("_", string.Empty)
                    .Replace("-", string.Empty);
                if ((name.Contains("wheel") || name.Contains("tire") || name.Contains("tyre")) &&
                    !name.Contains("collider") && !name.Contains("arch") && !name.Contains("well") &&
                    !name.EndsWith("s"))
                    return true;
            }
            return false;
        }

        static PropPrefabVariants FindPropPool(PropPrefabVariants[] pools, PropKind kind)
        {
            if (pools == null) return null;
            for (int i = 0; i < pools.Length; i++)
                if (pools[i] != null && pools[i].kind == kind &&
                    pools[i].prefabs != null && pools[i].prefabs.Length > 0)
                    return pools[i];
            return null;
        }
    }

    /// <summary>Maps source palette textures and native FBX material properties to URP Lit.</summary>
    sealed class NeonCitySourceModelPostprocessor : AssetPostprocessor
    {
        const string ModelRoot = "Assets/NeonCity/Art/Models/";

        public override uint GetVersion()
        {
            return 5;
        }

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(ModelRoot, StringComparison.Ordinal))
                return;

            ModelImporter importer = assetImporter as ModelImporter;
            if (importer == null) return;

            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.importCameras = false;
            importer.importLights = true;
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(ModelRoot, StringComparison.Ordinal))
                return;

            TextureImporter importer = assetImporter as TextureImporter;
            if (importer == null) return;

            string name = Path.GetFileName(assetPath);
            bool palette = name.IndexOf("Palette", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           name.IndexOf("palette32", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           string.Equals(name, "SSK_Atlas.png", StringComparison.OrdinalIgnoreCase);
            if (palette)
            {
                importer.mipmapEnabled = false;
                importer.filterMode = FilterMode.Point;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.sRGBTexture = true;
            }
        }

        void OnPostprocessMaterial(Material material)
        {
            ApplySourceMaterial(assetImporter.assetPath, material);
        }

        void OnPreprocessMaterialDescription(
            MaterialDescription description,
            Material material,
            AnimationClip[] materialAnimation)
        {
            ApplySourceMaterial(assetImporter.assetPath, material);
        }

        static void ApplySourceMaterial(string modelPath, Material material)
        {
            if (material == null || !modelPath.StartsWith(ModelRoot, StringComparison.Ordinal))
                return;

            string palettePath = null;
            string emissionPath = null;
            string metallicPath = null;

            if (modelPath.Contains("/CityStreetProps/"))
            {
                palettePath = ModelRoot + "CityStreetProps/Textures/T_DS_Palette.png";
                emissionPath = ModelRoot + "CityStreetProps/Textures/T_DS_Palette_E.png";
            }
            else if (modelPath.Contains("/SuburbStreet/"))
            {
                palettePath = ModelRoot + "SuburbStreet/Textures/T_DS_Palette.png";
                emissionPath = ModelRoot + "SuburbStreet/Textures/T_DS_Palette_E.png";
            }
            else if (modelPath.Contains("/Vegetation/"))
            {
                palettePath = ModelRoot + "Vegetation/Textures/Ekfs_bush_map.png";
            }
            else if (modelPath.Contains("/StoreSimulator/"))
            {
                palettePath = ModelRoot + "StoreSimulator/Textures/SSK_Atlas.png";
            }
            else if (modelPath.Contains("/KSKAlley/"))
            {
                palettePath = ModelRoot + "KSKAlley/Textures/KSK_Palette.png";
                emissionPath = ModelRoot + "KSKAlley/Textures/KSK_Palette_E.png";
                metallicPath = ModelRoot + "KSKAlley/Textures/KSK_Palette_MR.png";
            }

            Texture currentBase = GetFirstTexture(material, "_BaseMap", "_MainTex", "_BaseColorMap");
            Color currentColor = GetFirstColor(material, Color.white, "_BaseColor", "_Color");
            Texture currentEmission = GetFirstTexture(material, "_EmissionMap");
            Texture currentMetallic = GetFirstTexture(material, "_MetallicGlossMap");

            Texture palette = string.IsNullOrEmpty(palettePath)
                ? null
                : AssetDatabase.LoadAssetAtPath<Texture2D>(palettePath);
            Texture emission = string.IsNullOrEmpty(emissionPath)
                ? null
                : AssetDatabase.LoadAssetAtPath<Texture2D>(emissionPath);
            Texture metallic = string.IsNullOrEmpty(metallicPath)
                ? null
                : AssetDatabase.LoadAssetAtPath<Texture2D>(metallicPath);

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit != null && material.shader != urpLit)
                material.shader = urpLit;

            Texture baseTexture = palette != null ? palette : currentBase;
            if (baseTexture != null)
            {
                if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", baseTexture);
                if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", baseTexture);
            }

            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", currentColor);
            if (material.HasProperty("_Color")) material.SetColor("_Color", currentColor);

            Texture emissionTexture = emission != null ? emission : currentEmission;
            if (emissionTexture != null && material.HasProperty("_EmissionMap"))
            {
                material.SetTexture("_EmissionMap", emissionTexture);
                if (material.HasProperty("_EmissionColor"))
                    material.SetColor("_EmissionColor", Color.white);
                material.EnableKeyword("_EMISSION");
            }

            Texture metallicTexture = metallic != null ? metallic : currentMetallic;
            if (metallicTexture != null && material.HasProperty("_MetallicGlossMap"))
            {
                material.SetTexture("_MetallicGlossMap", metallicTexture);
                material.EnableKeyword("_METALLICSPECGLOSSMAP");
            }

            if (modelPath.Contains("/StoreSimulator/") &&
                material.name.IndexOf("Glass", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
                if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
                material.SetOverrideTag("RenderType", "Transparent");
                material.renderQueue = 3000;
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }

            Texture normal = GetFirstTexture(material, "_BumpMap", "_NormalMap");
            if (normal != null && material.HasProperty("_BumpMap"))
            {
                material.SetTexture("_BumpMap", normal);
                material.EnableKeyword("_NORMALMAP");
            }

            material.enableInstancing = true;
        }

        static Texture GetFirstTexture(Material material, params string[] properties)
        {
            for (int i = 0; i < properties.Length; i++)
                if (material.HasProperty(properties[i]))
                {
                    Texture value = material.GetTexture(properties[i]);
                    if (value != null) return value;
                }
            return null;
        }

        static Color GetFirstColor(Material material, Color fallback, params string[] properties)
        {
            for (int i = 0; i < properties.Length; i++)
                if (material.HasProperty(properties[i]))
                    return material.GetColor(properties[i]);
            return fallback;
        }
    }
}