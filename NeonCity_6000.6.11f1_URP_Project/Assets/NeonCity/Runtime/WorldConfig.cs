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

    /// <summary>
    /// Материалы и необязательные модели города.
    /// При пустых слотах используется встроенный процедурный low-poly набор.
    /// </summary>
    [CreateAssetMenu(menuName = "NeonCity/World Config", fileName = "WorldConfig")]
    public sealed class WorldConfig : ScriptableObject
    {
        [Header("Мир")]
        [Tooltip("0 — случайный seed при каждом запуске.")]
        public int seed = 314159;

        [Tooltip("Бюджет генерации/построения чанка на кадр, миллисекунды.")]
        [Range(0.1f, 10f)]
        public float chunkBudgetMs = 2f;

        [Range(1, 4)]
        public int loadRadius = 1;

        [Range(2, 6)]
        public int unloadRadius = 2;

        [Tooltip("Мировой масштаб UV. 0.1 означает один повтор текстуры на 10 единиц.")]
        [Min(0.001f)]
        public float uvScale = .1f;

        public bool terrainCollider = true;

        [Tooltip("Метров в одной единице генератора. 0.2: чанк 480 ед. = 96 м; автомобиль 22 ед. = 4.4 м.")]
        [Min(0.01f)]
        public float worldScale = 0.2f;

        [Header("Запечённый город")]
        [Tooltip("Manifest готовых Addressables-чанков. Создаётся командой Neon City > Bake City.")]
        public BakedCityManifest bakedCity;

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

        [Header("Необязательные модели")]
        [Tooltip("Модульные здания: ground, middle, roof. Части рассчитаны на размер 1x1x1.")]
        public ModularBuilding[] modularLow;
        public ModularBuilding[] modularTall;

        [Tooltip("Готовые дома фиксированного размера.")]
        public GameObject[] housePrefabs;

        [Tooltip("Витрины 8 типов. Локальный фасад модели направлен вдоль +Z.")]
        public GameObject[] storefrontPrefabs;

        [Tooltip("4 вида деревьев.")]
        public GameObject[] treePrefabs;

        [Tooltip("Порядок соответствует PropKind.")]
        public GameObject[] propPrefabs;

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
                uvScale = .1f;

            uvScale = Mathf.Clamp(uvScale, .001f, 10f);

            if (float.IsNaN(worldScale) || float.IsInfinity(worldScale))
                worldScale = 0.2f;

            worldScale = Mathf.Clamp(worldScale, 0.01f, 1f);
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

        public Material Building(bool tall, int colorIndex)
        {
            Material[] materials = tall ? tallBuildingMaterials : lowBuildingMaterials;
            string[] defaults = tall ? TallDefaults : LowDefaults;

            if (materials != null && materials.Length > 0)
            {
                int index = SafeIndex(colorIndex, materials.Length);
                if (materials[index] != null) return materials[index];
            }

            int fallbackIndex = SafeIndex(colorIndex, defaults.Length);
            return Make(
                (tall ? "tall_" : "low_") + fallbackIndex,
                ParseColor(defaults[fallbackIndex]));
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