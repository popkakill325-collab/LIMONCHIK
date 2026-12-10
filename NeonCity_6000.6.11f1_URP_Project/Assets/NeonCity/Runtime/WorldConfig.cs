using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonCity
{
    /// <summary>Модульное здание: элементы 1x1x1 с pivot у основания.</summary>
    [Serializable]
    public class ModularBuilding
    {
        public GameObject ground;
        public GameObject middle;
        public GameObject roof;
    }

    /// <summary>Optional district-specific asset overrides. Empty slots fall back to WorldConfig defaults.</summary>
    [Serializable]
    public sealed class DistrictAssetSet
    {
        public DistrictType district;
        public Material[] buildingMaterials;
        [Tooltip("Optional surface overrides indexed by SurfaceKind.")]
        public Material[] surfaceMaterials;
        public ModularBuilding[] modularLow;
        public ModularBuilding[] modularTall;
        public GameObject[] housePrefabs;
        public GameObject[] storefrontPrefabs;
        public GameObject[] treePrefabs;
        public GameObject[] propPrefabs;
    }

    /// <summary>
    /// Материалы и импортированные source-art модели города.
    /// Для зданий, деревьев и декора процедурная box-геометрия не используется.
    /// </summary>
    [CreateAssetMenu(menuName = "NeonCity/World Config", fileName = "WorldConfig")]
    public sealed class WorldConfig : ScriptableObject
    {
        [Header("Мир")]
        [Tooltip("Set to 0 to generate a new seed on the next Bake. The resolved seed is written back here and into the manifest.")]
        public int seed = 314159;

        [Header("Bake region (inclusive chunk coordinates)")]
        public int minChunkX = -7;
        public int maxChunkX = 7;
        public int minChunkZ = -7;
        public int maxChunkZ = 7;

        [Tooltip("Целевой бюджет работы интерактивного Editor Bake на один Editor update, мс. Отдельный шаг генерации может превысить бюджет; CI выполняет Bake синхронно.")]
        [Range(0.1f, 10f)]
        public float chunkBudgetMs = 2f;

        [Range(1, 4)]
        public int loadRadius = 1;

        [Range(2, 6)]
        public int unloadRadius = 2;

        [Tooltip("Мировой масштаб UV. 0.5 означает один повтор текстуры на 2 метра.")]
        [Min(0.001f)]
        public float uvScale = .5f;

        public bool terrainCollider = true;

        [Header("Запечённый город")]
        [Tooltip("Manifest готовых Addressables-чанков. Создаётся командой Neon City > Bake City.")]
        public BakedCityManifest bakedCity;

        [Header("Материалы классов дорог")]
        public Material localRoadMaterial;
        public Material avenueRoadMaterial;
        public Material highwayRoadMaterial;

        [Header("Материалы поверхностей (порядок = SurfaceKind)")]
        [Tooltip("Terrain, Road, Sidewalk, Park, Meadow, House, Forest, Plaza, Parking, Industrial, Shop, Marking, MarkingWhite")]
        public Material[] surfaces;

        [Header("Материалы процедурных зданий")]
        public Material[] tallBuildingMaterials;
        public Material[] lowBuildingMaterials;

        public Material houseRoofMaterial;
        public Material storefrontGlassMaterial;

        [Tooltip("8 типов вывесок: продуктовые магазины, салон, аптека, пекарня, шаурма, кофе.")]
        public Material[] storefrontSignMaterials;

        [Header("Наборы ассетов районов")]
        [Tooltip("Необязательные переопределения зданий, витрин, деревьев и объектов для каждого типа района.")]
        public DistrictAssetSet[] districtAssetSets;

        [Header("Необязательные модели")]
        [Tooltip("Модульные здания: ground, middle, roof. Части рассчитаны на размер 1x1x1.")]
        public ModularBuilding[] modularLow;
        public ModularBuilding[] modularTall;

        [Tooltip("Импортированные полноценные модели зданий. Индексы закреплены в BuildingPrefabFor.")]
        public GameObject[] buildingPrefabs;

        [Tooltip("Готовые дома фиксированного размера.")]
        public GameObject[] housePrefabs;

        [Tooltip("Витрины 8 типов. Локальный фасад модели направлен вдоль +Z.")]
        public GameObject[] storefrontPrefabs;

        [Tooltip("4 вида деревьев.")]
        public GameObject[] treePrefabs;

        [Tooltip("Порядок соответствует PropKind: Lamp, Hydrant, Mailbox, PhoneBox, Bench, Bin, BusStop, ParkedCar, Container, Planter, Fountain, TrafficLight.")]
        public GameObject[] propPrefabs;
        [Tooltip("Импортированные модели автомобилей для парковок, выбираются по стабильному индексу генератора.")]
        public GameObject[] parkedVehiclePrefabs;

        static readonly Dictionary<string, Material> Cache = new Dictionary<string, Material>();
        static Shader fallbackShader;

        static readonly string[] SurfaceDefaults =
        {
            "#3e8a4c", "#3a3d4e", "#b3b6c8", "#2f9a4a", "#4aa655",
            "#3e9a4c", "#2c7a3a", "#c6c1ac", "#3a3d4e", "#8f8c86",
            "#8f8c86", "#e0b83a", "#d8dcee"
        };

        static readonly string[] TallDefaults =
        {
            "#6b7fb0", "#7d6bb0", "#5f8fa8", "#8c8fb0"
        };

        static readonly string[] LowDefaults =
        {
            "#a08c7a", "#8c8fb0", "#b5654a", "#9aa0c0", "#7aa08c"
        };

        static readonly string[] DowntownTallDefaults =
        {
            "#52647a", "#657b93", "#3f5268", "#8294a8"
        };
        static readonly string[] DowntownLowDefaults =
        {
            "#777f8d", "#8b909b", "#6a7482", "#a0a5ad"
        };
        static readonly string[] ResidentialTallDefaults =
        {
            "#788a91", "#8c9a9d", "#6f8290", "#a29b8c"
        };
        static readonly string[] CommercialTallDefaults =
        {
            "#477582", "#5d8990", "#3d6175", "#9b8c80"
        };
        static readonly string[] CommercialLowDefaults =
        {
            "#b49a7b", "#8b9b9b", "#c4ab86", "#71868b", "#9e806e"
        };
        static readonly string[] IndustrialTallDefaults =
        {
            "#68757a", "#7c8079", "#59666c", "#898779"
        };
        static readonly string[] IndustrialLowDefaults =
        {
            "#77766f", "#8a8174", "#6a7377", "#9b927c", "#7d887f"
        };
        static readonly string[] GreenTallDefaults =
        {
            "#698078", "#7f9180", "#5c756f", "#9b9b80"
        };
        static readonly string[] GreenLowDefaults =
        {
            "#8a987b", "#a0a17e", "#6f8d72", "#b0a78d", "#7e9c85"
        };
        static readonly string[] SuburbanTallDefaults =
        {
            "#9b927f", "#a99c87", "#7f8e87", "#b2a78d"
        };
        static readonly string[] SuburbanLowDefaults =
        {
            "#b7a38b", "#9d8b73", "#c0aa8e", "#8f927b", "#a47d68"
        };

        public static readonly string[] SignColors =
        {
            "#d6282f", "#1e5aa8", "#e0302a", "#d94a8c",
            "#2a9a5a", "#d99a2b", "#e0742a", "#5a3a24"
        };

        void OnValidate()
        {
            if (float.IsNaN(chunkBudgetMs) || float.IsInfinity(chunkBudgetMs))
                chunkBudgetMs = 2f;

            chunkBudgetMs = Mathf.Clamp(chunkBudgetMs, .1f, 10f);
            loadRadius = Mathf.Clamp(loadRadius, 1, 4);
            unloadRadius = Mathf.Clamp(unloadRadius, loadRadius + 1, 6);

            if (float.IsNaN(uvScale) || float.IsInfinity(uvScale))
                uvScale = .5f;

            uvScale = Mathf.Clamp(uvScale, .001f, 10f);


        }

        public bool TryGetBakeChunkCount(out int count, out string error)
        {
            return TryGetBakeChunkCount(
                minChunkX, maxChunkX, minChunkZ, maxChunkZ, out count, out error);
        }

        public static bool TryGetBakeChunkCount(
            int minX, int maxX, int minZ, int maxZ, out int count, out string error)
        {
            count = 0;
            if (minX < -4096 || minX > 4096 || maxX < -4096 || maxX > 4096 ||
                minZ < -4096 || minZ > 4096 || maxZ < -4096 || maxZ > 4096)
            {
                error = "Bake bounds must stay within chunk coordinates -4096..4096.";
                return false;
            }

            if (maxX < minX || maxZ < minZ)
            {
                error = "Bake bounds are inverted.";
                return false;
            }

            long width = (long)maxX - minX + 1L;
            long depth = (long)maxZ - minZ + 1L;
            if (width > 4096L || depth > 4096L || width > 4096L / depth)
            {
                error = "Bake region exceeds the supported 4096-chunk limit.";
                return false;
            }

            count = (int)(width * depth);
            error = null;
            return true;
        }

        static Material Make(string key, Color color)
        {
            if (Cache.TryGetValue(key, out Material cached) && cached != null)
                return cached;

            if (fallbackShader == null)
            {
                // Pick a shader that matches the active pipeline. URP shaders render pink
                // in Built-in RP, while Standard is not a valid URP Lit replacement.
                if (GraphicsSettings.currentRenderPipeline != null)
                    fallbackShader = Shader.Find("Universal Render Pipeline/Lit");
                else
                    fallbackShader = Shader.Find("Standard");

                if (fallbackShader == null) fallbackShader = Shader.Find("Sprites/Default");
                if (fallbackShader == null) fallbackShader = Shader.Find("Hidden/InternalErrorShader");
            }

            if (fallbackShader == null)
            {
                Debug.LogError("NeonCity: не найден совместимый fallback shader.");
                return null;
            }

            Material material = new Material(fallbackShader) { name = "NC_" + key };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);

            Cache[key] = material;
            return material;
        }

        static Color ParseColor(string html)
        {
            return ColorUtility.TryParseHtmlString(html, out Color color)
                ? color
                : Color.magenta;
        }

        static int SafeIndex(int value, int length)
        {
            if (length <= 0) return 0;
            int index = value % length;
            return index < 0 ? index + length : index;
        }

        public Material Surface(SurfaceKind kind)
        {
            int index = (int)kind;
            if (surfaces != null && index >= 0 && index < surfaces.Length && surfaces[index] != null)
                return surfaces[index];

            if (index < 0 || index >= SurfaceDefaults.Length)
                return Make("surface_invalid", Color.magenta);

            return Make("surface_" + index, ParseColor(SurfaceDefaults[index]));
        }

        public Material RoadSurface(RoadClass roadClass)
        {
            Material classOverride = roadClass switch
            {
                RoadClass.Local => localRoadMaterial,
                RoadClass.Avenue => avenueRoadMaterial,
                RoadClass.Highway => highwayRoadMaterial,
                _ => null
            };
            if (classOverride != null)
                return classOverride;

            int roadSurfaceIndex = (int)SurfaceKind.Road;
            if (surfaces != null && roadSurfaceIndex >= 0 &&
                roadSurfaceIndex < surfaces.Length && surfaces[roadSurfaceIndex] != null)
                return surfaces[roadSurfaceIndex];

            string color = roadClass switch
            {
                RoadClass.Local => "#414451",
                RoadClass.Avenue => "#373b48",
                RoadClass.Highway => "#2e333f",
                _ => SurfaceDefaults[roadSurfaceIndex]
            };
            return Make("road_class_" + roadClass, ParseColor(color));
        }

        public bool HasSurfaceOverride(SurfaceKind kind, DistrictType district)
        {
            DistrictAssetSet set = FindDistrictAssets(district);
            int index = (int)kind;
            return set != null && set.surfaceMaterials != null &&
                   index >= 0 && index < set.surfaceMaterials.Length &&
                   set.surfaceMaterials[index] != null;
        }

        public Material Surface(SurfaceKind kind, DistrictType district)
        {
            DistrictAssetSet set = FindDistrictAssets(district);
            int index = (int)kind;
            if (set != null && set.surfaceMaterials != null &&
                index >= 0 && index < set.surfaceMaterials.Length &&
                set.surfaceMaterials[index] != null)
                return set.surfaceMaterials[index];

            return Surface(kind);
        }

        static Material[] DistrictMaterials(WorldConfig config, DistrictType district)
        {
            DistrictAssetSet set = config.FindDistrictAssets(district);
            return set != null ? set.buildingMaterials : null;
        }

        static string[] DistrictDefaults(DistrictType district, bool tall)
        {
            switch (district)
            {
                case DistrictType.Downtown: return tall ? DowntownTallDefaults : DowntownLowDefaults;
                case DistrictType.Residential: return tall ? ResidentialTallDefaults : LowDefaults;
                case DistrictType.Commercial: return tall ? CommercialTallDefaults : CommercialLowDefaults;
                case DistrictType.Industrial: return tall ? IndustrialTallDefaults : IndustrialLowDefaults;
                case DistrictType.GreenBelt: return tall ? GreenTallDefaults : GreenLowDefaults;
                case DistrictType.Suburban: return tall ? SuburbanTallDefaults : SuburbanLowDefaults;
                default: return tall ? TallDefaults : LowDefaults;
            }
        }

        public Material Building(bool tall, int colorIndex)
        {
            return Building(tall, colorIndex, DistrictType.Residential);
        }

        public Material Building(bool tall, int colorIndex, DistrictType district)
        {
            Material[] districtMaterials = DistrictMaterials(this, district);
            if (districtMaterials != null && districtMaterials.Length > 0)
            {
                int districtIndex = SafeIndex(colorIndex, districtMaterials.Length);
                if (districtMaterials[districtIndex] != null)
                    return districtMaterials[districtIndex];
            }

            Material[] materials = tall ? tallBuildingMaterials : lowBuildingMaterials;
            if (materials != null && materials.Length > 0)
            {
                int index = SafeIndex(colorIndex, materials.Length);
                if (materials[index] != null) return materials[index];
            }

            string[] defaults = DistrictDefaults(district, tall);
            int fallbackIndex = SafeIndex(colorIndex, defaults.Length);
            return Make(
                "district_" + district + "_" + (tall ? "tall_" : "low_") + fallbackIndex,
                ParseColor(defaults[fallbackIndex]));
        }

        DistrictAssetSet FindDistrictAssets(DistrictType district)
        {
            if (districtAssetSets == null) return null;
            for (int i = 0; i < districtAssetSets.Length; i++)
            {
                DistrictAssetSet set = districtAssetSets[i];
                if (set != null && set.district == district)
                    return set;
            }
            return null;
        }

        static GameObject PickPrefab(GameObject[] districtItems, GameObject[] sharedItems, int index)
        {
            if (districtItems != null && index >= 0 && index < districtItems.Length &&
                districtItems[index] != null)
                return districtItems[index];

            if (sharedItems != null && index >= 0 && index < sharedItems.Length)
                return sharedItems[index];

            return null;
        }

        static ModularBuilding PickModule(ModularBuilding[] items, int index)
        {
            if (items == null || items.Length == 0) return null;
            int start = SafeIndex(index, items.Length);

            for (int offset = 0; offset < items.Length; offset++)
            {
                ModularBuilding candidate = items[(start + offset) % items.Length];
                if (candidate != null && candidate.middle != null)
                    return candidate;
            }

            return null;
        }

        static GameObject PickVariantPrefab(GameObject[] items, int index)
        {
            if (items == null || items.Length == 0) return null;
            int start = SafeIndex(index, items.Length);

            for (int offset = 0; offset < items.Length; offset++)
            {
                GameObject candidate = items[(start + offset) % items.Length];
                if (candidate != null) return candidate;
            }

            return null;
        }

        public ModularBuilding ModularBuildingFor(DistrictType district, bool tall, int index)
        {
            DistrictAssetSet set = FindDistrictAssets(district);
            ModularBuilding[] districtItems = set != null
                ? (tall ? set.modularTall : set.modularLow)
                : null;
            ModularBuilding[] sharedItems = tall ? modularTall : modularLow;

            return PickModule(districtItems, index) ?? PickModule(sharedItems, index);
        }

        public GameObject HousePrefabFor(DistrictType district, int index)
        {
            DistrictAssetSet set = FindDistrictAssets(district);
            GameObject districtPrefab = PickVariantPrefab(set != null ? set.housePrefabs : null, index);
            return districtPrefab != null ? districtPrefab : PickVariantPrefab(housePrefabs, index);
        }

        static readonly int[] StorefrontBuildingChoices = { 3, 4 };
        static readonly int[] DowntownTallBuildingChoices = { 6, 7, 9, 10, 11, 12 };
        static readonly int[] DowntownLowBuildingChoices = { 5, 6, 10, 11, 12 };
        static readonly int[] CommercialTallBuildingChoices = { 5, 6, 10, 11, 12 };
        static readonly int[] CommercialLowBuildingChoices = { 3, 4, 5, 11 };
        static readonly int[] IndustrialBuildingChoices = { 13, 14 };
        static readonly int[] ResidentialTallBuildingChoices = { 8, 9, 5, 6 };
        static readonly int[] ResidentialLowBuildingChoices = { 0, 1, 2, 8 };
        static readonly int[] SuburbanTallBuildingChoices = { 8, 5, 6 };
        static readonly int[] SuburbanLowBuildingChoices = { 0, 1, 2, 8 };

        GameObject PickBuildingModel(int[] choices, int index)
        {
            if (buildingPrefabs == null || choices == null || choices.Length == 0)
                return null;

            int start = SafeIndex(index, choices.Length);
            for (int offset = 0; offset < choices.Length; offset++)
            {
                int assetIndex = choices[(start + offset) % choices.Length];
                if (assetIndex >= 0 && assetIndex < buildingPrefabs.Length &&
                    buildingPrefabs[assetIndex] != null)
                    return buildingPrefabs[assetIndex];
            }

            return PickVariantPrefab(buildingPrefabs, index);
        }

        public GameObject BuildingPrefabFor(
            DistrictType district,
            bool tall,
            bool isHouse,
            bool isStorefront,
            int index)
        {
            if (isHouse)
                return HousePrefabFor(district, index);

            int[] choices;
            if (isStorefront)
            {
                choices = StorefrontBuildingChoices;
            }
            else
            {
                switch (district)
                {
                    case DistrictType.Downtown:
                        choices = tall ? DowntownTallBuildingChoices : DowntownLowBuildingChoices;
                        break;
                    case DistrictType.Commercial:
                        choices = tall ? CommercialTallBuildingChoices : CommercialLowBuildingChoices;
                        break;
                    case DistrictType.Industrial:
                        choices = IndustrialBuildingChoices;
                        break;
                    case DistrictType.Residential:
                        choices = tall ? ResidentialTallBuildingChoices : ResidentialLowBuildingChoices;
                        break;
                    case DistrictType.GreenBelt:
                    case DistrictType.Suburban:
                    default:
                        choices = tall ? SuburbanTallBuildingChoices : SuburbanLowBuildingChoices;
                        break;
                }
            }

            return PickBuildingModel(choices, index);
        }

        public GameObject StorefrontPrefabFor(DistrictType district, int index)
        {
            DistrictAssetSet set = FindDistrictAssets(district);
            return PickPrefab(set != null ? set.storefrontPrefabs : null, storefrontPrefabs, index);
        }

        public GameObject TreePrefabFor(DistrictType district, int index)
        {
            DistrictAssetSet set = FindDistrictAssets(district);
            GameObject districtPrefab = PickVariantPrefab(set != null ? set.treePrefabs : null, index);
            return districtPrefab != null ? districtPrefab : PickVariantPrefab(treePrefabs, index);
        }

        public GameObject PropPrefabFor(DistrictType district, int index)
        {
            return PropPrefabFor(district, index, 0);
        }

        public GameObject PropPrefabFor(DistrictType district, int index, int variantIndex)
        {
            DistrictAssetSet set = FindDistrictAssets(district);

            if (index == (int)PropKind.ParkedCar)
            {
                GameObject districtOverride =
                    PickPrefab(set != null ? set.propPrefabs : null, null, index);
                if (districtOverride != null)
                    return districtOverride;

                GameObject vehicle = PickVariantPrefab(parkedVehiclePrefabs, variantIndex);
                if (vehicle != null)
                    return vehicle;
            }

            return PickPrefab(set != null ? set.propPrefabs : null, propPrefabs, index);
        }

        public Material HouseRoof()
        {
            return houseRoofMaterial != null
                ? houseRoofMaterial
                : Make("house_roof", ParseColor("#b5654a"));
        }

        public Material StoreGlass()
        {
            return storefrontGlassMaterial != null
                ? storefrontGlassMaterial
                : Make("store_glass", ParseColor("#8fd8ff"));
        }

        public Material StoreSign(int type)
        {
            if (storefrontSignMaterials != null && type >= 0 && type < storefrontSignMaterials.Length &&
                storefrontSignMaterials[type] != null)
                return storefrontSignMaterials[type];

            int index = SafeIndex(type, SignColors.Length);
            return Make("store_sign_" + index, ParseColor(SignColors[index]));
        }

        public Material Flat(string key, string htmlColor)
        {
            return Make(key, ParseColor(htmlColor));
        }
    }
}