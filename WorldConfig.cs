using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeonCity
{
    /// <summary>Один модульный дом: куски единичного размера (1x1x1, pivot — центр основания), растягиваются под участок.</summary>
    [Serializable]
    public class ModularBuilding
    {
        public GameObject ground;   // первый этаж (если у здания нет витрины)
        public GameObject middle;   // средний этаж, повторяется
        public GameObject roof;     // крыша/парапет
    }

    /// <summary>
    /// Все слоты, куда вы потом кидаете текстуры и low-poly модели (GLB → префаб).
    /// Пустой слот = процедурная заглушка, мир работает «из коробки».
    /// </summary>
    [CreateAssetMenu(menuName = "NeonCity/World Config", fileName = "WorldConfig")]
    public class WorldConfig : ScriptableObject
    {
        [Header("Мир")]
        [Tooltip("0 = случайный при каждом запуске")] public int seed = 0;
        [Tooltip("Сколько мс на кадр можно тратить на постройку чанков (меньше = плавнее, но дольше подгрузка)")] public float chunkBudgetMs = 2f;
        public int loadRadius = 1;
        public int unloadRadius = 2;
        [Tooltip("Размер тайла текстуры: 0.1 = один тайл на 10 единиц")] public float uvScale = .1f;
        public bool terrainCollider = true;

        [Header("Материалы поверхностей (порядок = enum SurfaceKind)")]
        [Tooltip("Terrain, Road, Sidewalk, Park, Meadow, House, Forest, Plaza, Parking, Industrial, Shop, Marking, MarkingWhite")]
        public Material[] surfaces;

        [Header("Материалы процедурных зданий")]
        public Material[] tallBuildingMaterials;   // 4
        public Material[] lowBuildingMaterials;    // 5
        public Material houseRoofMaterial;
        public Material storefrontGlassMaterial;
        [Tooltip("8 материалов вывесок: Пятнашка, Шестёрка, Магнат, Салон, Аптека, Пекарня, Шаурма, Кофе")] public Material[] storefrontSignMaterials;

        [Header("Модели (все необязательные)")]
        [Tooltip("Модульные здания: куски 1x1x1 растягиваются под участок")] public ModularBuilding[] modularLow, modularTall;
        [Tooltip("Готовые дома фиксированного размера")] public GameObject[] housePrefabs;
        [Tooltip("Первый этаж-магазин (8 типов), 1x1x1, лицом к +Z, растягивается вдоль фасада")] public GameObject[] storefrontPrefabs;
        [Tooltip("4 вида: лиственное, ель, берёза, осеннее")] public GameObject[] treePrefabs;
        [Tooltip("По одному на PropKind: Lamp, Hydrant, Mailbox, PhoneBox, Bench, Bin, BusStop, ParkedCar, Container, Planter")] public GameObject[] propPrefabs;

        // ------------------------------------------------------------ материалы с запасными вариантами
        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();
        static Shader fallbackShader;

        static Material Make(string key, Color c)
        {
            if (cache.TryGetValue(key, out var m) && m != null) return m;
            if (fallbackShader == null)
            {
                fallbackShader = Shader.Find("Universal Render Pipeline/Lit");
                if (fallbackShader == null) fallbackShader = Shader.Find("Standard");
                if (fallbackShader == null) fallbackShader = Shader.Find("Sprites/Default");
            }
            m = new Material(fallbackShader) { name = "NC_" + key };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            cache[key] = m;
            return m;
        }

        static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

        static readonly string[] surfDefault = { "#3e8a4c", "#3a3d4e", "#b3b6c8", "#2f9a4a", "#4aa655", "#3e9a4c", "#2c7a3a", "#c6c1ac", "#3a3d4e", "#8f8c86", "#8f8c86", "#e0b83a", "#d8dcee" };
        static readonly string[] tallDefault = { "#6b7fb0", "#7d6bb0", "#5f8fa8", "#8c8fb0" };
        static readonly string[] lowDefault = { "#a08c7a", "#8c8fb0", "#b5654a", "#9aa0c0", "#7aa08c" };
        public static readonly string[] SignColors = { "#d6282f", "#1e5aa8", "#e0302a", "#d94a8c", "#2a9a5a", "#d99a2b", "#e0742a", "#5a3a24" };

        public Material Surface(SurfaceKind k)
        {
            int i = (int)k;
            if (surfaces != null && i < surfaces.Length && surfaces[i] != null) return surfaces[i];
            return Make("surf" + i, Hex(surfDefault[i]));
        }
        public Material Building(bool tall, int idx)
        {
            var arr = tall ? tallBuildingMaterials : lowBuildingMaterials;
            if (arr != null && arr.Length > 0 && arr[idx % arr.Length] != null) return arr[idx % arr.Length];
            var def = tall ? tallDefault : lowDefault;
            return Make((tall ? "tall" : "low") + idx, Hex(def[idx % def.Length]));
        }
        public Material HouseRoof() => houseRoofMaterial != null ? houseRoofMaterial : Make("roof", Hex("#b5654a"));
        public Material StoreGlass() => storefrontGlassMaterial != null ? storefrontGlassMaterial : Make("glass", Hex("#8fd8ff"));
        public Material StoreSign(int t)
        {
            if (storefrontSignMaterials != null && t < storefrontSignMaterials.Length && storefrontSignMaterials[t] != null) return storefrontSignMaterials[t];
            return Make("sign" + t, Hex(SignColors[t % SignColors.Length]));
        }
        public Material Flat(string key, string hex) => Make(key, Hex(hex));
    }
}
